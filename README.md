# TexFrenzy — In-Game Texture Studio & Mod Merger for FFXIV

Merge multiple tattoos, Au Ra scales, freckles, tanlines, makeup, and custom body mods **directly inside Final Fantasy XIV** — no Photoshop required!

## Features
- **Direct Penumbra Integration (IPC V5):** Browse textures inside your installed Penumbra mods, open `.pmp` archives directly, or load active Bibo+ / Gen3 / TBSE / Vanilla body skins in 1 click.
- **Apply to Character & Revert Live:** Compiles compact BC3/DXT5 `.tex` files with mipmaps, updates `TexFrenzy Output` in Penumbra, enables it on your character, and redraws live. Click **Revert** anytime to restore your character.
- **Smart Background Extractor:**
  - **Tattoo Skin-Divide:** Smoothly extracts tattoos baked onto skin backgrounds without jagged edges or holes.
  - **Auto Au Ra Scale Protection:** Keeps underlying scales cleanly **on top** of tattoos and tanlines — works for black Xaela, white/beige Raen, and colored scale mods while ignoring skin shading.
  - **Base Skin Diff, Chroma Key (Eyedropper), Dark Ink & Light Glow Luma**.
- **Multi-Layer Studio:** Separate **Diffuse**, **Normal (RNM bump blending)**, and **Multi** channels, 8 blend modes, Mask Eraser/Restore brush with Undo, Move/Scale/Rotate/Flip, and Hue/Saturation/Brightness/Contrast/Tint adjustments.
- **Crash-Proof Auto-Save:** Automatically saves your entire workspace and restores it on reload, update, or crash.
- **Export Anywhere:** Export ready-to-share `.pmp` mod packs, or standalone `.tex`, `.dds`, and `.png` files.
- **Bilingual UI:** English (default) & Portuguese (EN / PT toggle) + built-in step-by-step Guide.

## Commands
- `/texfrenzy` or `/tf` — Open TexFrenzy Studio.

## Install via Custom Repository
Add to Dalamud Settings → Experimental → Custom Plugin Repositories:
```
https://n0wayplugins.discloud.app/repo.json
```

## Support
- [Ko-fi](https://ko-fi.com/n0way02)
- [n0way Plugins Hub](https://n0wayplugins.discloud.app)
