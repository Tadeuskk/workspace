<div align="center">

# Workspace

**Your apps, in place, with a single shortcut.**

[Español](README.md) · [Download](https://github.com/Tadeuskk/workspace/releases/latest)

<img src="docs/main-dark.png" alt="Workspace in dark mode" width="760">

</div>

---

Every time you sit down to study, code or play, do you go through the same ritual? Open the editor, find the PDF, snap the browser to one side, close Chrome because it's eating your RAM…

**Workspace does it for you.** Set up your workspaces once, then open them with one click or a shortcut like `Ctrl+Alt+1`. Everything opens at the same time and every window lands exactly where you want it.

## What it does

- 🚀 **Opens everything at once**: programs, folders, websites and links like `steam://` or `spotify:`.
- 🪟 **Arranges every window**: full screen, halves or quarters, on the monitor you choose, without covering the taskbar.
- ⌨️ **Global shortcuts**: they work even when the window is closed. Workspace waits quietly in the tray.
- 📄 **Remembers your last file**: for example, it opens VS Code with the last code you touched and Edge with the last PDF.
- 🧹 **Frees up memory**: optionally closes the apps that get in the way first (great for gaming).
- 🌗 **Feels like part of Windows**: light and dark mode, your accent color, and English or Spanish. By default it follows your Windows settings.

<div align="center">
<img src="docs/editor-light.png" alt="Workspace editor" width="760">
</div>

## Truly lightweight

Workspace is **1.4 MB** and uses about **40 MB of RAM** with the window open (and almost nothing while it sits in the tray). You don't need to install anything else: it runs on what Windows 10 and 11 already include.

It doesn't connect to the internet or collect any data either. Your workspaces stay on your PC, in `%APPDATA%\Workspace\workspaces.json`, and you can export them from Settings to move them to another computer.

## Download

[**Releases**](https://github.com/Tadeuskk/workspace/releases/latest) has two options:

| | |
|---|---|
| **`Workspace-Setup-x.y.exe`** | Installer. Lets you pick the language, adds a Start menu shortcut and can be uninstalled from *Settings → Apps*. |
| **`Workspace-x.y.exe`** | Portable. A single file: double-click and you're done. |

> The app isn't digitally signed, so Windows may show a SmartScreen warning. Click **More info → Run anyway**.

## In 30 seconds

1. Open Workspace and click **New workspace**.
2. Add what you want to open and choose where each window goes (the preview shows you how it will look).
3. Set a shortcut, click **Create**… and try it.

<div align="center">
<img src="docs/main-light.png" alt="Workspace in light mode" width="560">
</div>

## For the curious

It's written in C# with WPF on .NET Framework 4.8, and it moves windows by talking directly to the Windows API. To build it yourself:

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup   # optional, only for the installer
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The files end up in `dist\`. What changed in each version is in [CHANGELOG.md](CHANGELOG.md) (in Spanish).

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- Committer, reviewer and approver: [Tadeuskk](https://github.com/Tadeuskk)
- Signed files are built automatically from this repository with [GitHub Actions](.github/workflows/build.yml).

**Privacy policy:** this program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it (for example, by opening a link they added to a workspace).

---

<div align="center">

Made by **Tadeuskk** · [MIT](LICENSE) license

If you find it useful, a ⭐ on the repo helps a lot.

</div>
