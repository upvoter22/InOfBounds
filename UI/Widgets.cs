using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InOfBounds.UI;

internal enum Tone
{
    Red,
    Green,
}

/// <summary>Custom 8-bit widgets built on ImGui items + draw-list rendering.</summary>
internal static class Widgets
{
    private static Vector2 cardStart;
    private static float cardWidth;

    /// <summary>A chunky pixel button with a hard drop shadow that "presses" down.</summary>
    public static bool PixelButton(string id, string label, Vector2 size, Tone tone = Tone.Red, bool selected = false)
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        Vector4 fill, light, dark;
        if (tone == Tone.Red || selected)
        {
            fill = held ? Theme.HollyDark : hovered ? Theme.HollyHover : Theme.Holly;
            light = new Vector4(1f, 0.55f, 0.55f, 0.55f);
            dark = Theme.HollyShadow;
        }
        else
        {
            fill = held ? Theme.PineDeep : hovered ? new Vector4(0.12f, 0.40f, 0.25f, 0.95f) : new Vector4(0.09f, 0.32f, 0.20f, 0.92f);
            light = new Vector4(0.55f, 0.95f, 0.65f, 0.30f);
            dark = Theme.Ink;
        }

        var press = held ? px : 0;
        var min = pos + new Vector2(press, press);
        var max = min + size;

        if (!held)
            PixelArt.NotchedRect(dl, pos + new Vector2(px, px), pos + size + new Vector2(px, px), Theme.U32(Theme.Ink, 0.9f), px);
        PixelArt.NotchedRect(dl, min, max, Theme.U32(fill), px);
        // bevel
        dl.AddRectFilled(new Vector2(min.X + px, min.Y), new Vector2(max.X - px, min.Y + px), Theme.U32(light));
        dl.AddRectFilled(new Vector2(min.X + px, max.Y - px), new Vector2(max.X - px, max.Y), Theme.U32(dark));
        if (selected)
        {
            dl.AddRectFilled(new Vector2(min.X, min.Y + px), new Vector2(min.X + 2 * px, max.Y - px), Theme.U32(Theme.Gold));
        }

        var textPx = px;
        var tw = PixelFont.Measure(label, textPx);
        if (tw > size.X - 6 * px)
            textPx = MathF.Max(1, MathF.Floor(px / 2)); // fall back to a smaller size if it won't fit
        tw = PixelFont.Measure(label, textPx);
        var th = PixelFont.Height(textPx);
        var tpos = min + new Vector2((size.X - tw) / 2, (size.Y - th) / 2);
        PixelFont.DrawShadowed(dl, tpos, label, textPx, Theme.U32(selected ? Theme.Gold : Theme.Snow), Theme.U32(Theme.Ink));

