using System;
using System.Numerics;
using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using InOfBounds.Game;
using InOfBounds.Input;

namespace InOfBounds.Features;

/// <summary>
/// Teleports the player to the point under the mouse cursor, if it is walkable
/// ground — at any distance the camera can see.
///
/// Triggers:
///   Middle click      hold the middle button to aim (marker shows), release to teleport
///   Ctrl + Left click hold Ctrl to aim (marker shows), left click to teleport
/// </summary>
internal sealed unsafe class ClickTeleport
{
    // Surfaces steeper than ~57° (normal.Y below this) aren't considered ground.
    private const float MinGroundNormalY = 0.55f;

    // How far the cursor ray reaches — effectively "as far as the camera can see".
    private const float ViewDistance = 100000f;

    private readonly Plugin plugin;
    private bool middleArmed;

    public ClickTeleport(Plugin plugin) => this.plugin = plugin;

    public bool Aiming { get; private set; }
    public bool HasTarget { get; private set; }
    public bool TargetValid { get; private set; }
    public Vector3 Target { get; private set; }
    public float TargetDistance { get; private set; }

    public void Update()
    {
        Aiming = HasTarget = TargetValid = false;

        var config = plugin.Config;
        var input = plugin.Input;
        if (!config.TeleportEnabled)
        {
            middleArmed = false;
            return;
        }

        var player = GameUtil.LocalObject(plugin.Objects);
        if (player == null)
            return;

        var clickBlocked = input.ImGuiWantsMouse || input.CursorOverGameUi;
        bool fire;

        if (config.TeleportTrigger == TeleportTrigger.MiddleClick)
        {
            if (input.MousePressed(MouseButton.Middle) && !clickBlocked)
                middleArmed = true;

            Aiming = middleArmed && input.MouseDown(MouseButton.Middle);
            fire = middleArmed && input.MouseReleased(MouseButton.Middle);
            if (fire || !input.MouseDown(MouseButton.Middle))
                middleArmed = false;
        }
        else
        {
            middleArmed = false;
            Aiming = input.Key(VirtualKey.CONTROL);
            fire = Aiming && input.MousePressed(MouseButton.Left) && !clickBlocked;
        }

        if (!Aiming && !fire)
            return;

        ResolveTarget(player->Position);

        if (fire && TargetValid)
            plugin.MovePlayerTo(Target);
    }

    private void ResolveTarget(Vector3 playerPosition)
    {
        // No range limit: anything the camera can see under the cursor is fair game.
        if (!plugin.GameGui.ScreenToWorld(plugin.Input.Cursor, out var hit, ViewDistance))
            return;

        HasTarget = true;
        Target = hit;
        TargetDistance = Vector3.Distance(playerPosition, hit);

        // Pull back slightly toward the player so a hit on a wall face resolves
        // to the ground at its base, then look straight down for walkable ground.
        var toPlayer = playerPosition - hit;
        toPlayer.Y = 0;
        var probe = hit;
        if (toPlayer.LengthSquared() > 0.01f)
            probe += Vector3.Normalize(toPlayer) * 0.3f;
        probe.Y += 1.2f;

        if (!BGCollisionModule.RaycastMaterialFilter(probe, new Vector3(0, -1, 0), out var ground, 4f))
            return;

        var normal = ground.Normal;
        if (normal.LengthSquared() < 0.01f)
            normal = Vector3.Cross(ground.V2 - ground.V1, ground.V3 - ground.V1); // not all colliders fill Normal
        if (normal.LengthSquared() < 0.0001f)
            return;
        normal = Vector3.Normalize(normal);

        Target = ground.Point;
        TargetDistance = Vector3.Distance(playerPosition, ground.Point);
        TargetValid = MathF.Abs(normal.Y) >= MinGroundNormalY;
    }
}
