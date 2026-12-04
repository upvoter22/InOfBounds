using System;
using System.Numerics;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using InOfBounds.Game;
using InOfBounds.Input;

namespace InOfBounds.Features;

/// <summary>
/// Free 3D movement used by noclip and by swim mode. The player's position and
/// facing are tracked here and pushed into the game through MovementHooks, which
/// also stops the game's own movement (gravity, jumping) from touching them — so
/// height stays locked unless you rise or sink, and motion is perfectly smooth.
///
/// Steering (setting):
///   Character (default)  W/S forward/back along your facing, A/D turn, Q/E strafe;
///                        hold the right mouse button to turn with the camera
///   Camera               W/A/S/D move relative to the camera; you face where you go
/// Always: Space up, Ctrl down, Shift boost; Left + Right mouse buttons = forward;
/// gamepad left stick (Y forward/back, X turn or strafe), L3 toggles boost; and up/down
/// follow whatever the player has bound to Jump and Descend (gamepad or keyboard).
///
/// With <c>collide</c> off (noclip) the player passes through everything. With it on
/// (swim mode alone) short raycasts stop the player at walls, floors, and ceilings.
/// </summary>
internal sealed unsafe class FreeMovement
{
    private static readonly float[] ProbeHeights = { 0.2f, 0.8f, 1.4f };
    private const float Clearance = 0.35f;
    private const float TurnSpeed = 3.0f; // radians per second (~170°/s)

    private readonly Plugin plugin;
    private bool padBoost;

    public FreeMovement(Plugin plugin) => this.plugin = plugin;

    public bool Active { get; private set; }

    /// <summary>Where the player is held (read by the SetPosition hook).</summary>
    public Vector3 Position { get; private set; }

    /// <summary>Which way the player faces (read by the SetRotation hook).</summary>
    public float Rotation { get; private set; }

    /// <summary>
    /// This frame's motion relative to the character's facing, in yalms/second:
    /// X = right, Y = up, Z = forward. Drives the walking/swimming animations.
    /// </summary>
    public Vector3 Motion { get; private set; }

    /// <summary>Starts driving the player from its current position. False if no player.</summary>
    public bool Begin()
    {
        var obj = GameUtil.LocalObject(plugin.Objects);
        if (obj == null)
            return false;

        Position = obj->Position;
        Rotation = obj->Rotation;
        Motion = Vector3.Zero;
        padBoost = false;
        Active = true;
        return true;
    }

    public void End()
    {
        Active = false;
        Motion = Vector3.Zero;
    }

    /// <summary>Moves the tracked position (used by nudge / teleport while active).</summary>
    public void Relocate(Vector3 newPosition) => Position = newPosition;

    /// <summary>Turns the tracked facing (used by saved spots while active).</summary>
    public void SetRotation(float rotation) => Rotation = rotation;

