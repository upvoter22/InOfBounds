using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InOfBounds.UI;

internal sealed class MainWindow
{
    private enum Page
    {
        Movement,
        Teleport,
        Mount,
        Water,
    }

    private static readonly (Page Page, string Label)[] Pages =
    {
        (Page.Movement, "MOVEMENT"),
        (Page.Teleport, "TELEPORT"),
        (Page.Mount, "MOUNT"),
        (Page.Water, "WATER"),
    };

    private readonly Plugin plugin;
    private bool visible;
    private Page page = Page.Movement;

    // Minimize: the window shrinks to its header (above the light string) and back.
    private bool minimized;
    private bool restorePending;
    private Vector2 restoreSize;
    private float minimizedHeight;

    public MainWindow(Plugin plugin) => this.plugin = plugin;

    public void Open() => visible = true;

    public void Toggle() => visible = !visible;

    public void Draw()
    {
        // Let the framework-thread input logic know when ImGui owns the mouse/keyboard.
        var io = ImGui.GetIO();
        plugin.Input.ImGuiWantsMouse = io.WantCaptureMouse;
        plugin.Input.ImGuiWantsKeyboard = io.WantTextInput;

        DrawTeleportMarker();

        if (!visible)
            return;

        Theme.Push();
        DrawWindow();
        Theme.Pop();
    }

    // ---- Window chrome -------------------------------------------------------------

