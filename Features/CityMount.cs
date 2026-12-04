using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using InOfBounds.Game;

namespace InOfBounds.Features;

/// <summary>
/// City mount: ride any mount anywhere — including cities, where the game and
/// server refuse to let you mount — on your own screen only.
///
/// It uses the same two calls the game's event scripts use to put a character on
/// a mount in cutscenes (no server involved): MountContainer::CreateAndSetupMount
/// builds the mount under the character, and Character::SetMode(Mounted) switches
/// the rider into the riding pose. Movement comes from the free-movement driver,
/// so you can fly the mount (and toggle noclip to pass through walls). The server
/// never hears about the mount: other players see you walking — or frozen in
/// place with ghost mode on.
/// </summary>
internal sealed unsafe class CityMount
{
    // Call sites (ScanText follows the E8 to the function itself).
    private const string CreateAndSetupMountSig = "E8 ?? ?? ?? ?? 0F B7 56 66";
    private const string SetModeSig = "E8 ?? ?? ?? ?? 45 84 FF 75 40";

    private const int MaxMountId = 0x1C3; // CreateAndSetupMount rejects ids at or above this

    private delegate void CreateAndSetupMountDelegate(MountContainer* container, short mountId, uint buddyTop,
        uint buddyBody, uint buddyLegs, byte buddyStain, byte unk6, byte unk7);
    private delegate void SetModeDelegate(Character* character, CharacterModes mode, byte param);

    private readonly Plugin plugin;
    private readonly IDataManager data;
    private readonly CreateAndSetupMountDelegate? createAndSetupMount;
    private readonly SetModeDelegate? setMode;
    private List<(ushort Id, string Name)>? mounts;
    private ushort mountedId;
    private bool flightApplied;

    public CityMount(Plugin plugin, ISigScanner sigScanner, IDataManager data)
    {
        this.plugin = plugin;
        this.data = data;

        if (sigScanner.TryScanText(CreateAndSetupMountSig, out var create) && sigScanner.TryScanText(SetModeSig, out var mode))
        {
            createAndSetupMount = Marshal.GetDelegateForFunctionPointer<CreateAndSetupMountDelegate>(create);
            setMode = Marshal.GetDelegateForFunctionPointer<SetModeDelegate>(mode);
        }
        else
        {
            plugin.Log.Warning("City mount: game functions not found; feature disabled.");
        }
    }

    public bool Available => createAndSetupMount != null && setMode != null;

    public bool Active { get; private set; }

    /// <summary>
    /// The flying movement state is currently applied by us. While riding, the character
    /// is kept in the Flying state so the game itself treats the mount as airborne: real
    /// flight animations and forms, no drop-and-land.
    /// </summary>
    public bool FlightApplied => flightApplied;

    /// <summary>Every named mount in the game, sorted by name.</summary>
    public IReadOnlyList<(ushort Id, string Name)> Mounts => mounts ??= LoadMounts();

    public string MountName(ushort id) => Mounts.FirstOrDefault(m => m.Id == id).Name ?? $"Mount {id}";

    /// <summary>Puts the local player on <paramref name="mountId"/> (client-side). Framework thread.</summary>
    public bool Mount(ushort mountId)
    {
        if (!Available || mountId == 0 || mountId >= MaxMountId)
            return false;

        var character = GameUtil.LocalCharacter(plugin.Objects);
        if (character == null)
            return false;

        // Note: the game sets its local "Mounted" status for our mount too, so a real
        // mount is recognised as "a mount is on the character that isn't ours".
        var current = character->Mount.MountId;
        if (!Active && current != 0 && current != plugin.Config.CityMountId)
        {
            plugin.Print("You're already on a real mount — dismount first.");
            return false;
        }

        createAndSetupMount!(&character->Mount, (short)mountId, 0, 0, 0, 0, 0, 0);
        setMode!(character, CharacterModes.Mounted, 0);
        mountedId = mountId;
        Active = true;
        return true;
    }

    /// <summary>
    /// Removes the client-side mount and returns to the normal mode. Framework thread.
    /// With <paramref name="force"/>, also clears a leftover city mount the plugin lost
    /// track of (only if it's the configured city mount, never someone's real mount).
    /// </summary>
    public bool Dismount(bool force = false)
    {
        var character = GameUtil.LocalCharacter(plugin.Objects);
        var leftover = character != null && character->Mount.MountId == plugin.Config.CityMountId;
        if (!Active && !(force && leftover))
            return false;

        Active = false;
        mountedId = 0;
        if (character == null || !Available)
        {
            flightApplied = false;
            return true;
        }

        ClearFlight(character); // back to the normal movement state before the mount goes away
        createAndSetupMount!(&character->Mount, 0, 0, 0, 0, 0, 0, 0); // id 0 = dismount
        if (character->Mode == CharacterModes.Mounted)
            setMode!(character, CharacterModes.Normal, 0);
        return true;
    }

    /// <summary>Forget the mount without touching the character (zone change).</summary>
    public void Forget()
    {
        Active = false;
        mountedId = 0;
        flightApplied = false;
    }

    public void Update()
    {
        if (!Active)
            return;

        var character = GameUtil.LocalCharacter(plugin.Objects);
        if (character == null)
            return;

        // Something else replaced or removed our mount (a real mount, a cutscene...).
        if (character->Mount.MountId != mountedId)
        {
            Forget();
            return;
        }

        ref var mover = ref character->MoveController;
        if (mover.MovementState != MovementStateOptions.Flying)
            mover.MovementState = MovementStateOptions.Flying;
        flightApplied = true;
    }

    private void ClearFlight(Character* character)
    {
        if (flightApplied && character->MoveController.MovementState == MovementStateOptions.Flying)
            character->MoveController.MovementState = MovementStateOptions.Normal;
        flightApplied = false;
    }

    private List<(ushort Id, string Name)> LoadMounts()
    {
        var text = CultureInfo.InvariantCulture.TextInfo;
        var list = new List<(ushort, string)>();
        foreach (var row in data.GetExcelSheet<Lumina.Excel.Sheets.Mount>())
        {
            if (row.RowId == 0 || row.RowId >= MaxMountId || row.ModelChara.RowId == 0)
                continue;
            var name = row.Singular.ExtractText();
            if (string.IsNullOrWhiteSpace(name))
                continue;
            list.Add(((ushort)row.RowId, text.ToTitleCase(name)));
        }

        list.Sort((a, b) => string.Compare(a.Item2, b.Item2, StringComparison.OrdinalIgnoreCase));
        return list;
    }
}
