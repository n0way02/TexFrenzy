using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using TexFrenzy.Engine;
using TexFrenzy.Imaging;
using TexFrenzy.Penumbra;

namespace TexFrenzy.Windows;

/// <summary>
/// Modal browser for importing textures directly from installed Penumbra mods,
/// standalone .pmp archives, or vanilla FFXIV body skins.
/// </summary>
public sealed class ModBrowserPopup
{
    private readonly PenumbraBridge _penumbra;
    private readonly ProjectManager _project;
    private readonly FileDialogManager _fileDialogs;

    private bool _openRequested;
    private int _activeTab; // 0 = Penumbra Mods, 1 = .PMP Archive, 2 = Vanilla Game Skins

    private string _modSearch = string.Empty;
    private string _texSearch = string.Empty;
    private List<(string Folder, string Name)> _mods = [];
    private string _selectedModFolder = string.Empty;
    private List<ModTextureEntry> _modTextures = [];

    private string _pmpPath = string.Empty;
    private List<ModTextureEntry> _pmpTextures = [];

    private int _selectedFaceRaceIdx;
    private int _selectedFaceNum = 1;

    private string _status = string.Empty;

    public ModBrowserPopup(PenumbraBridge penumbra, ProjectManager project, FileDialogManager fileDialogs)
    {
        _penumbra = penumbra;
        _project = project;
        _fileDialogs = fileDialogs;
    }

    public void Open(int initialTab = 0)
    {
        _activeTab = initialTab;
        _openRequested = true;
        _status = string.Empty;
        RefreshModList();
    }

