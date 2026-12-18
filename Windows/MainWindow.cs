using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using TexFrenzy.Engine;
using TexFrenzy.Imaging;
using TexFrenzy.Penumbra;

namespace TexFrenzy.Windows;

/// <summary>
/// Main TexFrenzy In-Game Texture Studio window (3-pane Photoshop-like layout).
/// </summary>
public sealed class MainWindow : Window, IDisposable
{
    private readonly ProjectManager _project;
    private readonly PenumbraBridge _penumbra;
    private readonly FileDialogManager _fileDialogs = new();
    private readonly ModBrowserPopup _modBrowser;
    private readonly TutorialPopup _tutorial = new();

    private EditorTool _tool = EditorTool.PanZoom;
    private float _zoom = 1.0f;
    private Vector2 _pan = Vector2.Zero;
    private float _brushRadius = 0.035f;
    private float _brushHardness = 0.65f;
    private bool _isPainting;
    private bool _isExporting;
    private bool _showSettings;

    private static readonly string[] BlendLabelsEn = ["Normal", "Multiply (Dark Ink)", "Darken", "Overlay", "Screen (Light Glow)", "Soft Light", "Add", "Normal Map (RNM)"];
    private static readonly string[] BlendLabelsPt = ["Normal", "Multiplicar (Tinta Escura)", "Escurecer", "Sobrepor (Overlay)", "Tela (Brilho Claro)", "Luz Suave", "Adicionar", "Normal Map (Relevo RNM)"];

    private static readonly string[] BgModeLabelsEn =
    [
        "None (Keep Original Alpha)",
        "Base Skin Diff (Compare w/ Layer 1)",
        "Chroma Key (Pick Color)",
        "Dark Ink (Remove Light BG)",
        "Light Glow (Remove Dark BG)",
        "Tattoo Skin-Divide (Smooth / Best for Au Ra!)"
    ];
    private static readonly string[] BgModeLabelsPt =
    [
        "Nenhum (Manter Alpha Original)",
        "Subtração Pele Base (Compara c/ Camada 1)",
        "Remover Cor (Conta-gotas)",
        "Tinta Escura (Tira Fundo Claro)",
        "Brilho Claro (Tira Fundo Escuro)",
        "Tatuagem c/ Fundo de Pele (Suave / Melhor p/ Au Ra!)"
    ];

    private static readonly string[] ScaleModeLabelsEn =
    [
        "Auto (Any Scale Color — Raen / Xaela / Mods!)",
        "Dark Scales (Xaela)",
        "Light / White Scales (Raen)",
        "Custom Scale Color"
    ];
    private static readonly string[] ScaleModeLabelsPt =
    [
        "Auto (Qualquer Cor — Raen / Xaela / Mods!)",
        "Escamas Escuras (Xaela)",
        "Escamas Claras / Brancas (Raen)",
        "Cor Específica da Escama"
    ];

    public MainWindow(ProjectManager project, PenumbraBridge penumbra)
        : base("TexFrenzy — In-Game Texture Studio###TexFrenzyMain", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        _project = project;
        _penumbra = penumbra;
        _modBrowser = new ModBrowserPopup(penumbra, project, _fileDialogs);

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(1040, 660),
            MaximumSize = new Vector2(3840, 2160)
        };
        Size = new Vector2(1260, 780);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void PreDraw()
    {
        _project.Update();
    }

