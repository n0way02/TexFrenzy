using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace TexFrenzy.Windows;

/// <summary>
/// PetFrenzy-inspired "Update Notes / Changelog" modal tailored for TexFrenzy:
/// animated layered studio hero banner (no pets!), version & update badges,
/// Changelog + Credits tabs, collapsible version accordions, opt-out checkbox,
/// and centered pill dismiss button.
/// </summary>
public sealed class ChangelogWindow : Window
{
    private sealed record ChangeCategory(string Icon, string TitleEn, string TitlePt, Vector4 Tint, string[] ItemsEn, string[] ItemsPt);
    private sealed record ReleaseEntry(string Version, string TitleEn, string TitlePt, string DateEn, string DatePt, bool IsNew, ChangeCategory[] Categories);

    private static readonly ReleaseEntry[] Releases =
    [
        new(
            Version: "1.1.0.0",
            TitleEn: "Face & Makeup Studio, Symmetry Brush, Saved Projects & .PMP Options!",
            TitlePt: "Rosto & Maquiagem, Simetria, Projetos Salvos e .PMP c/ Opções!",
            DateEn: "Dec 21, 2026",
            DatePt: "21 Dez, 2026",
            IsNew: true,
            Categories:
            [
                new("★", "Face & Makeup Studio + Auto-Detect", "Rosto & Maquiagem + Auto-Detectar", new Vector4(0.62f, 0.14f, 0.42f, 0.50f),
                    [
                        "NEW FACE / MAKEUP TAB: Mix lipsticks, eyeshadows, blush, freckles, and face tattoos directly on Dawntrail 7.0+ face textures across every Race, Clan & Face number!",
                        "1-CLICK CHARACTER AUTO-DETECT: Reads your logged-in character's Race, Clan, Gender & Face ID automatically to load or target your exact Dawntrail face path with zero guesswork!",
                    ],
                    [
                        "NOVA ABA ROSTO / MAQUIAGEM: Misture batons, sombras, blush, sardas e tatuagens faciais direto nas texturas faciais Dawntrail 7.0+ para todas as Raças, Clãs e Rostos!",
                        "AUTO-DETECTAR PERSONAGEM EM 1 CLIQUE: Lê automaticamente a Raça, Clã, Gênero e Rosto do seu personagem logado para carregar ou definir o caminho exato sem precisar decorar paths!",
                    ]),
                new("◆", "Brush Symmetry & Mirror Duplicate", "Simetria no Pincel & Duplicar Espelhado", new Vector4(0.14f, 0.48f, 0.56f, 0.48f),
                    [
                        "BRUSH SYMMETRY (MIRROR X): Toggle symmetry on Mask Eraser & Restore to paint both left and right sides simultaneously with a live center guide and dual brush cursors!",
                        "DUPLICATE + FLIP H: Mirror any tattoo or makeup layer to the opposite side (flips horizontally and mirrors X offset) in 1 click inside Transform!",
                    ],
                    [
                        "SIMETRIA NO PINCEL (ESPELHO X): Ative a simetria na Borracha/Restaurar para pintar os lados esquerdo e direito ao mesmo tempo, com linha guia central e dois círculos ao vivo!",
                        "DUPLICAR ESPELHADO (OUTRO LADO): Espelhe qualquer tatuagem ou maquiagem pro lado oposto (inverte na horizontal e espelha o X) em 1 clique dentro de Transformar!",
                    ]),
                new("★", "Saved Projects & Multi-Option .PMP", "Projetos Salvos & .PMP com Opções", new Vector4(0.58f, 0.44f, 0.06f, 0.50f),
                    [
                        "MULTI-PROJECT SLOTS: Save, load, overwrite, and switch between multiple named looks (e.g. Casual, Makeup, Raid Glow, Alts) from the new 'Projects' button!",
                        "MULTI-OPTION .PMP BUILDER: Export -> 'Penumbra .PMP with Options / Toggles...' bundles multiple canvas snapshots or Saved Projects into ONE .pmp mod with selectable Penumbra options!",
                        "Updated the guided Spotlight Tutorial and added this Update Notes window.",
                    ],
                    [
                        "MÚLTIPLOS PROJETOS SALVOS: Salve, carregue, atualize e alterne entre vários looks nomeados (ex.: Casual, Maquiagem, Alts) pelo novo botão 'Projetos'!",
                        "CRIADOR DE .PMP COM OPÇÕES: Exportar -> 'Mod Pack .PMP com Opções / Toggles...' junta várias capturas do canvas ou Projetos Salvos em UM único .pmp com opções selecionáveis no Penumbra!",
                        "Tutorial interativo atualizado com todas as novidades + esta janela de Notas de Atualização.",
                    ]),
            ]),

        new(
            Version: "1.0.0.0",
            TitleEn: "Initial Release — In-Game Texture Studio!",
            TitlePt: "Lançamento Inicial — Estúdio de Texturas no Jogo!",
            DateEn: "Dec 18, 2026",
            DatePt: "18 Dez, 2026",
            IsNew: false,
            Categories:
            [
                new("★", "Core Texture Studio", "Estúdio Completo no Jogo", new Vector4(0.39f, 0.16f, 0.78f, 0.44f),
                    [
                        "Multi-layer Diffuse, Normal (RNM bump blending), and Multi channel editor with Undo/Redo (Ctrl+Z/Y) and crash-proof Auto-Save.",
                        "Smart Tattoo Skin-Divide background removal and Auto Any-Color Au Ra Scale Protection (works for dark Xaela, white/beige Raen, and colored scale mods!).",
                        "1-click live Apply to Character & Revert via Penumbra IPC, native Dalamud file picker, and .pmp/.tex/.dds/.png export.",
                    ],
                    [
                        "Editor multi-camadas para Diffuse, Normal (mesclagem RNM) e Multi com Desfazer/Refazer (Ctrl+Z/Y) e Auto-Save contra crash.",
                        "Extrator inteligente Tatuagem c/ Fundo de Pele e Proteção Automática de Escamas Au Ra (funciona pra Xaela escuras, Raen claras/beges e escamas coloridas!).",
                        "Aplicar no Personagem e Tirar ao vivo via Penumbra IPC, seletor nativo do Dalamud e exportação .pmp/.tex/.dds/.png.",
                    ]),
            ]),
    ];

