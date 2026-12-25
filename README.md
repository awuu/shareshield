<p align="center"><img src="docs/images/logo.png" width="96" alt="ShareShield logo: an open stage curtain"></p>

# ShareShield

**Share a clean stage, not your whole screen.**

[Polski](README.pl.md) · [简体中文](README.zh-CN.md) · [Русский](README.ru.md)

![On the left a Windows desktop with a spreadsheet and a browser, where a message and private notes appear. On the right the stage, where neither shows up. Then the curtain covers the stage.](docs/images/demo.gif)

**[Download for Windows](../../releases/latest)** (installer 51 MB, or portable 185 MB) · [How to use it](docs/guide.md)

> The first release is being tested and is not out yet.

## The problem

You share your screen, and a private message pops up in front of everyone. Sharing one window avoids that, but then you cannot switch between programs without stopping.

ShareShield gives you a separate window called the stage. You choose which windows appear on it and share the stage in your call. Everything else stays off it.

## What it does

- **Only what you chose.** New windows, notifications and chats are always off stage until you turn them on.
- **Live preview.** The panel shows the finished stage, exactly as others get it.
- **Curtain.** One shortcut hides everything when you need a moment. It also comes down by itself when the screen locks, the computer sleeps or something fails, and stays down until you lift it.
- **Two layouts.** Windows as they are on your screen, or only the active one.
- **English, Polish, Simplified Chinese and Russian.** Light and dark theme.

| Light | Dark | Curtain down |
|---|---|---|
| <img src="docs/images/panel-light.png" width="270" alt="The panel in the light theme"> | <img src="docs/images/panel-dark.png" width="270" alt="The panel in the dark theme"> | <img src="docs/images/curtain.png" width="270" alt="The panel with the curtain down"> |

## Install

1. Download `ShareShield-Setup` from the [latest release](../../releases/latest). It needs no administrator rights.
2. Windows may say "Windows protected your PC". The program has no paid signing certificate, so SmartScreen does not know it. Choose **More info**, then **Run anyway**. You can compare the file with `SHA256SUMS.txt` first.
3. Choose your windows, open the stage, and pick **ShareShield Stage** in your meeting app.

`ShareShield-Portable` is a single file that runs without installing and keeps its settings next to itself.

Works on Windows 11 and Windows 10 version 2004 or later, 64-bit. Developed and tested on Windows 11.

## Shortcuts and background

| Shortcut | Action |
|---|---|
| `Win + Alt + S` | Open the panel |
| `Win + Alt + C` | Lower or lift the curtain |

If another program already uses one of them, ShareShield switches to `Ctrl + Alt + Shift + S` or `C` and tells you in settings. You can also record your own.

On first start you decide whether the app runs in the background. If you say no, nothing starts with Windows and nothing stays after you close the window.

## Privacy and limits

- Only the windows you choose are captured. The whole screen never is.
- Pictures stay in memory. Nothing is recorded or sent, and the app makes no network connections.
- ShareShield does not inject code into other programs or change their windows.

What it cannot do:

- **Share the stage window, not your entire screen.** ShareShield cannot protect a full-screen share.
- Anything private inside a window you chose, such as another browser tab, is visible.
- Sound is not part of the stage. Your meeting app handles it.
- Windows that block capture, such as some video players, appear black.
- Some programs stop redrawing when other windows cover them completely, so their picture may freeze until they are visible again.
- Menus reach the stage only when it is certain they belong to a chosen window. Some custom menus stay hidden, and some Windows versions do not let menus be captured at all (seen on Windows Server 2025).

### Tested with

| Program | Result |
|---|---|
| Chrome, sharing a window through `getDisplayMedia` on a local test page | Works, also when other windows cover the stage |
| Microsoft Teams | Not tested |
| Zoom | Not tested |
| Google Meet | Not tested |
| Discord | Not tested |
| OBS Studio | Not tested |

Check a new meeting app in a test call before you rely on it.

## How is this different?

[Hidely](https://github.com/CodingRule/Hidely) and [Invisiwind](https://github.com/radiantly/Invisiwind) hide the windows you pick from a full-screen share. If you must share your entire screen, use one of them.

ShareShield works the other way round: nothing is visible until you add it, so a window you forgot about cannot slip in. The price is that you must share the stage window.

If you show only one program, sharing that single window in your meeting app is simpler and needs no extra tool.

## How it works

Every chosen window is captured on its own with Windows.Graphics.Capture. Direct3D 11 puts the pictures together in the stage window, which lies below all other windows and has the size of your monitor, so text stays sharp. Chosen windows are recognised by handle, process and start time, so a new window that reuses an old handle does not get in.

The rules that decide what may be on the stage live in `ShareShield.Core`, without any Windows code, and have their own tests. `tests/StageLab` opens artificial windows and checks the running program: secret windows are pure magenta, and the leak test looks for that colour in every pixel of every stage picture.

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
dotnet run --project src/ShareShield.App
dotnet test tests/ShareShield.Core.Tests
.\build.ps1   # portable program and installer, needs Inno Setup 6
```

## License

[MIT](LICENSE). The app includes the [Golos Text](https://github.com/googlefonts/golos-text) typeface under the SIL Open Font License. The Chinese installer texts come from [kira-96](https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation) under MIT.
