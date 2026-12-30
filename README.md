<p align="center">
  <img src="images/icon.png" alt="TexFrenzy Icon" width="128" height="128" />
</p>

<h1 align="center">TexFrenzy</h1>

<p align="center">
  <strong>In-Game Texture Studio &amp; Mod Merger for Final Fantasy XIV (Dalamud + Penumbra)</strong><br/>
  Merge multiple tattoos, Au Ra scales, freckles, tanlines, makeup, and body mods directly inside FFXIV — no Photoshop required!
</p>

<p align="center">
  <a href="https://n0wayplugins.discloud.app"><img src="https://img.shields.io/badge/Hub-n0way_Plugins-6410C9?style=for-the-badge" alt="n0way Plugins Hub" /></a>
  <img src="https://img.shields.io/badge/Dalamud-API_15-FFE600?style=for-the-badge" alt="API 15" />
  <a href="https://discord.gg/GPPtXCNzDT"><img src="https://img.shields.io/badge/Discord-Frenzy_Plugins-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord" /></a>
  <a href="https://ko-fi.com/n0way02"><img src="https://img.shields.io/badge/Support-Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi" /></a>
  <a href="https://www.patreon.com/cw/n0way02"><img src="https://img.shields.io/badge/Support-Patreon-FF424D?style=for-the-badge&logo=patreon&logoColor=white" alt="Patreon" /></a>
  <a href="https://github.com/n0way02/TexFrenzy/issues/new"><img src="https://img.shields.io/badge/Report-Issue-24292F?style=for-the-badge&logo=github&logoColor=white" alt="Report Issue" /></a>
</p>

---

## Features

- **Direct Penumbra Integration (IPC V5):** Browse textures inside your installed Penumbra mods, open `.pmp` archives directly, or load active **Bibo+ / Gen3 / TBSE / Vanilla** skins in 1 click.
- **Apply to Character & Revert Live:** Compiles compact BC3/DXT5 `.tex` files with mipmaps into `TexFrenzy Output`, enables it on your character, and redraws you live. Click **Revert** anytime to restore your character.
- **Smart Background Extractor & Au Ra Scale Protection:**
  - **Tattoo Skin-Divide:** Smoothly extracts tattoos baked onto skin backgrounds without jagged edges or holes.
  - **Protect Underlying Scales (Au Ra):** Keeps scales cleanly **on top** of tattoos and tanlines — **Auto (Any Color)** works for black Xaela, white/beige Raen, and colored scale mods while ignoring natural skin shading.
  - Also includes **Base Skin Diff**, **Chroma Key (Eyedropper)**, **Dark Ink**, and **Light Glow**.
- **Photoshop-Style Multi-Layer Studio:** Separate **Diffuse**, **Normal (RNM bump)**, and **Multi** channels, 8 blend modes, **Mask Eraser/Restore Brush**, full **Undo/Redo** (`Ctrl+Z` / `Ctrl+Y`), Transform & Color/Tint controls, native **Dalamud File Picker**, crash-proof **Auto-Save**, and `.pmp`/`.tex`/`.dds`/`.png` export.
- **Interactive Spotlight Tutorial & Bilingual UI:** Step-by-step guided tour in **English** (default) and **Portuguese (PT-BR)**.

---

## Installation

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
| `/texfrenzy` or `/tf` | Open or close TexFrenzy Texture Studio |

---

## Support & More Plugins

Part of the **[n0way Plugins](https://n0wayplugins.discloud.app)** collection. If you enjoy TexFrenzy, consider supporting development on **[Ko-fi](https://ko-fi.com/n0way02)** or **[Patreon](https://www.patreon.com/cw/n0way02)**, and join our **[Frenzy Plugins Discord](https://discord.gg/GPPtXCNzDT)**!
