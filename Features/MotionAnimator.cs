using System;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using InOfBounds.Game;

namespace InOfBounds.Features;

/// <summary>
/// Client-side animations while free movement is active, chosen from the driver's
/// motion each frame:
///   Swim mode   the game's underwater set — tread water, swim, strafe, rise, sink
///   Noclip      the normal on-foot set — walk and run through the air instead of falling
///   City mount  the flying-mount set, on the mount itself — so it flies instead of
///               dropping and landing (the server never put it into flight)
///
/// Purely visual and local: it sets base-animation overrides
/// (TimelineContainer.BaseOverride) and never touches the movement state machine.
/// </summary>
internal sealed unsafe class MotionAnimator
{
    private readonly record struct AnimationSet(
        ushort Idle, ushort Walk, ushort WalkLeft, ushort WalkRight, ushort WalkBack,
        ushort Run, ushort RunLeft, ushort RunRight, ushort Sprint, ushort Rise, ushort Sink);

    // ActionTimeline rows (slot 0, looping).
    private static readonly AnimationSet Swim = new(          // normal/swim_under_*
        Idle: 4968, Walk: 4971, WalkLeft: 4972, WalkRight: 4973, WalkBack: 4974,
        Run: 4975, RunLeft: 4976, RunRight: 4977, Sprint: 4979, Rise: 4980, Sink: 4981);

    private static readonly AnimationSet OnFoot = new(        // normal/idle, walk*, run*, sprint
        Idle: 3, Walk: 13, WalkLeft: 14, WalkRight: 15, WalkBack: 16,
        Run: 22, RunLeft: 23, RunRight: 24, Sprint: 30, Rise: 3, Sink: 3);

    private static readonly AnimationSet FlyingMount = new(   // flying_mount/*
        Idle: 4040, Walk: 4053, WalkLeft: 4054, WalkRight: 4055, WalkBack: 4046,
        Run: 4043, RunLeft: 4044, RunRight: 4045, Sprint: 4049, Rise: 4052, Sink: 4056);

    private const float MoveThreshold = 0.3f;
    private const float RunSpeed = 4.5f;
    private const float SprintSpeed = 9.5f;
    private const float VerticalThreshold = 1.2f;
    private const float SwitchDelay = 0.12f; // seconds a new pose must persist before switching

    /// <summary>Override state for one animated object.</summary>
    private sealed class Slot
    {
        public ushort Applied;
        public ushort Pending;
        public float PendingTime;

        public void Reset()
        {
            Applied = 0;
            Pending = 0;
            PendingTime = 0;
        }
    }

    private readonly Plugin plugin;
    private readonly Slot rider = new();
    private readonly Slot mount = new();
    private Character* mountObject; // the city mount we're animating (compared, never dereferenced stale)

    public MotionAnimator(Plugin plugin) => this.plugin = plugin;

    public void Update(float dt)
    {
        var character = GameUtil.LocalCharacter(plugin.Objects);
        if (character == null)
        {
            rider.Reset();
            mount.Reset();
            mountObject = null;
            return;
        }

        if (!plugin.Free.Active)
        {
            ReleaseRider(character);
            ReleaseMount(character);
            return;
        }

        var motion = plugin.Free.Motion;

        // City mount: the rider's pose comes from the mount mode; animate the mount.
        if (plugin.CityMount.Active)
        {
            ReleaseRider(character);
            if (plugin.CityMount.FlightApplied)
            {
                // The game is genuinely flying the mount: let it animate it natively
                // (including special flight forms).
                ReleaseMount(character);
                return;
            }

            var current = character->Mount.MountObject;
            if (current != mountObject)
            {
                mount.Reset(); // a new (or no) mount object — start fresh
                mountObject = current;
            }

            if (current != null)
                Apply(mount, current, Choose(FlyingMount, motion), dt);
            return;
        }

        ReleaseMount(character);

        // A real mount: the game animates it (and actually flies it) itself.
        if (plugin.Condition[ConditionFlag.Mounted] || plugin.Condition[ConditionFlag.RidingPillion])
        {
            ReleaseRider(character);
            return;
        }

        Apply(rider, character, Choose(plugin.Swim.Enabled ? Swim : OnFoot, motion), dt);
    }

    private static void Apply(Slot slot, Character* target, ushort wanted, float dt)
    {
        if (wanted != slot.Pending)
        {
            slot.Pending = wanted;
            slot.PendingTime = 0;
        }
        else
        {
            slot.PendingTime += dt;
        }

        var timeline = &target->Timeline;
        var next = slot.Applied == 0 || slot.PendingTime >= SwitchDelay ? slot.Pending : slot.Applied;
        if (next != slot.Applied || timeline->BaseOverride != next)
        {
            timeline->BaseOverride = next;
            slot.Applied = next;
        }
    }

    private static ushort Choose(AnimationSet set, Vector3 motion)
    {
        var strafe = motion.X;
        var vertical = motion.Y;
        var forward = motion.Z;
        var planar = MathF.Sqrt(strafe * strafe + forward * forward);

        if (MathF.Abs(vertical) > VerticalThreshold && MathF.Abs(vertical) > planar * 0.5f)
            return vertical > 0 ? set.Rise : set.Sink;
        if (planar < MoveThreshold)
            return set.Idle;

        var fast = planar >= RunSpeed;
        if (forward < -0.3f * planar)
            return set.WalkBack;
        if (MathF.Abs(strafe) > MathF.Abs(forward))
            return strafe > 0 ? (fast ? set.RunRight : set.WalkRight) : (fast ? set.RunLeft : set.WalkLeft);
        return planar >= SprintSpeed ? set.Sprint : fast ? set.Run : set.Walk;
    }

    private void ReleaseRider(Character* character)
    {
        if (rider.Applied != 0 && character->Timeline.BaseOverride == rider.Applied)
            character->Timeline.BaseOverride = 0;
        rider.Reset();
    }

    private void ReleaseMount(Character* character)
    {
        // Only touch the mount if it's still the character's live mount object; once
        // the game has removed it, the old pointer must never be written through.
        var current = character->Mount.MountObject;
        if (mount.Applied != 0 && current != null && current == mountObject
            && current->Timeline.BaseOverride == mount.Applied)
            current->Timeline.BaseOverride = 0;
        mount.Reset();
        mountObject = null;
    }

    /// <summary>Clears any overrides that are still ours (plugin unload).</summary>
    public void Release()
    {
        var character = GameUtil.LocalCharacter(plugin.Objects);
        if (character == null)
            return;

        ReleaseRider(character);
        ReleaseMount(character);
    }
}
