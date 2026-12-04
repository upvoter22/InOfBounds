using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace InOfBounds;

public enum NudgeFrame
{
    Character = 0,
    Camera = 1,
}

public enum TeleportTrigger
{
    MiddleClick = 0,
    CtrlLeftClick = 1,
}

/// <summary>A remembered position the player can teleport back to (same zone only).</summary>
[Serializable]
public sealed class SavedSpot
{
    public string Name { get; set; } = "";
    public uint Territory { get; set; }
    public string ZoneName { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Rotation { get; set; }
}

public enum Steering
{
    Character = 0, // W/S along your facing, A/D turn, Q/E strafe
    Camera = 1,    // W/A/S/D relative to the camera
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;

    // Dismount
    public bool DismountEnabled { get; set; } = true;

    // City mount (client-side) — default: Starlight Sleigh
    public ushort CityMountId { get; set; } = 419;

    // Noclip
    public float NoclipSpeed { get; set; } = 7f;
    public float NoclipVerticalSpeed { get; set; } = 7f;
    public float NoclipBoost { get; set; } = 2.5f;
    public bool NoclipFollowCameraPitch { get; set; }
    public Steering NoclipSteering { get; set; } = Steering.Character;

    // Ghost mode (opt-in safety switch): other players keep seeing you where
    // noclip/swim started, and you return there when you stop. Off = noclip
    // really moves you, so you can leave the map and stay there.
    public bool GhostMode { get; set; }

    // Nudge
    public float NudgeDistance { get; set; } = 1f;
    public NudgeFrame NudgeRelativeTo { get; set; } = NudgeFrame.Character;

    // Click-to-teleport
    public bool TeleportEnabled { get; set; }
    public TeleportTrigger TeleportTrigger { get; set; } = TeleportTrigger.MiddleClick;

    // Saved spots
    public List<SavedSpot> SavedSpots { get; set; } = new();
}
