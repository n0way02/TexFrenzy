using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace TexFrenzy.Windows;

/// <summary>
/// Shared royal-purple & electric-yellow Frenzy design system.
/// </summary>
public static class Theme
{
    public static readonly Vector4 BgDark       = new(0.055f, 0.024f, 0.105f, 0.98f); // #0E061B
    public static readonly Vector4 BgPanel      = new(0.088f, 0.042f, 0.160f, 0.96f); // #160B29
    public static readonly Vector4 BgSurface    = new(0.118f, 0.058f, 0.215f, 1.00f); // #1E0F37
    public static readonly Vector4 PurpleMain   = new(0.392f, 0.063f, 0.788f, 1.00f); // #6410C9
    public static readonly Vector4 PurpleBright = new(0.510f, 0.200f, 0.925f, 1.00f); // #8233EC
    public static readonly Vector4 PurpleSoft   = new(0.392f, 0.063f, 0.788f, 0.34f);
    public static readonly Vector4 YellowMain   = new(1.000f, 0.902f, 0.000f, 1.00f); // #FFE600
    public static readonly Vector4 YellowDark   = new(0.120f, 0.080f, 0.000f, 1.00f);
    public static readonly Vector4 TextLight    = new(0.914f, 0.914f, 0.914f, 1.00f);
    public static readonly Vector4 TextWhite    = new(1.000f, 1.000f, 1.000f, 1.00f);
    public static readonly Vector4 TextMuted    = new(0.710f, 0.665f, 0.820f, 1.00f);
    public static readonly Vector4 BorderSoft   = new(0.557f, 0.255f, 0.945f, 0.28f);
    public static readonly Vector4 GreenAccent  = new(0.290f, 0.871f, 0.502f, 1.00f);
    public static readonly Vector4 CyanAccent   = new(0.220f, 0.780f, 0.970f, 1.00f);
    public static readonly Vector4 OrangeAccent = new(0.990f, 0.620f, 0.240f, 1.00f);
    public static readonly Vector4 RedDanger    = new(0.937f, 0.267f, 0.267f, 1.00f);
    public static readonly Vector4 SupportPink  = new(0.890f, 0.340f, 0.420f, 1.00f); // PetFrenzy Support Me coral-pink
    public static readonly Vector4 SupportHover = new(0.960f, 0.430f, 0.510f, 1.00f);

    public static uint ColU32(Vector4 v) => ImGui.ColorConvertFloat4ToU32(v);

    public static int PushTheme()
    {
        var c = 0;
        void Push(ImGuiCol col, Vector4 val) { ImGui.PushStyleColor(col, val); c++; }

        Push(ImGuiCol.WindowBg, BgDark);
        Push(ImGuiCol.ChildBg, BgPanel);
        Push(ImGuiCol.PopupBg, BgPanel);
        Push(ImGuiCol.Border, BorderSoft);
        Push(ImGuiCol.FrameBg, BgSurface);
        Push(ImGuiCol.FrameBgHovered, new Vector4(0.22f, 0.08f, 0.42f, 1f));
        Push(ImGuiCol.FrameBgActive, PurpleMain);
        Push(ImGuiCol.TitleBg, BgPanel);
        Push(ImGuiCol.TitleBgActive, PurpleMain);
        Push(ImGuiCol.Button, PurpleMain);
        Push(ImGuiCol.ButtonHovered, PurpleBright);
        Push(ImGuiCol.ButtonActive, new Vector4(0.31f, 0.04f, 0.65f, 1f));
        Push(ImGuiCol.Header, PurpleSoft);
        Push(ImGuiCol.HeaderHovered, PurpleMain);
        Push(ImGuiCol.HeaderActive, PurpleBright);
        Push(ImGuiCol.Tab, BgSurface);
        Push(ImGuiCol.TabHovered, PurpleBright);
        Push(ImGuiCol.TabActive, PurpleMain);
        Push(ImGuiCol.CheckMark, YellowMain);
        Push(ImGuiCol.SliderGrab, YellowMain);
        Push(ImGuiCol.SliderGrabActive, TextWhite);
        Push(ImGuiCol.Text, TextLight);
        Push(ImGuiCol.TextDisabled, TextMuted);

        return c;
    }

    public static int PushStyleVars()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 6f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12f, 10f));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8f, 5f));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 6f));
        return 7;
    }

    public static bool PrimaryYellowButton(string label, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, YellowMain);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 0.94f, 0.35f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.88f, 0.78f, 0f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Text, YellowDark);
        var clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    public static bool SubtleButton(string label, bool active = false, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, active ? PurpleMain : BgSurface);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, PurpleBright);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, PurpleMain);
        var clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(3);
        return clicked;
    }
}
