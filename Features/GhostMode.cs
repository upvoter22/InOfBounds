using System;
using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using InOfBounds.Game;

namespace InOfBounds.Features;

/// <summary>
/// Keeps other players seeing you where you started while noclip or swim mode
/// moves you around: the client's position-update packets are withheld, so the
/// server (and everyone else) just sees you standing still. When the movement
/// ends, your character is put back on that spot before any update goes out, so
/// your client and the server always agree.
///
/// Every position update the client sends goes through one of two small sender
/// functions (packet 0x141 normally, 0x1D2 in instances); the sync routine that
/// calls them only compares positions and records what it "sent", so skipping the
/// send is indistinguishable from standing still.
/// </summary>
internal sealed unsafe class GhostMode : IDisposable
{
    // Position-update sender (opcode 0x141): (this, positionBlock*, flag).
    private const string SendPositionSig =
        "48 89 5C 24 08 48 89 74 24 20 57 48 81 EC 80 0F 00 00 48 8B 05 ?? ?? ?? ?? 48 33 C4 " +
        "48 89 84 24 70 0F 00 00 48 8B F9 41 8B D8 48 8B 0D ?? ?? ?? ?? 48 8B F2 E8 ?? ?? ?? ?? 8B 4E 10";

    // Position-update sender used in instances (opcode 0x1D2): (this, positionBlock*, flag).
    private const string SendPositionInstanceSig =
        "48 89 5C 24 08 48 89 74 24 20 57 48 81 EC 80 0F 00 00 48 8B 05 ?? ?? ?? ?? 48 33 C4 " +
        "48 89 84 24 70 0F 00 00 48 8B F9 41 8B F0 48 8B 0D ?? ?? ?? ?? 48 8B DA E8 ?? ?? ?? ?? 0F B6 53 0A";

    private delegate void SendPositionDelegate(nint self, nint data, int flag);

    private readonly Plugin plugin;
    private readonly Hook<SendPositionDelegate>? sendPositionHook;
    private readonly Hook<SendPositionDelegate>? sendPositionInstanceHook;

    private Vector3 lockedPosition;
    private float lockedRotation;
    private uint lockedTerritory;

    public GhostMode(Plugin plugin, ISigScanner sigScanner, IGameInteropProvider interop)
    {
        this.plugin = plugin;

        // Both senders must be found: hiding only one would leak positions in some zones.
        if (!sigScanner.TryScanText(SendPositionSig, out var sendAddress) ||
            !sigScanner.TryScanText(SendPositionInstanceSig, out var sendInstanceAddress))
        {
            plugin.Log.Warning("Ghost mode: position senders not found; feature disabled.");
            return;
        }

        sendPositionHook = interop.HookFromAddress<SendPositionDelegate>(sendAddress, SendPositionDetour);
        sendPositionInstanceHook = interop.HookFromAddress<SendPositionDelegate>(sendInstanceAddress, SendPositionInstanceDetour);
        sendPositionHook.Enable();
        sendPositionInstanceHook.Enable();
    }

    /// <summary>
    /// False when a game update broke the sender signatures. Then nothing is withheld:
    /// other players see every move, so callers must never claim ghost mode is on.
    /// </summary>
    public bool Available => sendPositionHook != null && sendPositionInstanceHook != null;

    /// <summary>True while position updates are being withheld.</summary>
    public bool Locked { get; private set; }

    /// <summary>Starts withholding updates, pinning you where you stand now.</summary>
    public void Lock()
    {
        if (!Available)
            return;

        var obj = GameUtil.LocalObject(plugin.Objects);
        if (obj == null)
            return;

        lockedPosition = obj->Position;
        lockedRotation = obj->Rotation;
        lockedTerritory = plugin.ClientState.TerritoryType;
        Locked = true;
    }

    /// <summary>
    /// Stops withholding updates. With <paramref name="returnToLock"/>, first puts the
    /// character back where others see it; otherwise the current spot is sent as-is.
    /// </summary>
    public void Unlock(bool returnToLock)
    {
        if (!Locked)
            return;

        if (returnToLock && plugin.ClientState.TerritoryType == lockedTerritory)
        {
            var obj = GameUtil.LocalObject(plugin.Objects);
            if (obj != null)
            {
                plugin.MovePlayerTo(lockedPosition);
                obj->Rotation = lockedRotation;
            }
        }

        Locked = false;
    }

    /// <summary>Forget the lock without moving (zone changes: the old spot is meaningless).</summary>
    public void Discard() => Locked = false;

    private void SendPositionDetour(nint self, nint data, int flag)
    {
        if (Locked)
            return;
        sendPositionHook!.Original(self, data, flag);
    }

    private void SendPositionInstanceDetour(nint self, nint data, int flag)
    {
        if (Locked)
            return;
        sendPositionInstanceHook!.Original(self, data, flag);
    }

    public void Dispose()
    {
        sendPositionHook?.Dispose();
        sendPositionInstanceHook?.Dispose();
    }
}
