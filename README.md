<div align="center">

# Workspace

**Your apps, in place, with a single shortcut.**

[Español](README.es.md) · [Download](https://github.com/Tadeuskk/workspace/releases/latest)

<img src="docs/main-dark.png" alt="Workspace in dark mode" width="760">

</div>

---

Every time you sit down to study, code or play, you open the same apps and drag the same windows into place. **Workspace does it for you.** Set up a workspace once, then open it with one click or a shortcut like `Ctrl+Alt+1`: everything opens at once and every window lands where you want it.

## What it does

- 🚀 **Opens everything at once**: programs, folders, websites and links like `steam://` or `spotify:`.
- 🪟 **Arranges every window**: full screen, halves or quarters, on the monitor you choose.
- ⌨️ **Global shortcuts** that work even with the window closed, while Workspace waits in the tray.
- 📄 **Picks up where you left off**: VS Code reopens your folder, the browser can bring back your tabs, and other apps open your last file.
- 🧹 **Frees up memory** by closing the apps you don't need first (great for gaming).
- 🌗 **Feels like Windows**: light and dark mode, your accent color, English or Spanish.

<div align="center">
<img src="docs/editor-light.png" alt="Workspace editor" width="760">
</div>

## Light and private

Workspace is a 0.2 MB download and uses about **39 MB of memory** with the window open and **about 2 MB** in the tray.

It never connects to the internet. Your workspaces are saved on your PC in `%APPDATA%\Workspace\workspaces.json`, and you can export them from Settings to move them to another computer. See the [privacy policy](PRIVACY.md).

> **Importing someone else's workspaces?** A workspace can open any program. Workspace shows you everything it will open before importing, but only import files from people you trust.

## Download

Get it from [**Releases**](https://github.com/Tadeuskk/workspace/releases/latest):

| | |
|---|---|
| **`Workspace-Setup-x.y.exe`** | Installer, with a Start menu shortcut and uninstaller. |
| **`Workspace-x.y.exe`** | Portable: a single file, just double-click it. |

> The app isn't digitally signed, so Windows may show a SmartScreen warning: click **More info → Run anyway**. You can check the download against `SHA256SUMS.txt` with `Get-FileHash`.

## Getting started

1. Click **New workspace**.
2. Add what you want to open and pick where each window goes. The preview shows how it will look.
3. Set a shortcut, click **Create** and try it.

<div align="center">
<img src="docs/main-light.png" alt="Workspace in light mode" width="560">
</div>

## Building from source

Written in C# with WPF on .NET Framework 4.8.

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup   # optional, only for the installer
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The script runs the tests first and puts the files in `dist\`. See [CHANGELOG.md](CHANGELOG.md) for what changed in each version (in Spanish).

---

<div align="center">

Made by **Tadeuskk** · [MIT](LICENSE) license

If you find it useful, a ⭐ helps a lot.

</div>
