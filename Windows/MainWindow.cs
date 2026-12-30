using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using TexFrenzy.Engine;
using TexFrenzy.Imaging;
using TexFrenzy.Penumbra;

namespace TexFrenzy.Windows;

/// <summary>
/// TexFrenzy In-Game Texture Studio — PetFrenzy royal-purple aesthetic + Photoshop workflow.
/// </summary>
public sealed class MainWindow : Window, IDisposable
{
    private readonly ProjectManager _project;
    private readonly PenumbraBridge _penumbra;
    private readonly ChangelogWindow _changelog;
    private readonly FileDialogManager _fileDialogs = new();
    private readonly ModBrowserPopup _modBrowser;
    public TutorialOverlay Tutorial { get; } = new();

    private EditorTool _tool = EditorTool.PanZoom;
    private float _zoom = 1.0f;
    private Vector2 _pan = Vector2.Zero;
    private float _brushRadius = 0.035f;
    private float _brushHardness = 0.65f;
    private bool _brushSymmetry;
    private bool _isPainting;
    private bool _isDraggingLayer;
    private bool _isExporting;
    private bool _showSettings;
    private bool _sliderUndoArmed;

    // Saved projects modal state
    private bool _openProjectsModal;
    private string _newProjectName = string.Empty;
    private System.Collections.Generic.List<SavedProjectInfo> _savedProjects = [];

    // Multi-option .PMP builder modal state
    private bool _openPmpOptionsModal;
    private string _pmpModName = "TexFrenzy Custom Pack";
    private string _pmpAuthor = "TexFrenzy";
    private string _pmpGroupName = "Style";
    private string _pmpSnapshotName = string.Empty;
    private string _pmpModalStatus = string.Empty;
    private bool _pmpBusy;
    private readonly System.Collections.Generic.List<PmpOptionVariant> _pmpOptions = [];

    private static readonly string[] BlendLabelsEn = ["Normal", "Multiply (Dark Ink)", "Darken", "Overlay", "Screen (Glow)", "Soft Light", "Add", "Normal Map (RNM)"];
    private static readonly string[] BlendLabelsPt = ["Normal", "Multiplicar (Tinta)", "Escurecer", "Sobrepor", "Tela (Brilho)", "Luz Suave", "Adicionar", "Normal Map (RNM)"];

    private static readonly string[] BgModeLabelsEn =
    [
        "None (Keep Alpha)",
        "Base Skin Diff",
        "Chroma Key (Pick Color)",
        "Dark Ink (Luma)",
        "Light Glow (Luma)",
        "Tattoo Skin-Divide (Best!)"
    ];
    private static readonly string[] BgModeLabelsPt =
    [
        "Nenhum (Manter Alpha)",
        "Subtração Pele Base",
        "Remover Cor (Conta-gotas)",
        "Tinta Escura (Luma)",
        "Brilho Claro (Luma)",
        "Tatuagem c/ Pele (Melhor!)"
    ];

    private static readonly string[] ScaleModeLabelsEn =
    [
        "Auto (Any Color — Raen / Xaela / Mods)",
        "Dark Scales (Xaela)",
        "Light / White Scales (Raen)",
        "Custom Scale Color"
    ];
    private static readonly string[] ScaleModeLabelsPt =
    [
        "Auto (Qualquer Cor — Raen / Xaela / Mods)",
        "Escamas Escuras (Xaela)",
        "Escamas Claras / Brancas (Raen)",
        "Cor Específica da Escama"
    ];

    public MainWindow(ProjectManager project, PenumbraBridge penumbra, ChangelogWindow changelog)
        : base("TexFrenzy — In-Game Texture Studio###TexFrenzyMain", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        _project = project;
        _penumbra = penumbra;
        _changelog = changelog;
        _modBrowser = new ModBrowserPopup(penumbra, project, _fileDialogs);

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(1080, 680),
            MaximumSize = new Vector2(3840, 2160)
        };
        Size = new Vector2(1280, 800);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen()
    {
        if (!Plugin.Config.TutorialCompleted && !Tutorial.IsActive)
        {
            Tutorial.Start();
        }
        else if (Plugin.Config.AutoShowChangelogOnUpdate &&
                 !string.Equals(Plugin.Config.LastSeenChangelogVersion, Plugin.CurrentVersion, StringComparison.Ordinal))
        {
            _changelog.IsOpen = true;
        }
    }

    public override void PreDraw()
    {
        _project.Update();
    }