    private readonly HashSet<string> _expandedVersions = new(StringComparer.Ordinal) { Releases[0].Version };
    private int _activeTab; // 0 = Changelog, 1 = Credits
    private int _resetScrollFrames;
    private float _animTime;

    public ChangelogWindow()
        : base("TexFrenzy — Update Notes###TexFrenzyChangelog",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        Size = new Vector2(560f, 590f);
        SizeCondition = ImGuiCond.Always;
        IsOpen = false;
    }

    public override void OnOpen()
    {
        _resetScrollFrames = 2;
        _activeTab = 0;
        _expandedVersions.Clear();
        _expandedVersions.Add(Releases[0].Version);
    }

    public override void OnClose() => MarkSeen();

    public override void PreDraw()
    {
        var vp = ImGui.GetMainViewport();
        var center = vp.WorkPos + vp.WorkSize * 0.5f;
        ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
    }

    public static void MarkSeen()
    {
        var cfg = Plugin.Config;
        if (!string.Equals(cfg.LastSeenChangelogVersion, Plugin.CurrentVersion, StringComparison.Ordinal))
        {
            cfg.LastSeenChangelogVersion = Plugin.CurrentVersion;
            cfg.Save();
        }
    }

    public override void Draw()
    {
        _animTime += ImGui.GetIO().DeltaTime;
        var cfg = Plugin.Config;
        var t = _animTime;

        var pushedColors = Theme.PushTheme();
        var pushedVars = Theme.PushStyleVars();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 14f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.075f, 0.020f, 0.140f, 0.98f));
        ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.58f, 0.34f, 0.94f, 0.65f));

        try
        {
            var winW = ImGui.GetWindowSize().X;
            var dl = ImGui.GetWindowDrawList();

            // ── 1. TOP ANIMATED TEXTURE-STUDIO HERO BANNER (NO PETS!) ──
            const float bannerH = 122f;
            var bMin = ImGui.GetCursorScreenPos();
            var bMax = bMin + new Vector2(winW, bannerH);

            dl.AddRectFilledMultiColor(
                bMin,
                bMax,
                Rgba(0.18f, 0.04f, 0.38f, 1f),
                Rgba(0.32f, 0.08f, 0.52f, 1f),
                Rgba(0.12f, 0.03f, 0.24f, 1f),
                Rgba(0.08f, 0.02f, 0.16f, 1f));

            // Subtle geometric studio rings + floating color swatches
            dl.AddCircle(bMin + new Vector2(winW * 0.18f, bannerH * 0.52f), 54f, Rgba(1f, 0.90f, 0.25f, 0.10f), 32, 1.5f);
            dl.AddCircle(bMin + new Vector2(winW * 0.72f, bannerH * 0.35f), 42f, Rgba(0.42f, 0.85f, 1.0f, 0.12f), 28, 1.4f);

            // Animated stacked texture layer cards (Diffuse / Normal / Multi visual!)
            DrawFloatingLayerStack(dl, bMin + new Vector2(36f, 22f), t);

            // Twinkling studio sparks
            for (var s = 0; s < 12; s++)
            {
                var sx = bMin.X + ((s * 89 + 41) % (int)(winW - 28)) + 14f;
                var sy = bMin.Y + ((s * 43 + 17) % (int)(bannerH - 34)) + 10f;
                var tw = 0.30f + 0.70f * MathF.Abs(MathF.Sin(t * 2.0f + s * 1.15f));
                dl.AddCircleFilled(new Vector2(sx, sy), (s % 3 == 0 ? 2.0f : 1.3f), Rgba(1f, 0.95f, 0.58f, 0.55f * tw));
            }

            // Bottom fade + brand mark
            dl.AddRectFilledMultiColor(
                new Vector2(bMin.X, bMax.Y - 34f),
                bMax,
                Rgba(0.075f, 0.020f, 0.140f, 0.00f),
                Rgba(0.075f, 0.020f, 0.140f, 0.00f),
                Rgba(0.075f, 0.020f, 0.140f, 0.98f),
                Rgba(0.075f, 0.020f, 0.140f, 0.98f));

            dl.AddText(new Vector2(bMax.X - 186f, bMax.Y - 38f), Theme.ColU32(Theme.YellowMain), "★ TEXFRENZY");
            dl.AddText(new Vector2(bMax.X - 186f, bMax.Y - 21f), Rgba(0.86f, 0.80f, 0.96f, 0.85f), "IN-GAME TEXTURE STUDIO");

            // Top-right floating glass action pill (EN/PT | ♥ | ×)
            var pillW = 114f;
            var pillH = 26f;
            var pillMin = new Vector2(bMax.X - pillW - 12f, bMin.Y + 10f);
            dl.AddRectFilled(pillMin, pillMin + new Vector2(pillW, pillH), Rgba(0.06f, 0.01f, 0.12f, 0.82f), 13f);
            dl.AddRect(pillMin, pillMin + new Vector2(pillW, pillH), Rgba(1f, 1f, 1f, 0.18f), 13f);

            ImGui.SetCursorScreenPos(pillMin + new Vector2(6f, 3f));
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.16f));
            if (ImGui.SmallButton(cfg.Language == "pt" ? "PT##TfChgLang" : "EN##TfChgLang"))
            {
                cfg.Language = cfg.Language == "pt" ? "en" : "pt";
                cfg.Save();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Switch language (EN / PT-BR)", "Trocar idioma (EN / PT-BR)"));

            ImGui.SameLine(0, 4f);
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.YellowMain);
            if (ImGui.SmallButton("♥##TfChgSup"))
                TutorialOverlay.OpenUrl("https://www.patreon.com/cw/n0way02");
            ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Support on Patreon ♥", "Apoiar no Patreon ♥"));

            ImGui.SameLine(0, 4f);
            if (ImGui.SmallButton("×##TfChgClose"))
            {
                MarkSeen();
                IsOpen = false;
            }
            ImGui.PopStyleColor(2);

            ImGui.SetCursorScreenPos(new Vector2(bMin.X, bMax.Y));
            ImGui.Dummy(new Vector2(winW, 6f));

            // ── 2. HEADER STRIP (Title + Version & Updates Pills) ──
            const float sidePad = 16f;
            var contentW = winW - sidePad * 2f;
            ImGui.SetCursorPosX(sidePad);

            var hdrStart = ImGui.GetCursorScreenPos();
            ImGui.BeginGroup();
            ImGui.TextColored(Theme.TextWhite, "TexFrenzy");
            ImGui.SameLine(0, 8f);
            ImGui.TextColored(Theme.PurpleBright, L.T("Update Notes", "Notas de Atualização"));
            ImGui.TextColored(Theme.YellowMain, L.T("★ What's New", "★ Novidades"));
            ImGui.SameLine(0, 8f);
            ImGui.TextColored(Theme.TextMuted, L.T("Face Studio, Symmetry & .PMP Options", "Rosto, Simetria e .PMP c/ Opções"));
            ImGui.EndGroup();

            var verTxt = $"● v{Plugin.CurrentVersion}";
            var newCount = 0;
            foreach (var r in Releases) if (r.IsNew) newCount++;
            var updTxt = L.T($"★ {newCount} new release", $"★ {newCount} novidade");
            var verW = ImGui.CalcTextSize(verTxt).X + 18f;
            var updW = ImGui.CalcTextSize(updTxt).X + 18f;
            var badgeH = 22f;
            var rightEdge = hdrStart.X + contentW;

            var updMin = new Vector2(rightEdge - updW, hdrStart.Y + 4f);
            dl.AddRectFilled(updMin, updMin + new Vector2(updW, badgeH), Rgba(0.14f, 0.56f, 0.32f, 0.90f), 11f);
            dl.AddRect(updMin, updMin + new Vector2(updW, badgeH), Rgba(0.35f, 0.92f, 0.58f, 0.65f), 11f);
            dl.AddText(updMin + new Vector2(9f, 3f), Theme.ColU32(Theme.TextWhite), updTxt);

            var verMin = new Vector2(updMin.X - verW - 8f, hdrStart.Y + 4f);
            dl.AddRectFilled(verMin, verMin + new Vector2(verW, badgeH), Rgba(0.24f, 0.08f, 0.42f, 0.95f), 11f);
            dl.AddRect(verMin, verMin + new Vector2(verW, badgeH), Rgba(0.75f, 0.48f, 0.98f, 0.55f), 11f);
            dl.AddText(verMin + new Vector2(9f, 3f), Theme.ColU32(Theme.YellowMain), verTxt);

            ImGui.Dummy(new Vector2(0, 8f));

            // ── 3. TWO-TAB UNDERLINE BAR (Changelog | Credits) ──
            var tabOrigin = new Vector2(bMin.X + sidePad, ImGui.GetCursorScreenPos().Y);
            var halfW = contentW * 0.5f;
            const float tabH = 30f;

            ImGui.SetCursorScreenPos(tabOrigin);
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 1f, 1f, 0.06f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 1f, 1f, 0.10f));

            ImGui.PushStyleColor(ImGuiCol.Text, _activeTab == 0 ? Theme.TextWhite : Theme.TextMuted);
            if (ImGui.Button(L.T("≡  Changelog##TfTabChg", "≡  Changelog##TfTabChg"), new Vector2(halfW, tabH)))
            {
                _activeTab = 0;
                _resetScrollFrames = 1;
            }
            ImGui.PopStyleColor();

            ImGui.SameLine(0, 0);
            ImGui.PushStyleColor(ImGuiCol.Text, _activeTab == 1 ? Theme.TextWhite : Theme.TextMuted);
            if (ImGui.Button(L.T("♥  Credits##TfTabCred", "♥  Créditos##TfTabCred"), new Vector2(halfW, tabH)))
            {
                _activeTab = 1;
                _resetScrollFrames = 1;
            }
            ImGui.PopStyleColor(4);

            var lineY = tabOrigin.Y + tabH;
            dl.AddLine(new Vector2(tabOrigin.X, lineY), new Vector2(tabOrigin.X + contentW, lineY), Rgba(1f, 1f, 1f, 0.12f), 1.0f);
            var activeMinX = _activeTab == 0 ? tabOrigin.X : tabOrigin.X + halfW;
            dl.AddLine(new Vector2(activeMinX, lineY), new Vector2(activeMinX + halfW, lineY), Theme.ColU32(Theme.YellowMain), 2.5f);

            ImGui.Dummy(new Vector2(0, 8f));

            // ── 4. SCROLLABLE CONTENT AREA ──
            var footerReserve = 94f;
            var scrollH = MathF.Max(140f, ImGui.GetContentRegionAvail().Y - footerReserve);
            ImGui.SetCursorPosX(sidePad);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
            ImGui.BeginChild("##TfChangelogScroll", new Vector2(contentW, scrollH), false);
            ImGui.PopStyleColor();

            if (_resetScrollFrames > 0)
            {
                ImGui.SetScrollY(0f);
                _resetScrollFrames--;
            }

            if (_activeTab == 0)
                DrawChangelogAccordionList(ImGui.GetContentRegionAvail().X);
            else
                DrawCreditsTab();

            ImGui.EndChild();

            // ── 5. FOOTER: Opt-out checkbox + Centered Pill Button ──
            ImGui.Dummy(new Vector2(0, 4f));
            var optLabel = L.T(
                "Don't show automatically on future updates##TfChgOptOut",
                "Não mostrar automaticamente nas próximas atualizações##TfChgOptOut");
            var optVisLabel = optLabel.Split("##")[0];
            var optW = ImGui.CalcTextSize(optVisLabel).X + 28f;
            ImGui.SetCursorPosX(MathF.Max(sidePad, (winW - optW) * 0.5f));
            var dontAutoShow = !cfg.AutoShowChangelogOnUpdate;
            if (ImGui.Checkbox(optLabel, ref dontAutoShow))
            {
                cfg.AutoShowChangelogOnUpdate = !dontAutoShow;
                cfg.Save();
            }

            ImGui.Dummy(new Vector2(0, 4f));
            const float okW = 190f;
            ImGui.SetCursorPosX((winW - okW) * 0.5f);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 16f);
            ImGui.PushStyleColor(ImGuiCol.Button, Theme.YellowMain);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 0.95f, 0.42f, 1f));
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.BgDark);
            if (ImGui.Button(L.T("✓  Got it!", "✓  Entendi!"), new Vector2(okW, 32f)))
            {
                MarkSeen();
                IsOpen = false;
            }
            ImGui.PopStyleColor(3);
            ImGui.PopStyleVar();
        }
        finally
        {
            ImGui.PopStyleColor(2);
            ImGui.PopStyleVar(2);
            ImGui.PopStyleVar(pushedVars);
            ImGui.PopStyleColor(pushedColors);
        }
    }

    private static void DrawFloatingLayerStack(ImDrawListPtr dl, Vector2 origin, float t)
    {
        // 3 softly hovering layered texture cards representing Diffuse (Yellow), Normal (Cyan), Multi (Purple)
        var bob1 = MathF.Sin(t * 2.1f) * 3.5f;
        var bob2 = MathF.Sin(t * 2.1f + 1.1f) * 3.5f;
        var bob3 = MathF.Sin(t * 2.1f + 2.2f) * 3.5f;

        DrawLayerCard(dl, origin + new Vector2(0f, 22f + bob1),  new Vector2(88f, 52f), Rgba(0.42f, 0.18f, 0.82f, 0.85f), Rgba(0.76f, 0.54f, 1.00f, 0.85f), "MULTI");
        DrawLayerCard(dl, origin + new Vector2(44f, 11f + bob2), new Vector2(88f, 52f), Rgba(0.10f, 0.48f, 0.68f, 0.88f), Rgba(0.38f, 0.88f, 1.00f, 0.90f), "NORMAL");
        DrawLayerCard(dl, origin + new Vector2(88f, 0f + bob3),  new Vector2(92f, 54f), Rgba(0.95f, 0.80f, 0.10f, 0.92f), Rgba(1.00f, 0.95f, 0.55f, 0.95f), "DIFFUSE", darkText: true);
    }

    private static void DrawLayerCard(ImDrawListPtr dl, Vector2 pos, Vector2 size, uint fill, uint border, string label, bool darkText = false)
    {
        dl.AddRectFilled(pos + new Vector2(3f, 4f), pos + size + new Vector2(3f, 4f), Rgba(0f, 0f, 0f, 0.35f), 8f);
        dl.AddRectFilled(pos, pos + size, fill, 8f);
        dl.AddRect(pos, pos + size, border, 8f, ImDrawFlags.None, 1.5f);
        var ts = ImGui.CalcTextSize(label);
        var txtCol = darkText ? Rgba(0.08f, 0.03f, 0.14f, 1f) : Rgba(1f, 1f, 1f, 0.95f);
        dl.AddText(pos + (size - ts) * 0.5f, txtCol, label);
    }

    private void DrawChangelogAccordionList(float width)
    {
        var dl = ImGui.GetWindowDrawList();

        for (var i = 0; i < Releases.Length; i++)
        {
            var rel = Releases[i];
            var isOpen = _expandedVersions.Contains(rel.Version);

            if (i > 0) ImGui.Dummy(new Vector2(0, 6f));

            var cardMin = ImGui.GetCursorScreenPos();
            const float hdrH = 36f;

            ImGui.InvisibleButton($"##TfRelHdr_{rel.Version}", new Vector2(width, hdrH));
            var hovered = ImGui.IsItemHovered();
            if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
            {
                if (!_expandedVersions.Remove(rel.Version))
                    _expandedVersions.Add(rel.Version);
                isOpen = _expandedVersions.Contains(rel.Version);
            }

            var hdrBg = hovered
                ? Rgba(0.18f, 0.06f, 0.34f, 0.95f)
                : Rgba(0.13f, 0.04f, 0.25f, 0.92f);
            dl.AddRectFilled(cardMin, cardMin + new Vector2(width, hdrH), hdrBg, 8f);
            dl.AddRect(cardMin, cardMin + new Vector2(width, hdrH),
                isOpen ? Rgba(0.75f, 0.50f, 0.98f, 0.55f) : Rgba(1f, 1f, 1f, 0.14f), 8f);

            var titleStr = $"★  v{rel.Version} - {L.T(rel.TitleEn, rel.TitlePt)}";
            var textY = cardMin.Y + (hdrH - ImGui.GetTextLineHeight()) * 0.5f;
            dl.AddText(new Vector2(cardMin.X + 12f, textY), Theme.ColU32(Theme.YellowMain), titleStr);

            if (rel.IsNew)
            {
                var tW = ImGui.CalcTextSize(titleStr).X;
                var newStr = L.T("New", "Novo");
                var nW = ImGui.CalcTextSize(newStr).X + 12f;
                var datePreviewW = ImGui.CalcTextSize($"{L.T(rel.DateEn, rel.DatePt)}   v").X + 20f;
                if (cardMin.X + 20f + tW + nW < cardMin.X + width - datePreviewW)
                {
                    var newPos = new Vector2(cardMin.X + 20f + tW, cardMin.Y + 9f);
                    dl.AddRectFilled(newPos, newPos + new Vector2(nW, 18f), Rgba(0.15f, 0.58f, 0.34f, 0.92f), 9f);
                    dl.AddText(newPos + new Vector2(6f, 1.5f), Theme.ColU32(Theme.TextWhite), newStr);
                }
            }

            var dateStr = $"{L.T(rel.DateEn, rel.DatePt)}   {(isOpen ? "v" : ">")}";
            var dW = ImGui.CalcTextSize(dateStr).X;
            dl.AddText(new Vector2(cardMin.X + width - dW - 12f, textY), Theme.ColU32(Theme.TextMuted), dateStr);

            if (!isOpen) continue;

            ImGui.Dummy(new Vector2(0, 3f));
            var bodyMin = ImGui.GetCursorScreenPos();
            ImGui.BeginGroup();
            ImGui.Dummy(new Vector2(width, 4f));

            foreach (var cat in rel.Categories)
            {
                var stripMin = new Vector2(bodyMin.X + 10f, ImGui.GetCursorScreenPos().Y);
                var stripW = width - 20f;
                const float stripH = 24f;
                dl.AddRectFilled(stripMin, stripMin + new Vector2(stripW, stripH), Theme.ColU32(cat.Tint), 6f);
                dl.AddText(stripMin + new Vector2(10f, 4f), Theme.ColU32(Theme.TextWhite), $"{cat.Icon}  {L.T(cat.TitleEn, cat.TitlePt)}");
                ImGui.Dummy(new Vector2(width, stripH + 4f));

                var items = L.IsPt ? cat.ItemsPt : cat.ItemsEn;
                foreach (var item in items)
                {
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 14f);
                    ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width - 28f);
                    ImGui.TextColored(Theme.TextWhite, $"•  {item}");
                    ImGui.PopTextWrapPos();
                    ImGui.Dummy(new Vector2(0, 2f));
                }
                ImGui.Dummy(new Vector2(0, 4f));
            }
            ImGui.EndGroup();

            var bodyMax = new Vector2(bodyMin.X + width, ImGui.GetCursorScreenPos().Y + 2f);
            dl.AddRect(bodyMin, bodyMax, Rgba(0.75f, 0.50f, 0.98f, 0.28f), 8f);
        }
    }

    private static void DrawCreditsTab()
    {
        using (UiCard.Begin(L.T("Created with Love ♥", "Criado com Carinho ♥")))
        {
            ImGui.TextColored(Theme.YellowMain, "TexFrenzy — In-Game Texture Studio");
            ImGui.TextColored(Theme.TextMuted, "Author: n0way02  •  Part of the Frenzy Suite");
            ImGui.Dummy(new Vector2(0, 6f));
            ImGui.TextWrapped(L.T(
                "Thank you for using TexFrenzy! Every bit of feedback, bug report, and support helps keep all Frenzy plugins free and updated.",
                "Obrigado por usar o TexFrenzy! Cada feedback, reporte de bug e apoio ajuda a manter todos os plugins Frenzy gratuitos e atualizados."));
        }

        using (UiCard.Begin(L.T("Community & Support", "Comunidade & Apoio")))
        {
            var avail = ImGui.GetContentRegionAvail().X - 12f;
            var btnW = (avail - 8f) * 0.5f;

            if (Theme.SubtleButton(L.T("★  Official Website", "★  Site Oficial"), false, new Vector2(btnW, 30f)))
                TutorialOverlay.OpenUrl("https://n0wayplugins.discloud.app");
            ImGui.SameLine(0, 8f);
            if (Theme.SubtleButton("GitHub / Report Bug", false, new Vector2(btnW, 30f)))
                TutorialOverlay.OpenUrl("https://github.com/n0way02/TexFrenzy/issues");

            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.49f, 0.23f, 0.93f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.58f, 0.33f, 1.00f, 1f));
            if (ImGui.Button("♥  Patreon", new Vector2(btnW, 30f)))
                TutorialOverlay.OpenUrl("https://www.patreon.com/cw/n0way02");
            ImGui.PopStyleColor(2);

            ImGui.SameLine(0, 8f);
            if (Theme.PrimaryYellowButton("♥  Ko-Fi", new Vector2(btnW, 30f)))
                TutorialOverlay.OpenUrl("https://ko-fi.com/n0way02");
        }
    }

    private static uint Rgba(float r, float g, float b, float a) =>
        ImGui.GetColorU32(new Vector4(r, g, b, a));
}