        return clicked;
    }

    /// <summary>An 8-bit on/off switch followed by a label. Returns true when toggled.</summary>
    public static bool PixelToggle(string id, string label, ref bool value, string? tooltip = null)
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var trackSize = new Vector2(20 * px, 10 * px);
        var textSize = ImGui.CalcTextSize(label);
        var height = MathF.Max(trackSize.Y, textSize.Y);
        var spacing = 6 * px;

        var clicked = ImGui.InvisibleButton(id, new Vector2(trackSize.X + spacing + textSize.X, height));
        var hovered = ImGui.IsItemHovered();
        if (clicked)
            value = !value;
        if (hovered && tooltip != null)
            ImGui.SetTooltip(tooltip);

        var tmin = pos + new Vector2(0, (height - trackSize.Y) / 2);
        var tmax = tmin + trackSize;
        var track = value ? (hovered ? Theme.HollyHover : Theme.Holly) : (hovered ? Theme.PineActive : Theme.PineDeep);
        PixelArt.NotchedRect(dl, tmin, tmax, Theme.U32(track), px);
        PixelArt.NotchedFrame(dl, tmin, tmax, Theme.U32(value ? Theme.HollyShadow : Theme.Ink), px);

        // ON/OFF pips
        var pip = value ? Theme.Gold : Theme.Frost with { W = 0.45f };
        var pipX = value ? tmin.X + 3 * px : tmax.X - 5 * px;
        dl.AddRectFilled(new Vector2(pipX, tmin.Y + 4 * px), new Vector2(pipX + 2 * px, tmin.Y + 6 * px), Theme.U32(pip));

        // knob
        var knob = 8 * px;
        var kx = value ? tmax.X - knob - px : tmin.X + px;
        var kmin = new Vector2(kx, tmin.Y + px);
        PixelArt.NotchedRect(dl, kmin, kmin + new Vector2(knob, knob), Theme.U32(Theme.Snow), px);
        dl.AddRectFilled(new Vector2(kmin.X + px, kmin.Y + knob - px), new Vector2(kmin.X + knob - px, kmin.Y + knob), Theme.U32(Theme.Frost));

        dl.AddText(new Vector2(tmax.X + spacing, pos.Y + (height - textSize.Y) / 2), Theme.U32(value ? Theme.Snow : Theme.Frost), label);
        return clicked;
    }

    /// <summary>Gold pixel heading with a twinkling light string underneath.</summary>
    public static void SectionHeader(string title, int seed = 0)
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;

        PixelFont.DrawShadowed(dl, pos, title, px, Theme.U32(Theme.Gold), Theme.U32(Theme.HollyShadow));
        PixelArt.LightString(dl, pos + new Vector2(0, PixelFont.Height(px) + 3 * px), width, px, ImGui.GetTime(), seed);
        ImGui.Dummy(new Vector2(width, PixelFont.Height(px) + 10 * px));
    }

    /// <summary>Begins a translucent "card" panel; pair with <see cref="EndCard"/>.</summary>
    public static void BeginCard()
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        dl.ChannelsSplit(2);
        dl.ChannelsSetCurrent(1);
        cardStart = ImGui.GetCursorScreenPos();
        cardWidth = ImGui.GetContentRegionAvail().X;
        ImGui.SetCursorScreenPos(cardStart + new Vector2(8 * px, 7 * px));
        ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + cardWidth - 16 * px);
    }

    public static void EndCard()
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        ImGui.PopTextWrapPos();
        ImGui.EndGroup();
        var bottom = ImGui.GetItemRectMax().Y + 7 * px;
        var min = cardStart;
        var max = new Vector2(cardStart.X + cardWidth, bottom);

        dl.ChannelsSetCurrent(0);
        PixelArt.NotchedRect(dl, min, max, Theme.U32(Theme.PineCard), px);
        PixelArt.NotchedFrame(dl, min, max, Theme.U32(Theme.Holly, 0.55f), px);
        dl.AddRectFilled(new Vector2(min.X + px, min.Y + px), new Vector2(max.X - px, min.Y + 2 * px), Theme.U32(Theme.Snow, 0.06f));
        dl.ChannelsMerge();

        ImGui.SetCursorScreenPos(new Vector2(cardStart.X, bottom + 8 * px));
        ImGui.Dummy(new Vector2(cardWidth, 0));
    }

    public static void Hint(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Frost);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    /// <summary>A "KEY  description" row for control legends.</summary>
    public static void Legend(string device, string text)
    {
        var px = Theme.Px;
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var labelWidth = PixelFont.Measure("KEYBOARD", px) + 10 * px;
        var th = ImGui.GetTextLineHeight();
        PixelFont.Draw(dl, pos + new Vector2(0, MathF.Floor((th - PixelFont.Height(px)) / 2)), device, px, Theme.U32(Theme.Gold));
        ImGui.SetCursorScreenPos(pos + new Vector2(labelWidth, 0));
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Frost);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    public static bool SliderFloat(string label, ref float value, float min, float max, string format, Action? onChange = null)
    {
        ImGui.SetNextItemWidth(MathF.Min(260 * Theme.Scale, ImGui.GetContentRegionAvail().X * 0.6f));
        var changed = ImGui.SliderFloat(label, ref value, min, max, format);
        if (changed)
            onChange?.Invoke();
        return changed;
    }
}