    public override void Draw()
    {
        Tutorial.BeginFrame();

        // Global Ctrl+Z / Ctrl+Y shortcuts when window is focused
        var io = ImGui.GetIO();
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && io.KeyCtrl && !io.WantTextInput)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.Z)) _project.Undo();
            else if (ImGui.IsKeyPressed(ImGuiKey.Y)) _project.Redo();
        }

        var pushedColors = Theme.PushTheme();
        var pushedVars = Theme.PushStyleVars();

        try
        {
            DrawHeaderBar();
            ImGui.Spacing();
            DrawPhotoshopToolbar();
            ImGui.Separator();
            ImGui.Spacing();

            var avail = ImGui.GetContentRegionAvail();
            var contentH = MathF.Max(300f, avail.Y - 26f);

            // LEFT PANE: Import + Photoshop Tools + Brush
            if (ImGui.BeginChild("##LeftTools", new Vector2(240, contentH), false))
                DrawLeftPane();
            ImGui.EndChild();

            ImGui.SameLine(0, 10);

            // CENTER PANE: Interactive Canvas
            var rightW = 345f;
            var centerW = MathF.Max(320f, avail.X - 240f - rightW - 20f);
            if (ImGui.BeginChild("##CenterCanvas", new Vector2(centerW, contentH), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                DrawCanvasPane();
            ImGui.EndChild();
            Tutorial.RegisterTarget("canvas_pane");

            ImGui.SameLine(0, 10);

            // RIGHT PANE: Layers + Extractor + Scale Protect + Transform + Color
            if (ImGui.BeginChild("##RightInspector", new Vector2(0, contentH), false))
                DrawRightPane();
            ImGui.EndChild();

            DrawStatusBar();

            DrawProjectsModal();
            DrawPmpOptionsModal();
            _modBrowser.Draw();
            _fileDialogs.Draw();
        }
        finally
        {
            ImGui.PopStyleVar(pushedVars);
            ImGui.PopStyleColor(pushedColors);
        }
    }

    private void DrawHeaderBar()
    {
        // PetFrenzy-style header
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.TextWhite, "TEX");
        ImGui.SameLine(0, 0);
        ImGui.TextColored(Theme.YellowMain, "FRENZY");
        ImGui.SameLine(0, 8);
        ImGui.TextDisabled($"v{Plugin.CurrentVersion}  •  In-Game Texture Studio");

        const float rightW = 558f;
        var targetX = ImGui.GetWindowWidth() - rightW - 14f;
        if (targetX > ImGui.GetCursorPosX()) ImGui.SameLine(targetX);
        else ImGui.SameLine();

        // Split Patreon (top) / Ko-fi (bottom) support pill
        DrawSupportSplitPill(
            "TfSupport",
            new Vector2(86f, 30f),
            L.T(
                "TexFrenzy is 100% free, saving you hours of Photoshop work right inside FFXIV. Please consider supporting!",
                "O TexFrenzy é 100% grátis e te poupa horas no Photoshop direto no FFXIV. Considere apoiar!"),
            () => TutorialOverlay.OpenUrl("https://www.patreon.com/cw/n0way02"),
            () => TutorialOverlay.OpenUrl("https://ko-fi.com/n0way02"));

        ImGui.SameLine(0, 6);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.24f, 0.27f, 0.65f, 0.92f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.35f, 0.40f, 0.95f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.28f, 0.32f, 0.80f, 1f));
        if (ImGui.Button("Discord", new Vector2(70, 28)))
            TutorialOverlay.OpenUrl("https://discord.gg/GPPtXCNzDT");
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Join the Frenzy Plugins Discord community!", "Entre no Discord oficial Frenzy Plugins!"));

        ImGui.SameLine(0, 6);
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.BgSurface);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.70f, 0.24f, 0.20f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.RedDanger);
        if (IconTextButton(FontAwesomeIcon.Bug, L.T("Report Bug", "Reportar Bug"), new Vector2(118, 28)))
            TutorialOverlay.OpenUrl("https://github.com/n0way02/TexFrenzy/issues/new");
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Open GitHub Issues to report a bug or suggest a feature", "Abrir GitHub Issues para reportar um bug ou sugerir melhoria"));

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.T("★ Notes", "★ Notas"), _changelog.IsOpen, new Vector2(84, 28)))
            _changelog.IsOpen = !_changelog.IsOpen;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("View Update Notes / Changelog", "Ver Notas de Atualização / Changelog"));

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.T("? Tutorial", "? Tutorial"), Tutorial.IsActive, new Vector2(90, 28)))
            Tutorial.Start();

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.IsPt ? "PT / EN" : "EN / PT", false, new Vector2(72, 28)))
        {
            Plugin.Config.Language = L.IsPt ? "en" : "pt";
            Plugin.Config.Save();
        }
    }

    private void DrawPhotoshopToolbar()
    {
        // LEFT GROUP: Channels + Undo / Redo + Zoom (highlighted by Tutorial Step 3)
        ImGui.BeginGroup();
        DrawChannelTab(TextureChannel.Diffuse, "Diffuse", _project.Diffuse.Layers.Count);
        ImGui.SameLine(0, 4);
        DrawChannelTab(TextureChannel.Normal, "Normal", _project.Normal.Layers.Count);
        ImGui.SameLine(0, 4);
        DrawChannelTab(TextureChannel.Multi, "Multi", _project.Multi.Layers.Count);

        ImGui.SameLine(0, 14);

        // Always-visible Photoshop Undo / Redo buttons!
        ImGui.BeginDisabled(!_project.CanUndo);
        if (IconTextButton(FontAwesomeIcon.Undo, L.T("Undo", "Desfazer"), new Vector2(92, 28)))
            _project.Undo();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(L.T($"Undo last change (Ctrl+Z) — {_project.UndoCount} step(s)", $"Desfazer última alteração (Ctrl+Z) — {_project.UndoCount} passo(s)"));

        ImGui.SameLine(0, 4);

        ImGui.BeginDisabled(!_project.CanRedo);
        if (IconTextButton(FontAwesomeIcon.Redo, L.T("Redo", "Refazer"), new Vector2(88, 28)))
            _project.Redo();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(L.T($"Redo (Ctrl+Y) — {_project.RedoCount} step(s)", $"Refazer (Ctrl+Y) — {_project.RedoCount} passo(s)"));

        ImGui.SameLine(0, 12);

        if (IconButton(FontAwesomeIcon.SearchMinus, "##ZoomOut", new Vector2(28, 28)))
            _zoom = Math.Clamp(_zoom * 0.82f, 0.25f, 6.0f);
        ImGui.SameLine(0, 3);
        if (Theme.SubtleButton($"{(int)(_zoom * 100)}%", false, new Vector2(54, 28)))
        {
            _zoom = 1f;
            _pan = Vector2.Zero;
        }
        ImGui.SameLine(0, 3);
        if (IconButton(FontAwesomeIcon.SearchPlus, "##ZoomIn", new Vector2(28, 28)))
            _zoom = Math.Clamp(_zoom * 1.22f, 0.25f, 6.0f);
        ImGui.EndGroup();
        Tutorial.RegisterTarget("history_bar");

        // RIGHT GROUP: Apply to Character + Revert + Projects + Export + New + Settings
        const float rightBlockW = 576f;
        var targetX = ImGui.GetWindowWidth() - rightBlockW - 14f;
        if (targetX > ImGui.GetCursorPosX() + 12f) ImGui.SameLine(targetX);
        else ImGui.SameLine(0, 12);

        ImGui.BeginGroup();
        ImGui.BeginDisabled(_isExporting);
        if (Theme.PrimaryYellowButton(
            _isExporting
                ? L.T("Applying...", "Aplicando...")
                : L.T("Apply to Character", "Aplicar no Personagem"),
            new Vector2(180, 28)))
        {
            ApplyLiveAsync();
        }
        ImGui.EndDisabled();

        ImGui.SameLine(0, 5);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.55f, 0.14f, 0.22f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.RedDanger);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.75f, 0.12f, 0.18f, 1f));
        if (ImGui.Button(L.T("Revert", "Tirar"), new Vector2(66, 28)))
        {
            var (_, msg) = PenumbraExporter.RevertFromPenumbra(_penumbra);
            _project.StatusMessage = msg;
        }
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Disable 'TexFrenzy Output' in Penumbra & redraw", "Desativa o 'TexFrenzy Output' no Penumbra e atualiza o personagem"));

        ImGui.SameLine(0, 5);
        if (IconTextButton(FontAwesomeIcon.FolderOpen, L.T("Projects", "Projetos"), new Vector2(98, 28)))
        {
            _savedProjects = WorkspacePersistence.ListSavedProjects();
            _newProjectName = _project.CurrentProjectName;
            _openProjectsModal = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Save, load & switch between multiple named projects", "Salvar, carregar e alternar entre vários projetos salvos"));

        ImGui.SameLine(0, 5);
        if (Theme.SubtleButton(L.T("Export", "Exportar"), false, new Vector2(76, 28)))
            ImGui.OpenPopup("##ExportMenu");

        if (ImGui.BeginPopup("##ExportMenu"))
        {
            if (ImGui.MenuItem(L.T("Penumbra Mod Pack (.pmp)", "Mod Pack Penumbra (.pmp)")))
                ExportPmpDialog();
            if (ImGui.MenuItem(L.T("Penumbra .PMP with Options / Toggles...", "Mod Pack .PMP com Opções / Toggles...")))
            {
                _savedProjects = WorkspacePersistence.ListSavedProjects();
                _pmpModalStatus = string.Empty;
                if (!string.IsNullOrWhiteSpace(_project.CurrentProjectName))
                    _pmpModName = _project.CurrentProjectName;
                _openPmpOptionsModal = true;
            }
            ImGui.Separator();
            if (ImGui.MenuItem(L.T("Active Channel (.png)", "Canal Atual (.png)")))
                ExportImageDialog("png");
            if (ImGui.MenuItem(L.T("Active Channel (.tex)", "Canal Atual (.tex)")))
                ExportImageDialog("tex");
            if (ImGui.MenuItem(L.T("Active Channel (.dds)", "Canal Atual (.dds)")))
                ExportImageDialog("dds");
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 5);
        if (Theme.SubtleButton(L.T("New", "Novo"), false, new Vector2(52, 28)))
            ImGui.OpenPopup("##ConfirmClear");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Clear project", "Limpar projeto"));

        if (ImGui.BeginPopup("##ConfirmClear"))
        {
            ImGui.TextUnformatted(L.T("Clear all layers?", "Limpar todas as camadas?"));
            if (ImGui.Button(L.T("Yes, Clear", "Sim, Limpar"), new Vector2(105, 24)))
            {
                _project.ClearAll();
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (Theme.SubtleButton(L.T("Cancel", "Cancelar"), false, new Vector2(85, 24)))
                ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 5);
        if (IconButton(FontAwesomeIcon.Cog, "##SettingsBtn", new Vector2(32, 28), _showSettings))
            _showSettings = !_showSettings;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Settings", "Configurações"));

        ImGui.EndGroup();
        Tutorial.RegisterTarget("apply_bar");
    }

    private void DrawChannelTab(TextureChannel ch, string label, int count)
    {
        var active = _project.ActiveChannel == ch;
        var text = count > 0 ? $"{label} ({count})" : label;
        if (Theme.SubtleButton(text, active, new Vector2(0, 28)))
        {
            _project.ActiveChannel = ch;
            _project.MarkDirty();
        }
    }

    private void DrawLeftPane()
    {
        if (_showSettings)
        {
            DrawSettingsCard();
            return;
        }

        // Card 1: Import
        ImGui.BeginGroup();
        using (UiCard.Begin(L.T("Import", "Importar")))
        {
            var w = ImGui.GetContentRegionAvail().X - 12f;
            if (Theme.PrimaryYellowButton(L.T("+ Penumbra / .PMP", "+ Penumbra / .PMP"), new Vector2(w, 30)))
                _modBrowser.Open(0);

            if (IconTextButton(FontAwesomeIcon.FileImage, L.T("Image File", "Arquivo de Imagem"), new Vector2(w, 28)))
                OpenLocalTextureDialog();

            if (Theme.SubtleButton(L.T("+ Body Skin (Bibo/TBSE)", "+ Pele Corpo (Bibo/TBSE)"), false, new Vector2(w, 26)))
                _modBrowser.Open(2);

            if (Theme.SubtleButton(L.T("+ Face / Makeup Skin", "+ Rosto / Maquiagem"), false, new Vector2(w, 26)))
                _modBrowser.Open(3);
        }
        ImGui.EndGroup();
        Tutorial.RegisterTarget("import_card");

        // Card 2: Photoshop Tools
        ImGui.BeginGroup();
        using (UiCard.Begin(L.T("Tools", "Ferramentas")))
        {
            var w = ImGui.GetContentRegionAvail().X - 12f;
            DrawToolBtn(EditorTool.PanZoom,     FontAwesomeIcon.HandPaper,  L.T("Pan / Zoom", "Mover Tela"), w);
            DrawToolBtn(EditorTool.MoveLayer,   FontAwesomeIcon.ArrowsAlt,  L.T("Move Layer", "Mover Camada"), w);
            DrawToolBtn(EditorTool.EraseMask,   FontAwesomeIcon.Eraser,     L.T("Mask Eraser", "Borracha"), w);
            DrawToolBtn(EditorTool.RestoreMask, FontAwesomeIcon.PaintBrush, L.T("Mask Restore", "Restaurar"), w);
            DrawToolBtn(EditorTool.Eyedropper,  FontAwesomeIcon.EyeDropper, L.T("Pick BG Color", "Conta-gotas"), w);
        }
        ImGui.EndGroup();
        Tutorial.RegisterTarget("tools_card");

        // Card 3: Brush Controls (shown when Eraser/Restore selected)
        if (_tool is EditorTool.EraseMask or EditorTool.RestoreMask)
        {
            using (UiCard.Begin(L.T("Brush", "Pincel")))
            {
                var w = ImGui.GetContentRegionAvail().X - 12f;
                var sizePct = _brushRadius * 100f;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##BrushSz", ref sizePct, 0.5f, 20f, L.T("Size: %.1f%%", "Tam: %.1f%%")))
                    _brushRadius = sizePct / 100f;

                ImGui.SetNextItemWidth(w);
                ImGui.SliderFloat("##BrushHd", ref _brushHardness, 0.05f, 0.99f, L.T("Hardness: %.2f", "Dureza: %.2f"));

                UiControls.ToggleRow("BrushSym", L.T("Symmetry (Mirror X)", "Simetria (Espelho X)"), ref _brushSymmetry);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(L.T("Paints/erases symmetrically on both left and right sides at once", "Pinta/apaga simetricamente nos lados esquerdo e direito ao mesmo tempo"));

                var sel = _project.ActiveDoc.SelectedLayer;
                if (sel != null)
                {
                    var half = (w - 6f) * 0.5f;
                    if (Theme.SubtleButton(L.T("Reset Mask", "Limpar"), false, new Vector2(half, 24)))
                    {
                        _project.PushUndo();
                        sel.ResetMask();
                        _project.MarkDirty();
                    }
                    ImGui.SameLine(0, 6);
                    if (Theme.SubtleButton(L.T("Invert", "Inverter"), false, new Vector2(half, 24)))
                    {
                        _project.PushUndo();
                        sel.InvertMask();
                        _project.MarkDirty();
                    }
                }
            }
        }
    }

    private void DrawToolBtn(EditorTool tool, FontAwesomeIcon icon, string label, float width)
    {
        var active = _tool == tool;
        ImGui.PushStyleColor(ImGuiCol.Button, active ? Theme.PurpleMain : Theme.BgSurface);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.PurpleBright);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.PurpleMain);
        if (IconTextButton(icon, label, new Vector2(width, 28)))
            _tool = tool;
        ImGui.PopStyleColor(3);
    }

    private void DrawSettingsCard()
    {
        using (UiCard.Begin(L.T("Settings", "Configurações")))
        {
            var w = ImGui.GetContentRegionAvail().X - 12f;

            var outName = Plugin.Config.OutputModName;
            ImGui.TextDisabled(L.T("Penumbra Output Mod", "Mod de Saída Penumbra"));
            ImGui.SetNextItemWidth(w);
            if (ImGui.InputText("##OutMod", ref outName, 128))
            {
                Plugin.Config.OutputModName = outName;
                Plugin.Config.Save();
            }

            var prio = Plugin.Config.OutputModPriority;
            ImGui.SetNextItemWidth(w);
            if (ImGui.SliderInt("##OutPrio", ref prio, 0, 500, L.T("Priority: %d", "Prioridade: %d")))
            {
                Plugin.Config.OutputModPriority = prio;
                Plugin.Config.Save();
            }

            ImGui.Spacing();
            var autoRedraw = Plugin.Config.AutoRedrawOnApply;
            if (UiControls.ToggleRow("AutoRedraw", L.T("Auto Redraw", "Redraw Auto"), ref autoRedraw))
            {
                Plugin.Config.AutoRedrawOnApply = autoRedraw;
                Plugin.Config.Save();
            }

            var checker = Plugin.Config.ShowCheckerboard;
            if (UiControls.ToggleRow("Checker", L.T("Alpha Grid", "Grade Alpha"), ref checker))
            {
                Plugin.Config.ShowCheckerboard = checker;
                Plugin.Config.Save();
            }

            ImGui.Spacing();
            ImGui.TextDisabled(L.T("Preview Resolution", "Resolução Preview"));
            int[] prevOpts = [512, 1024, 2048];
            var btnW = (w - 8f) / 3f;
            foreach (var r in prevOpts)
            {
                if (Theme.SubtleButton($"{r}px##prev", Plugin.Config.PreviewResolution == r, new Vector2(btnW, 24)))
                {
                    Plugin.Config.PreviewResolution = r;
                    Plugin.Config.Save();
                    _project.MarkDirty();
                }
                if (r != 2048) ImGui.SameLine(0, 4);
            }

            ImGui.Spacing();
            ImGui.TextDisabled(L.T("Export Resolution", "Resolução Exportação"));
            int[] expOpts = [1024, 2048, 4096];
            foreach (var r in expOpts)
            {
                if (Theme.SubtleButton($"{r}px##exp", Plugin.Config.ExportResolution == r, new Vector2(btnW, 24)))
                {
                    Plugin.Config.ExportResolution = r;
                    Plugin.Config.Save();
                }
                if (r != 4096) ImGui.SameLine(0, 4);
            }

            ImGui.Spacing();
            var manualDir = Plugin.Config.ManualPenumbraDir;
            ImGui.TextDisabled(L.T("Manual Penumbra Dir", "Pasta Penumbra (Opcional)"));
            ImGui.SetNextItemWidth(w);
            if (ImGui.InputText("##ManDir", ref manualDir, 256))
            {
                Plugin.Config.ManualPenumbraDir = manualDir;
                Plugin.Config.Save();
            }

            ImGui.Spacing();
            if (Theme.PrimaryYellowButton(L.T("Back to Tools", "Voltar às Ferramentas"), new Vector2(w, 28)))
                _showSettings = false;
        }
    }

    private void DrawCanvasPane()
    {
        var doc = _project.ActiveDoc;
        var avail = ImGui.GetContentRegionAvail();
        var canvasH = MathF.Max(220f, avail.Y - 40f);

        var origin = ImGui.GetCursorScreenPos();
        var canvasSize = new Vector2(avail.X, canvasH);

        ImGui.InvisibleButton("##CanvasViewport", canvasSize,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        var io = ImGui.GetIO();

        if (hovered && MathF.Abs(io.MouseWheel) > 0.01f)
            _zoom = Math.Clamp(_zoom * (io.MouseWheel > 0 ? 1.15f : 0.87f), 0.25f, 6.0f);

        var baseSide = MathF.Min(canvasSize.X, canvasSize.Y) - 18f;
        var drawSide = baseSide * _zoom;
        var center = origin + canvasSize * 0.5f + _pan;
        var texMin = center - new Vector2(drawSide * 0.5f);
        var texMax = center + new Vector2(drawSide * 0.5f);

        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(origin, origin + canvasSize, true);
        dl.AddRectFilled(origin, origin + canvasSize, Theme.ColU32(new Vector4(0.035f, 0.015f, 0.07f, 1f)), 6f);

        if (Plugin.Config.ShowCheckerboard)
            DrawCheckerboard(dl, texMin, texMax, 16f);

        if (_project.PreviewWrap != null)
        {
            dl.AddImage(_project.PreviewWrap.Handle, texMin, texMax);
        }
        else
        {
            var hint = L.T("Import a mod or image on the left to start", "Importe um mod ou imagem à esquerda para começar");
            var ts = ImGui.CalcTextSize(hint);
            dl.AddText(origin + (canvasSize - ts) * 0.5f, Theme.ColU32(Theme.TextMuted), hint);
        }

        dl.AddRect(texMin, texMax, Theme.ColU32(Theme.BorderSoft), 0f, ImDrawFlags.None, 1.5f);

        var mousePos = io.MousePos;
        var uv = new Vector2((mousePos.X - texMin.X) / MathF.Max(1f, drawSide), (mousePos.Y - texMin.Y) / MathF.Max(1f, drawSide));
        var inTex = uv.X >= 0f && uv.X <= 1f && uv.Y >= 0f && uv.Y <= 1f;

        if (hovered && (ImGui.IsMouseDragging(ImGuiMouseButton.Middle) || ImGui.IsMouseDragging(ImGuiMouseButton.Right)))
        {
            _pan += io.MouseDelta;
        }
        else if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var sel = doc.SelectedLayer;
            switch (_tool)
            {
                case EditorTool.PanZoom:
                    _pan += io.MouseDelta;
                    break;
                case EditorTool.MoveLayer when sel != null && !sel.Locked:
                    if (!_isDraggingLayer)
                    {
                        _project.PushUndo();
                        _isDraggingLayer = true;
                    }
                    sel.OffsetX += io.MouseDelta.X / MathF.Max(1f, drawSide);
                    sel.OffsetY += io.MouseDelta.Y / MathF.Max(1f, drawSide);
                    _project.MarkDirty();
                    break;
                case EditorTool.EraseMask or EditorTool.RestoreMask when sel != null && !sel.Locked && inTex:
                    if (!_isPainting)
                    {
                        _project.PushUndo();
                        _isPainting = true;
                    }
                    _project.PaintMaskAt(sel, uv.X, uv.Y, _brushRadius, _brushHardness, _tool == EditorTool.EraseMask, _brushSymmetry);
                    break;
                case EditorTool.Eyedropper when sel != null && inTex:
                    var sampled = _project.SampleColorAt(sel, uv.X, uv.Y);
                    if (sampled.HasValue)
                    {
                        _project.PushUndo();
                        sel.KeyColor = sampled.Value;
                        if (sel.BgRemoval == BgRemovalMode.None)
                            sel.BgRemoval = BgRemovalMode.ChromaKey;
                        _project.MarkDirty();
                    }
                    break;
            }
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _isPainting = false;
            _isDraggingLayer = false;
        }

        if (_tool is EditorTool.EraseMask or EditorTool.RestoreMask)
        {
            if (_brushSymmetry)
            {
                var midX = texMin.X + drawSide * 0.5f;
                dl.AddLine(new Vector2(midX, texMin.Y), new Vector2(midX, texMax.Y),
                    Theme.ColU32(new Vector4(0.35f, 0.85f, 1.00f, 0.55f)), 1.5f);
            }
            if (hovered)
            {
                var rScreen = _brushRadius * drawSide;
                var ringCol = _tool == EditorTool.EraseMask ? Theme.RedDanger : Theme.GreenAccent;
                dl.AddCircle(mousePos, rScreen, Theme.ColU32(ringCol), 32, 1.8f);
                if (_brushSymmetry)
                {
                    var mirrorX = texMin.X + (1f - uv.X) * drawSide;
                    dl.AddCircle(new Vector2(mirrorX, mousePos.Y), rScreen, Theme.ColU32(Theme.CyanAccent), 32, 1.4f);
                }
            }
        }

        dl.PopClipRect();

        // Bottom target bar: Body / Face Preset + Target Game Path
        ImGui.Spacing();
        if (Theme.SubtleButton(L.T("Body / Face...", "Corpo / Rosto..."), false, new Vector2(138, 26)))
            ImGui.OpenPopup("##BodyPresetPopup");

        if (ImGui.BeginPopup("##BodyPresetPopup"))
        {
            var detectedFace = PenumbraModScanner.TryDetectLocalPlayerFace();
            if (detectedFace != null)
            {
                ImGui.TextColored(Theme.YellowMain, L.T("Current Character", "Personagem Atual"));
                if (ImGui.MenuItem($"★ {detectedFace.Label}"))
                {
                    _project.Diffuse.TargetGamePath = detectedFace.DiffusePath;
                    _project.Normal.TargetGamePath  = detectedFace.NormalPath;
                    _project.Multi.TargetGamePath   = detectedFace.MultiPath;
                    _project.MarkDirty();
                    _project.StatusMessage = L.T($"Target Face: {detectedFace.Label}", $"Rosto Alvo: {detectedFace.Label}");
                }
                ImGui.Separator();
            }

            if (ImGui.BeginMenu(L.T("Face / Makeup Presets (Dawntrail)", "Rosto / Maquiagem (Dawntrail)")))
            {
                foreach (var raceOpt in PenumbraModScanner.FaceRaceOptions)
                {
                    if (ImGui.BeginMenu(raceOpt.Label))
                    {
                        for (var fn = 1; fn <= raceOpt.MaxFaces; fn++)
                        {
                            var fp = PenumbraModScanner.BuildFacePreset(raceOpt.Label, raceOpt.RaceCode, raceOpt.FaceBaseOffset + fn);
                            if (ImGui.MenuItem(L.T($"Face {fn}  ({raceOpt.RaceCode}/f{raceOpt.FaceBaseOffset + fn:D4})", $"Rosto {fn}  ({raceOpt.RaceCode}/f{raceOpt.FaceBaseOffset + fn:D4})")))
                            {
                                _project.Diffuse.TargetGamePath = fp.DiffusePath;
                                _project.Normal.TargetGamePath  = fp.NormalPath;
                                _project.Multi.TargetGamePath   = fp.MultiPath;
                                _project.MarkDirty();
                                _project.StatusMessage = L.T($"Target Face: {fp.Label}", $"Rosto Alvo: {fp.Label}");
                            }
                        }
                        ImGui.EndMenu();
                    }
                }
                ImGui.EndMenu();
            }

            ImGui.Separator();
            ImGui.TextColored(Theme.YellowMain, L.T("Target Body (Reni's Guide paths)", "Corpo Alvo (Caminhos Reni's Guide)"));
            foreach (var preset in PenumbraModScanner.VanillaPresets)
            {
                if (ImGui.MenuItem(preset.Label))
                {
                    _project.Diffuse.TargetGamePath = preset.DiffusePath;
                    _project.Normal.TargetGamePath  = preset.NormalPath;
                    _project.Multi.TargetGamePath   = preset.MultiPath;
                    _project.MarkDirty();
                    _project.StatusMessage = L.T($"Target: {preset.Label}", $"Corpo: {preset.Label}");
                }
            }
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 8);
        var gamePath = doc.TargetGamePath;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##TargetGamePath", L.T("Target game path (auto Bibo+ if empty)", "Caminho no jogo (Bibo+ auto se vazio)"), ref gamePath, 256))
            doc.TargetGamePath = gamePath;
    }

    private void DrawRightPane()
    {
        var doc = _project.ActiveDoc;
        var w = ImGui.GetContentRegionAvail().X - 24f;

        // ── CARD 1: LAYERS ──
        ImGui.BeginGroup();
        using (UiCard.Begin(L.T($"Layers ({doc.Layers.Count})", $"Camadas ({doc.Layers.Count})")))
        {
            if (ImGui.BeginChild("##LayersScroll", new Vector2(w, 155), false))
            {
                if (doc.Layers.Count == 0)
                {
                    ImGui.TextDisabled(L.T("No layers yet.", "Nenhuma camada ainda."));
                }
                else
                {
                    for (var i = doc.Layers.Count - 1; i >= 0; i--)
                    {
                        var layer = doc.Layers[i];
                        var isSel = doc.SelectedLayer?.Id == layer.Id;
                        ImGui.PushID(layer.Id.ToString());

                        if (IconButton(layer.Visible ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, "##vis", new Vector2(24, 24), layer.Visible))
                        {
                            _project.PushUndo();
                            layer.Visible = !layer.Visible;
                            _project.MarkDirty();
                        }
                        ImGui.SameLine(0, 6);

                        var label = layer.BgRemoval != BgRemovalMode.None ? $"{layer.Name} [Cut]" : layer.Name;
                        if (ImGui.Selectable(label, isSel, ImGuiSelectableFlags.AllowDoubleClick, new Vector2(MathF.Max(60f, ImGui.GetContentRegionAvail().X - 116f), 24)))
                            doc.SelectedLayerId = layer.Id;

                        ImGui.SameLine(0, 6);
                        if (IconButton(FontAwesomeIcon.ChevronUp, "##up", new Vector2(24, 24)) && i < doc.Layers.Count - 1)
                        {
                            _project.PushUndo();
                            (doc.Layers[i], doc.Layers[i + 1]) = (doc.Layers[i + 1], doc.Layers[i]);
                            _project.MarkDirty();
                        }
                        if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Move Up", "Subir Camada"));
                        ImGui.SameLine(0, 4);
                        if (IconButton(FontAwesomeIcon.ChevronDown, "##dn", new Vector2(24, 24)) && i > 0)
                        {
                            _project.PushUndo();
                            (doc.Layers[i], doc.Layers[i - 1]) = (doc.Layers[i - 1], doc.Layers[i]);
                            _project.MarkDirty();
                        }
                        if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Move Down", "Descer Camada"));
                        ImGui.SameLine(0, 4);
                        if (IconButton(FontAwesomeIcon.Copy, "##dup", new Vector2(24, 24)))
                        {
                            _project.PushUndo();
                            var dup = layer.Duplicate();
                            doc.Layers.Insert(i + 1, dup);
                            doc.SelectedLayerId = dup.Id;
                            _project.MarkDirty();
                        }
                        if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Duplicate Layer", "Duplicar Camada"));
                        ImGui.SameLine(0, 4);
                        if (IconButton(FontAwesomeIcon.Trash, "##del", new Vector2(24, 24), false, new Vector4(0.58f, 0.14f, 0.22f, 1f), Theme.RedDanger))
                        {
                            _project.PushUndo();
                            doc.Layers.RemoveAt(i);
                            _project.MarkDirty();
                        }
                        if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Delete Layer", "Apagar Camada"));

                        ImGui.PopID();
                    }
                }
            }
            ImGui.EndChild();

            var selLayer = doc.SelectedLayer;
            if (selLayer != null)
            {
                ImGui.Spacing();
                var blendIdx = (int)selLayer.BlendMode;
                var blendLabels = L.IsPt ? BlendLabelsPt : BlendLabelsEn;
                ImGui.SetNextItemWidth(w);
                if (ImGui.Combo("##Blend", ref blendIdx, blendLabels, blendLabels.Length))
                {
                    _project.PushUndo();
                    selLayer.BlendMode = (BlendMode)blendIdx;
                    _project.MarkDirty();
                }

                var op = selLayer.Opacity * 100f;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Opacity", ref op, 0f, 100f, L.T("Opacity: %.0f%%", "Opacidade: %.0f%%")))
                {
                    ArmSliderUndo();
                    selLayer.Opacity = op / 100f;
                    _project.MarkDirty();
                }
                CheckSliderRelease();
            }
        }
        ImGui.EndGroup();
        Tutorial.RegisterTarget("layers_card");

        var sel = doc.SelectedLayer;
        if (sel == null) return;

        // ── CARD 2: BACKGROUND EXTRACTOR & AU RA SCALES ──
        ImGui.BeginGroup();
        using (UiCard.Begin(L.T("Background & Scales", "Fundo & Escamas")))
        {
            var bgIdx = (int)sel.BgRemoval;
            var bgLabels = L.IsPt ? BgModeLabelsPt : BgModeLabelsEn;
            ImGui.SetNextItemWidth(w);
            if (ImGui.Combo("##BgMode", ref bgIdx, bgLabels, bgLabels.Length))
            {
                _project.PushUndo();
                sel.BgRemoval = (BgRemovalMode)bgIdx;
                _project.MarkDirty();
            }

            if (sel.BgRemoval != BgRemovalMode.None)
            {
                if (sel.BgRemoval is BgRemovalMode.ChromaKey or BgRemovalMode.SkinDivideMultiply)
                {
                    var col = sel.KeyColor;
                    ImGui.SetNextItemWidth(w - 116f);
                    if (ImGui.ColorEdit3("##KeyCol", ref col))
                    {
                        ArmSliderUndo();
                        sel.KeyColor = col;
                        _project.MarkDirty();
                    }
                    CheckSliderRelease();

                    ImGui.SameLine(0, 4);
                    if (Theme.SubtleButton(L.T("Pick", "Pegar"), _tool == EditorTool.Eyedropper, new Vector2(54, 24)))
                        _tool = EditorTool.Eyedropper;
                    ImGui.SameLine(0, 4);
                    if (Theme.SubtleButton("Auto", false, new Vector2(54, 24)))
                    {
                        _project.PushUndo();
                        sel.KeyColor = BackgroundRemover.EstimateDominantSkinColor(sel.SourceImage);
                        _project.MarkDirty();
                    }
                }

                var tol = sel.Tolerance;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Tol", ref tol, 0.01f, 0.75f, L.T("Tolerance: %.2f", "Tolerância: %.2f")))
                {
                    ArmSliderUndo();
                    sel.Tolerance = tol;
                    _project.MarkDirty();
                }
                CheckSliderRelease();

                var fth = sel.Feather;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Fth", ref fth, 0.005f, 0.40f, L.T("Softness: %.2f", "Suavização: %.2f")))
                {
                    ArmSliderUndo();
                    sel.Feather = fth;
                    _project.MarkDirty();
                }
                CheckSliderRelease();

                if (sel.BgRemoval != BgRemovalMode.SkinDivideMultiply)
                {
                    var keepInk = sel.PreserveDarkInk;
                    if (UiControls.ToggleRow("KeepInk", L.T("Protect Dark Ink", "Proteger Tinta Escura"), ref keepInk))
                    {
                        _project.PushUndo();
                        sel.PreserveDarkInk = keepInk;
                        _project.MarkDirty();
                    }
                    var inv = sel.InvertRemoval;
                    if (UiControls.ToggleRow("InvRem", L.T("Invert", "Inverter"), ref inv))
                    {
                        _project.PushUndo();
                        sel.InvertRemoval = inv;
                        _project.MarkDirty();
                    }
                }
            }

            ImGui.Spacing();
            var protScales = sel.ProtectUnderlyingScales;
            if (UiControls.ToggleRow("ProtScales", L.T("Protect Au Ra Scales", "Proteger Escamas Au Ra"), ref protScales))
            {
                _project.PushUndo();
                sel.ProtectUnderlyingScales = protScales;
                _project.MarkDirty();
            }

            if (sel.ProtectUnderlyingScales)
            {
                var smIdx = (int)sel.ScaleProtectMode;
                var smLabels = L.IsPt ? ScaleModeLabelsPt : ScaleModeLabelsEn;
                ImGui.SetNextItemWidth(w);
                if (ImGui.Combo("##ScaleMode", ref smIdx, smLabels, smLabels.Length))
                {
                    _project.PushUndo();
                    sel.ScaleProtectMode = (ScaleProtectMode)smIdx;
                    _project.MarkDirty();
                }

                if (sel.ScaleProtectMode == ScaleProtectMode.CustomColor)
                {
                    var scCol = sel.ScaleProtectColor;
                    ImGui.SetNextItemWidth(w);
                    if (ImGui.ColorEdit3("##ScaleCol", ref scCol))
                    {
                        ArmSliderUndo();
                        sel.ScaleProtectColor = scCol;
                        _project.MarkDirty();
                    }
                    CheckSliderRelease();
                }

                var st = sel.ScaleProtectThreshold;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##ScaleThr", ref st, 0.04f, 0.65f, L.T("Sensitivity: %.2f", "Sensibilidade: %.2f")))
                {
                    ArmSliderUndo();
                    sel.ScaleProtectThreshold = st;
                    _project.MarkDirty();
                }
                CheckSliderRelease();
            }
        }
        ImGui.EndGroup();
        Tutorial.RegisterTarget("extractor_card");

        // ── CARD 3: TRANSFORM & COLOR (Collapsible inside clean card) ──
        using (UiCard.Begin())
        {
            if (ImGui.CollapsingHeader(L.T("Transform", "Transformar")))
            {
                var ox = sel.OffsetX;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Ox", ref ox, -0.5f, 0.5f, "X: %.3f")) { ArmSliderUndo(); sel.OffsetX = ox; _project.MarkDirty(); }
                CheckSliderRelease();

                var oy = sel.OffsetY;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Oy", ref oy, -0.5f, 0.5f, "Y: %.3f")) { ArmSliderUndo(); sel.OffsetY = oy; _project.MarkDirty(); }
                CheckSliderRelease();

                var sc = sel.Scale;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Sc", ref sc, 0.05f, 3.0f, L.T("Scale: %.2fx", "Escala: %.2fx"))) { ArmSliderUndo(); sel.Scale = sc; _project.MarkDirty(); }
                CheckSliderRelease();

                var rot = sel.RotationDeg;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Rot", ref rot, -180f, 180f, L.T("Rotate: %.1f°", "Girar: %.1f°"))) { ArmSliderUndo(); sel.RotationDeg = rot; _project.MarkDirty(); }
                CheckSliderRelease();

                var fh = sel.FlipH;
                if (ImGui.Checkbox(L.T("Flip H", "Espelhar H"), ref fh)) { _project.PushUndo(); sel.FlipH = fh; _project.MarkDirty(); }
                ImGui.SameLine();
                var fv = sel.FlipV;
                if (ImGui.Checkbox(L.T("Flip V", "Espelhar V"), ref fv)) { _project.PushUndo(); sel.FlipV = fv; _project.MarkDirty(); }
                ImGui.SameLine();
                if (Theme.SubtleButton(L.T("Reset", "Resetar"), false, new Vector2(72, 22))) { _project.PushUndo(); sel.ResetTransform(); _project.MarkDirty(); }

                if (Theme.SubtleButton(L.T("Duplicate + Flip H (Mirror Side)", "Duplicar Espelhado (Outro Lado)"), false, new Vector2(w, 24)))
                {
                    _project.PushUndo();
                    var mirrored = sel.Duplicate();
                    mirrored.Name = sel.Name + L.T(" (Mirrored)", " (Espelhado)");
                    mirrored.FlipH = !sel.FlipH;
                    mirrored.OffsetX = -sel.OffsetX;
                    var idx = doc.Layers.IndexOf(sel);
                    doc.Layers.Insert(idx >= 0 ? idx + 1 : doc.Layers.Count, mirrored);
                    doc.SelectedLayerId = mirrored.Id;
                    _project.MarkDirty();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(L.T("Creates a mirrored copy on the opposite side (great for arms, legs, cheeks & eyes!)", "Cria uma cópia espelhada no lado oposto (ótimo para braços, pernas, bochechas e olhos!)"));
            }

            if (ImGui.CollapsingHeader(L.T("Color & Tint", "Cor & Tint")))
            {
                var hue = sel.HueShift;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Hue", ref hue, -180f, 180f, L.T("Hue: %.0f°", "Matiz: %.0f°"))) { ArmSliderUndo(); sel.HueShift = hue; _project.MarkDirty(); }
                CheckSliderRelease();

                var sat = sel.Saturation;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Sat", ref sat, -1f, 1f, L.T("Saturation: %.2f", "Saturação: %.2f"))) { ArmSliderUndo(); sel.Saturation = sat; _project.MarkDirty(); }
                CheckSliderRelease();

                var bri = sel.Brightness;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Bri", ref bri, -0.5f, 0.5f, L.T("Brightness: %.2f", "Brilho: %.2f"))) { ArmSliderUndo(); sel.Brightness = bri; _project.MarkDirty(); }
                CheckSliderRelease();

                var con = sel.Contrast;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##Con", ref con, -0.5f, 0.8f, L.T("Contrast: %.2f", "Contraste: %.2f"))) { ArmSliderUndo(); sel.Contrast = con; _project.MarkDirty(); }
                CheckSliderRelease();

                var tc = sel.TintColor;
                ImGui.SetNextItemWidth(w - 78f);
                if (ImGui.ColorEdit3("##TintCol", ref tc)) { ArmSliderUndo(); sel.TintColor = tc; _project.MarkDirty(); }
                CheckSliderRelease();
                ImGui.SameLine(0, 4);
                if (Theme.SubtleButton(L.T("Reset", "Resetar"), false, new Vector2(74, 22))) { _project.PushUndo(); sel.ResetColor(); _project.MarkDirty(); }

                var ts = sel.TintStrength;
                ImGui.SetNextItemWidth(w);
                if (ImGui.SliderFloat("##TintStr", ref ts, 0f, 1f, L.T("Tint: %.2f", "Força Tint: %.2f"))) { ArmSliderUndo(); sel.TintStrength = ts; _project.MarkDirty(); }
                CheckSliderRelease();
            }
        }
    }

    private void ArmSliderUndo()
    {
        if (!_sliderUndoArmed)
        {
            _project.PushUndo();
            _sliderUndoArmed = true;
        }
    }

    private void CheckSliderRelease()
    {
        if (_sliderUndoArmed && ImGui.IsItemDeactivatedAfterEdit())
            _sliderUndoArmed = false;
    }

    private void DrawStatusBar()
    {
        var penCol = _penumbra.IsAvailable ? Theme.GreenAccent : Theme.OrangeAccent;
        var penTxt = _penumbra.IsAvailable ? "Penumbra IPC: OK" : "Penumbra IPC: Offline";
        ImGui.TextColored(penCol, penTxt);
        if (!string.IsNullOrWhiteSpace(_project.CurrentProjectName))
        {
            ImGui.SameLine(0, 12);
            ImGui.TextColored(Theme.YellowMain, $"[{_project.CurrentProjectName}]");
        }
        ImGui.SameLine(0, 14);
        if (_project.IsCompositing)
            ImGui.TextColored(Theme.CyanAccent, L.T("Rendering...", "Renderizando..."));
        else if (!string.IsNullOrEmpty(_project.StatusMessage))
            ImGui.TextUnformatted(_project.StatusMessage);
        else
            ImGui.TextDisabled(L.T("Auto-Save Active  •  /texfrenzy", "Auto-Save Ativo  •  /texfrenzy"));
    }

    private void DrawProjectsModal()
    {
        var title = L.T("Saved Projects###TexFrenzyProjects", "Projetos Salvos###TexFrenzyProjects");
        if (_openProjectsModal)
        {
            ImGui.OpenPopup(title);
            _openProjectsModal = false;
        }

        ImGui.SetNextWindowSize(new Vector2(620, 440), ImGuiCond.Appearing);
        var open = true;
        if (!ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.None))
            return;

        ImGui.TextDisabled(L.T(
            "Save multiple looks (e.g. Casual, Raid Glow, Face Makeup, Alts) and switch anytime without losing layers.",
            "Salve vários looks (ex.: Casual, Maquiagem, Alt) e alterne quando quiser sem perder suas camadas."));
        ImGui.Spacing();

        ImGui.SetNextItemWidth(380);
        ImGui.InputTextWithHint("##ProjName", L.T("Project name (e.g. Au Ra Main - Casual)...", "Nome do projeto (ex.: Au Ra Main - Casual)..."), ref _newProjectName, 80);
        ImGui.SameLine(0, 8);
        if (Theme.PrimaryYellowButton(L.T("Save New Slot", "Salvar Novo"), new Vector2(140, 28)))
        {
            WorkspacePersistence.SaveNamedProject(_project, _newProjectName);
            _savedProjects = WorkspacePersistence.ListSavedProjects();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        var avail = ImGui.GetContentRegionAvail();
        if (ImGui.BeginChild("##SavedProjectsList", new Vector2(0, avail.Y - 42f), true))
        {
            if (_savedProjects.Count == 0)
            {
                ImGui.TextDisabled(L.T("No saved projects yet. Enter a name above and click Save New Slot!", "Nenhum projeto salvo ainda. Digite um nome acima e clique em Salvar Novo!"));
            }
            else
            {
                for (var i = 0; i < _savedProjects.Count; i++)
                {
                    var p = _savedProjects[i];
                    ImGui.PushID(p.SlotId);

                    var isCurrent = string.Equals(p.DisplayName, _project.CurrentProjectName, StringComparison.OrdinalIgnoreCase);
                    ImGui.TextColored(isCurrent ? Theme.YellowMain : Theme.TextWhite, p.DisplayName);
                    ImGui.SameLine();
                    ImGui.TextDisabled($"({p.TotalLayers} {L.T("layers", "camadas")} • {p.SavedAtUtc.ToLocalTime():dd/MM HH:mm})");

                    if (!string.IsNullOrWhiteSpace(p.TargetPath))
                        ImGui.TextDisabled($"  {p.TargetPath}");

                    if (Theme.PrimaryYellowButton(L.T("Load", "Carregar"), new Vector2(88, 24)))
                    {
                        WorkspacePersistence.LoadNamedProject(_project, p.SlotId);
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine(0, 6);
                    if (Theme.SubtleButton(L.T("Overwrite", "Atualizar"), false, new Vector2(92, 24)))
                    {
                        WorkspacePersistence.SaveNamedProject(_project, p.DisplayName, p.SlotId);
                        _savedProjects = WorkspacePersistence.ListSavedProjects();
                    }
                    ImGui.SameLine(0, 6);
                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.55f, 0.14f, 0.22f, 1f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.RedDanger);
                    if (ImGui.Button(L.T("Delete", "Apagar"), new Vector2(76, 24)))
                    {
                        WorkspacePersistence.DeleteNamedProject(p.SlotId);
                        _savedProjects = WorkspacePersistence.ListSavedProjects();
                    }
                    ImGui.PopStyleColor(2);

                    ImGui.Separator();
                    ImGui.PopID();
                }
            }
        }
        ImGui.EndChild();

        ImGui.Spacing();
        if (ImGui.Button(L.T("Close", "Fechar"), new Vector2(110, 28)))
            ImGui.CloseCurrentPopup();

        ImGui.EndPopup();
    }

    private void DrawPmpOptionsModal()
    {
        var title = L.T("Export .PMP with Penumbra Options###TexFrenzyPmpOptions", "Exportar .PMP com Opções Penumbra###TexFrenzyPmpOptions");
        if (_openPmpOptionsModal)
        {
            ImGui.OpenPopup(title);
            _openPmpOptionsModal = false;
        }

        ImGui.SetNextWindowSize(new Vector2(680, 540), ImGuiCond.Appearing);
        var open = true;
        if (!ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.None))
            return;

        ImGui.TextWrapped(L.T(
            "Build a single .PMP mod pack with selectable Penumbra options (e.g. 'Arms Only', 'Full Body', 'Off'). Capture snapshots from the current canvas or pull from your Saved Projects!",
            "Monte um único mod .PMP com opções selecionáveis no Penumbra (ex.: 'Só Braços', 'Corpo Todo', 'Desligado'). Capture variações do canvas atual ou puxe dos seus Projetos Salvos!"));
        ImGui.Spacing();

        ImGui.SetNextItemWidth(220);
        ImGui.InputText(L.T("Mod Name", "Nome do Mod"), ref _pmpModName, 80);
        ImGui.SameLine(0, 12);
        ImGui.SetNextItemWidth(160);
        ImGui.InputText(L.T("Group Name", "Nome do Grupo"), ref _pmpGroupName, 48);

        ImGui.SetNextItemWidth(220);
        ImGui.InputText(L.T("Author", "Autor"), ref _pmpAuthor, 48);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // Add option actions
        ImGui.BeginDisabled(_pmpBusy);
        ImGui.SetNextItemWidth(240);
        ImGui.InputTextWithHint("##SnapName", L.T("Option label (e.g. Full Tattoos)...", "Nome da opção (ex.: Full Tatuagens)..."), ref _pmpSnapshotName, 64);
        ImGui.SameLine(0, 6);
        if (Theme.PrimaryYellowButton(L.T("+ Capture Current Canvas", "+ Capturar Canvas Atual"), new Vector2(196, 26)))
        {
            var optLabel = string.IsNullOrWhiteSpace(_pmpSnapshotName)
                ? $"Option {_pmpOptions.Count + 1}"
                : _pmpSnapshotName.Trim();
            _pmpBusy = true;
            _pmpModalStatus = L.T("Rendering option...", "Renderizando opção...");
            Task.Run(() =>
            {
                try
                {
                    var (variant, err) = PenumbraExporter.CaptureOptionFromProject(_project, optLabel);
                    if (variant != null)
                    {
                        lock (_pmpOptions) { _pmpOptions.Add(variant); }
                        _pmpModalStatus = L.T($"Captured '{optLabel}' ({variant.ChannelTextures.Count} channel(s)).", $"Capturada '{optLabel}' ({variant.ChannelTextures.Count} canal(is)).");
                    }
                    else
                    {
                        _pmpModalStatus = err;
                    }
                }
                catch (Exception ex) { _pmpModalStatus = $"Error: {ex.Message}"; }
                finally { _pmpBusy = false; }
            });
            _pmpSnapshotName = string.Empty;
        }

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.T("+ Add 'None / Off'", "+ Opção 'Desligado'"), false, new Vector2(150, 26)))
        {
            lock (_pmpOptions)
            {
                _pmpOptions.Add(new PmpOptionVariant
                {
                    Name = L.T("None (Off)", "Nenhum (Desligado)"),
                    IsEmptyToggle = true
                });
            }
            _pmpModalStatus = L.T("Added empty toggle option.", "Adicionada opção vazia (desligado).");
        }

        if (_savedProjects.Count > 0)
        {
            if (Theme.SubtleButton(L.T("+ Add from Saved Project...", "+ Puxar de Projeto Salvo..."), false, new Vector2(210, 24)))
                ImGui.OpenPopup("##PmpAddFromSaved");

            if (ImGui.BeginPopup("##PmpAddFromSaved"))
            {
                foreach (var sp in _savedProjects)
                {
                    if (ImGui.MenuItem($"{sp.DisplayName}  ({sp.TotalLayers} {L.T("layers", "camadas")})"))
                    {
                        var slotId = sp.SlotId;
                        var label = sp.DisplayName;
                        _pmpBusy = true;
                        _pmpModalStatus = L.T($"Rendering '{label}'...", $"Renderizando '{label}'...");
                        Task.Run(() =>
                        {
                            try
                            {
                                var temp = WorkspacePersistence.LoadDetachedProject(slotId, out var loadedName);
                                if (temp == null)
                                {
                                    _pmpModalStatus = L.T("Project has no layers.", "Projeto sem camadas.");
                                    return;
                                }
                                var (variant, err) = PenumbraExporter.CaptureOptionFromProject(temp, string.IsNullOrWhiteSpace(loadedName) ? label : loadedName);
                                if (variant != null)
                                {
                                    lock (_pmpOptions) { _pmpOptions.Add(variant); }
                                    _pmpModalStatus = L.T($"Added '{variant.Name}' ({variant.ChannelTextures.Count} channel(s)).", $"Adicionada '{variant.Name}' ({variant.ChannelTextures.Count} canal(is)).");
                                }
                                else _pmpModalStatus = err;
                            }
                            catch (Exception ex) { _pmpModalStatus = $"Error: {ex.Message}"; }
                            finally { _pmpBusy = false; }
                        });
                    }
                }
                ImGui.EndPopup();
            }
        }
        ImGui.EndDisabled();

        ImGui.Spacing();

        // Options list
        var avail = ImGui.GetContentRegionAvail();
        if (ImGui.BeginChild("##PmpOptionsList", new Vector2(0, MathF.Max(140f, avail.Y - 72f)), true))
        {
            lock (_pmpOptions)
            {
                if (_pmpOptions.Count == 0)
                {
                    ImGui.TextDisabled(L.T("No options added yet. Capture the current canvas or pick from Saved Projects above!", "Nenhuma opção adicionada ainda. Capture o canvas atual ou puxe de Projetos Salvos acima!"));
                }
                else
                {
                    for (var i = 0; i < _pmpOptions.Count; i++)
                    {
                        var opt = _pmpOptions[i];
                        ImGui.PushID(i);

                        ImGui.TextColored(Theme.YellowMain, $"#{i + 1}");
                        ImGui.SameLine(0, 8);

                        var optName = opt.Name;
                        ImGui.SetNextItemWidth(240);
                        if (ImGui.InputText("##OptNm", ref optName, 64))
                            opt.Name = optName;

                        ImGui.SameLine(0, 8);
                        ImGui.TextDisabled(opt.IsEmptyToggle
                            ? L.T("(Empty / Off)", "(Vazio / Desligado)")
                            : $"({opt.ChannelTextures.Count} {L.T("tex", "tex")})");

                        ImGui.SameLine(ImGui.GetContentRegionAvail().X - 96f);
                        if (IconButton(FontAwesomeIcon.ChevronUp, "##oup", new Vector2(24, 24)) && i > 0)
                            (_pmpOptions[i], _pmpOptions[i - 1]) = (_pmpOptions[i - 1], _pmpOptions[i]);
                        ImGui.SameLine(0, 4);
                        if (IconButton(FontAwesomeIcon.ChevronDown, "##odn", new Vector2(24, 24)) && i < _pmpOptions.Count - 1)
                            (_pmpOptions[i], _pmpOptions[i + 1]) = (_pmpOptions[i + 1], _pmpOptions[i]);
                        ImGui.SameLine(0, 4);
                        if (IconButton(FontAwesomeIcon.Trash, "##odel", new Vector2(24, 24), false, new Vector4(0.58f, 0.14f, 0.22f, 1f), Theme.RedDanger))
                        {
                            _pmpOptions.RemoveAt(i);
                            ImGui.PopID();
                            break;
                        }

                        ImGui.Separator();
                        ImGui.PopID();
                    }
                }
            }
        }
        ImGui.EndChild();

        if (!string.IsNullOrEmpty(_pmpModalStatus))
            ImGui.TextColored(Theme.CyanAccent, _pmpModalStatus);

        ImGui.Spacing();
        ImGui.BeginDisabled(_pmpBusy || _pmpOptions.Count == 0);
        if (Theme.PrimaryYellowButton(L.T("Export Multi-Option .PMP...", "Exportar .PMP com Opções..."), new Vector2(230, 28)))
        {
            var snapshotList = _pmpOptions.ToArray();
            var mName = _pmpModName;
            var mAuthor = _pmpAuthor;
            var mGroup = _pmpGroupName;
            var defaultFile = string.IsNullOrWhiteSpace(mName) ? "TexFrenzy_Options.pmp" : $"{mName.Trim().Replace(' ', '_')}.pmp";

            _fileDialogs.SaveFileDialog(
                L.T("Export Multi-Option Penumbra Mod Pack (.pmp)", "Exportar Mod Pack .PMP com Opções"),
                "Penumbra Mod Pack{.pmp}",
                defaultFile,
                ".pmp",
                (ok, path) =>
                {
                    if (!ok || string.IsNullOrWhiteSpace(path)) return;
                    if (!path.EndsWith(".pmp", StringComparison.OrdinalIgnoreCase)) path += ".pmp";
                    Plugin.Config.LastDirectory = Path.GetDirectoryName(path) ?? string.Empty;
                    Plugin.Config.Save();
                    _isExporting = true;
                    Task.Run(() =>
                    {
                        try
                        {
                            var (_, msg) = PenumbraExporter.ExportMultiOptionPmp(path, mName, mAuthor, mGroup, snapshotList);
                            _project.StatusMessage = msg;
                        }
                        catch (Exception ex) { _project.StatusMessage = $"Error: {ex.Message}"; }
                        finally { _isExporting = false; }
                    });
                },
                string.IsNullOrWhiteSpace(Plugin.Config.LastDirectory) ? null : Plugin.Config.LastDirectory);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();

        ImGui.SameLine(0, 8);
        if (Theme.SubtleButton(L.T("Clear List", "Limpar Lista"), false, new Vector2(100, 28)))
        {
            lock (_pmpOptions) { _pmpOptions.Clear(); }
            _pmpModalStatus = string.Empty;
        }

        ImGui.SameLine(0, 8);
        if (ImGui.Button(L.T("Close", "Fechar"), new Vector2(96, 28)))
            ImGui.CloseCurrentPopup();

        ImGui.EndPopup();
    }

    private static bool IconButton(FontAwesomeIcon icon, string id, Vector2 size, bool active = false, Vector4? customBg = null, Vector4? customHover = null)
    {
        var pos = ImGui.GetCursorScreenPos();
        ImGui.PushStyleColor(ImGuiCol.Button, customBg ?? (active ? Theme.PurpleMain : Theme.BgSurface));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, customHover ?? Theme.PurpleBright);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
        var clicked = ImGui.Button($"##{id}", size);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(2);

        ImGui.PushFont(UiBuilder.IconFont);
        var iconStr = icon.ToIconString();
        var iconSz = ImGui.CalcTextSize(iconStr);
        var dl = ImGui.GetWindowDrawList();
        dl.AddText(pos + (size - iconSz) * 0.5f, Theme.ColU32(Theme.TextWhite), iconStr);
        ImGui.PopFont();

        return clicked;
    }

    private static bool IconTextButton(FontAwesomeIcon icon, string label, Vector2 size)
    {
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Button($"##btn_{label}_{icon}", size);
        var dl = ImGui.GetWindowDrawList();

        ImGui.PushFont(UiBuilder.IconFont);
        var iconStr = icon.ToIconString();
        var iconSz = ImGui.CalcTextSize(iconStr);
        ImGui.PopFont();

        var textSz = ImGui.CalcTextSize(label);
        var totalW = iconSz.X + 7f + textSz.X;
        var startX = pos.X + (size.X - totalW) * 0.5f;
        var textCol = Theme.ColU32(Theme.TextWhite);

        ImGui.PushFont(UiBuilder.IconFont);
        dl.AddText(new Vector2(startX, pos.Y + (size.Y - iconSz.Y) * 0.5f), textCol, iconStr);
        ImGui.PopFont();
        dl.AddText(new Vector2(startX + iconSz.X + 7f, pos.Y + (size.Y - textSz.Y) * 0.5f), textCol, label);

        return clicked;
    }

    private void OpenLocalTextureDialog()
    {
        _fileDialogs.OpenFileDialog(
            L.T("Import Texture (.png, .dds, .tex, .tga)", "Importar Textura (.png, .dds, .tex, .tga)"),
            "Textures{.png,.dds,.tex,.tga},PNG{.png},FFXIV TEX{.tex},DDS{.dds},TGA{.tga},All Files{.*}",
            (ok, files) =>
            {
                if (!ok || files == null || files.Count == 0) return;
                foreach (var path in files)
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    Plugin.Config.LastDirectory = Path.GetDirectoryName(path) ?? string.Empty;
                    Plugin.Config.Save();
                    try
                    {
                        var img = TextureLoader.LoadFromFile(path);
                        var layer = new TextureLayer(Path.GetFileNameWithoutExtension(path), img)
                        {
                            SourceDescription = path
                        };
                        _project.AddLayer(layer);
                        _project.StatusMessage = L.T($"Loaded {Path.GetFileName(path)} ({img.Width}x{img.Height})", $"Carregado {Path.GetFileName(path)} ({img.Width}x{img.Height})");
                    }
                    catch (Exception ex)
                    {
                        _project.StatusMessage = $"Error: {ex.Message}";
                        Plugin.Log.Error(ex, "Failed to load local texture.");
                    }
                }
            },
            8,
            string.IsNullOrWhiteSpace(Plugin.Config.LastDirectory) ? null : Plugin.Config.LastDirectory);
    }

    private void ApplyLiveAsync()
    {
        _isExporting = true;
        _project.StatusMessage = L.T("Applying to Penumbra...", "Aplicando no Penumbra...");
        Task.Run(() =>
        {
            try
            {
                var (ok, msg) = PenumbraExporter.ApplyLiveToPenumbra(_project, _penumbra);
                _project.StatusMessage = msg;
                if (!ok) Plugin.Log.Warning(msg);
            }
            catch (Exception ex)
            {
                _project.StatusMessage = $"Error: {ex.Message}";
                Plugin.Log.Error(ex, "ApplyLive failed.");
            }
            finally
            {
                _isExporting = false;
            }
        });
    }

    private void ExportPmpDialog()
    {
        _fileDialogs.SaveFileDialog(
            L.T("Export Penumbra Mod Pack (.pmp)", "Exportar Mod Pack Penumbra (.pmp)"),
            "Penumbra Mod Pack{.pmp}",
            "TexFrenzy_Merged.pmp",
            ".pmp",
            (ok, path) =>
            {
                if (!ok || string.IsNullOrWhiteSpace(path)) return;
                if (!path.EndsWith(".pmp", StringComparison.OrdinalIgnoreCase)) path += ".pmp";
                Plugin.Config.LastDirectory = Path.GetDirectoryName(path) ?? string.Empty;
                Plugin.Config.Save();
                _isExporting = true;
                Task.Run(() =>
                {
                    try
                    {
                        var (_, msg) = PenumbraExporter.ExportPmp(_project, path, Path.GetFileNameWithoutExtension(path));
                        _project.StatusMessage = msg;
                    }
                    catch (Exception ex) { _project.StatusMessage = $"Error: {ex.Message}"; }
                    finally { _isExporting = false; }
                });
            },
            string.IsNullOrWhiteSpace(Plugin.Config.LastDirectory) ? null : Plugin.Config.LastDirectory);
    }

    private void ExportImageDialog(string ext)
    {
        _fileDialogs.SaveFileDialog(
            L.T($"Export as .{ext.ToUpperInvariant()}", $"Exportar como .{ext.ToUpperInvariant()}"),
            $"{ext.ToUpperInvariant()} File{{.{ext}}}",
            $"TexFrenzy_{_project.ActiveChannel}.{ext}",
            $".{ext}",
            (ok, path) =>
            {
                if (!ok || string.IsNullOrWhiteSpace(path)) return;
                if (!path.EndsWith($".{ext}", StringComparison.OrdinalIgnoreCase)) path += $".{ext}";
                Plugin.Config.LastDirectory = Path.GetDirectoryName(path) ?? string.Empty;
                Plugin.Config.Save();
                _isExporting = true;
                Task.Run(() =>
                {
                    try
                    {
                        var img = _project.RenderFullResolution(_project.ActiveDoc);
                        var bytes = ext switch
                        {
                            "tex" => TexCodec.EncodeBc3(img),
                            "dds" => DdsCodec.EncodeBgra(img),
                            _     => PngCodec.Encode(img)
                        };
                        File.WriteAllBytes(path, bytes);
                        _project.StatusMessage = L.T($"Exported {Path.GetFileName(path)} ({img.Width}x{img.Height})!", $"Exportado {Path.GetFileName(path)} ({img.Width}x{img.Height})!");
                    }
                    catch (Exception ex) { _project.StatusMessage = $"Error: {ex.Message}"; }
                    finally { _isExporting = false; }
                });
            },
            string.IsNullOrWhiteSpace(Plugin.Config.LastDirectory) ? null : Plugin.Config.LastDirectory);
    }

    private static void DrawCheckerboard(ImDrawListPtr dl, Vector2 min, Vector2 max, float cell)
    {
        var c1 = Theme.ColU32(new Vector4(0.14f, 0.09f, 0.22f, 1f));
        var c2 = Theme.ColU32(new Vector4(0.09f, 0.05f, 0.15f, 1f));
        dl.AddRectFilled(min, max, c2);
        var cols = (int)MathF.Ceiling((max.X - min.X) / cell);
        var rows = (int)MathF.Ceiling((max.Y - min.Y) / cell);
        for (var y = 0; y < rows; y++)
        for (var x = (y & 1); x < cols; x += 2)
        {
            var p0 = new Vector2(min.X + x * cell, min.Y + y * cell);
            var p1 = new Vector2(MathF.Min(max.X, p0.X + cell), MathF.Min(max.Y, p0.Y + cell));
            dl.AddRectFilled(p0, p1, c1);
        }
    }

    private static void DrawSupportSplitPill(string id, Vector2 size, string tooltipText, Action onPatreon, Action onKofi)
    {
        var pos = ImGui.GetCursorScreenPos();
        var halfH = MathF.Floor(size.Y * 0.5f);
        var botH = size.Y - halfH;
        var dl = ImGui.GetWindowDrawList();
        var rounding = MathF.Min(7f, halfH * 0.55f);

        ImGui.BeginGroup();
        var patreonClicked = ImGui.InvisibleButton($"##{id}_patreon", new Vector2(size.X, halfH));
        var patreonHovered = ImGui.IsItemHovered();
        var patreonActive = ImGui.IsItemActive();

        ImGui.SetCursorScreenPos(new Vector2(pos.X, pos.Y + halfH));
        var kofiClicked = ImGui.InvisibleButton($"##{id}_kofi", new Vector2(size.X, botH));
        var kofiHovered = ImGui.IsItemHovered();
        var kofiActive = ImGui.IsItemActive();
        ImGui.EndGroup();

        var patreonCol = patreonActive
            ? ImGui.GetColorU32(new Vector4(0.38f, 0.16f, 0.78f, 1f))
            : patreonHovered
                ? ImGui.GetColorU32(new Vector4(0.58f, 0.33f, 1.00f, 1f))
                : ImGui.GetColorU32(new Vector4(0.49f, 0.23f, 0.93f, 1f));

        var kofiCol = kofiActive
            ? ImGui.GetColorU32(new Vector4(0.84f, 0.70f, 0.04f, 1f))
            : kofiHovered
                ? ImGui.GetColorU32(new Vector4(1.00f, 0.90f, 0.30f, 1f))
                : ImGui.GetColorU32(new Vector4(0.96f, 0.82f, 0.09f, 1f));

        dl.AddRectFilled(pos, new Vector2(pos.X + size.X, pos.Y + halfH), patreonCol, rounding, ImDrawFlags.RoundCornersTop);
        dl.AddRectFilled(new Vector2(pos.X, pos.Y + halfH), new Vector2(pos.X + size.X, pos.Y + size.Y), kofiCol, rounding, ImDrawFlags.RoundCornersBottom);
        dl.AddLine(new Vector2(pos.X, pos.Y + halfH), new Vector2(pos.X + size.X, pos.Y + halfH), ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.22f)), 1f);

        var font = ImGui.GetFont();
        var fontSize = ImGui.GetFontSize() * 0.82f;
        var white = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f));
        var scaleRatio = fontSize / ImGui.GetFontSize();

        var pSize = ImGui.CalcTextSize("Patreon") * scaleRatio;
        dl.AddText(font, fontSize, new Vector2(pos.X + (size.X - pSize.X) * 0.5f, pos.Y + (halfH - pSize.Y) * 0.5f), white, "Patreon");

        var kSize = ImGui.CalcTextSize("Ko-Fi") * scaleRatio;
        var darkText = ImGui.GetColorU32(new Vector4(0.09f, 0.04f, 0.15f, 1f));
        dl.AddText(font, fontSize, new Vector2(pos.X + (size.X - kSize.X) * 0.5f, pos.Y + halfH + (botH - kSize.Y) * 0.5f), darkText, "Ko-Fi");

        if (patreonHovered || kofiHovered)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12f, 8f));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 6f);
            ImGui.PushStyleColor(ImGuiCol.PopupBg, new Vector4(0.08f, 0.08f, 0.11f, 0.96f));
            ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(1f, 1f, 1f, 0.16f));
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(tooltipText);
            ImGui.EndTooltip();
            ImGui.PopStyleColor(2);
            ImGui.PopStyleVar(2);
        }

        if (patreonClicked) onPatreon();
        if (kofiClicked) onKofi();
    }

    public void Dispose() { }
}