    public void Update(float dt, bool collide)
    {
        Motion = Vector3.Zero;
        if (!Active)
            return;

        var obj = GameUtil.LocalObject(plugin.Objects);
        if (obj == null || !GameUtil.TryGetCameraAngles(out var yaw, out var pitch))
            return;

        var config = plugin.Config;
        var input = plugin.Input;
        var characterSteering = config.NoclipSteering == Steering.Character;

        // --- Gather input -----------------------------------------------------------
        var advance = 0f; // +forward
        var strafe = 0f;  // +right
        var turn = 0f;    // +right (clockwise)
        var lift = 0f;    // +up

        if (input.Key(VirtualKey.W)) advance += 1;
        if (input.Key(VirtualKey.S)) advance -= 1;
        if (characterSteering)
        {
            if (input.Key(VirtualKey.D)) turn += 1;
            if (input.Key(VirtualKey.A)) turn -= 1;
            if (input.Key(VirtualKey.E)) strafe += 1;
            if (input.Key(VirtualKey.Q)) strafe -= 1;
        }
        else
        {
            if (input.Key(VirtualKey.D)) strafe += 1;
            if (input.Key(VirtualKey.A)) strafe -= 1;
        }
        if (input.Key(VirtualKey.SPACE)) lift += 1;
        if (input.Key(VirtualKey.CONTROL)) lift -= 1;
        var boost = input.Key(VirtualKey.SHIFT);

        var mouseFree = !input.ImGuiWantsMouse;
        var rightHeld = mouseFree && input.MouseDown(MouseButton.Right);
        if (rightHeld && input.MouseDown(MouseButton.Left))
            advance += 1;

        var stick = input.LeftStick;
        advance += stick.Y;
        if (characterSteering) turn += stick.X;
        else strafe += stick.X;
        if (input.PadPressed(GamepadButtons.L3)) padBoost = !padBoost;
        boost |= padBoost;

        // Up/down also follow the player's own Jump and Descend bindings (gamepad or keyboard).
        if (input.GameFocused && !input.GameTextFocused)
        {
            if (plugin.Hooks.JumpHeld) lift += 1;
            if (plugin.Hooks.DescendHeld) lift -= 1;
        }

        // --- Facing -----------------------------------------------------------------
        var rotation = Rotation;
        if (characterSteering)
        {
            if (rightHeld)
                rotation = MathF.PI - yaw; // mouse-look: face where the camera faces, like the game does
            else
                rotation -= Math.Clamp(turn, -1f, 1f) * TurnSpeed * dt; // turning right = clockwise = decreasing
            rotation = WrapAngle(rotation);
        }

        // --- Movement vector ------------------------------------------------------------
        Vector3 forward, right;
        if (characterSteering)
        {
            forward = GameUtil.FacingForward(rotation);
            right = GameUtil.FacingRight(rotation);
        }
        else
        {
            forward = GameUtil.CameraForward(yaw);
            right = GameUtil.CameraRight(yaw);
        }

        var planar = new Vector2(strafe, advance);
        if (planar.Length() > 1f)
            planar = Vector2.Normalize(planar);

        var forwardMove = forward;
        if (config.NoclipFollowCameraPitch)
        {
            var cosP = MathF.Cos(pitch);
            forwardMove = new Vector3(forward.X * cosP, MathF.Sin(pitch), forward.Z * cosP);
        }

        var velocity = (right * planar.X + forwardMove * planar.Y) * config.NoclipSpeed;
        velocity.Y += Math.Clamp(lift, -1f, 1f) * config.NoclipVerticalSpeed;
        if (boost)
            velocity *= config.NoclipBoost;

        // Camera steering: turn to face the direction of travel.
        if (!characterSteering)
        {
            var horizontal = new Vector3(velocity.X, 0, velocity.Z);
            if (horizontal.LengthSquared() > 0.0001f)
                rotation = GameUtil.RotationFor(horizontal);
        }

        // --- Apply ----------------------------------------------------------------------
        var step = velocity * dt;
        if (collide)
            step = ResolveCollision(Position, step);

        Position += step;
        Rotation = rotation;
        plugin.Hooks.SetPosition((nint)obj, Position);
        plugin.Hooks.SetRotation((nint)obj, Rotation);

        if (dt > 0)
        {
            var actual = step / dt;
            var facingForward = GameUtil.FacingForward(Rotation);
            var facingRight = GameUtil.FacingRight(Rotation);
            Motion = new Vector3(Vector3.Dot(actual, facingRight), actual.Y, Vector3.Dot(actual, facingForward));
        }

        // Never write MoveController.MovementState: forcing a state the game didn't
        // enter itself (e.g. Diving on dry land) crashed the client in testing.
    }

    private static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    /// <summary>Full step if clear; otherwise slide along whichever axes are clear.</summary>
    private static Vector3 ResolveCollision(Vector3 from, Vector3 step)
    {
        if (step.LengthSquared() < 1e-10f || !Blocked(from, step))
            return step;

        var result = Vector3.Zero;
        foreach (var axis in new[] { new Vector3(step.X, 0, 0), new Vector3(0, 0, step.Z), new Vector3(0, step.Y, 0) })
        {
            if (axis.LengthSquared() > 1e-10f && !Blocked(from + result, axis))
                result += axis;
        }

        return result;
    }

    private static bool Blocked(Vector3 from, Vector3 step)
    {
        var length = step.Length();
        var direction = step / length;
        foreach (var height in ProbeHeights)
        {
            var origin = from + new Vector3(0, height, 0);
            if (BGCollisionModule.RaycastMaterialFilter(origin, direction, out var hit, length + Clearance)
                && hit.Distance < length + Clearance)
                return true;
        }

        return false;
    }
}
