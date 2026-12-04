using System;
using System.Runtime.InteropServices;
using Dalamud.Memory;
using Dalamud.Plugin.Services;

namespace InOfBounds.Features;

/// <summary>
/// Lets the camera pass through walls and terrain. Without this, noclipping into a
/// wall makes the camera collide and get pushed in against the character, and the
/// game fades the character out when the camera is that close — it "disappears".
///
/// Same technique as Cammy's "Disable Camera Collision": the camera update calls a
/// collision check and only adjusts the camera when it returns true; the call is
/// replaced with <c>xor al, al</c> (+ nops) so it always reports "no collision".
/// </summary>
internal sealed class CameraNoCollision : IDisposable
{
    // Leading context starts on a non-call instruction (ScanText would otherwise
    // follow the E8 to its target); the call itself is 4 bytes in.
    private const string CollisionCallSig =
        "89 74 24 58 E8 ?? ?? ?? ?? 84 C0 0F 84 ?? ?? ?? ?? F3 0F 10 44 24 ?? 41 B7 01";
    private const int CallOffset = 4;

    private static readonly byte[] Patch = { 0x30, 0xC0, 0x90, 0x90, 0x90 }; // xor al, al; nop x3

    private readonly IPluginLog log;
    private readonly nint address;
    private readonly byte[] original = new byte[5];

    public CameraNoCollision(ISigScanner sigScanner, IPluginLog log)
    {
        this.log = log;
        if (!sigScanner.TryScanText(CollisionCallSig, out var match))
        {
            log.Warning("Camera collision call not found; camera will still collide while noclipping.");
            return;
        }

        address = match + CallOffset;
        Marshal.Copy(address, original, 0, original.Length);
        if (original[0] != 0xE8)
        {
            log.Warning("Unexpected bytes at the camera collision call; leaving it alone.");
            address = 0;
        }
    }

    public bool Available => address != 0;

    public bool Enabled { get; private set; }

    public void SetEnabled(bool on)
    {
        if (!Available || on == Enabled)
            return;

        Write(on ? Patch : original);
        Enabled = on;
    }

    private void Write(byte[] bytes)
    {
        try
        {
            MemoryHelper.ChangePermission(address, bytes.Length, MemoryProtection.ExecuteReadWrite, out var old);
            Marshal.Copy(bytes, 0, address, bytes.Length);
            MemoryHelper.ChangePermission(address, bytes.Length, old, out _);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Failed to patch camera collision.");
        }
    }

    public void Dispose() => SetEnabled(false);
}