    private void DrawWindow()
    {
        var s = Theme.Scale;
        var px = Theme.Px;

        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse
                    | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        if (minimized && minimizedHeight > 0)
        {
            // Just the header, cut off right above the light string.
            ImGui.SetNextWindowSizeConstraints(new Vector2(660 * s, 0), new Vector2(1600, 1400) * s);
            ImGui.SetNextWindowSize(new Vector2(restoreSize.X, minimizedHeight), ImGuiCond.Always);
            flags |= ImGuiWindowFlags.NoResize;
        }
        else
        {
            ImGui.SetNextWindowSizeConstraints(new Vector2(660, 480) * s, new Vector2(1600, 1400) * s);
            if (restorePending)
            {
                ImGui.SetNextWindowSize(restoreSize, ImGuiCond.Always);
                restorePending = false;
            }
            else
            {
                ImGui.SetNextWindowSize(new Vector2(720, 600) * s, ImGuiCond.FirstUseEver);
            }
        }

        if (!ImGui.Begin("In of Bounds###InOfBoundsMain", ref visible, flags))
        {
            ImGui.End();
            return;
        }

        var dl = ImGui.GetWindowDrawList();
        var wpos = ImGui.GetWindowPos();
        var wsize = ImGui.GetWindowSize();
        var wmax = wpos + wsize;
        var time = ImGui.GetTime();

        PixelArt.Snowfall(dl, wpos, wmax, px, time);

        // Double pixel border: holly red outside, dark red inside.
        PixelArt.NotchedFrame(dl, wpos, wmax, Theme.U32(Theme.Holly), px);
        PixelArt.NotchedFrame(dl, wpos + new Vector2(px, px), wmax - new Vector2(px, px), Theme.U32(Theme.HollyShadow, 0.8f), px);

        var headerBottom = DrawHeader(dl, wpos, wmax, px, s, time);
        minimizedHeight = headerBottom - 10 * s - wpos.Y; // the light string starts just below this
        if (minimized)
        {
            ImGui.End();
            return;
        }

        // Body layout: sidebar + page.
        var margin = 14 * s;
        var top = headerBottom + 10 * s;
        var height = wmax.Y - margin - top;
        var navWidth = 196 * s; // wide enough for "USE AT OWN RISK!" in the pixel font

        ImGui.SetCursorScreenPos(new Vector2(wpos.X + margin, top));
        if (ImGui.BeginChild("##iob_nav", new Vector2(navWidth, height), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            DrawSidebar(navWidth, height, px, s);
        ImGui.EndChild();

        var bodyX = wpos.X + margin + navWidth + margin;
        ImGui.SetCursorScreenPos(new Vector2(bodyX, top));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(4, 2) * s);
        if (ImGui.BeginChild("##iob_body", new Vector2(wmax.X - margin - bodyX, height), false, ImGuiWindowFlags.None))
        {
            switch (page)
            {
                case Page.Movement: DrawMovementPage(); break;
                case Page.Teleport: DrawTeleportPage(); break;
                case Page.Mount: DrawMountPage(); break;
                case Page.Water: DrawWaterPage(); break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        ImGui.End();
    }

    /// <summary>Candy-cane stripe, pixel tree, title, tagline, status lights, close button.</summary>
    private float DrawHeader(ImDrawListPtr dl, Vector2 wpos, Vector2 wmax, float px, float s, double time)
    {
        var stripeTop = wpos.Y + 2 * px;
        var stripeBottom = stripeTop + 4 * px;
        PixelArt.CandyStripe(dl, new Vector2(wpos.X + 2 * px, stripeTop), new Vector2(wmax.X - 2 * px, stripeBottom), px);

        var palette = PixelArt.TreePalette();
        var treePx = MathF.Round(px * 1.5f);
        var treePos = new Vector2(wpos.X + 16 * s, stripeBottom + 10 * s);
        var treeSize = PixelArt.SpriteSize(PixelArt.Tree, treePx);
        PixelArt.Sprite(dl, treePos, PixelArt.Tree, treePx, palette);

        var titlePx = 2 * px;
        var titlePos = new Vector2(treePos.X + treeSize.X + 14 * s, stripeBottom + 10 * s);
        PixelFont.DrawShadowed(dl, titlePos, "IN OF BOUNDS", titlePx, Theme.U32(Theme.Snow), Theme.U32(Theme.Holly));

        var tagPos = titlePos + new Vector2(0, PixelFont.Height(titlePx) + 6 * s);
        dl.AddText(tagPos, Theme.U32(Theme.Gold), "Remember not to go out of bounds!");

        // Status lights sit on the tagline row, right-aligned, clear of the title.
        var chipHeight = 22 * s;
        var chipY = tagPos.Y + (ImGui.GetTextLineHeight() - chipHeight) / 2;
        var headerBottom = MathF.Max(MathF.Max(treePos.Y + treeSize.Y, tagPos.Y + ImGui.GetTextLineHeight()), chipY + chipHeight) + 12 * s;

        // Close and minimize buttons (top right). Interactive items are submitted before the
        // drag handle: in ImGui the first item under the mouse wins.
        var buttonSize = new Vector2(24, 24) * s;
        var closePos = new Vector2(wmax.X - 16 * s - buttonSize.X, stripeBottom + 10 * s);
        var minimizePos = closePos - new Vector2(buttonSize.X + 6 * s, 0);
        ImGui.SetCursorScreenPos(closePos);
        if (Widgets.PixelButton("##iob_close", "×", buttonSize))
            visible = false;
        ImGui.SetCursorScreenPos(minimizePos);
        if (Widgets.PixelButton("##iob_min", minimized ? "+" : "-", buttonSize, Tone.Green))
            ToggleMinimized();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(minimized ? "Restore" : "Minimize");

        // Status lights — click one to toggle that feature.
        var chipX = wmax.X - 16 * s;
        chipX = DrawChip(dl, chipX, chipY, chipHeight, "TP", plugin.Config.TeleportEnabled,
            "Click to teleport", () => plugin.SetTeleport(!plugin.Config.TeleportEnabled), px, s, time);
        chipX = DrawChip(dl, chipX, chipY, chipHeight, "GHOST", plugin.GhostOn,
            "Ghost mode  /ghost", () => plugin.SetGhost(!plugin.GhostOn), px, s, time);
        chipX = DrawChip(dl, chipX, chipY, chipHeight, "SWIM", plugin.Swim.Enabled,
            "Swim mode  /swim", () => plugin.SetSwim(!plugin.Swim.Enabled), px, s, time);
        DrawChip(dl, chipX, chipY, chipHeight, "NOCLIP", plugin.NoclipEnabled,
            "Noclip  /noclip", () => plugin.SetNoclip(!plugin.NoclipEnabled), px, s, time);

        // Drag handle over the rest of the header.
        ImGui.SetCursorScreenPos(new Vector2(wpos.X, wpos.Y));
        ImGui.InvisibleButton("##iob_drag", new Vector2(MathF.Max(1, minimizePos.X - wpos.X - 8 * s), headerBottom - wpos.Y));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);

        PixelArt.LightString(dl, new Vector2(wpos.X + 2 * px, headerBottom - 8 * s), wmax.X - wpos.X - 4 * px, px, time, 1);
        return headerBottom;
    }

    private void ToggleMinimized()
    {
        if (!minimized)
            restoreSize = ImGui.GetWindowSize(); // remember the full size to come back to
        else
            restorePending = true;
        minimized = !minimized;
    }

    /// <summary>
    /// Draws a clickable status chip ending at <paramref name="right"/> (click runs
    /// <paramref name="toggle"/>); returns its left edge minus spacing.
    /// </summary>
    private static float DrawChip(ImDrawListPtr dl, float right, float y, float h, string label, bool lit,
        string tooltip, Action toggle, float px, float s, double time)
    {
        var pad = 4 * px;
        var w = PixelFont.Measure(label, px) + pad * 2 + 6 * px;
        var min = new Vector2(right - w, y);
        var max = new Vector2(right, y + h);

        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton($"##chip_{label}", max - min))
            toggle();
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip($"{tooltip}\nClick to turn {(lit ? "off" : "on")}");

        PixelArt.NotchedRect(dl, min, max, Theme.U32(lit ? (hovered ? Theme.Holly : Theme.HollyDark) : (hovered ? Theme.PineActive : Theme.PineDeep)), px);
        PixelArt.NotchedFrame(dl, min, max, Theme.U32(lit ? Theme.Holly : hovered ? Theme.Leaf : Theme.LeafDark, lit || hovered ? 1f : 0.6f), px);

        // a little bulb that twinkles while lit
        var glow = lit ? 0.7f + 0.3f * MathF.Sin((float)time * 4f) : 0.25f;
        var bulb = new Vector2(min.X + pad, y + (h - 2 * px) / 2);
        dl.AddRectFilled(bulb, bulb + new Vector2(2 * px, 2 * px), Theme.U32(lit ? Theme.Gold : Theme.Frost, glow));

        var textPos = new Vector2(min.X + pad + 6 * px, y + (h - PixelFont.Height(px)) / 2);
        PixelFont.Draw(dl, textPos, label, px, Theme.U32(lit ? Theme.Gold : Theme.Frost, lit ? 1f : 0.45f));
        return min.X - 6 * s;
    }

    private void DrawSidebar(float width, float height, float px, float s)
    {
        foreach (var (p, label) in Pages)
        {
            if (Widgets.PixelButton($"##nav_{p}", label, new Vector2(width - px, 34 * s), Tone.Green, page == p))
                page = p;
            ImGui.Dummy(new Vector2(0, 2 * s));
        }

        // Footer: snowflake + version, credit, and the warning underneath.
        var dl = ImGui.GetWindowDrawList();
        var x = ImGui.GetWindowPos().X;
        var flakePx = MathF.Max(1, MathF.Round(px * 1.5f));
        var flake = PixelArt.SpriteSize(PixelArt.Snowflake, flakePx);
        var warningY = ImGui.GetWindowPos().Y + height - PixelFont.Height(px) - 2 * px;
        var creditY = warningY - PixelFont.Height(px) - 6 * s;
        var versionY = creditY - flake.Y - 8 * s;
        PixelFont.DrawShadowed(dl, new Vector2(x, warningY), "USE AT OWN RISK!", px,
            Theme.U32(Theme.HollyHover), Theme.U32(Theme.Ink));

        PixelArt.Sprite(dl, new Vector2(x, versionY), PixelArt.Snowflake, flakePx, PixelArt.TreePalette());
        var version = typeof(Plugin).Assembly.GetName().Version;
        var versionText = version == null ? "V?" : $"V{version.Major}.{version.Minor}.{version.Build}";
        PixelFont.Draw(dl, new Vector2(x + flake.X + 8 * s, versionY + (flake.Y - PixelFont.Height(px)) / 2),
            versionText, px, Theme.U32(Theme.Frost, 0.85f));
        PixelFont.Draw(dl, new Vector2(x, creditY), "BY UPVOTER22", px, Theme.U32(Theme.Frost, 0.6f));
    }

    // ---- Pages -----------------------------------------------------------------------

    private void DrawMovementPage()
    {
        var cfg = plugin.Config;
        var s = Theme.Scale;

        Widgets.SectionHeader("GHOST MODE", 3);
        Widgets.BeginCard();
        {
            var ghost = plugin.GhostOn;
            if (Widgets.PixelToggle("##ghost", "Ghost mode   /ghost", ref ghost))
                plugin.SetGhost(ghost);
            if (!plugin.Ghost.Available)
                ImGui.TextColored(Theme.HollyHover, "Not available on this game version: other players see you move.");

            ImGui.Spacing();
            ImGui.TextColored(Theme.Gold, "Off");
            ImGui.SameLine();
            Widgets.Hint("Other players see you move.");
            ImGui.TextColored(Theme.Gold, "On");
            ImGui.SameLine();
            Widgets.Hint("Freezes your position for other players.");
            Widgets.Hint("Players will see you snap to new position if you do not move back to original spot.");

            if (plugin.Ghost.Locked)
            {
                ImGui.Spacing();
                if (Widgets.PixelButton("##ghost_here", "STAY HERE", new Vector2(150, 30) * s))
                    plugin.GhostStayHere();
            }
        }
        Widgets.EndCard();

        Widgets.SectionHeader("NOCLIP", 0);
        Widgets.BeginCard();
        {
            var on = plugin.NoclipEnabled;
            if (Widgets.PixelToggle("##noclip", "Noclip   /noclip", ref on))
                plugin.SetNoclip(on);
            Widgets.Hint("Walk through walls and barriers.");
            if (!plugin.Hooks.Available)
                ImGui.TextColored(Theme.HollyHover, "Not available on this game version.");

            ImGui.Spacing();
            Widgets.Hint("Speed settings apply to noclip and to swim mode.");
            var speed = cfg.NoclipSpeed;
            Widgets.SliderFloat("Speed##nc_speed", ref speed, 1f, 40f, "%.1f yalms/s", () => { cfg.NoclipSpeed = speed; plugin.SaveConfig(); });
            var vspeed = cfg.NoclipVerticalSpeed;
            Widgets.SliderFloat("Vertical speed##nc_vspeed", ref vspeed, 1f, 40f, "%.1f yalms/s", () => { cfg.NoclipVerticalSpeed = vspeed; plugin.SaveConfig(); });
            var boost = cfg.NoclipBoost;
            Widgets.SliderFloat("Boost##nc_boost", ref boost, 1f, 6f, "x%.1f", () => { cfg.NoclipBoost = boost; plugin.SaveConfig(); });

            ImGui.Spacing();
            var pitch = cfg.NoclipFollowCameraPitch;
            if (Widgets.PixelToggle("##nc_pitch", "Fly where the camera points", ref pitch,
                    "Moving forward also climbs or dives with the camera's tilt."))
            {
                cfg.NoclipFollowCameraPitch = pitch;
                plugin.SaveConfig();
            }

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Frost, "Steering");
            ImGui.SameLine();
            if (Widgets.PixelButton("##steer_char", "CHARACTER", new Vector2(124, 26) * s, Tone.Green, cfg.NoclipSteering == Steering.Character))
            {
                cfg.NoclipSteering = Steering.Character;
                plugin.SaveConfig();
            }
            ImGui.SameLine();
            if (Widgets.PixelButton("##steer_cam", "CAMERA", new Vector2(124, 26) * s, Tone.Green, cfg.NoclipSteering == Steering.Camera))
            {
                cfg.NoclipSteering = Steering.Camera;
                plugin.SaveConfig();
            }

            ImGui.Spacing();
            if (cfg.NoclipSteering == Steering.Character)
            {
                Widgets.Legend("KEYBOARD", "W / S forward · back  ·  A / D turn  ·  Q / E strafe  ·  Space or your Jump key up  ·  Ctrl or your Descend key down  ·  Shift boost");
                Widgets.Legend("MOUSE", "Hold right button to steer with the camera  ·  hold both buttons to move forward");
                Widgets.Legend("GAMEPAD", "Left stick: up/down moves, left/right turns  ·  your Jump button up  ·  your Descend button down  ·  L3 toggles boost");
            }
            else
            {
                Widgets.Legend("KEYBOARD", "W A S D move with the camera  ·  Space or your Jump key up  ·  Ctrl or your Descend key down  ·  Shift boost");
                Widgets.Legend("MOUSE", "Hold Left + Right buttons to move forward; steer with the camera");
                Widgets.Legend("GAMEPAD", "Left stick move  ·  your Jump button up  ·  your Descend button down  ·  L3 toggles boost");
            }
        }
        Widgets.EndCard();

        Widgets.SectionHeader("NUDGE", 2);
        Widgets.BeginCard();
        {
            var distance = cfg.NudgeDistance;
            ImGui.SetNextItemWidth(140 * s);
            if (ImGui.DragFloat("Distance (yalms)##nudge_dist", ref distance, 0.05f, 0.05f, 200f, "%.2f"))
            {
                cfg.NudgeDistance = Math.Clamp(distance, 0.05f, 200f);
                plugin.SaveConfig();
            }

            foreach (var preset in new[] { 0.5f, 1f, 5f, 10f, 25f })
            {
                ImGui.SameLine();
                if (Widgets.PixelButton($"##preset{preset}", preset.ToString("0.#"), new Vector2(40, 26) * s, Tone.Green,
                        MathF.Abs(cfg.NudgeDistance - preset) < 0.001f))
                {
                    cfg.NudgeDistance = preset;
                    plugin.SaveConfig();
                }
            }

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Frost, "Relative to");
            ImGui.SameLine();
            if (Widgets.PixelButton("##nudge_char", "CHARACTER", new Vector2(124, 26) * s, Tone.Green, cfg.NudgeRelativeTo == NudgeFrame.Character))
            {
                cfg.NudgeRelativeTo = NudgeFrame.Character;
                plugin.SaveConfig();
            }
            ImGui.SameLine();
            if (Widgets.PixelButton("##nudge_cam", "CAMERA", new Vector2(124, 26) * s, Tone.Green, cfg.NudgeRelativeTo == NudgeFrame.Camera))
            {
                cfg.NudgeRelativeTo = NudgeFrame.Camera;
                plugin.SaveConfig();
            }

            ImGui.Spacing();
            ImGui.Spacing();
            DrawNudgePad(s);
        }
        Widgets.EndCard();
    }

    private void DrawNudgePad(float s)
    {
        var px = Theme.Px;
        var bw = 100 * s;
        var bh = 32 * s;
        var gap = 6 * s;
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(bw, bh);

        void Button(string id, string label, float col, float row, Vector3 dir, float xOffset = 0)
        {
            ImGui.SetCursorScreenPos(origin + new Vector2(xOffset + col * (bw + gap), row * (bh + gap)));
            if (Widgets.PixelButton(id, label, size))
                plugin.Nudge(dir);
        }

        // Horizontal plane cross.
        Button("##n_fwd", "↑ FORWARD", 1, 0, new Vector3(0, 0, 1));
        Button("##n_left", "← LEFT", 0, 1, new Vector3(-1, 0, 0));
        Button("##n_right", "RIGHT →", 2, 1, new Vector3(1, 0, 0));
        Button("##n_back", "↓ BACK", 1, 2, new Vector3(0, 0, -1));

        // Center tile with a tiny pixel adventurer.
        var dl = ImGui.GetWindowDrawList();
        var cmin = origin + new Vector2(bw + gap, bh + gap);
        PixelArt.NotchedRect(dl, cmin, cmin + size, Theme.U32(Theme.PineDeep), px);
        var figPx = px; // 12 rows tall — fits the tile at the base pixel size
        var figSize = PixelArt.SpriteSize(PixelArt.Santa, figPx);
        PixelArt.Sprite(dl, cmin + (size - figSize) / 2, PixelArt.Santa, figPx, PixelArt.TreePalette());

        // Vertical column.
        var columnX = 3 * (bw + gap) + 18 * s;
        Button("##n_up", "↑ UP", 0, 0, new Vector3(0, 1, 0), columnX);
        Button("##n_down", "↓ DOWN", 0, 2, new Vector3(0, -1, 0), columnX);
        var lift = origin + new Vector2(columnX, bh + gap);
        var midX = lift.X + bw / 2 - px;
        for (var y = lift.Y + 4 * s; y < lift.Y + bh - 4 * s; y += 3 * px)
            dl.AddRectFilled(new Vector2(midX, y), new Vector2(midX + 2 * px, y + px * 1.5f), Theme.U32(Theme.Gold, 0.5f));

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(columnX + bw, 3 * bh + 2 * gap));
    }

    private void DrawTeleportPage()
    {
        var cfg = plugin.Config;
        var s = Theme.Scale;
        var tp = plugin.Teleport;

        Widgets.SectionHeader("CLICK TO TELEPORT", 1);
        Widgets.BeginCard();
        {
            var on = cfg.TeleportEnabled;
            if (Widgets.PixelToggle("##tp_on", "Click to teleport", ref on))
            {
                cfg.TeleportEnabled = on;
                plugin.SaveConfig();
            }
            Widgets.Hint("It's like runescape!!!");

            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Frost, "Trigger");
            ImGui.SameLine();
            if (Widgets.PixelButton("##tp_mmb", "MIDDLE CLICK", new Vector2(150, 26) * s, Tone.Green, cfg.TeleportTrigger == TeleportTrigger.MiddleClick))
            {
                cfg.TeleportTrigger = TeleportTrigger.MiddleClick;
                plugin.SaveConfig();
            }
            ImGui.SameLine();
            if (Widgets.PixelButton("##tp_ctrl", "CTRL + CLICK", new Vector2(150, 26) * s, Tone.Green, cfg.TeleportTrigger == TeleportTrigger.CtrlLeftClick))
            {
                cfg.TeleportTrigger = TeleportTrigger.CtrlLeftClick;
                plugin.SaveConfig();
            }
            Widgets.Hint(cfg.TeleportTrigger == TeleportTrigger.MiddleClick
                ? "Hold the middle mouse button to aim, then release to teleport."
                : "Hold Ctrl to aim, then left click to teleport.");

            ImGui.Spacing();
            string status;
            Vector4 color;
            if (!cfg.TeleportEnabled) { status = "Off"; color = Theme.Frost; }
            else if (!tp.Aiming) { status = "Ready — aim to see a target"; color = Theme.Frost; }
            else if (!tp.HasTarget) { status = "Nothing under the cursor"; color = Theme.HollyHover; }
            else if (tp.TargetValid) { status = $"Valid ground · {tp.TargetDistance:0.0} yalms"; color = Theme.Gold; }
            else { status = "Not walkable ground"; color = Theme.HollyHover; }
            ImGui.TextColored(Theme.Frost, "Status:");
            ImGui.SameLine();
            ImGui.TextColored(color, status);
        }
        Widgets.EndCard();

        DrawSavedSpots(s);
    }

    private void DrawSavedSpots(float s)
    {
        var cfg = plugin.Config;

        Widgets.SectionHeader("SAVED SPOTS", 2);
        Widgets.BeginCard();
        {
            if (Widgets.PixelButton("##spot_save", "SAVE MY SPOT", new Vector2(170, 32) * s))
                plugin.SaveSpot();
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            Widgets.Hint("/spot save · /spot 1");

            if (cfg.SavedSpots.Count == 0)
            {
                ImGui.Spacing();
                Widgets.Hint("No saved spots yet.");
            }

            SavedSpot? remove = null;
            var here = plugin.CurrentTerritory;
            for (var i = 0; i < cfg.SavedSpots.Count; i++)
            {
                var spot = cfg.SavedSpots[i];
                var sameZone = spot.Territory == here;
                ImGui.PushID(i);

                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Gold, $"{i + 1}.");
                ImGui.SameLine();

                var name = spot.Name;
                ImGui.SetNextItemWidth(150 * s);
                if (ImGui.InputText("##name", ref name, 40))
                    spot.Name = name;
                if (ImGui.IsItemDeactivatedAfterEdit())
                    plugin.SaveConfig();

                ImGui.SameLine();
                if (Widgets.PixelButton("##go", "GO", new Vector2(52, 26) * s, sameZone ? Tone.Red : Tone.Green))
                    plugin.GoToSpot(spot);
                if (!sameZone && ImGui.IsItemHovered())
                    ImGui.SetTooltip($"In {spot.ZoneName} — travel there first.");

                ImGui.SameLine();
                if (Widgets.PixelButton("##del", "×", new Vector2(26, 26) * s, Tone.Green))
                    remove = spot;
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Delete this spot");

                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(sameZone ? Theme.Frost : Theme.Frost with { W = 0.45f }, spot.ZoneName);

                ImGui.PopID();
            }

            if (remove != null)
                plugin.DeleteSpot(remove);
        }
        Widgets.EndCard();
    }

    private void DrawMountPage()
    {
        var cfg = plugin.Config;
        var s = Theme.Scale;

        Widgets.SectionHeader("DISMOUNT ANYWHERE", 3);
        Widgets.BeginCard();
        {
            var on = cfg.DismountEnabled;
            if (Widgets.PixelToggle("##dismount", "Dismount Anywhere", ref on))
            {
                cfg.DismountEnabled = on;
                plugin.SaveConfig();
            }
            Widgets.Hint("Allows you to dismount in places you normally can't.");
            if (!plugin.Dismount.Available)
                ImGui.TextColored(Theme.HollyHover, "Not available on this game version.");

            ImGui.Spacing();
            if (Widgets.PixelButton("##dismount_now", "DISMOUNT NOW", new Vector2(190, 34) * s))
                plugin.OnFramework(plugin.Dismount.DismountNow);
        }
        Widgets.EndCard();

        DrawCityMount(s);
    }

    private string mountFilter = "";

    private void DrawCityMount(float s)
    {
        var cfg = plugin.Config;
        var city = plugin.CityMount;

        Widgets.SectionHeader("CITY MOUNT", 1);
        Widgets.BeginCard();
        {
            if (!city.Available || !plugin.Hooks.Available)
            {
                Widgets.Hint("Not available on this game version.");
            }
            else
            {
                var on = city.Active;
                if (Widgets.PixelToggle("##citymount", "City mount   /citymount", ref on))
                    plugin.SetCityMount(on);

                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Frost, "Mount");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(MathF.Min(260 * s, ImGui.GetContentRegionAvail().X));
                if (ImGui.BeginCombo("##mountpick", city.MountName(cfg.CityMountId)))
                {
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.IsWindowAppearing())
                        ImGui.SetKeyboardFocusHere();
                    ImGui.InputTextWithHint("##mountfilter", "Search mounts...", ref mountFilter, 40);
                    foreach (var (id, name) in city.Mounts)
                    {
                        if (mountFilter.Length > 0 && !name.Contains(mountFilter, StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (ImGui.Selectable($"{name}##m{id}", id == cfg.CityMountId))
                        {
                            var wasActive = city.Active;
                            if (wasActive)
                                plugin.SetCityMount(false);
                            plugin.SetCityMount(wasActive, id); // switch mounts in place if already riding
                        }
                    }
                    ImGui.EndCombo();
                }

                Widgets.Hint("Allows mounts in city state. Other players will see you walking (in air if flying), " +
                             "unless ghost mode is turned on. Can be paired with noclip.");
            }
        }
        Widgets.EndCard();
    }

    private void DrawWaterPage()
    {
        Widgets.SectionHeader("SWIM MODE", 2);
        Widgets.BeginCard();
        {
            var on = plugin.Swim.Enabled;
            if (Widgets.PixelToggle("##swim", "Swim mode   /swim", ref on))
                plugin.SetSwim(on);
            if (!plugin.Hooks.Available)
                ImGui.TextColored(Theme.HollyHover, "Not available on this game version.");
            Widgets.Hint("Swimming animation is client side only. Other players will see you walking in air if " +
                         "ghost mode is not toggled. Pair with /noclip for more fun.");
        }
        Widgets.EndCard();
    }

    // ---- World overlay -----------------------------------------------------------------

    private void DrawTeleportMarker()
    {
        var tp = plugin.Teleport;
        if (!plugin.Config.TeleportEnabled || !tp.Aiming || !tp.HasTarget)
            return;
        if (!plugin.GameGui.WorldToScreen(tp.Target, out var screen))
            return;

        var dl = ImGui.GetBackgroundDrawList();
        var px = Theme.Px;
        var color = Theme.U32(tp.TargetValid ? Theme.Gold : Theme.Holly);
        var shadow = Theme.U32(Theme.Ink);
        var radius = 8 * px;

        // Dotted pixel ring with a hard shadow.
        for (var i = 0; i < 16; i++)
        {
            var a = i / 16f * MathF.Tau;
            var p = screen + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.55f) * radius;
            p = new Vector2(MathF.Floor(p.X / px) * px, MathF.Floor(p.Y / px) * px);
            dl.AddRectFilled(p + new Vector2(px, px), p + new Vector2(3 * px, 3 * px), shadow);
            dl.AddRectFilled(p, p + new Vector2(2 * px, 2 * px), color);
        }

        if (tp.TargetValid)
        {
            var c = screen - new Vector2(px, px);
            dl.AddRectFilled(c + new Vector2(px, px), c + new Vector2(3 * px, 3 * px), shadow);
            dl.AddRectFilled(c, c + new Vector2(2 * px, 2 * px), Theme.U32(Theme.Snow));
        }
        else
        {
            var glyph = PixelFont.Measure("×", px);
            PixelFont.DrawShadowed(dl, screen - new Vector2(glyph / 2, PixelFont.Height(px) / 2), "×", px, color, shadow);
        }

        var label = $"{tp.TargetDistance:0.0}Y";
        var lw = PixelFont.Measure(label, px);
        PixelFont.DrawShadowed(dl, screen + new Vector2(-lw / 2, radius * 0.55f + 6 * px), label, px, color, shadow);
    }
}