    public override void Draw()
    {
        var pushedColors = Theme.PushTheme();
        var pushedVars = Theme.PushStyleVars();

        try
        {
            DrawTopBar();
            ImGui.Spacing();
            DrawActionBar();
            ImGui.Separator();

            var avail = ImGui.GetContentRegionAvail();
            var contentH = MathF.Max(300f, avail.Y - 26f);

            // LEFT PANE: Tools + Quick Add + Brush / Settings
            if (ImGui.BeginChild("##LeftTools", new Vector2(226, contentH), true))
                DrawLeftToolbar();
            ImGui.EndChild();

            ImGui.SameLine();

            // CENTER PANE: Interactive Canvas
            var rightW = 330f;
            var centerW = MathF.Max(320f, avail.X - 226f - rightW - 16f);
            if (ImGui.BeginChild("##CenterCanvas", new Vector2(centerW, contentH), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                DrawCanvasPane();
            ImGui.EndChild();

            ImGui.SameLine();

            // RIGHT PANE: Layers + Auto Background Extractor + Properties
            if (ImGui.BeginChild("##RightInspector", new Vector2(0, contentH), true))
                DrawRightInspector();
            ImGui.EndChild();

            // Bottom status bar
            DrawStatusBar();

            // Mod Browser + Tutorial + Dalamud in-game File Dialog
            _modBrowser.Draw();
            _tutorial.Draw();
            _fileDialogs.Draw();
        }
        finally
        {
            ImGui.PopStyleVar(pushedVars);
            ImGui.PopStyleColor(pushedColors);
        }
    }

    private void DrawTopBar()
    {
        // PetFrenzy-inspired header bar
        ImGui.TextColored(Theme.TextWhite, "TEX");
        ImGui.SameLine(0, 0);
        ImGui.TextColored(Theme.YellowMain, "FRENZY");
        ImGui.SameLine();
        ImGui.TextDisabled("v1.0.0  •  In-Game Texture Studio");

        var rightW = 285f;
        var targetX = ImGui.GetWindowWidth() - rightW - 14f;
        if (targetX > ImGui.GetCursorPosX()) ImGui.SameLine(targetX);
        else ImGui.SameLine();

        // PetFrenzy coral-pink Support Me button
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.SupportPink);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.SupportHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.SupportPink);
        if (ImGui.Button(L.T("♥ Support Me", "♥ Apoiar"), new Vector2(118, 26)))
            TutorialPopup.OpenUrl("https://ko-fi.com/n0way02");
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Support on Ko-fi\nhttps://ko-fi.com/n0way02");

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.T("? Guide", "? Guia"), false, new Vector2(78, 26)))
            _tutorial.Open();

        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton(L.IsPt ? "EN / PT" : "EN / PT", false, new Vector2(68, 26)))
        {
            Plugin.Config.Language = L.IsPt ? "en" : "pt";
            Plugin.Config.Save();
        }
    }

    private void DrawActionBar()
    {
        // Channel Switcher (Diffuse / Normal / Multi)
        DrawChannelTab(TextureChannel.Diffuse, L.T("Diffuse", "Diffuse"), _project.Diffuse.Layers.Count);
        ImGui.SameLine(0, 5);
        DrawChannelTab(TextureChannel.Normal, L.T("Normal", "Normal"), _project.Normal.Layers.Count);
        ImGui.SameLine(0, 5);
        DrawChannelTab(TextureChannel.Multi, L.T("Multi", "Multi"), _project.Multi.Layers.Count);

        // Right-aligned live actions
        var rightBlockW = 548f;
        var targetX = ImGui.GetWindowWidth() - rightBlockW - 14f;
        if (targetX > ImGui.GetCursorPosX()) ImGui.SameLine(targetX);
        else ImGui.SameLine();

        ImGui.BeginDisabled(_isExporting);
        if (Theme.PrimaryYellowButton(
            _isExporting
                ? L.T("Applying...", "Aplicando...")
                : L.T("Apply to Character", "Aplicar no Personagem"),
            new Vector2(182, 28)))
        {
            ApplyLiveAsync();
        }
        ImGui.EndDisabled();

        ImGui.SameLine(0, 5);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.55f, 0.14f, 0.22f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.RedDanger);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.75f, 0.12f, 0.18f, 1f));
        if (ImGui.Button(L.T("Revert", "Tirar"), new Vector2(68, 28)))
        {
            var (_, msg) = PenumbraExporter.RevertFromPenumbra(_penumbra);
            _project.StatusMessage = msg;
        }
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(L.T("Disable 'TexFrenzy Output' in Penumbra and restore your character", "Desativa o 'TexFrenzy Output' no Penumbra e restaura seu personagem"));

        ImGui.SameLine(0, 5);
        if (Theme.SubtleButton(L.T("Export", "Exportar"), false, new Vector2(82, 28)))
            ImGui.OpenPopup("##ExportMenu");

        if (ImGui.BeginPopup("##ExportMenu"))
        {
            if (ImGui.MenuItem(L.T("Penumbra Mod Pack (.pmp)", "Mod Pack Penumbra (.pmp)")))
                ExportPmpDialog();
            if (ImGui.MenuItem(L.T("Active Channel (.png)", "Canal Atual (.png)")))
                ExportImageDialog("png");
            if (ImGui.MenuItem(L.T("Active Channel (.tex)", "Canal Atual (.tex)")))
                ExportImageDialog("tex");
            if (ImGui.MenuItem(L.T("Active Channel (.dds)", "Canal Atual (.dds)")))
                ExportImageDialog("dds");
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 5);
        if (Theme.SubtleButton(L.T("New", "Novo"), false, new Vector2(54, 28)))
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
        if (Theme.SubtleButton(_showSettings ? L.T("Settings*", "Config*") : L.T("Settings", "Config"), _showSettings, new Vector2(74, 28)))
            _showSettings = !_showSettings;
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

    private void DrawLeftToolbar()
    {
        if (_showSettings)
        {
            DrawSettingsPanel();
            return;
        }

        ImGui.TextColored(Theme.YellowMain, L.T("IMPORT", "IMPORTAR"));
        ImGui.Spacing();

        if (Theme.PrimaryYellowButton(L.T("+ Penumbra / .PMP", "+ Penumbra / .PMP"), new Vector2(-1, 30)))
            _modBrowser.Open(0);

        if (ImGui.Button(L.T("+ Image File", "+ Arquivo de Imagem"), new Vector2(-1, 28)))
            OpenLocalTextureDialog();

        if (Theme.SubtleButton(L.T("+ Active / Vanilla Skin", "+ Pele Ativa / Vanilla"), false, new Vector2(-1, 26)))
            _modBrowser.Open(2);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextColored(Theme.YellowMain, L.T("TOOLS", "FERRAMENTAS"));
        ImGui.Spacing();

        DrawToolBtn(EditorTool.PanZoom,     L.T("Pan / Zoom", "Mover Tela / Zoom"));
        DrawToolBtn(EditorTool.MoveLayer,   L.T("Move Layer", "Mover Camada"));
        DrawToolBtn(EditorTool.EraseMask,   L.T("Mask Eraser", "Borracha"));
        DrawToolBtn(EditorTool.RestoreMask, L.T("Mask Restore", "Restaurar"));
        DrawToolBtn(EditorTool.Eyedropper,  L.T("Pick BG Color", "Conta-gotas"));

        if (_tool is EditorTool.EraseMask or EditorTool.RestoreMask)
        {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.TextColored(Theme.CyanAccent, L.T("BRUSH", "PINCEL"));
            var sizePct = _brushRadius * 100f;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##BrushSz", ref sizePct, 0.5f, 20f, L.T("Size: %.1f%%", "Tam: %.1f%%")))
                _brushRadius = sizePct / 100f;

            ImGui.SetNextItemWidth(-1);
            ImGui.SliderFloat("##BrushHd", ref _brushHardness, 0.05f, 0.99f, L.T("Hardness: %.2f", "Dureza: %.2f"));

            var sel = _project.ActiveDoc.SelectedLayer;
            if (sel != null)
            {
                ImGui.BeginDisabled(!_project.CanUndo);
                if (Theme.SubtleButton(L.T("Undo Stroke", "Desfazer Traço"), false, new Vector2(-1, 24)))
                    _project.UndoMask();
                ImGui.EndDisabled();

                if (Theme.SubtleButton(L.T("Reset Mask", "Limpar Máscara"), false, new Vector2(100, 24)))
                {
                    sel.ResetMask();
                    _project.MarkDirty();
                }
                ImGui.SameLine();
                if (Theme.SubtleButton(L.T("Invert", "Inverter"), false, new Vector2(-1, 24)))
                {
                    sel.InvertMask();
                    _project.MarkDirty();
                }
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (Theme.SubtleButton(L.T("Open Step-by-Step Guide", "Abrir Guia Passo a Passo"), false, new Vector2(-1, 28)))
            _tutorial.Open();
    }

    private void DrawToolBtn(EditorTool tool, string label)
    {
        if (Theme.SubtleButton(label, _tool == tool, new Vector2(-1, 26)))
            _tool = tool;
    }

    private void DrawSettingsPanel()
    {
        ImGui.TextColored(Theme.YellowMain, L.T("SETTINGS", "CONFIGURAÇÕES"));
        ImGui.Spacing();

        var outName = Plugin.Config.OutputModName;
        ImGui.TextUnformatted(L.T("Penumbra Output Mod:", "Mod de Saída Penumbra:"));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText("##OutMod", ref outName, 128))
        {
            Plugin.Config.OutputModName = outName;
            Plugin.Config.Save();
        }

        var prio = Plugin.Config.OutputModPriority;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderInt("##OutPrio", ref prio, 0, 500, L.T("Priority: %d", "Prioridade: %d")))
        {
            Plugin.Config.OutputModPriority = prio;
            Plugin.Config.Save();
        }

        var autoRedraw = Plugin.Config.AutoRedrawOnApply;
        if (ImGui.Checkbox(L.T("Auto Redraw Player", "Redraw Automático"), ref autoRedraw))
        {
            Plugin.Config.AutoRedrawOnApply = autoRedraw;
            Plugin.Config.Save();
        }

        var checker = Plugin.Config.ShowCheckerboard;
        if (ImGui.Checkbox(L.T("Show Checkerboard", "Mostrar Grade Alpha"), ref checker))
        {
            Plugin.Config.ShowCheckerboard = checker;
            Plugin.Config.Save();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(L.T("Preview Resolution:", "Resolução Preview:"));
        int[] prevOpts = [512, 1024, 2048];
        foreach (var r in prevOpts)
        {
            if (Theme.SubtleButton($"{r}px##prev", Plugin.Config.PreviewResolution == r, new Vector2(60, 24)))
            {
                Plugin.Config.PreviewResolution = r;
                Plugin.Config.Save();
                _project.MarkDirty();
            }
            if (r != 2048) ImGui.SameLine(0, 4);
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(L.T("Export Resolution:", "Resolução Exportação:"));
        int[] expOpts = [1024, 2048, 4096];
        foreach (var r in expOpts)
        {
            if (Theme.SubtleButton($"{r}px##exp", Plugin.Config.ExportResolution == r, new Vector2(60, 24)))
            {
                Plugin.Config.ExportResolution = r;
                Plugin.Config.Save();
            }
            if (r != 4096) ImGui.SameLine(0, 4);
        }

        ImGui.Spacing();
        var manualDir = Plugin.Config.ManualPenumbraDir;
        ImGui.TextUnformatted(L.T("Manual Penumbra Dir:", "Pasta Penumbra (Opcional):"));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText("##ManDir", ref manualDir, 256))
        {
            Plugin.Config.ManualPenumbraDir = manualDir;
            Plugin.Config.Save();
        }

        ImGui.Spacing();
        if (ImGui.Button(L.T("Back to Tools", "Voltar às Ferramentas"), new Vector2(-1, 28)))
            _showSettings = false;
    }

    private void DrawCanvasPane()
    {
        var doc = _project.ActiveDoc;
        var avail = ImGui.GetContentRegionAvail();
        var canvasH = MathF.Max(220f, avail.Y - 62f);

        var origin = ImGui.GetCursorScreenPos();
        var canvasSize = new Vector2(avail.X, canvasH);

        // Invisible interactive button covering the canvas viewport
        ImGui.InvisibleButton("##CanvasViewport", canvasSize,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        var io = ImGui.GetIO();

        // Zoom with mouse wheel
        if (hovered && MathF.Abs(io.MouseWheel) > 0.01f)
        {
            _zoom = Math.Clamp(_zoom * (io.MouseWheel > 0 ? 1.15f : 0.87f), 0.25f, 6.0f);
        }

        // Compute texture draw rect centered in viewport
        var baseSide = MathF.Min(canvasSize.X, canvasSize.Y) - 20f;
        var drawSide = baseSide * _zoom;
        var center = origin + canvasSize * 0.5f + _pan;
        var texMin = center - new Vector2(drawSide * 0.5f);
        var texMax = center + new Vector2(drawSide * 0.5f);

        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(origin, origin + canvasSize, true);

        // Canvas dark backdrop
        dl.AddRectFilled(origin, origin + canvasSize, Theme.ColU32(new Vector4(0.035f, 0.015f, 0.07f, 1f)), 6f);

        // Checkerboard behind texture
        if (Plugin.Config.ShowCheckerboard)
            DrawCheckerboard(dl, texMin, texMax, 16f);

        if (_project.PreviewWrap != null)
        {
            dl.AddImage(_project.PreviewWrap.Handle, texMin, texMax);
        }
        else
        {
            var hint = L.T("Drop or add a texture on the left to start!", "Adicione uma textura à esquerda para começar!");
            var ts = ImGui.CalcTextSize(hint);
            dl.AddText(origin + (canvasSize - ts) * 0.5f, Theme.ColU32(Theme.TextMuted), hint);
        }

        // Texture border
        dl.AddRect(texMin, texMax, Theme.ColU32(Theme.BorderSoft), 0f, ImDrawFlags.None, 1.5f);

        // Mouse interactions on canvas
        var mousePos = io.MousePos;
        var uv = new Vector2((mousePos.X - texMin.X) / MathF.Max(1f, drawSide), (mousePos.Y - texMin.Y) / MathF.Max(1f, drawSide));
        var inTex = uv.X >= 0f && uv.X <= 1f && uv.Y >= 0f && uv.Y <= 1f;

        // Middle or Right drag always pans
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
                    sel.OffsetX += io.MouseDelta.X / MathF.Max(1f, drawSide);
                    sel.OffsetY += io.MouseDelta.Y / MathF.Max(1f, drawSide);
                    _project.MarkDirty();
                    break;
                case EditorTool.EraseMask or EditorTool.RestoreMask when sel != null && !sel.Locked && inTex:
                    if (!_isPainting)
                    {
                        _project.PushMaskUndo(sel);
                        _isPainting = true;
                    }
                    _project.PaintMaskAt(sel, uv.X, uv.Y, _brushRadius, _brushHardness, _tool == EditorTool.EraseMask);
                    break;
                case EditorTool.Eyedropper when sel != null && inTex:
                    var sampled = _project.SampleColorAt(sel, uv.X, uv.Y);
                    if (sampled.HasValue)
                    {
                        sel.KeyColor = sampled.Value;
                        if (sel.BgRemoval == BgRemovalMode.None)
                            sel.BgRemoval = BgRemovalMode.ChromaKey;
                        _project.MarkDirty();
                    }
                    break;
            }
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            _isPainting = false;

        // Brush cursor ring preview
        if (hovered && _tool is EditorTool.EraseMask or EditorTool.RestoreMask)
        {
            var rScreen = _brushRadius * drawSide;
            var ringCol = _tool == EditorTool.EraseMask ? Theme.RedDanger : Theme.GreenAccent;
            dl.AddCircle(mousePos, rScreen, Theme.ColU32(ringCol), 32, 1.8f);
        }

        dl.PopClipRect();

        // Bottom canvas toolbar: Zoom + Body Target Preset + Target Game Path
        ImGui.Spacing();
        if (Theme.SubtleButton("100%", false, new Vector2(48, 24)))
        {
            _zoom = 1f;
            _pan = Vector2.Zero;
        }
        ImGui.SameLine();
        ImGui.TextDisabled($"{(int)(_zoom * 100)}%");
        ImGui.SameLine(0, 10);

        if (Theme.SubtleButton(L.T("Body Preset...", "Escolher Corpo..."), false, new Vector2(130, 24)))
            ImGui.OpenPopup("##BodyPresetPopup");

        if (ImGui.BeginPopup("##BodyPresetPopup"))
        {
            ImGui.TextColored(Theme.YellowMain, L.T("Select Target Body (sets Diffuse + Normal + Multi paths)", "Escolha o Corpo Alvo (preenche Diffuse + Normal + Multi)"));
            ImGui.Separator();
            foreach (var preset in PenumbraModScanner.VanillaPresets)
            {
                if (ImGui.MenuItem(preset.Label))
                {
                    _project.Diffuse.TargetGamePath = preset.DiffusePath;
                    _project.Normal.TargetGamePath  = preset.NormalPath;
                    _project.Multi.TargetGamePath   = preset.MultiPath;
                    _project.StatusMessage = L.T($"Target set to: {preset.Label}", $"Corpo alvo definido: {preset.Label}");
                }
            }
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 8);
        var gamePath = doc.TargetGamePath;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##TargetGamePath", L.T("Target game path (auto-defaults to Bibo+ if empty)", "Caminho no jogo (usa Bibo+ auto se vazio)"), ref gamePath, 256))
            doc.TargetGamePath = gamePath;
    }

    private void DrawRightInspector()
    {
        var doc = _project.ActiveDoc;

        // ── 1. LAYERS LIST ──
        ImGui.TextColored(Theme.YellowMain, L.T("LAYERS", "CAMADAS"));
        ImGui.SameLine();
        ImGui.TextDisabled($"({doc.Layers.Count})");

        if (ImGui.BeginChild("##LayersList", new Vector2(-1, 175), true))
        {
            if (doc.Layers.Count == 0)
            {
                ImGui.TextDisabled(L.T("No layers yet.", "Nenhuma camada ainda."));
            }
            else
            {
                // Draw top-most layer first (Photoshop order)
                for (var i = doc.Layers.Count - 1; i >= 0; i--)
                {
                    var layer = doc.Layers[i];
                    var isSel = doc.SelectedLayer?.Id == layer.Id;
                    ImGui.PushID(layer.Id.ToString());

                    var vis = layer.Visible;
                    if (ImGui.Checkbox("##vis", ref vis))
                    {
                        layer.Visible = vis;
                        _project.MarkDirty();
                    }
                    ImGui.SameLine();

                    var label = layer.BgRemoval != BgRemovalMode.None ? $"{layer.Name} [Cut]" : layer.Name;
                    if (ImGui.Selectable(label, isSel, ImGuiSelectableFlags.AllowDoubleClick, new Vector2(ImGui.GetContentRegionAvail().X - 96, 22)))
                        doc.SelectedLayerId = layer.Id;

                    ImGui.SameLine();
                    if (Theme.SubtleButton("^", false, new Vector2(22, 22)) && i < doc.Layers.Count - 1)
                    {
                        (doc.Layers[i], doc.Layers[i + 1]) = (doc.Layers[i + 1], doc.Layers[i]);
                        _project.MarkDirty();
                    }
                    ImGui.SameLine(0, 2);
                    if (Theme.SubtleButton("v", false, new Vector2(22, 22)) && i > 0)
                    {
                        (doc.Layers[i], doc.Layers[i - 1]) = (doc.Layers[i - 1], doc.Layers[i]);
                        _project.MarkDirty();
                    }
                    ImGui.SameLine(0, 2);
                    if (Theme.SubtleButton("+", false, new Vector2(22, 22)))
                    {
                        var dup = layer.Duplicate();
                        doc.Layers.Insert(i + 1, dup);
                        doc.SelectedLayerId = dup.Id;
                        _project.MarkDirty();
                    }
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Duplicate", "Duplicar"));
                    ImGui.SameLine(0, 2);
                    ImGui.PushStyleColor(ImGuiCol.Button, Theme.RedDanger);
                    if (ImGui.Button("X", new Vector2(22, 22)))
                    {
                        doc.Layers.RemoveAt(i);
                        _project.MarkDirty();
                    }
                    ImGui.PopStyleColor();

                    ImGui.PopID();
                }
            }
        }
        ImGui.EndChild();

        var sel = doc.SelectedLayer;
        if (sel == null) return;

        ImGui.Spacing();

        // ── 2. BLEND & OPACITY ──
        var blendIdx = (int)sel.BlendMode;
        var blendLabels = L.IsPt ? BlendLabelsPt : BlendLabelsEn;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.Combo("##Blend", ref blendIdx, blendLabels, blendLabels.Length))
        {
            sel.BlendMode = (BlendMode)blendIdx;
            _project.MarkDirty();
        }

        var op = sel.Opacity * 100f;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##Opacity", ref op, 0f, 100f, L.T("Opacity: %.0f%%", "Opacidade: %.0f%%")))
        {
            sel.Opacity = op / 100f;
            _project.MarkDirty();
        }

        ImGui.Spacing();

        // ── 3. BACKGROUND REMOVAL / TATTOO EXTRACTOR (STAR FEATURE!) ──
        if (ImGui.CollapsingHeader(L.T("Background Extractor (Tattoos & Scales)", "Extrator de Fundo (Tatuagens / Escamas)"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            var bgIdx = (int)sel.BgRemoval;
            var bgLabels = L.IsPt ? BgModeLabelsPt : BgModeLabelsEn;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##BgMode", ref bgIdx, bgLabels, bgLabels.Length))
            {
                sel.BgRemoval = (BgRemovalMode)bgIdx;
                _project.MarkDirty();
            }

            if (sel.BgRemoval != BgRemovalMode.None)
            {
                if (sel.BgRemoval == BgRemovalMode.ChromaKey || sel.BgRemoval == BgRemovalMode.SkinDivideMultiply)
                {
                    var col = sel.KeyColor;
                    ImGui.SetNextItemWidth(135);
                    if (ImGui.ColorEdit3("##KeyCol", ref col))
                    {
                        sel.KeyColor = col;
                        _project.MarkDirty();
                    }
                    ImGui.SameLine(0, 4);
                    if (Theme.SubtleButton(L.T("Pick", "Pegar"), _tool == EditorTool.Eyedropper, new Vector2(54, 24)))
                        _tool = EditorTool.Eyedropper;
                    ImGui.SameLine(0, 4);
                    if (Theme.SubtleButton("Auto", false, new Vector2(-1, 24)))
                    {
                        sel.KeyColor = BackgroundRemover.EstimateDominantSkinColor(sel.SourceImage);
                        _project.MarkDirty();
                    }
                    if (ImGui.IsItemHovered())
                        ImGui.SetTooltip(L.T("Auto-detect dominant skin color from this layer", "Detectar automaticamente a cor de pele desta camada"));
                }

                var tol = sel.Tolerance;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.SliderFloat("##Tol", ref tol, 0.01f, 0.75f, L.T("Tolerance: %.2f", "Tolerância: %.2f")))
                {
                    sel.Tolerance = tol;
                    _project.MarkDirty();
                }

                var fth = sel.Feather;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.SliderFloat("##Fth", ref fth, 0.005f, 0.40f, L.T("Edge Softness: %.2f", "Suavização Borda: %.2f")))
                {
                    sel.Feather = fth;
                    _project.MarkDirty();
                }

                if (sel.BgRemoval != BgRemovalMode.SkinDivideMultiply)
                {
                    var keepInk = sel.PreserveDarkInk;
                    if (ImGui.Checkbox(L.T("Protect Dark Ink", "Proteger Tinta Escura"), ref keepInk))
                    {
                        sel.PreserveDarkInk = keepInk;
                        _project.MarkDirty();
                    }
                    ImGui.SameLine();
                    var inv = sel.InvertRemoval;
                    if (ImGui.Checkbox(L.T("Invert", "Inverter"), ref inv))
                    {
                        sel.InvertRemoval = inv;
                        _project.MarkDirty();
                    }
                }
            }

            // Au Ra Scale Protection (Auto any color, Dark Xaela, Light Raen, or Custom color!)
            var protScales = sel.ProtectUnderlyingScales;
            if (ImGui.Checkbox(L.T("Protect Underlying Scales (Au Ra)", "Proteger Escamas Abaixo (Au Ra)"), ref protScales))
            {
                sel.ProtectUnderlyingScales = protScales;
                _project.MarkDirty();
            }
            if (sel.ProtectUnderlyingScales)
            {
                var smIdx = (int)sel.ScaleProtectMode;
                var smLabels = L.IsPt ? ScaleModeLabelsPt : ScaleModeLabelsEn;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.Combo("##ScaleMode", ref smIdx, smLabels, smLabels.Length))
                {
                    sel.ScaleProtectMode = (ScaleProtectMode)smIdx;
                    _project.MarkDirty();
                }

                if (sel.ScaleProtectMode == ScaleProtectMode.CustomColor)
                {
                    var scCol = sel.ScaleProtectColor;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.ColorEdit3("##ScaleCol", ref scCol))
                    {
                        sel.ScaleProtectColor = scCol;
                        _project.MarkDirty();
                    }
                }

                var st = sel.ScaleProtectThreshold;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.SliderFloat("##ScaleThr", ref st, 0.04f, 0.65f, L.T("Scale Sensitivity: %.2f", "Sensibilidade Escamas: %.2f")))
                {
                    sel.ScaleProtectThreshold = st;
                    _project.MarkDirty();
                }
            }
        }

        // ── 4. TRANSFORM ──
        if (ImGui.CollapsingHeader(L.T("Transform (Move / Scale / Rotate)", "Transformar (Mover / Escala / Girar)")))
        {
            var ox = sel.OffsetX;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Ox", ref ox, -0.5f, 0.5f, "Offset X: %.3f")) { sel.OffsetX = ox; _project.MarkDirty(); }

            var oy = sel.OffsetY;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Oy", ref oy, -0.5f, 0.5f, "Offset Y: %.3f")) { sel.OffsetY = oy; _project.MarkDirty(); }

            var sc = sel.Scale;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Sc", ref sc, 0.05f, 3.0f, L.T("Scale: %.2fx", "Escala: %.2fx"))) { sel.Scale = sc; _project.MarkDirty(); }

            var rot = sel.RotationDeg;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Rot", ref rot, -180f, 180f, L.T("Rotate: %.1f°", "Girar: %.1f°"))) { sel.RotationDeg = rot; _project.MarkDirty(); }

            var fh = sel.FlipH;
            if (ImGui.Checkbox(L.T("Flip H", "Espelhar H"), ref fh)) { sel.FlipH = fh; _project.MarkDirty(); }
            ImGui.SameLine();
            var fv = sel.FlipV;
            if (ImGui.Checkbox(L.T("Flip V", "Espelhar V"), ref fv)) { sel.FlipV = fv; _project.MarkDirty(); }
            ImGui.SameLine();
            if (Theme.SubtleButton(L.T("Reset", "Resetar"), false, new Vector2(-1, 22))) { sel.ResetTransform(); _project.MarkDirty(); }
        }

        // ── 5. COLOR ADJUSTMENTS ──
        if (ImGui.CollapsingHeader(L.T("Color & Tint", "Cor & Tonalidade")))
        {
            var hue = sel.HueShift;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Hue", ref hue, -180f, 180f, L.T("Hue: %.0f°", "Matiz: %.0f°"))) { sel.HueShift = hue; _project.MarkDirty(); }

            var sat = sel.Saturation;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Sat", ref sat, -1f, 1f, L.T("Saturation: %.2f", "Saturação: %.2f"))) { sel.Saturation = sat; _project.MarkDirty(); }

            var bri = sel.Brightness;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Bri", ref bri, -0.5f, 0.5f, L.T("Brightness: %.2f", "Brilho: %.2f"))) { sel.Brightness = bri; _project.MarkDirty(); }

            var con = sel.Contrast;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##Con", ref con, -0.5f, 0.8f, L.T("Contrast: %.2f", "Contraste: %.2f"))) { sel.Contrast = con; _project.MarkDirty(); }

            var tc = sel.TintColor;
            ImGui.SetNextItemWidth(170);
            if (ImGui.ColorEdit3("##TintCol", ref tc)) { sel.TintColor = tc; _project.MarkDirty(); }
            ImGui.SameLine();
            if (Theme.SubtleButton(L.T("Reset", "Resetar"), false, new Vector2(-1, 22))) { sel.ResetColor(); _project.MarkDirty(); }

            var ts = sel.TintStrength;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##TintStr", ref ts, 0f, 1f, L.T("Tint Amount: %.2f", "Força Tint: %.2f"))) { sel.TintStrength = ts; _project.MarkDirty(); }
        }
    }

    private void DrawStatusBar()
    {
        var penCol = _penumbra.IsAvailable ? Theme.GreenAccent : Theme.OrangeAccent;
        var penTxt = _penumbra.IsAvailable ? "Penumbra IPC: OK" : "Penumbra IPC: Offline";
        ImGui.TextColored(penCol, penTxt);
        ImGui.SameLine(0, 16);
        if (_project.IsCompositing)
            ImGui.TextColored(Theme.CyanAccent, L.T("Rendering preview...", "Renderizando preview..."));
        else if (!string.IsNullOrEmpty(_project.StatusMessage))
            ImGui.TextUnformatted(_project.StatusMessage);
        else
            ImGui.TextDisabled(L.T("Ready — /texfrenzy", "Pronto — /texfrenzy"));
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
        _project.StatusMessage = L.T("Compiling full-res .tex and applying to Penumbra...", "Compilando .tex em alta resolução e aplicando no Penumbra...");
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

    public void Dispose() { }
}