    public void RefreshModList()
    {
        var dict = _penumbra.GetModList();
        _mods = dict
            .Select(kv => (kv.Key, kv.Value))
            .OrderBy(x => x.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void Draw()
    {
        var popupTitle = L.T("Import Texture from Mod / Game###TexFrenzyModBrowser", "Importar Textura de Mod / Jogo###TexFrenzyModBrowser");
        if (_openRequested)
        {
            ImGui.OpenPopup(popupTitle);
            _openRequested = false;
        }

        ImGui.SetNextWindowSize(new Vector2(820, 560), ImGuiCond.Appearing);
        var open = true;
        if (!ImGui.BeginPopupModal(popupTitle, ref open, ImGuiWindowFlags.None))
            return;

        if (ImGui.BeginTabBar("##ModBrowserTabs"))
        {
            if (ImGui.BeginTabItem(L.T("Penumbra Mods", "Mods do Penumbra"), _activeTab == 0 ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            {
                if (_activeTab == 0) _activeTab = -1;
                DrawPenumbraTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem(L.T("Open .PMP File", "Abrir Arquivo .PMP"), _activeTab == 1 ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            {
                if (_activeTab == 1) _activeTab = -1;
                DrawPmpTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem(L.T("Body Skins", "Peles de Corpo"), _activeTab == 2 ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            {
                if (_activeTab == 2) _activeTab = -1;
                DrawVanillaTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem(L.T("Face / Makeup", "Rosto / Maquiagem"), _activeTab == 3 ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            {
                if (_activeTab == 3) _activeTab = -1;
                DrawFaceTab();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }

        if (!string.IsNullOrEmpty(_status))
        {
            ImGui.Separator();
            ImGui.TextColored(Theme.YellowMain, _status);
        }

        ImGui.Separator();
        if (ImGui.Button(L.T("Close", "Fechar"), new Vector2(110, 28)))
            ImGui.CloseCurrentPopup();

        ImGui.EndPopup();
    }

    private void DrawPenumbraTab()
    {
        var modRoot = _penumbra.GetModDirectory();
        if (string.IsNullOrWhiteSpace(modRoot))
        {
            ImGui.TextColored(Theme.OrangeAccent, L.T(
                "Penumbra IPC not detected. You can set your Penumbra Mods folder manually in Settings or use the .PMP tab.",
                "Penumbra IPC não detectado. Você pode informar sua pasta de mods do Penumbra nas Configurações ou usar a aba .PMP."));
            return;
        }

        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##ModSearch", L.T("Search mod name...", "Buscar nome do mod..."), ref _modSearch, 128);
        ImGui.SameLine();
        if (Theme.SubtleButton(L.T("Refresh", "Atualizar")))
            RefreshModList();
        ImGui.SameLine();
        ImGui.TextDisabled($"({_mods.Count} mods)");

        var avail = ImGui.GetContentRegionAvail();
        var listHeight = avail.Y - 46f;

        // Left: Mod List
        if (ImGui.BeginChild("##ModListPane", new Vector2(280, listHeight), true))
        {
            foreach (var (folder, name) in _mods)
            {
                if (!string.IsNullOrWhiteSpace(_modSearch) &&
                    !name.Contains(_modSearch, StringComparison.OrdinalIgnoreCase) &&
                    !folder.Contains(_modSearch, StringComparison.OrdinalIgnoreCase))
                    continue;

                var selected = folder == _selectedModFolder;
                if (ImGui.Selectable($"{name}##{folder}", selected))
                {
                    _selectedModFolder = folder;
                    _modTextures = PenumbraModScanner.ScanPenumbraModFolder(modRoot, folder, name);
                }
            }
        }
        ImGui.EndChild();

        ImGui.SameLine();

        // Right: Textures inside selected mod
        if (ImGui.BeginChild("##ModTexPane", new Vector2(0, listHeight), true))
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##TexSearch", L.T("Filter texture path (e.g. body, bibo, face, scale)...", "Filtrar textura (ex: body, bibo, face, scale)..."), ref _texSearch, 128);
            ImGui.Separator();

            if (_modTextures.Count == 0)
            {
                ImGui.TextDisabled(string.IsNullOrEmpty(_selectedModFolder)
                    ? L.T("Select a mod on the left to inspect its textures.", "Selecione um mod à esquerda para ver as texturas.")
                    : L.T("No .tex / .dds / .png files found in this mod.", "Nenhum arquivo .tex / .dds / .png encontrado neste mod."));
            }
            else
            {
                DrawTextureEntries(_modTextures);
            }
        }
        ImGui.EndChild();
    }

    private void DrawPmpTab()
    {
        if (Theme.PrimaryYellowButton(L.T("Select .PMP File...", "Escolher Arquivo .PMP..."), new Vector2(200, 30)))
        {
            _fileDialogs.OpenFileDialog(
                L.T("Select Penumbra Mod Pack (.pmp)", "Selecionar Mod Pack do Penumbra (.pmp)"),
                "Penumbra Mod Pack{.pmp},All Files{.*}",
                (ok, files) =>
                {
                    if (!ok || files == null || files.Count == 0) return;
                    var path = files[0];
                    if (string.IsNullOrWhiteSpace(path)) return;
                    Plugin.Config.LastDirectory = Path.GetDirectoryName(path) ?? string.Empty;
                    Plugin.Config.Save();
                    _pmpPath = path;
                    try
                    {
                        _pmpTextures = PenumbraModScanner.ScanPmpArchive(path);
                        _status = L.T($"Loaded {_pmpTextures.Count} textures from .pmp", $"Carregadas {_pmpTextures.Count} texturas do .pmp");
                    }
                    catch (Exception ex)
                    {
                        _status = $"Error: {ex.Message}";
                    }
                },
                1,
                string.IsNullOrWhiteSpace(Plugin.Config.LastDirectory) ? null : Plugin.Config.LastDirectory);
        }

        if (!string.IsNullOrEmpty(_pmpPath))
        {
            ImGui.SameLine();
            ImGui.TextDisabled(Path.GetFileName(_pmpPath));
        }

        ImGui.Separator();
        var avail = ImGui.GetContentRegionAvail();
        if (ImGui.BeginChild("##PmpList", new Vector2(0, avail.Y - 46f), true))
        {
            if (_pmpTextures.Count == 0)
                ImGui.TextDisabled(L.T("Open any .pmp mod pack to extract its textures directly!", "Abra qualquer .pmp para extrair as texturas diretamente!"));
            else
                DrawTextureEntries(_pmpTextures);
        }
        ImGui.EndChild();
    }

    private void DrawVanillaTab()
    {
        ImGui.TextWrapped(L.T(
            "Loads your active Penumbra skin (Bibo+, Gen3, TBSE) or clean Vanilla FFXIV body textures directly! Note: Bibo+/Gen3/TBSE require that body mod to be enabled in Penumbra.",
            "Carrega direto a sua pele ativa no Penumbra (Bibo+, Gen3, TBSE) ou a pele Vanilla do FFXIV! Obs: Bibo+/Gen3/TBSE precisam estar ativados no Penumbra."));
        ImGui.Spacing();

        var avail = ImGui.GetContentRegionAvail();
        if (ImGui.BeginChild("##VanillaList", new Vector2(0, avail.Y - 46f), true))
        {
            foreach (var preset in PenumbraModScanner.VanillaPresets)
            {
                ImGui.PushID(preset.Label);
                ImGui.TextUnformatted(preset.Label);
                ImGui.SameLine(340);

                if (ImGui.Button("Diffuse"))
                    ImportVanilla(preset.Label + " [D]", preset.DiffusePath, TextureChannel.Diffuse);
                ImGui.SameLine();
                if (Theme.SubtleButton("Normal"))
                    ImportVanilla(preset.Label + " [N]", preset.NormalPath, TextureChannel.Normal);
                ImGui.SameLine();
                if (Theme.SubtleButton("Multi"))
                    ImportVanilla(preset.Label + " [M]", preset.MultiPath, TextureChannel.Multi);

                ImGui.TextDisabled($"  {preset.DiffusePath}");
                ImGui.Separator();
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
    }

    private void DrawFaceTab()
    {
        ImGui.TextWrapped(L.T(
            "Load your character's active or vanilla Face texture (Dawntrail 7.0+) to mix lipsticks, eyeshadows, blush, freckles, and face tattoos!",
            "Carregue a textura de Rosto ativa ou Vanilla (Dawntrail 7.0+) para misturar batons, sombras, blush, sardas e tatuagens faciais!"));
        ImGui.Spacing();

        var detected = PenumbraModScanner.TryDetectLocalPlayerFace();
        if (detected != null)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.BgSurface);
            if (ImGui.BeginChild("##DetectedFaceCard", new Vector2(0, 68), true, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.TextColored(Theme.YellowMain, L.T("Current Character Detected:", "Personagem Atual Detectado:"));
                ImGui.SameLine();
                ImGui.TextUnformatted(detected.Label);

                if (Theme.PrimaryYellowButton(L.T("Load Diffuse", "Carregar Diffuse"), new Vector2(140, 26)))
                    ImportVanilla(detected.Label + " [D]", detected.DiffusePath, TextureChannel.Diffuse);
                ImGui.SameLine(0, 6);
                if (Theme.SubtleButton("Normal", false, new Vector2(82, 26)))
                    ImportVanilla(detected.Label + " [N]", detected.NormalPath, TextureChannel.Normal);
                ImGui.SameLine(0, 6);
                if (Theme.SubtleButton("Multi", false, new Vector2(82, 26)))
                    ImportVanilla(detected.Label + " [M]", detected.MultiPath, TextureChannel.Multi);
                ImGui.SameLine(0, 10);
                ImGui.TextDisabled(detected.DiffusePath);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.Spacing();
        }

        // Manual Race/Clan + Face ID picker
        var raceOpts = PenumbraModScanner.FaceRaceOptions;
        var raceNames = raceOpts.Select(r => r.Label).ToArray();
        _selectedFaceRaceIdx = Math.Clamp(_selectedFaceRaceIdx, 0, raceOpts.Length - 1);
        var opt = raceOpts[_selectedFaceRaceIdx];

        ImGui.TextDisabled(L.T("Or pick any Race / Clan & Face number:", "Ou escolha qualquer Raça / Clã e número do Rosto:"));
        ImGui.SetNextItemWidth(280);
        if (ImGui.Combo("##FaceRace", ref _selectedFaceRaceIdx, raceNames, raceNames.Length))
        {
            opt = raceOpts[_selectedFaceRaceIdx];
            _selectedFaceNum = Math.Clamp(_selectedFaceNum, 1, opt.MaxFaces);
        }

        ImGui.SameLine(0, 10);
        ImGui.SetNextItemWidth(130);
        ImGui.SliderInt("##FaceNum", ref _selectedFaceNum, 1, opt.MaxFaces, L.T("Face %d", "Rosto %d"));

        var manualPreset = PenumbraModScanner.BuildFacePreset(opt.Label, opt.RaceCode, opt.FaceBaseOffset + _selectedFaceNum);
        ImGui.Spacing();

        if (ImGui.Button(L.T("Load Face Diffuse", "Carregar Diffuse do Rosto"), new Vector2(180, 28)))
            ImportVanilla(manualPreset.Label + " [D]", manualPreset.DiffusePath, TextureChannel.Diffuse);
        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton("Normal", false, new Vector2(84, 28)))
            ImportVanilla(manualPreset.Label + " [N]", manualPreset.NormalPath, TextureChannel.Normal);
        ImGui.SameLine(0, 6);
        if (Theme.SubtleButton("Multi", false, new Vector2(84, 28)))
            ImportVanilla(manualPreset.Label + " [M]", manualPreset.MultiPath, TextureChannel.Multi);

        ImGui.Spacing();
        ImGui.TextDisabled($"Diffuse: {manualPreset.DiffusePath}");
        ImGui.TextDisabled($"Normal:  {manualPreset.NormalPath}");
        ImGui.TextDisabled($"Multi:   {manualPreset.MultiPath}");
    }

    private void DrawTextureEntries(List<ModTextureEntry> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (!string.IsNullOrWhiteSpace(_texSearch) &&
                !e.DisplayName.Contains(_texSearch, StringComparison.OrdinalIgnoreCase) &&
                !e.GamePath.Contains(_texSearch, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID(i);
            var tag = e.SuggestedChannel switch
            {
                TextureChannel.Normal => "[N]",
                TextureChannel.Multi  => "[M]",
                _                     => "[D]"
            };
            var tagCol = e.SuggestedChannel switch
            {
                TextureChannel.Normal => Theme.CyanAccent,
                TextureChannel.Multi  => Theme.OrangeAccent,
                _                     => Theme.YellowMain
            };

            ImGui.TextColored(tagCol, tag);
            ImGui.SameLine();
            ImGui.TextUnformatted(e.DisplayName);

            ImGui.SameLine(ImGui.GetContentRegionAvail().X - 96);
            if (ImGui.Button(L.T("+ Add Layer", "+ Camada"), new Vector2(96, 24)))
                ImportEntry(e);

            if (!string.IsNullOrEmpty(e.GamePath))
                ImGui.TextDisabled($"   -> {e.GamePath}");

            ImGui.Separator();
            ImGui.PopID();
        }
    }

    private void ImportEntry(ModTextureEntry e)
    {
        try
        {
            var img = e.IsPmp
                ? TextureLoader.LoadFromPmpEntry(e.DiskPath, e.PmpEntryName)
                : TextureLoader.LoadFromFile(e.DiskPath);

            var layerName = $"{e.ModName} - {Path.GetFileNameWithoutExtension(e.DisplayName)}";
            var layer = new TextureLayer(layerName, img)
            {
                SourceDescription = e.DisplayName,
                DetectedGamePath = e.GamePath
            };

            // Auto-enable smooth SkinDivideMultiply + Scale Protection when stacking an opaque tattoo mod!
            var targetDoc = _project.ActiveDoc;
            if (targetDoc.Layers.Count > 0 && targetDoc.Channel == TextureChannel.Diffuse)
            {
                if (!HasSignificantTransparency(img))
                {
                    layer.BgRemoval = BgRemovalMode.SkinDivideMultiply;
                    layer.KeyColor = BackgroundRemover.EstimateDominantSkinColor(img);
                    layer.Tolerance = 0.08f;
                    layer.Feather = 0.06f;
                    layer.ProtectUnderlyingScales = true;
                }
            }

            _project.AddLayer(layer, targetDoc);
            _project.StatusMessage = L.T($"Added '{layerName}' ({img.Width}x{img.Height})", $"Adicionada '{layerName}' ({img.Width}x{img.Height})");
            ImGui.CloseCurrentPopup();
        }
        catch (Exception ex)
        {
            _status = $"Error: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to import mod texture.");
        }
    }

    private void ImportVanilla(string label, string gamePath, TextureChannel ch)
    {
        RgbaImage? img = null;
        var sourceDesc = gamePath;

        // 1. First ask Penumbra to resolve the active modded file on disk (works for Bibo+, Gen3, TBSE & modded vanilla!)
        var diskPath = _penumbra.ResolveActiveFileOnDisk(gamePath);
        if (!string.IsNullOrEmpty(diskPath))
        {
            try
            {
                img = TextureLoader.LoadFromFile(diskPath);
                sourceDesc = diskPath;
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, $"Failed to load Penumbra-resolved file '{diskPath}'");
            }
        }

        // 2. Fallback to vanilla FFXIV game files via Lumina DataManager
        img ??= TextureLoader.LoadFromGamePath(gamePath);

        if (img == null)
        {
            _status = L.T(
                $"Not found in Penumbra or Vanilla game files: {gamePath} (make sure the Bibo+/Gen3/TBSE mod is enabled in Penumbra!)",
                $"Não encontrado no Penumbra nem nos arquivos Vanilla: {gamePath} (verifique se o mod Bibo+/Gen3/TBSE está ativo no Penumbra!)");
            return;
        }

        _project.ActiveChannel = ch;
        var layer = new TextureLayer(label, img)
        {
            SourceDescription = sourceDesc,
            DetectedGamePath = gamePath
        };
        _project.AddLayer(layer, _project.ActiveDoc);
        _project.StatusMessage = L.T($"Loaded {label} ({img.Width}x{img.Height})", $"Carregado {label} ({img.Width}x{img.Height})");
        ImGui.CloseCurrentPopup();
    }

    /// <summary>Quick heuristic to detect whether an imported image already has transparent areas (PNG overlay).</summary>
    private static bool HasSignificantTransparency(RgbaImage img)
    {
        var px = img.Pixels;
        var step = Math.Max(4, (px.Length / 4 / 2000) * 4);
        int transparent = 0, sampled = 0;
        for (var i = 3; i < px.Length; i += step)
        {
            sampled++;
            if (px[i] < 245) transparent++;
        }
        return sampled > 0 && (float)transparent / sampled > 0.05f;
    }
}
