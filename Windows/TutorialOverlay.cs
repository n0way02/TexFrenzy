using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace TexFrenzy.Windows;

/// <summary>
/// Interactive Spotlight / Coach-Mark Guided Tutorial (identical style to PetFrenzy).
/// Dims the screen outside the highlighted UI element with a pulsing electric-yellow border,
/// EN / PT-BR selector on Step 1, Back / Next / Skip controls, and Donate / Support links.
/// </summary>
public sealed class TutorialOverlay
{
    private const string KofiUrl = "https://ko-fi.com/n0way02";
    private const string GithubUrl = "https://github.com/n0way02/TexFrenzy";

    private sealed record StepDef(
        string TargetKey,
        string TitleEn,
        string TitlePt,
        string BodyEn,
        string BodyPt,
        bool IsLanguageChoice = false,
        bool IsFinal = false);

    private static readonly StepDef[] Steps =
    [
        new(
            TargetKey: "",
            TitleEn: "Welcome to TexFrenzy!",
            TitlePt: "Bem-vindo ao TexFrenzy!",
            BodyEn: "Merge tattoos, Au Ra scales, freckles, and body mods right inside FFXIV — no Photoshop needed.\n\nChoose your language below to start a quick guided tour.",
            BodyPt: "Misture tatuagens, escamas de Au Ra, sardas e mods de corpo direto dentro do FFXIV — sem precisar de Photoshop.\n\nEscolha seu idioma abaixo para começar o tour rápido.",
            IsLanguageChoice: true),

        new(
            TargetKey: "import_card",
            TitleEn: "1. Import Mods, Body & Face Skins",
            TitlePt: "1. Importar Mods, Corpo e Rosto",
            BodyEn: "• Penumbra / .PMP: Browse textures inside installed mods or open .pmp files.\n• Image File: Load PNG, DDS, TEX, or TGA (multi-select supported).\n• Body & Face / Makeup: Load Bibo+/Gen3/TBSE/Vanilla body OR auto-detect your character's Dawntrail Face texture in 1 click!",
            BodyPt: "• Penumbra / .PMP: Puxe texturas direto dos mods instalados ou abra .pmp.\n• Arquivo de Imagem: Carregue PNG, DDS, TEX ou TGA (vários de uma vez).\n• Corpo & Rosto/Maquiagem: Carregue Bibo+/Gen3/TBSE/Vanilla OU auto-detecte o rosto Dawntrail do seu personagem em 1 clique!"),

        new(
            TargetKey: "tools_card",
            TitleEn: "2. Photoshop Tools & Brush Symmetry",
            TitlePt: "2. Ferramentas & Simetria no Pincel",
            BodyEn: "• Pan / Zoom & Move Layer: Navigate or drag loose PNGs into place.\n• Mask Eraser & Restore: Paint directly on the canvas — toggle 'Symmetry (Mirror X)' to erase/paint both left and right sides at once!\n• Eyedropper: Click the canvas to pick a background color to remove.",
            BodyPt: "• Mover Tela & Mover Camada: Navegue ou arraste PNGs soltos pro lugar.\n• Borracha & Restaurar: Pinte direto no canvas — ligue 'Simetria (Espelho X)' para apagar/pintar os dois lados ao mesmo tempo!\n• Conta-gotas: Clique no canvas para capturar a cor de fundo a remover."),

        new(
            TargetKey: "history_bar",
            TitleEn: "3. Channels, Undo / Redo & Zoom",
            TitlePt: "3. Canais, Desfazer / Refazer e Zoom",
            BodyEn: "• Switch between Diffuse (Color), Normal (3D Bump), and Multi (Shine).\n• Use Undo / Redo buttons (or Ctrl+Z / Ctrl+Y) anytime — works for brush strokes, layers, and settings!",
            BodyPt: "• Alterne entre Diffuse (Cor), Normal (Relevo 3D) e Multi (Brilho).\n• Use os botões Desfazer / Refazer (ou Ctrl+Z / Ctrl+Y) a qualquer hora — funciona pra borracha, camadas e ajustes!"),

        new(
            TargetKey: "canvas_pane",
            TitleEn: "4. Live Canvas & Body / Face Presets",
            TitlePt: "4. Canvas ao Vivo e Corpo / Rosto Alvo",
            BodyEn: "Scroll to zoom, right-drag to pan, and use 'Body / Face...' below the canvas to auto-detect your character's face or pick official Dawntrail Body & Face paths.",
            BodyPt: "Use o scroll para zoom, arraste com o botão direito para mover e clique em 'Corpo / Rosto...' embaixo para auto-detectar seu rosto ou escolher caminhos oficiais Dawntrail."),

        new(
            TargetKey: "layers_card",
            TitleEn: "5. Layers, Blend Modes & Mirror Flip",
            TitlePt: "5. Camadas, Mesclagem e Espelhar",
            BodyEn: "Stack as many layers as you want! Toggle visibility, reorder, duplicate, adjust Opacity/Blend Modes, and use Transform -> Flip H/V or 'Duplicate + Flip H' to mirror a tattoo or makeup to the opposite side in 1 click!",
            BodyPt: "Empilhe quantas camadas quiser! Ligue/desligue, reordene, duplique, ajuste Opacidade/Mesclagem e use Transformar -> Espelhar H/V ou 'Duplicar Espelhado' para copiar uma tatuagem/maquiagem pro outro lado em 1 clique!"),

        new(
            TargetKey: "extractor_card",
            TitleEn: "6. Background Extractor & Au Ra Scales",
            TitlePt: "6. Extrator de Fundo e Escamas Au Ra",
            BodyEn: "• Tattoo Skin-Divide: Cleanly removes skin backgrounds from baked tattoo mods.\n• Protect Underlying Scales (Au Ra): Keeps scales cleanly ON TOP of tattoos & tanlines — Auto mode works for black Xaela, white/beige Raen, and colored scale mods!",
            BodyPt: "• Tatuagem c/ Fundo de Pele: Remove o fundo de pele de mods assados sem deixar buracos.\n• Proteger Escamas Abaixo (Au Ra): Mantém as escamas limpas POR CIMA — o modo Auto funciona para Xaela pretas, Raen brancas/beges e escamas coloridas!"),

        new(
            TargetKey: "apply_bar",
            TitleEn: "7. Apply Live, Saved Projects & .PMP Options",
            TitlePt: "7. Aplicar, Projetos Salvos e .PMP c/ Opções",
            BodyEn: "• Apply / Revert: Preview live on your character via Penumbra and revert in 1 click.\n• Projects: Save & switch between multiple named looks (Casual, Makeup, Alts).\n• Export -> .PMP with Options: Bundle multiple looks into ONE Penumbra mod with selectable toggles!",
            BodyPt: "• Aplicar / Tirar: Veja ao vivo no personagem pelo Penumbra e remova em 1 clique.\n• Projetos: Salve e alterne entre vários looks nomeados (Casual, Maquiagem, Alts).\n• Exportar -> .PMP c/ Opções: Junte vários looks em UM mod Penumbra com opções selecionáveis!"),

        new(
            TargetKey: "",
            TitleEn: "You're Ready! Auto-Save is Active ♥",
            TitlePt: "Tudo Pronto! Auto-Save Ativo ♥",
            BodyEn: "Your workspace is automatically saved after every edit — even if the game crashes or you update TexFrenzy.\n\nUse /texfrenzy or /tf anytime, and replay this guide from the '? Tutorial' button!",
            BodyPt: "Seu projeto é salvo automaticamente após cada edição — mesmo se o jogo fechar ou você atualizar o TexFrenzy.\n\nUse /texfrenzy ou /tf quando quiser, e reveja este guia clicando em '? Tutorial'!",
            IsFinal: true)
    ];

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _targets = new(StringComparer.Ordinal);
    private int _bringToFrontFrames;
    private float _animTime;

