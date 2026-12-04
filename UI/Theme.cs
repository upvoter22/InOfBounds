using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace InOfBounds.UI;

/// <summary>
/// 8-bit holiday palette: translucent pine green, holly red accents, warm gold
/// highlights, and snow-white text. Square corners everywhere for a pixel look.
/// </summary>
internal static class Theme
{
    // Greens
    public static readonly Vector4 Pine = new(0.035f, 0.155f, 0.095f, 0.88f);
    public static readonly Vector4 PineCard = new(0.06f, 0.235f, 0.145f, 0.60f);
    public static readonly Vector4 PineDeep = new(0.02f, 0.095f, 0.06f, 0.80f);
    public static readonly Vector4 PineHover = new(0.05f, 0.18f, 0.11f, 0.90f);
    public static readonly Vector4 PineActive = new(0.08f, 0.24f, 0.15f, 0.95f);
    public static readonly Vector4 Leaf = new(0.30f, 0.72f, 0.40f, 1f);
    public static readonly Vector4 LeafDark = new(0.15f, 0.47f, 0.26f, 1f);

    // Reds
    public static readonly Vector4 Holly = new(0.84f, 0.16f, 0.20f, 1f);
    public static readonly Vector4 HollyHover = new(0.94f, 0.27f, 0.29f, 1f);
    public static readonly Vector4 HollyDark = new(0.50f, 0.07f, 0.11f, 1f);
    public static readonly Vector4 HollyShadow = new(0.24f, 0.03f, 0.06f, 0.95f);

    // Accents
    public static readonly Vector4 Gold = new(1.00f, 0.82f, 0.38f, 1f);
    public static readonly Vector4 GoldDim = new(0.75f, 0.60f, 0.28f, 0.55f);
    public static readonly Vector4 Snow = new(0.95f, 0.97f, 0.94f, 1f);
    public static readonly Vector4 Frost = new(0.66f, 0.80f, 0.72f, 1f);
    public static readonly Vector4 Ice = new(0.56f, 0.83f, 0.96f, 1f);
    public static readonly Vector4 Bark = new(0.45f, 0.28f, 0.14f, 1f);
    public static readonly Vector4 Ink = new(0.01f, 0.05f, 0.03f, 0.85f);

    /// <summary>Base unit for pixel art: one "pixel" in screen pixels.</summary>
    public static float Px => MathF.Max(1f, MathF.Round(2f * ImGuiHelpers.GlobalScale));

    public static float Scale => ImGuiHelpers.GlobalScale;

    public static uint U32(Vector4 color) => ImGui.GetColorU32(color);

    public static uint U32(Vector4 color, float alpha) => ImGui.GetColorU32(color with { W = color.W * alpha });

    private const int ColorCount = 27;
    private const int VarCount = 13;

    public static void Push()
    {
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Pine);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0, 0, 0, 0));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new Vector4(0.03f, 0.13f, 0.08f, 0.97f));
        ImGui.PushStyleColor(ImGuiCol.Border, Holly with { W = 0.85f });
        ImGui.PushStyleColor(ImGuiCol.Text, Snow);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Frost);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, PineDeep);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, PineHover);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, PineActive);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, Holly);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, HollyHover);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Gold);
        ImGui.PushStyleColor(ImGuiCol.Button, Holly);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, HollyHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, HollyDark);
        ImGui.PushStyleColor(ImGuiCol.Header, Holly with { W = 0.75f });
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, HollyHover with { W = 0.85f });
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, HollyDark);
        ImGui.PushStyleColor(ImGuiCol.Separator, GoldDim);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, new Vector4(0, 0, 0, 0));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, Holly with { W = 0.55f });
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, Holly with { W = 0.8f });
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, HollyHover);
        ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, Holly with { W = 0.45f });
        ImGui.PushStyleColor(ImGuiCol.NavHighlight, Gold);
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, Holly with { W = 0.35f });
        ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, Holly with { W = 0.75f });

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 5) * Scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 8) * Scale);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, 12f * Scale);
    }

    public static void Pop()
    {
        ImGui.PopStyleVar(VarCount);
        ImGui.PopStyleColor(ColorCount);
    }
}
