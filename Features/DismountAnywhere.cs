using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using InOfBounds.Game;

namespace InOfBounds.Features;

/// <summary>
/// Lets the player dismount anywhere: mid-air, in no-dismount/no-landing zones,
/// out of bounds, underwater, and grounded out of bounds — from the dismount
/// button, the hotbar mount (re-using a mount while mounted), or /dismount.
/// </summary>
internal sealed unsafe class DismountAnywhere : IDisposable
{
    // Client::Game::GameMain::ExecuteCommand — sends a client command to the
    // server. Command 101 (0x65) is the dismount request.
    private const string ExecuteCommandSig =
        "48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 57 48 81 EC 80 0F 00 00 " +
        "48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 70 0F 00 00 8B E9 41 8B D9 " +
        "48 8B 0D ?? ?? ?? ?? 41 8B F8 8B F2 E8";

    // Client::Game::UI::UIState::GetIsAirDismountable(Vector3* outPos) — the gate
    // on the flying dismount path (fails when too high, over restricted or
    // unwalkable terrain, out of bounds, or underwater).
    private const string GetIsAirDismountableSig =
        "48 89 5C 24 08 48 89 74 24 18 57 48 81 EC 70 02 00 00 " +
        "48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 60 02 00 00 " +
        "48 8B 1D ?? ?? ?? ?? 48 8B FA 48 85 DB";

    // Client::Game::UI::UIState::Dismount(byte arg) — the entry point for every
    // dismount request: the dismount button/general action, and ActionManager::
    // UseAction when a mount action is used while already mounted (hotbar).
    private const string DismountSig =
        "48 89 5C 24 10 48 89 6C 24 18 57 48 83 EC 60 48 8B 3D ?? ?? ?? ?? " +
        "0F B6 EA 48 8B D9 48 85 FF";

    private const uint DismountCommandId = 101;

    private delegate long ExecuteCommandDelegate(uint command, int param1, int param2, int param3, int param4);
    private delegate byte GetIsAirDismountableDelegate(nint uiState, Vector3* outPosition);
    private delegate void DismountDelegate(nint uiState, byte arg);

    private readonly Plugin plugin;
    private readonly ExecuteCommandDelegate? executeCommand;
    private readonly DismountDelegate? dismount;
    private readonly Hook<GetIsAirDismountableDelegate>? airDismountableHook;
    private readonly Hook<DismountDelegate>? dismountHook;

    public DismountAnywhere(Plugin plugin, ISigScanner sigScanner, IGameInteropProvider interop)
    {
        this.plugin = plugin;

        // All three functions must be found before anything is hooked. If a game patch
        // changed one, only this feature is switched off (Available = false) instead of
        // calling into the wrong code or failing the whole plugin.
        if (!sigScanner.TryScanText(ExecuteCommandSig, out var executeAddress) ||
            !sigScanner.TryScanText(DismountSig, out var dismountAddress) ||
            !sigScanner.TryScanText(GetIsAirDismountableSig, out var airDismountableAddress))
        {
            plugin.Log.Warning("Dismount Anywhere: game functions not found; feature disabled.");
            return;
        }

        executeCommand = Marshal.GetDelegateForFunctionPointer<ExecuteCommandDelegate>(executeAddress);
        dismount = Marshal.GetDelegateForFunctionPointer<DismountDelegate>(dismountAddress);
        dismountHook = interop.HookFromAddress<DismountDelegate>(dismountAddress, DismountDetour);
        airDismountableHook = interop.HookFromAddress<GetIsAirDismountableDelegate>(
            airDismountableAddress, GetIsAirDismountableDetour);

        airDismountableHook.Enable();
        dismountHook.Enable();
    }

    /// <summary>False when a game update broke this feature's signatures.</summary>
    public bool Available => dismountHook != null;

    /// <summary>Dismount through the game's own handler (used by /dismount and the UI).</summary>
    public void DismountNow()
    {
        if (plugin.CityMount.Dismount())
            return; // the city mount is client-side: just take it off locally

        if (dismount == null)
        {
            plugin.Print("Dismount Anywhere isn't available on this game version.");
            return;
        }

        if (!plugin.Condition[ConditionFlag.Mounted])
        {
            plugin.Print("You are not mounted.");
            return;
        }

        // Calls the (hooked) game function, so it behaves exactly like the button.
        dismount((nint)UIState.Instance(), 0);
    }

    private void DismountDetour(nint uiState, byte arg)
    {
        try
        {
            // Riding a client-side city mount: the server doesn't know about it, so the
            // dismount button / hotbar mount just takes it off locally.
            if (plugin.CityMount.Active)
            {
                plugin.CityMount.Dismount();
                return;
            }

            // The game's grounded path has a mount-capability check that refuses
            // the dismount out of bounds (and for some mounts). When grounded,
            // send the native grounded dismount command directly instead.
            if (plugin.Config.DismountEnabled && IsGroundedOnMount())
            {
                executeCommand!(DismountCommandId, 0, 0, 0, 0);
                return;
            }
        }
        catch (Exception ex)
        {
            plugin.Log.Error(ex, "Dismount detour failed; falling back to the game's handler.");
        }

        // Airborne/underwater: the game sends a location-based dismount, gated by
        // GetIsAirDismountable — which the hook below forces to succeed.
        dismountHook!.Original(uiState, arg);
    }

    private byte GetIsAirDismountableDetour(nint uiState, Vector3* outPosition)
    {
        var result = airDismountableHook!.Original(uiState, outPosition);
        if (result != 0 || !plugin.Config.DismountEnabled || !plugin.Condition[ConditionFlag.Mounted])
            return result;

        var player = plugin.Objects.LocalPlayer;
        if (player == null)
            return result;

        // No valid spot below: dismount in place and fall/swim from there.
        *outPosition = player.Position;
        return 1;
    }

    private bool IsGroundedOnMount()
    {
        var condition = plugin.Condition;
        if (!condition[ConditionFlag.Mounted] || condition[ConditionFlag.RidingPillion])
            return false;
        if (condition[ConditionFlag.InFlight] || condition[ConditionFlag.Diving])
            return false;

        var character = GameUtil.LocalCharacter(plugin.Objects);
        return character != null && character->MoveController.MovementState == MovementStateOptions.Normal;
    }

    public void Dispose()
    {
        dismountHook?.Dispose();
        airDismountableHook?.Dispose();
    }
}
