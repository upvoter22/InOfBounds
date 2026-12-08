using System;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using InOfBounds.Features;
using InOfBounds.Game;
using InOfBounds.Input;
using InOfBounds.UI;

namespace InOfBounds;

public sealed class Plugin : IDalamudPlugin
{
    internal const string DisplayName = "In of Bounds";

    private const string NoclipCommand = "/noclip";
    private const string DismountCommand = "/dismount";
    private const string SwimCommand = "/swim";
    private const string GhostCommand = "/ghost";
    private const string SpotCommand = "/spot";
    private const string CityMountCommand = "/citymount";
    private const string NudgeCommand = "/nudge";
    private const string WindowCommand = "/iob";

    private static readonly string[] AllCommands =
    {
        NoclipCommand, DismountCommand, SwimCommand, GhostCommand, SpotCommand, CityMountCommand, NudgeCommand, WindowCommand,
    };

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IFramework framework;
    private readonly IDataManager data;
    private readonly MainWindow window;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        ISigScanner sigScanner,
        IGameInteropProvider interop,
        ICondition condition,
        IObjectTable objects,
        IClientState clientState,
        IGameGui gameGui,
        IDataManager data,
        IChatGui chat,
        IFramework framework,
        IKeyState keyState,
        IGamepadState gamepadState,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.chat = chat;
        this.framework = framework;
        Condition = condition;
        Objects = objects;
        ClientState = clientState;
        GameGui = gameGui;
        this.data = data;
        Log = log;

        Config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Input = new InputState(keyState, gamepadState);
        Free = new FreeMovement(this);
        Swim = new SwimMode();
        Animator = new MotionAnimator(this);
        Teleport = new ClickTeleport(this);
        Dismount = new DismountAnywhere(this, sigScanner, interop);
        Ghost = new GhostMode(this, sigScanner, interop);
        Hooks = new MovementHooks(this, sigScanner, interop);
        CameraPatch = new CameraNoCollision(sigScanner, log);
        CityMount = new CityMount(this, sigScanner, data);
        window = new MainWindow(this);

        // Commands are hidden from Dalamud's help lists: the installer description lists them.
        AddCommand(NoclipCommand, OnNoclipCommand);
        AddCommand(DismountCommand, OnDismountCommand);
        AddCommand(SwimCommand, OnSwimCommand);
        AddCommand(GhostCommand, OnGhostCommand);
        AddCommand(CityMountCommand, OnCityMountCommand);
        AddCommand(SpotCommand, OnSpotCommand);
        AddCommand(NudgeCommand, OnNudgeCommand);
        AddCommand(WindowCommand, OnWindowCommand);

        ReportUnavailableFeatures();

