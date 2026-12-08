using System;
using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;

namespace InOfBounds.Features;

/// <summary>
/// Makes free movement (noclip / swim) smooth by taking over the local player's
/// position and rotation *at the source*, and turns the jump key into a pure
/// "swim up" while free movement is active.
///
/// Why: the game still runs its own movement update every frame. It applies
/// gravity (building up fall speed because the player never lands), so the
/// character was drawn a little below the plugin's position, snapped back, and so
/// on — choppy movement, the falling pose, and the swim-idle shake. Every native
/// position/rotation change goes through GameObject::SetPosition / SetRotation, so
/// substituting the plugin's values there means nothing else ever moves the player.
/// </summary>
internal sealed unsafe class MovementHooks : IDisposable
{
    // Client::Game::Object::GameObject::SetPosition(x, y, z)
    private const string SetPositionSig =
        "40 53 48 83 EC 20 F3 0F 11 89 B0 00 00 00 48 8B D9 F3 0F 11 91 B4 00 00 00 F3 0F 11 99 B8 00 00 00";

    // Client::Game::Object::GameObject::SetRotation(rotation)
    private const string SetRotationSig =
        "40 53 48 83 EC 20 F3 0F 10 81 C0 00 00 00 48 8B D9 0F 2E C1 7A 02 74 28";

    // InputData::IsInputIdDownIgnoreGamepadModifier — resolved through its call in the
    // local movement code (which asks it about the JUMP input).
    private const string InputDownSig = "E8 ?? ?? ?? ?? 84 C0 74 05 F3 45 0F 58 D9";

    // InputData::IsInputIdPressed
    private const string InputPressedSig =
        "48 89 74 24 18 57 41 56 41 57 48 83 EC 20 48 63 C2 48 8B F9 4C 6B F0 0B 48 89 5C 24 40 " +
        "4C 03 B1 B8 09 00 00 33 F6 48 89 6C 24 48 44 8D 7E 02";

    // InputData.InputId values (index into the player's keybind table).
    private const int JumpInputId = 348;     // JUMP (keyboard bind)
    private const int PadJumpInputId = 526;  // PAD_JUMPANDCANCELCAST (the gamepad's jump bind)
    private const int DescendInputId = 448;  // MOVE_DESCENT (keyboard and gamepad binds)

    private delegate void SetPositionDelegate(nint obj, float x, float y, float z);
    private delegate void SetRotationDelegate(nint obj, float rotation);
    private delegate byte InputQueryDelegate(nint inputData, int inputId);

    private readonly Plugin plugin;
    private readonly Hook<SetPositionDelegate>? setPositionHook;
    private readonly Hook<SetRotationDelegate>? setRotationHook;
    private readonly Hook<InputQueryDelegate>? inputDownHook;
    private readonly Hook<InputQueryDelegate>? inputPressedHook;

    public MovementHooks(Plugin plugin, ISigScanner sigScanner, IGameInteropProvider interop)
    {
        this.plugin = plugin;

        // All four must be found before anything is hooked; otherwise noclip, swim and
        // city mount are switched off (Available = false) and the rest of the plugin runs.
        if (!sigScanner.TryScanText(SetPositionSig, out var setPositionAddress) ||
            !sigScanner.TryScanText(SetRotationSig, out var setRotationAddress) ||
            !sigScanner.TryScanText(InputDownSig, out var inputDownAddress) ||
            !sigScanner.TryScanText(InputPressedSig, out var inputPressedAddress))
        {
            plugin.Log.Warning("Movement hooks: game functions not found; noclip, swim and city mount disabled.");
            return;
        }

        setPositionHook = interop.HookFromAddress<SetPositionDelegate>(setPositionAddress, SetPositionDetour);
        setRotationHook = interop.HookFromAddress<SetRotationDelegate>(setRotationAddress, SetRotationDetour);
        inputDownHook = interop.HookFromAddress<InputQueryDelegate>(inputDownAddress, InputDownDetour);
        inputPressedHook = interop.HookFromAddress<InputQueryDelegate>(inputPressedAddress, InputPressedDetour);

        setPositionHook.Enable();
        setRotationHook.Enable();
        inputDownHook.Enable();
        inputPressedHook.Enable();
    }

    /// <summary>False when a game update broke these signatures (noclip, swim and city mount need them).</summary>
    public bool Available => setPositionHook != null;

    /// <summary>Sets an object's position through the game (also updates its model).</summary>
    public void SetPosition(nint obj, Vector3 position)
    {
        if (setPositionHook != null)
            setPositionHook.Original(obj, position.X, position.Y, position.Z);
        else if (obj != 0)
            ((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)obj)->Position = position;
    }

    /// <summary>Sets an object's rotation through the game (also updates its model).</summary>
    public void SetRotation(nint obj, float rotation)
    {
        if (setRotationHook != null)
            setRotationHook.Original(obj, rotation);
        else if (obj != 0)
            ((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)obj)->Rotation = rotation;
    }

    /// <summary>The player's own Jump binding is held (keyboard or gamepad) — read past our suppression.</summary>
    public bool JumpHeld => IsHeld(JumpInputId) || IsHeld(PadJumpInputId);

    /// <summary>The player's own Descend binding is held (keyboard or gamepad).</summary>
    public bool DescendHeld => IsHeld(DescendInputId);

    /// <summary>Asks the game's own input object whether a bound control is held right now.</summary>
    private bool IsHeld(int inputId)
    {
        var ui = (nint)FFXIVClientStructs.FFXIV.Client.UI.UIInputData.Instance(); // inherits InputData at offset 0
        return ui != 0 && inputDownHook != null && inputDownHook.Original(ui, inputId) != 0;
    }

    private static bool IsJump(int inputId) => inputId is JumpInputId or PadJumpInputId;

    private bool Controls(nint obj) => obj != 0 && obj == plugin.LocalPlayerAddress && plugin.Free.Active;

    private void SetPositionDetour(nint obj, float x, float y, float z)
    {
        if (Controls(obj))
        {
            var p = plugin.Free.Position;
            x = p.X;
            y = p.Y;
            z = p.Z;
        }

        setPositionHook!.Original(obj, x, y, z);
    }

    private void SetRotationDetour(nint obj, float rotation)
    {
        if (Controls(obj))
            rotation = plugin.Free.Rotation;

        setRotationHook!.Original(obj, rotation);
    }

    // While noclip/swim is moving you, the game never sees the jump key: no hop, no jump
    // animation, no jump sent to the server. The plugin reads Space / the gamepad
    // directly, so jump still means "swim / float upward".
    private byte InputDownDetour(nint data, int inputId) =>
        IsJump(inputId) && plugin.Free.Active ? (byte)0 : inputDownHook!.Original(data, inputId);

    private byte InputPressedDetour(nint data, int inputId) =>
        IsJump(inputId) && plugin.Free.Active ? (byte)0 : inputPressedHook!.Original(data, inputId);

    public void Dispose()
    {
        setPositionHook?.Dispose();
        setRotationHook?.Dispose();
        inputDownHook?.Dispose();
        inputPressedHook?.Dispose();
    }
}
