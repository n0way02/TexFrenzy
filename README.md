<p align="center">
  <img src="images/icon.png" alt="TexFrenzy Icon" width="128" height="128" />
</p>

<h1 align="center">TexFrenzy</h1>

<p align="center">
  <strong>In-Game Texture Studio &amp; Mod Merger for Final Fantasy XIV (Dalamud + Penumbra)</strong><br/>
  Merge multiple tattoos, Au Ra scales, freckles, tanlines, makeup, and body mods directly inside FFXIV — no Photoshop required!
</p>

<p align="center">
  <a href="https://n0wayplugins.discloud.app"><img src="https://img.shields.io/badge/Repository-n0way_Plugins-6410C9?style=for-the-badge" alt="Repository" /></a>
  <a href="https://ko-fi.com/n0way02"><img src="https://img.shields.io/badge/Support_on-Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi" /></a>
  <img src="https://img.shields.io/badge/Dalamud-API_15-FFE600?style=for-the-badge" alt="API 15" />
</p>

---

## Features

- **Direct Penumbra Integration (IPC V5):**
  - Browse textures straight from your installed Penumbra mods, open `.pmp` archives without installing them, or load your active **Bibo+ / Gen3 / TBSE / Vanilla** skin in 1 click.
  - **Apply to Character & Revert Live:** Compiles compact BC3/DXT5 `.tex` files with mipmaps into `TexFrenzy Output`, enables it on your character, and redraws you live. Click **Revert** anytime to disable it and restore your character.
- **Smart Background Extractor & Au Ra Scale Protection:**
  - **Tattoo Skin-Divide:** Cleanly removes skin backgrounds from baked tattoo mods while keeping smooth shading and gradients (no jagged edges or holes).
  - **Protect Underlying Scales (Au Ra):** Keeps underlying scales cleanly **on top** of tattoos and tanlines! **Auto (Any Color)** works for black Xaela, white/beige Raen, and colored scale mods while ignoring natural skin shading.
  - Also includes **Base Skin Diff**, **Chroma Key (Eyedropper)**, **Dark Ink**, and **Light Glow** extractors.
- **Photoshop-Style Multi-Layer Studio:**
  - Separate **Diffuse (Color)**, **Normal (RNM 3D Bump blending)**, and **Multi (Shine/Specular)** channels.
  - **8 Blend Modes**, **Mask Eraser & Restore Brush**, full **Undo / Redo** (`Ctrl+Z` / `Ctrl+Y`), **Move / Scale / Rotate / Flip**, and **Hue / Saturation / Brightness / Contrast / Tint**.
  - Native **Dalamud In-Game File Picker** (supports multi-file import for `.png`, `.dds`, `.tex`, `.tga`).
- **Official Body Presets (Reni's Guide):** 1-click official Dawntrail 7.x paths for Bibo+, Gen3, TBSE, and Vanilla across all races.
- **Crash-Proof Auto-Save:** Automatically saves your entire workspace (layers, masks, sliders, paths) and restores it on reload, update, or crash.
- **Built-in Interactive Tutorial:** Step-by-step spotlight guide with **English** (default) and **Portuguese (PT-BR)** toggle.

---

## Installation (Dalamud Custom Repository)

1. In-game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add:
   ```
   https://n0wayplugins.discloud.app/repo.json
   ```
3. Click **`+`** and **Save**.
4. Open `/xlplugins`, search for **TexFrenzy**, and install!

---

## Commands

| Command | Description |
| --- | --- |
| `/texfrenzy` | Open / close the TexFrenzy Texture Studio |
| `/tf` | Short alias for `/texfrenzy` |

---

## Exporting

- **Penumbra Mod Pack (`.pmp`)** — ready to import or share
- **FFXIV Texture (`.tex`)** — compact BC3/DXT5 with mipmaps
- **Image Files (`.png` / `.dds`)** — active channel export

---

## Support

If TexFrenzy saves you time, consider supporting development on **[Ko-fi](https://ko-fi.com/n0way02)** or checking out all plugins at **[n0way Plugins Hub](https://n0wayplugins.discloud.app)**!