        framework.Update += OnFrameworkUpdate;
        clientState.TerritoryChanged += OnTerritoryChanged;
        pluginInterface.UiBuilder.Draw += window.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += window.Open;
        pluginInterface.UiBuilder.OpenMainUi += window.Open;
    }

    internal Configuration Config { get; }
    internal ICondition Condition { get; }
    internal IObjectTable Objects { get; }
    internal IClientState ClientState { get; }
    internal IGameGui GameGui { get; }
    internal IPluginLog Log { get; }
    internal InputState Input { get; }
    internal FreeMovement Free { get; }
    internal SwimMode Swim { get; }
    internal MotionAnimator Animator { get; }
    internal MovementHooks Hooks { get; }

    /// <summary>The local player's GameObject address, refreshed every frame (0 when none).</summary>
    internal nint LocalPlayerAddress { get; private set; }
    internal ClickTeleport Teleport { get; }
    internal DismountAnywhere Dismount { get; }
    internal GhostMode Ghost { get; }
    internal CameraNoCollision CameraPatch { get; }
    internal CityMount CityMount { get; }

    /// <summary>Noclip is on (free movement with no collision).</summary>
    internal bool NoclipEnabled { get; private set; }

    internal void SaveConfig() => pluginInterface.SavePluginConfig(Config);

    private void AddCommand(string name, IReadOnlyCommandInfo.HandlerDelegate handler) =>
        commands.AddHandler(name, new CommandInfo(handler) { ShowInHelp = false });

    internal void Print(string message) => chat.Print(message, DisplayName);

    /// <summary>Ghost mode is switched on and actually able to hide your movement.</summary>
    internal bool GhostOn => Config.GhostMode && Ghost.Available;

    /// <summary>
    /// After a game update some signatures may no longer match. Those features switch
    /// themselves off; say which ones once, so it's not a silent mystery.
    /// </summary>
    private void ReportUnavailableFeatures()
    {
        var missing = new System.Collections.Generic.List<string>();
        if (!Dismount.Available) missing.Add("Dismount Anywhere");
        if (!Ghost.Available) missing.Add("Ghost mode");
        if (!Hooks.Available) missing.Add("Noclip, Swim mode");
        if (!CityMount.Available || !Hooks.Available) missing.Add("City mount");
        if (!CameraPatch.Available) missing.Add("Camera through walls");
        if (missing.Count == 0)
            return;

        var list = string.Join(", ", missing);
        Log.Warning($"Disabled after a game update: {list}");
        chat.PrintError($"Not available on this game version (wait for a plugin update): {list}.", DisplayName);
    }

    /// <summary>Runs an action on the game's framework thread (safe from UI callbacks).</summary>
    internal void OnFramework(Action action) => framework.RunOnFrameworkThread(action);

    // ---- Shared movement helpers -------------------------------------------------

    /// <summary>Instantly moves the player (framework thread only).</summary>
    internal unsafe void MovePlayerTo(Vector3 position)
    {
        var obj = GameUtil.LocalObject(Objects);
        if (obj == null)
            return;

        if (Free.Active)
        {
            Free.Relocate(position);
            Hooks.SetPosition((nint)obj, position);
        }
        else
        {
            obj->Position = position;
        }
    }

    /// <summary>
    /// Nudges the player along a local direction (X = right, Y = up, Z = forward, relative
    /// to the character or the camera) by <paramref name="distance"/>, or the window's value.
    /// </summary>
    internal void Nudge(Vector3 local, float? distance = null)
    {
        OnFramework(() =>
        {
            unsafe
            {
                var obj = GameUtil.LocalObject(Objects);
                if (obj == null)
                    return;

                Vector3 forward, right;
                if (Config.NudgeRelativeTo == NudgeFrame.Camera && GameUtil.TryGetCameraAngles(out var yaw, out _))
                {
                    forward = GameUtil.CameraForward(yaw);
                    right = GameUtil.CameraRight(yaw);
                }
                else
                {
                    forward = GameUtil.FacingForward(obj->Rotation);
                    right = GameUtil.FacingRight(obj->Rotation);
                }

                var delta = (right * local.X + Vector3.UnitY * local.Y + forward * local.Z) * (distance ?? Config.NudgeDistance);
                Vector3 current = obj->Position;
                MovePlayerTo(current + delta);
            }
        });
    }

    internal void SetNoclip(bool on)
    {
        OnFramework(() =>
        {
            if (on && !Hooks.Available)
            {
                Print("Noclip isn't available on this game version.");
                return;
            }

            if (on && Objects.LocalPlayer == null)
            {
                Print("Can't enable noclip right now — no character loaded.");
                return;
            }

            NoclipEnabled = on;
            Print(on ? "Noclip ON." : "Noclip OFF.");
            if (on)
                WarnGhostUnavailable();
        });
    }

    internal void SetSwim(bool on)
    {
        OnFramework(() =>
        {
            if (on && !Hooks.Available)
            {
                Print("Swim mode isn't available on this game version.");
                return;
            }

            Swim.SetEnabled(on);
            Print(on ? "Swim mode ON (only you can see the swimming)." : "Swim mode OFF.");
            if (on)
                WarnGhostUnavailable();
        });
    }

    /// <summary>Ghost mode is wanted but broken by a game update: make sure the player knows others see them move.</summary>
    private void WarnGhostUnavailable()
    {
        if (Config.GhostMode && !Ghost.Available)
            chat.PrintError("Ghost mode isn't available on this game version — other players WILL see you move.", DisplayName);
    }

    // ---- Saved spots ------------------------------------------------------------------

    internal uint CurrentTerritory => ClientState.TerritoryType;

    internal string ZoneName(uint territory)
    {
        var row = data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(territory);
        var name = row?.PlaceName.ValueNullable?.Name.ExtractText();
        return string.IsNullOrWhiteSpace(name) ? $"Zone {territory}" : name;
    }

    /// <summary>Saves where the player stands (and faces) as a new spot.</summary>
    internal void SaveSpot(string? name = null)
    {
        OnFramework(() =>
        {
            unsafe
            {
                var obj = GameUtil.LocalObject(Objects);
                if (obj == null)
                {
                    Print("Can't save a spot right now — no character loaded.");
                    return;
                }

                Vector3 pos = obj->Position;
                var spot = new SavedSpot
                {
                    Name = string.IsNullOrWhiteSpace(name) ? $"Spot {Config.SavedSpots.Count + 1}" : name.Trim(),
                    Territory = CurrentTerritory,
                    ZoneName = ZoneName(CurrentTerritory),
                    X = pos.X,
                    Y = pos.Y,
                    Z = pos.Z,
                    Rotation = obj->Rotation,
                };
                Config.SavedSpots.Add(spot);
                SaveConfig();
                Print($"Saved \"{spot.Name}\" ({spot.ZoneName}). Use /spot {Config.SavedSpots.Count} to come back.");
            }
        });
    }

    /// <summary>Teleports back to a saved spot (same zone only), facing the saved way.</summary>
    internal void GoToSpot(SavedSpot spot)
    {
        OnFramework(() =>
        {
            unsafe
            {
                var obj = GameUtil.LocalObject(Objects);
                if (obj == null)
                    return;

                if (spot.Territory != CurrentTerritory)
                {
                    Print($"\"{spot.Name}\" is in {spot.ZoneName} — travel there first.");
                    return;
                }

                MovePlayerTo(new Vector3(spot.X, spot.Y, spot.Z));
                if (Free.Active)
                    Free.SetRotation(spot.Rotation);
                Hooks.SetRotation((nint)obj, spot.Rotation);
            }
        });
    }

    internal void DeleteSpot(SavedSpot spot)
    {
        OnFramework(() =>
        {
            Config.SavedSpots.Remove(spot);
            SaveConfig();
        });
    }

    // ---- City mount -----------------------------------------------------------------

    /// <summary>Gets on (optionally a different mount) or off the client-side mount.</summary>
    internal void SetCityMount(bool on, ushort? mountId = null)
    {
        OnFramework(() =>
        {
            if (!CityMount.Available || !Hooks.Available)
            {
                if (on)
                    Print("City mount isn't available on this game version.");
                return;
            }

            if (mountId is { } id && id != Config.CityMountId)
            {
                Config.CityMountId = id;
                SaveConfig();
            }

            if (!on)
            {
                if (CityMount.Dismount(force: true))
                    Print("City mount OFF.");
                return;
            }

            if (CityMount.Mount(Config.CityMountId))
            {
                Print($"Riding {CityMount.MountName(Config.CityMountId)} (only you see it). Fly with the noclip controls.");
                WarnGhostUnavailable();
            }
        });
    }

    internal void SetTeleport(bool on)
    {
        OnFramework(() =>
        {
            Config.TeleportEnabled = on;
            SaveConfig();
            Print(on ? "Click to teleport ON." : "Click to teleport OFF.");
        });
    }

    internal void SetGhost(bool on)
    {
        OnFramework(() =>
        {
            if (on && !Ghost.Available)
            {
                chat.PrintError("Ghost mode isn't available on this game version — other players see you move.", DisplayName);
                return;
            }

            Config.GhostMode = on;
            SaveConfig();
            if (on)
                Print(Free.Active
                    ? "Ghost mode ON — others now see you here; you'll return here when you stop."
                    : "Ghost mode ON — while you noclip or swim, others keep seeing you where you started.");
            else
                Print(Free.Active
                    ? "Ghost mode OFF — others now see you where you are, and you'll stay where you stop."
                    : "Ghost mode OFF — noclip and swim really move you.");
        });
    }

    /// <summary>While ghosted: make your current spot the one others see, and keep ghosting from there.</summary>
    internal void GhostStayHere()
    {
        OnFramework(() =>
        {
            if (!Ghost.Locked)
            {
                Print("Ghost mode isn't holding a position right now.");
                return;
            }

            Ghost.Unlock(returnToLock: false); // next frame re-locks at the new spot
            Print("Position kept — others now see you here.");
        });
    }

    // ---- Framework -----------------------------------------------------------------

    private void OnFrameworkUpdate(IFramework fw)
    {
        var dt = (float)fw.UpdateDelta.TotalSeconds;
        if (dt <= 0f || dt > 0.25f)
            dt = 1f / 60f;

        LocalPlayerAddress = Objects.LocalPlayer?.Address ?? 0;
        Input.Update();
        CityMount.Update();
        SyncMovement();
        Free.Update(dt, collide: !NoclipEnabled); // swim alone bumps into walls; noclip passes through
        CameraPatch.SetEnabled(NoclipEnabled); // camera passes through walls while noclipping
        Teleport.Update();
        Animator.Update(dt); // last, so it sees this frame's movement
    }

    /// <summary>
    /// Starts/stops free movement when noclip or swim mode is toggled, and keeps the
    /// ghost lock in step with it. Ending the movement under ghost mode returns you
    /// to where others see you *before* the game sends any position update.
    /// </summary>
    private void SyncMovement()
    {
        var wantFree = Hooks.Available && (NoclipEnabled || Swim.Enabled || CityMount.Active);
        if (wantFree && !Free.Active)
        {
            if (!Free.Begin())
                return; // no character yet (e.g. loading screen) — try again next frame
        }
        else if (!wantFree && Free.Active)
        {
            Free.End();
        }

        var wantLock = Free.Active && GhostOn;
        if (wantLock && !Ghost.Locked)
            Ghost.Lock();
        else if (!wantLock && Ghost.Locked)
            Ghost.Unlock(returnToLock: !Free.Active); // ghost switched off mid-move = keep the new spot
    }

    private void OnTerritoryChanged(uint territory)
    {
        // Tracked/locked positions belong to the old zone; never carry them over.
        Ghost.Discard();
        Free.End();
        CityMount.Forget(); // the character object is rebuilt on zone change
        if (NoclipEnabled)
        {
            NoclipEnabled = false;
            Print("Noclip turned off for the zone change.");
        }
    }

    // ---- Commands --------------------------------------------------------------------

    private static bool? ParseOnOff(string args) => args.Trim().ToLowerInvariant() switch
    {
        "on" or "1" or "true" => true,
        "off" or "0" or "false" => false,
        _ => null,
    };

    private void OnNoclipCommand(string command, string args) =>
        SetNoclip(ParseOnOff(args) ?? !NoclipEnabled);

    private void OnSwimCommand(string command, string args) =>
        SetSwim(ParseOnOff(args) ?? !Swim.Enabled);

    private void OnCityMountCommand(string command, string args)
    {
        var a = args.Trim();
        if (a.Length == 0)
        {
            SetCityMount(!CityMount.Active);
            return;
        }

        if (ParseOnOff(a) is { } onOff)
        {
            SetCityMount(onOff);
            return;
        }

        var match = CityMount.Mounts.FirstOrDefault(m => m.Name.Equals(a, StringComparison.OrdinalIgnoreCase));
        if (match.Id == 0)
            match = CityMount.Mounts.FirstOrDefault(m => m.Name.Contains(a, StringComparison.OrdinalIgnoreCase));
        if (match.Id == 0)
        {
            Print($"No mount called \"{a}\".");
            return;
        }

        if (CityMount.Active)
            SetCityMount(false);
        SetCityMount(true, match.Id);
    }

    private void OnSpotCommand(string command, string args)
    {
        var a = args.Trim();
        if (a.Length == 0)
        {
            Print("Usage: /spot save [name]  ·  /spot <number or name>");
            return;
        }

        if (a.Equals("save", StringComparison.OrdinalIgnoreCase) || a.StartsWith("save ", StringComparison.OrdinalIgnoreCase))
        {
            SaveSpot(a.Length > 4 ? a[4..] : null);
            return;
        }

        SavedSpot? spot = null;
        if (int.TryParse(a, out var number) && number >= 1 && number <= Config.SavedSpots.Count)
            spot = Config.SavedSpots[number - 1];
        else
            spot = Config.SavedSpots.Find(s => s.Name.Equals(a, StringComparison.OrdinalIgnoreCase));

        if (spot == null)
            Print($"No saved spot \"{a}\". You have {Config.SavedSpots.Count}.");
        else
            GoToSpot(spot);
    }

    private void OnGhostCommand(string command, string args)
    {
        if (args.Trim().Equals("here", StringComparison.OrdinalIgnoreCase))
        {
            GhostStayHere();
            return;
        }

        SetGhost(ParseOnOff(args) ?? !Config.GhostMode);
    }

    private void OnDismountCommand(string command, string args) => OnFramework(Dismount.DismountNow);

    private void OnNudgeCommand(string command, string args)
    {
        var parts = args.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Vector3? direction = parts.Length == 0 ? null : parts[0] switch
        {
            "forward" or "fwd" or "f" => new Vector3(0, 0, 1),
            "back" or "backward" or "b" => new Vector3(0, 0, -1),
            "left" or "l" => new Vector3(-1, 0, 0),
            "right" or "r" => new Vector3(1, 0, 0),
            "up" or "u" => new Vector3(0, 1, 0),
            "down" or "d" => new Vector3(0, -1, 0),
            _ => null,
        };
        if (direction == null)
        {
            Print("Usage: /nudge <forward|back|left|right|up|down> [distance]");
            return;
        }

        float? distance = null;
        if (parts.Length > 1)
        {
            if (!float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d) || d <= 0)
            {
                Print($"\"{parts[1]}\" isn't a distance. Example: /nudge {parts[0]} 5");
                return;
            }
            distance = d;
        }

        Nudge(direction.Value, distance);
    }

    private void OnWindowCommand(string command, string args) => window.Toggle();

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        ClientState.TerritoryChanged -= OnTerritoryChanged;
        pluginInterface.UiBuilder.Draw -= window.Draw;
        pluginInterface.UiBuilder.OpenConfigUi -= window.Open;
        pluginInterface.UiBuilder.OpenMainUi -= window.Open;

        foreach (var name in AllCommands)
            commands.RemoveHandler(name);

        // Unloading mid-move: put the character back where others see it, then
        // release the hooks so normal position updates resume.
        Free.End();
        Ghost.Unlock(returnToLock: true);
        CityMount.Dismount();
        Animator.Release();
        Hooks.Dispose();
        Ghost.Dispose();
        CameraPatch.Dispose();
        Dismount.Dispose();
    }
}
