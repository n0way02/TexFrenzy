using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace TexFrenzy.Windows;

/// <summary>
/// PetFrenzy-style rounded grouped card container with subtle royal-purple border.
/// </summary>
public sealed class UiCard : IDisposable
{
    private const float PaddingX = 12f;
    private const float PaddingY = 10f;
    private const float CardGap = 10f;

    internal static float ContentLeftEdge { get; private set; }
    internal static float ContentRightEdge { get; private set; }

    private readonly Vector2 _cardOrigin;
    private readonly float _cardWidth;

    public static UiCard Begin(string sectionTitle = "")
    {
        if (!string.IsNullOrEmpty(sectionTitle))
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 2f);
            ImGui.TextColored(Theme.YellowMain, sectionTitle.ToUpperInvariant());
            ImGui.Dummy(new Vector2(0, 3f));
        }
        return new UiCard();
    }

    private UiCard()
    {
        var scale = ImGuiHelpers.GlobalScale;
        _cardOrigin = ImGui.GetCursorScreenPos();
        _cardWidth = MathF.Max(120f, ImGui.GetContentRegionAvail().X - 2f * scale);
        ContentLeftEdge = _cardOrigin.X + PaddingX * scale;
        ContentRightEdge = _cardOrigin.X + _cardWidth - PaddingX * scale;

        var dl = ImGui.GetWindowDrawList();
        dl.ChannelsSplit(2);
        dl.ChannelsSetCurrent(1);

        ImGui.SetCursorScreenPos(_cardOrigin + new Vector2(PaddingX, PaddingY) * scale);
        ImGui.BeginGroup();
    }

    public void Dispose()
    {
        ImGui.EndGroup();
        var scale = ImGuiHelpers.GlobalScale;
        var cardEnd = new Vector2(_cardOrigin.X + _cardWidth, ImGui.GetItemRectMax().Y + PaddingY * scale);

        var dl = ImGui.GetWindowDrawList();
        dl.ChannelsSetCurrent(0);
        var rounding = 10f * scale;
        dl.AddRectFilled(_cardOrigin, cardEnd, Theme.ColU32(Theme.BgPanel), rounding);
        dl.AddRect(_cardOrigin, cardEnd, Theme.ColU32(Theme.BorderSoft), rounding, ImDrawFlags.None, 1f);
        dl.ChannelsMerge();

        ImGui.SetCursorScreenPos(new Vector2(_cardOrigin.X, cardEnd.Y));
        ImGui.Dummy(new Vector2(_cardWidth, 0f));
        ImGui.Dummy(new Vector2(0, CardGap * scale));
    }
}

/// <summary>
/// PetFrenzy-style electric-yellow pill toggle switches & icon helpers.
/// </summary>
public static class UiControls
{
    public static bool ToggleSwitch(string id, ref bool value)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var trackW = 38f * scale;
        var trackH = 19f * scale;
        var knobR = (trackH - 5f * scale) * 0.5f;
        var padX = 3f * scale;

        var origin = ImGui.GetCursorScreenPos();
        var end = origin + new Vector2(trackW, trackH);
        var dl = ImGui.GetWindowDrawList();
        var hovered = ImGui.IsMouseHoveringRect(origin, end);

        var trackCol = value
            ? (hovered ? new Vector4(1f, 0.94f, 0.35f, 1f) : Theme.YellowMain)
            : (hovered ? new Vector4(0.24f, 0.08f, 0.45f, 1f) : Theme.BgSurface);
        var borderCol = value ? Theme.YellowMain : (hovered ? Theme.PurpleBright : Theme.BorderSoft);
        var knobCol = value ? Theme.BgDark : Theme.TextMuted;

        dl.AddRectFilled(origin, end, Theme.ColU32(trackCol), trackH * 0.5f);
        dl.AddRect(origin, end, Theme.ColU32(borderCol), trackH * 0.5f);

        var knobX = value ? end.X - knobR - padX : origin.X + knobR + padX;
        var knobY = origin.Y + trackH * 0.5f;
        dl.AddCircleFilled(new Vector2(knobX, knobY), knobR, Theme.ColU32(knobCol));

        ImGui.InvisibleButton($"##tgl_{id}", new Vector2(trackW, trackH));
        if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            value = !value;
            return true;
        }
        return false;
    }

    public static bool ToggleRow(string id, string label, ref bool value)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var availW = ImGui.GetContentRegionAvail().X;
        var trackW = 38f * scale;

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.TextLight, label);
        ImGui.SameLine(ImGui.GetCursorPosX() + MathF.Max(8f, availW - ImGui.CalcTextSize(label).X - trackW - 8f));
        return ToggleSwitch(id, ref value);
    }
}
