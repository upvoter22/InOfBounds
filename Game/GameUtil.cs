using System;
using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace InOfBounds.Game;

/// <summary>Small helpers for reading/writing the local player and camera.</summary>
internal static unsafe class GameUtil
{
    public static GameObjectStruct* LocalObject(IObjectTable objects)
    {
        var player = objects.LocalPlayer;
        return player == null ? null : (GameObjectStruct*)player.Address;
    }

    public static GameCharacter* LocalCharacter(IObjectTable objects)
    {
        var player = objects.LocalPlayer;
        return player == null ? null : (GameCharacter*)player.Address;
    }

    /// <summary>
    /// Camera yaw (DirH: 0 = north/−Z, increasing clockwise) and pitch
    /// (DirV: 0 = horizontal, positive = looking up).
    /// </summary>
    public static bool TryGetCameraAngles(out float yaw, out float pitch)
    {
        yaw = pitch = 0;
        var control = Control.Instance();
        if (control == null)
            return false;

        var camera = control->CameraManager.Camera;
        if (camera == null)
            return false;

        yaw = camera->DirH;
        pitch = camera->DirV;
        return true;
    }

    // Horizontal basis vectors for the camera's yaw.
    public static Vector3 CameraForward(float yaw) => new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
    public static Vector3 CameraRight(float yaw) => new(MathF.Cos(yaw), 0, MathF.Sin(yaw));

    // Horizontal basis vectors for a GameObject rotation (0 = facing +Z/south).
    public static Vector3 FacingForward(float rotation) => new(MathF.Sin(rotation), 0, MathF.Cos(rotation));
    public static Vector3 FacingRight(float rotation) => new(-MathF.Cos(rotation), 0, MathF.Sin(rotation));

    /// <summary>Rotation that makes a character face along a horizontal direction.</summary>
    public static float RotationFor(Vector3 direction) => MathF.Atan2(direction.X, direction.Z);
}
