using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace TexFrenzy.Windows;

/// <summary>
/// Interactive bilingual Tutorial & Support guide modal (PetFrenzy card aesthetic).
/// </summary>
public sealed class TutorialPopup
{
    private const string KofiUrl = "https://ko-fi.com/n0way02";
    private const string GithubUrl = "https://github.com/n0way02/TexFrenzy";
    private const string SiteUrl = "https://n0wayplugins.discloud.app";

    private bool _openRequested;

    public void Open() => _openRequested = true;

    public void Draw()
    {
        var title = L.T("TexFrenzy — Guide & Support###TexFrenzyTutorial", "TexFrenzy — Guia & Apoio###TexFrenzyTutorial");
        if (_openRequested)
        {
            ImGui.OpenPopup(title);
            _openRequested = false;
        }

        ImGui.SetNextWindowSize(new Vector2(720, 520), ImGuiCond.Appearing);
        var open = true;
        if (!ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.None))
            return;

        if (ImGui.BeginTabBar("##GuideTabs"))
        {
            if (ImGui.BeginTabItem(L.T("1. Quick Start", "1. Início Rápido")))
            {
                DrawCard(L.T("STEP 1 — LOAD YOUR BASE SKIN", "PASSO 1 — CARREGUE A PELE BASE"), L.T(
                    "Click '+ From Penumbra / .PMP' (or '+ Active / Vanilla Skin') to load your character's base body texture (Bibo+, Gen3, TBSE, Au Ra scales, or Vanilla). TexFrenzy automatically detects the game path!",
                    "Clique em '+ Do Penumbra / .PMP' (ou '+ Pele Ativa / Vanilla') para carregar a textura base do seu corpo (Bibo+, Gen3, TBSE, escamas Au Ra ou Vanilla). O TexFrenzy já detecta o caminho no jogo!"));

                DrawCard(L.T("STEP 2 — STACK TATTOOS OR MODS", "PASSO 2 — EMPILHE TATUAGENS OU MODS"), L.T(
                    "Add transparent PNG tattoos, freckles, tanlines, or even full baked body mods on top. Reorder layers using ^ / v and toggle visibility with the checkbox.",
                    "Adicione tatuagens PNG transparentes, sardas, marquinhas ou até mods inteiros com fundo de pele por cima. Reordene as camadas com ^ / v e ligue/desligue no checkbox."));

                DrawCard(L.T("STEP 3 — APPLY LIVE TO YOUR CHARACTER", "PASSO 3 — APLICAR NO PERSONAGEM"), L.T(
                    "Click 'Apply to Character' at the top! TexFrenzy compiles a compact .tex, updates 'TexFrenzy Output' in Penumbra, enables it automatically, and redraws your character live. Click 'Revert' anytime to disable it.",
                    "Clique em 'Aplicar no Personagem' no topo! O TexFrenzy gera o .tex, atualiza o mod 'TexFrenzy Output' no Penumbra, ativa sozinho e atualiza seu personagem ao vivo. Clique em 'Tirar' quando quiser remover."));
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(L.T("2. Background & Au Ra Scales", "2. Fundo & Escamas Au Ra")))
            {
                DrawCard(L.T("BAKED TATTOOS (WITH SKIN BACKGROUND)", "TATUAGENS COM FUNDO DE PELE"), L.T(
                    "Select the tattoo layer and choose 'Tattoo Skin-Divide (Best for Au Ra!)' in Background Extractor. Click 'Auto' (or 'Pick' with the Eyedropper) on the skin color, then tune Tolerance & Softness for smooth, hole-free ink!",
                    "Selecione a camada da tatuagem e escolha 'Tatuagem c/ Fundo de Pele' no Extrator de Fundo. Clique em 'Auto' (ou 'Pegar' com o Conta-gotas) na cor da pele e ajuste Tolerância e Suavização!"));

                DrawCard(L.T("PROTECT UNDERLYING SCALES (AU RA)", "PROTEGER ESCAMAS ABAIXO (AU RA)"), L.T(
                    "Turn on 'Protect Underlying Scales (Au Ra)' on tattoo/tanline layers so your scales stay clean ON TOP of the ink. 'Auto (Any Color)' works for black Xaela, white/beige Raen, and colored scale mods while ignoring skin shading!",
                    "Ative 'Proteger Escamas Abaixo (Au Ra)' nas camadas de tatuagem/marquinha para as escamas ficarem limpas POR CIMA. O modo 'Auto (Qualquer Cor)' funciona para Xaela pretas, Raen brancas/beges e escamas coloridas!"));

                DrawCard(L.T("OTHER EXTRACTION MODES", "OUTROS MODOS DE EXTRAÇÃO"), L.T(
                    "• Multiply Blend Mode: Instant removal of white/light backgrounds on dark tattoos.\n• Base Skin Diff: Compares pixel-by-pixel against Layer 1.\n• Chroma Key: Removes any solid color picked on the canvas.",
                    "• Modo Multiplicar: Remove fundo branco/claro de tatuagens escuras em 1 clique.\n• Subtração Pele Base: Compara pixel a pixel com a Camada 1.\n• Remover Cor: Tira qualquer cor escolhida no canvas."));
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(L.T("3. Tools & Channels", "3. Ferramentas & Canais")))
            {
                DrawCard(L.T("CANVAS & MASK BRUSH", "CANVAS & BORRACHA DE MÁSCARA"), L.T(
                    "• Mouse Wheel = Zoom | Middle/Right Drag = Pan.\n• Mask Eraser / Restore: Paint directly on the canvas to hide unwanted parts of a tattoo (e.g., remove ink from one arm). Supports Undo!\n• Move Layer: Drag a loose tattoo PNG directly into place, or use Transform sliders.",
                    "• Scroll do Mouse = Zoom | Arrastar Botão Direito/Meio = Mover Tela.\n• Borracha / Restaurar Máscara: Pinte direto no canvas para apagar partes indesejadas da tatuagem. Tem Desfazer!\n• Mover Camada: Arraste PNGs soltos direto na tela ou use os sliders."));

                DrawCard(L.T("DIFFUSE, NORMAL & MULTI CHANNELS", "CANAIS DIFFUSE, NORMAL E MULTI"), L.T(
                    "Switch tabs at the top to edit Color (Diffuse), 3D Bump Relief (Normal — uses RNM blending so scales keep their depth!), and Shine/Gloss (Multi). All populated channels are exported together!",
                    "Alterne as abas no topo para editar Cor (Diffuse), Relevo 3D (Normal — mesclagem RNM pra manter o relevo das escamas!) e Brilho (Multi). Todos os canais preenchidos são exportados juntos!"));
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(L.T("4. Export & Auto-Save", "4. Exportar & Auto-Save")))
            {
                DrawCard(L.T("EXPORTING & SHARING", "EXPORTAR & COMPARTILHAR"), L.T(
                    "• Export .PMP: Creates a ready-to-import Penumbra Mod Pack.\n• Export .PNG / .TEX / .DDS: Saves the active channel to disk.\n• Body Preset: Quickly set official Reni's Guide paths for Bibo+, Gen3, TBSE, or Vanilla.",
                    "• Exportar .PMP: Gera um Mod Pack pronto para importar no Penumbra.\n• Exportar .PNG / .TEX / .DDS: Salva o canal atual no PC.\n• Escolher Corpo: Preenche os caminhos oficiais do Reni's Guide (Bibo+, Gen3, TBSE, Vanilla)."));

                DrawCard(L.T("CRASH-PROOF AUTO-SAVE", "AUTO-SAVE CONTRA CRASH"), L.T(
                    "Your entire workspace (layers, masks, sliders, and paths) is automatically saved 1.5s after every edit and restored when you reopen or update TexFrenzy. Use 'New' to start fresh.",
                    "Todo o seu projeto (camadas, máscaras, sliders e caminhos) é salvo automaticamente 1,5s após cada edição e restaurado ao abrir ou atualizar o TexFrenzy. Use 'Novo' para começar do zero."));
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // Support / Donate / Links footer (PetFrenzy style)
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.SupportPink);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.SupportHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.SupportPink);
        if (ImGui.Button(L.T("♥ Support Me on Ko-fi", "♥ Apoiar no Ko-fi"), new Vector2(180, 30)))
            OpenUrl(KofiUrl);
        ImGui.PopStyleColor(3);

        ImGui.SameLine();
        if (Theme.SubtleButton("GitHub Repo", false, new Vector2(120, 30)))
            OpenUrl(GithubUrl);

        ImGui.SameLine();
        if (Theme.SubtleButton("n0way Plugins", false, new Vector2(125, 30)))
            OpenUrl(SiteUrl);

        var closeX = ImGui.GetWindowWidth() - 122f;
        if (closeX > ImGui.GetCursorPosX()) ImGui.SameLine(closeX);
        else ImGui.SameLine();

        if (Theme.PrimaryYellowButton(L.T("Got it!", "Entendi!"), new Vector2(105, 30)))
            ImGui.CloseCurrentPopup();

        ImGui.EndPopup();
    }

    private static void DrawCard(string header, string body)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.BgSurface);
        if (ImGui.BeginChild($"##card_{header}", new Vector2(-1, 0), true, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(Theme.YellowMain, header);
            ImGui.Spacing();
            ImGui.TextWrapped(body);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.Spacing();
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { ImGui.SetClipboardText(url); }
    }
}