    public bool IsActive { get; private set; }
    public int StepIndex { get; private set; }

    public void Start()
    {
        IsActive = true;
        StepIndex = 0;
        _bringToFrontFrames = 2;
    }

    public void Stop(bool markCompleted)
    {
        IsActive = false;
        if (markCompleted && !Plugin.Config.TutorialCompleted)
        {
            Plugin.Config.TutorialCompleted = true;
            Plugin.Config.Save();
        }
    }

    public void BeginFrame()
    {
        _targets.Clear();
        _animTime += ImGui.GetIO().DeltaTime;
    }

    public void RegisterTarget(string key)
    {
        if (!IsActive) return;
        _targets[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    public void Draw(bool hostOpen)
    {
        if (!IsActive || !hostOpen) return;

        var step = Steps[Math.Clamp(StepIndex, 0, Steps.Length - 1)];
        var vp = ImGui.GetMainViewport();
        var vpPos = vp.Pos;
        var vpSize = vp.Size;

        var hasHole = false;
        Vector2 holeMin = default;
        Vector2 holeMax = default;

        if (!string.IsNullOrEmpty(step.TargetKey) && _targets.TryGetValue(step.TargetKey, out var rawRect))
        {
            const float pad = 6f;
            holeMin = new Vector2(MathF.Max(vpPos.X, rawRect.Min.X - pad), MathF.Max(vpPos.Y, rawRect.Min.Y - pad));
            holeMax = new Vector2(MathF.Min(vpPos.X + vpSize.X, rawRect.Max.X + pad), MathF.Min(vpPos.Y + vpSize.Y, rawRect.Max.Y + pad));
            hasHole = (holeMax.X - holeMin.X) >= 8f && (holeMax.Y - holeMin.Y) >= 8f;
        }

        var forceFront = _bringToFrontFrames > 0;
        var scrimCol = Theme.ColU32(new Vector4(0.03f, 0.01f, 0.09f, 0.72f));
        if (hasHole)
        {
            DrawScrimBlocker("##TfTutTop", vpPos, new Vector2(vpSize.X, MathF.Max(0f, holeMin.Y - vpPos.Y)), scrimCol, forceFront);
            DrawScrimBlocker("##TfTutBot", new Vector2(vpPos.X, holeMax.Y), new Vector2(vpSize.X, MathF.Max(0f, (vpPos.Y + vpSize.Y) - holeMax.Y)), scrimCol, forceFront);
            DrawScrimBlocker("##TfTutLeft", new Vector2(vpPos.X, holeMin.Y), new Vector2(MathF.Max(0f, holeMin.X - vpPos.X), holeMax.Y - holeMin.Y), scrimCol, forceFront);
            DrawScrimBlocker("##TfTutRight", new Vector2(holeMax.X, holeMin.Y), new Vector2(MathF.Max(0f, (vpPos.X + vpSize.X) - holeMax.X), holeMax.Y - holeMin.Y), scrimCol, forceFront);

            var fg = ImGui.GetForegroundDrawList();
            var pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 5.0f);
            fg.AddRect(holeMin - new Vector2(3f, 3f), holeMax + new Vector2(3f, 3f),
                Theme.ColU32(new Vector4(1f, 0.90f, 0f, 0.28f + pulse * 0.28f)), 10f, ImDrawFlags.None, 5f);
            fg.AddRect(holeMin, holeMax, Theme.ColU32(Theme.YellowMain), 8f, ImDrawFlags.None, 2.5f);
        }
        else
        {
            DrawScrimBlocker("##TfTutFull", vpPos, vpSize, scrimCol, forceFront);
        }

        const float cardW = 460f;
        var cardEstH = step.IsLanguageChoice ? 250f : 230f;
        var cardPos = ComputeGuideCardPos(vpPos, vpSize, hasHole, holeMin, holeMax, cardW, cardEstH);

        var pushedColors = Theme.PushTheme();
        var pushedVars = Theme.PushStyleVars();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.095f, 0.022f, 0.205f, 1.00f));
        ImGui.PushStyleColor(ImGuiCol.Border, Theme.YellowMain);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 2.0f);

        ImGui.SetNextWindowPos(cardPos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(cardW, 0f), ImGuiCond.Always);
        if (forceFront)
        {
            ImGui.SetNextWindowFocus();
            _bringToFrontFrames--;
        }

        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize;

        if (ImGui.Begin("##TexFrenzyTutorialCard", flags))
        {
            ImGui.TextColored(Theme.CyanAccent, L.T($"GUIDE  •  Step {StepIndex + 1} / {Steps.Length}", $"GUIA  •  Passo {StepIndex + 1} / {Steps.Length}"));
            ImGui.Spacing();

            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + cardW - 28f);
            ImGui.TextColored(Theme.YellowMain, L.T(step.TitleEn, step.TitlePt));
            ImGui.Spacing();
            ImGui.TextColored(Theme.TextWhite, L.T(step.BodyEn, step.BodyPt));
            ImGui.PopTextWrapPos();

            if (step.IsLanguageChoice)
            {
                ImGui.Spacing();
                var langBtnW = (cardW - 36f) * 0.5f;
                var isEn = !L.IsPt;
                if (isEn) { ImGui.PushStyleColor(ImGuiCol.Button, Theme.YellowMain); ImGui.PushStyleColor(ImGuiCol.Text, Theme.BgDark); }
                if (ImGui.Button("English", new Vector2(langBtnW, 28f)))
                {
                    Plugin.Config.Language = "en";
                    Plugin.Config.Save();
                }
                if (isEn) ImGui.PopStyleColor(2);

                ImGui.SameLine(0, 8f);

                var isPt = L.IsPt;
                if (isPt) { ImGui.PushStyleColor(ImGuiCol.Button, Theme.YellowMain); ImGui.PushStyleColor(ImGuiCol.Text, Theme.BgDark); }
                if (ImGui.Button("Português (BR)", new Vector2(langBtnW, 28f)))
                {
                    Plugin.Config.Language = "pt";
                    Plugin.Config.Save();
                }
                if (isPt) ImGui.PopStyleColor(2);
            }

            if (step.IsFinal)
            {
                ImGui.Spacing();
                ImGui.PushStyleColor(ImGuiCol.Button, Theme.SupportPink);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.SupportHover);
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.SupportPink);
                if (ImGui.Button("♥ Ko-fi", new Vector2(88, 28)))
                    OpenUrl(KofiUrl);
                ImGui.SameLine(0, 6);
                if (ImGui.Button("♥ Patreon", new Vector2(96, 28)))
                    OpenUrl("https://www.patreon.com/cw/n0way02");
                ImGui.PopStyleColor(3);
                ImGui.SameLine();
                if (Theme.SubtleButton("GitHub", false, new Vector2(82, 28)))
                    OpenUrl(GithubUrl);
                ImGui.SameLine();
                if (Theme.SubtleButton(L.T("Report Bug", "Reportar Bug"), false, new Vector2(108, 28)))
                    OpenUrl(GithubUrl + "/issues/new");
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            var footerW = ImGui.GetContentRegionAvail().X;
            const float backW = 86f;
            const float nextW = 108f;
            const float gap = 8f;

            if (Theme.SubtleButton(L.T("Skip", "Pular"), false, new Vector2(82f, 28f)))
                Stop(markCompleted: true);

            var rightStart = ImGui.GetCursorPosX() + footerW - (backW + nextW + gap);
            ImGui.SameLine(MathF.Max(110f, rightStart));

            ImGui.BeginDisabled(StepIndex <= 0);
            if (Theme.SubtleButton(L.T("< Back", "< Voltar"), false, new Vector2(backW, 28f)))
                GoToStep(StepIndex - 1);
            ImGui.EndDisabled();

            ImGui.SameLine(0, gap);

            var nextLabel = step.IsLanguageChoice
                ? L.T("Start >", "Começar >")
                : step.IsFinal
                    ? L.T("Finish ♥", "Concluir ♥")
                    : L.T("Next >", "Próximo >");
            if (Theme.PrimaryYellowButton(nextLabel, new Vector2(nextW, 28f)))
            {
                if (step.IsFinal) Stop(markCompleted: true);
                else GoToStep(StepIndex + 1);
            }
        }
        ImGui.End();

        ImGui.PopStyleVar(1);
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(pushedVars);
        ImGui.PopStyleColor(pushedColors);
    }

    private void GoToStep(int newIndex)
    {
        StepIndex = Math.Clamp(newIndex, 0, Steps.Length - 1);
        _bringToFrontFrames = 2;
    }

    private static void DrawScrimBlocker(string id, Vector2 pos, Vector2 size, uint col, bool forceFront)
    {
        if (size.X <= 1f || size.Y <= 1f) return;
        ImGui.SetNextWindowPos(pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        if (forceFront) ImGui.SetNextWindowFocus();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, ImGui.ColorConvertU32ToFloat4(col));

        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus;
        if (!forceFront) flags |= ImGuiWindowFlags.NoFocusOnAppearing;

        ImGui.Begin(id, flags);
        ImGui.End();

        ImGui.PopStyleColor(1);
        ImGui.PopStyleVar(3);
    }

    private static Vector2 ComputeGuideCardPos(Vector2 vpPos, Vector2 vpSize, bool hasHole, Vector2 holeMin, Vector2 holeMax, float cardW, float cardH)
    {
        if (!hasHole)
            return new Vector2(vpPos.X + (vpSize.X - cardW) * 0.5f, vpPos.Y + (vpSize.Y - cardH) * 0.5f);

        const float gap = 18f;
        const float margin = 16f;
        var vpRight = vpPos.X + vpSize.X;
        var vpBottom = vpPos.Y + vpSize.Y;

        Vector2 pos;
        if (holeMax.Y + gap + cardH <= vpBottom - margin)
            pos = new Vector2(holeMin.X, holeMax.Y + gap);
        else if (holeMax.X + gap + cardW <= vpRight - margin)
            pos = new Vector2(holeMax.X + gap, holeMin.Y);
        else if (holeMin.X - gap - cardW >= vpPos.X + margin)
            pos = new Vector2(holeMin.X - gap - cardW, holeMin.Y);
        else
            pos = new Vector2(holeMin.X, holeMin.Y - gap - cardH);

        pos.X = Math.Clamp(pos.X, vpPos.X + margin, MathF.Max(vpPos.X + margin, vpRight - cardW - margin));
        pos.Y = Math.Clamp(pos.Y, vpPos.Y + margin, MathF.Max(vpPos.Y + margin, vpBottom - cardH - margin));
        return pos;
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { ImGui.SetClipboardText(url); }
    }
}
