# H-Terminal Brand Identity & Assets — الهوية البصرية

**Brand Name:** `H-Terminal`  
**Tagline:** *A Modern Cross-Platform Terminal Emulator*  
**Designer / Copyright:** Copyright © 2026 **Hayder Fuad** (`+967776797221`). All Rights Reserved.

---

## Color Palette

| Token | Hex | Usage |
|---|---|---|
| Deep Space Black | `#060A13` – `#111A30` | Primary Dark Icon Container & Surfaces |
| Electric Blue | `#3B82F6` / `#60A5FA` | Primary Geometric H Pillars & Focus Rim |
| Neon Cyan | `#22D3EE` / `#06B6D4` | Active Prompt Chevron `>` Accent |
| Violet Accent | `#A855F7` / `#8B5CF6` | Terminal Prompt Bar `_` & Rim Harmony |
| Light Surface | `#F1F5FD` – `#DDE7FC` | Light Mode Badge Background (`#1E3A8A` + `#0891B2` + `#7C3AED` Monogram) |

## Folder Structure (`assets/branding/`)

- `source/`: Master vector `.svg` files (`h-terminal-icon.svg`, `h-terminal-icon-light.svg`, `h-terminal-mark-transparent.svg`, `h-terminal-tray.svg`, horizontal & vertical logos).
- `logo/`: Production `.png` and `.svg` logos (dark, light, transparent, horizontal, vertical, mark).
- `icons/`: Multi-resolution PNGs (`16px` – `1024px`) plus dark/light System Tray icons (`16/24/32px`).
- `windows/`: Multi-size `h-terminal.ico` (`16` to `256px`), `h-terminal-tray.ico`, and 24-bit Inno Setup wizard bitmaps (`installer-wizard-banner.bmp`, `installer-wizard-small.bmp`).
- `linux/`: Standard Freedesktop `hicolor` tree (`16x16`..`512x512` + `scalable/apps/h-terminal.svg`), `appimage/`, `flatpak/`, and `tray/` assets.

Regenerate all derived assets cleanly from vector geometry using:
```bash
dotnet run --project tools/BrandAssetGenerator/BrandAssetGenerator.csproj -- .
```
