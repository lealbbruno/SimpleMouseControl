<p align="center"><img src="docs/images/logo.png" width="110" alt=""></p>
<h1 align="center">SimpleMouseControl</h1>
<p align="center">Logitech MX Master settings for Windows 11, without Logi Options+.<br><b>For the whole MX Master family</b></p>

<p align="center"><a href="https://github.com/lealbbruno/SimpleMouseControl/releases/latest/download/SimpleMouseControl-Setup.exe"><img src="docs/images/download.svg" width="300" alt="Download for Windows 11"></a></p>

<p align="center"><img src="docs/images/window.png" width="380" alt="Window listing the mice and their settings: volume, pointer speed, play and pause, smooth scrolling and ratchet"></p>

It lives in the tray and opens with one click. No account, no telemetry.

## Features

- **Play and pause** on the gesture, top and thumb buttons
- **Volume** on the thumb wheel, with adjustable speed and direction
- **Smooth scrolling** and pointer speed
- **Ratchet** that frees the wheel on a fast spin, with an adjustable release point
- **Separate settings** for each mouse, with its connection and battery status
- **Automatic updates**, which you can turn off

## Supported mice

| Model | Status |
|---|---|
| MX Master 2S | Tested over Bluetooth |
| MX Master 3S | Tested over Bluetooth and the Logi Bolt receiver |
| MX Master 4 | Tested over Bluetooth and the Logi Bolt receiver |
| MX Master (2015), MX Master 3, and the "for Mac" and "for Business" versions | Works, same controls as the models above |

## Install

Download `SimpleMouseControl-Setup.exe` from [Releases](https://github.com/lealbbruno/SimpleMouseControl/releases/latest) and run it. It installs for your user only, with no administrator rights. After that, new versions install by themselves.

The program is not digitally signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.

Requires 64-bit Windows 11 with the WebView2 Runtime, which Windows 11 already includes. The interface is in Portuguese when Windows is in Portuguese, and in English otherwise.

## Good to know

- Logi Options+ may compete for the mouse buttons. Uninstall it or turn on **Close Options+ whenever it opens**.
- The program adds itself to the Windows startup the first time it runs. Turn that off in the window or by right-clicking the tray icon.
- Using [Mouse without Borders](https://learn.microsoft.com/windows/powertoys/mouse-without-borders)? If scrolling or play and pause don't reach the other PC, turn **Start with Windows** off and on again while it is running. The program then opens as administrator, through a scheduled task, and Windows asks for permission only once. Without Mouse without Borders, administrator rights are never used.
- Firmware updates, Flow, per-app profiles and MX Master 4 haptics are not supported.
- Every hour, and when the window opens, it asks GitHub whether there is a newer version. With **Update automatically** on (the default), the new version installs while the window is closed and the program comes back in the tray. Otherwise an **Update** button installs it with one click. Your settings are kept.
- Settings and log are stored in `%LOCALAPPDATA%\SimpleMouseControl`. Uninstalling keeps them.

## Build

Visual Studio is not needed: the script uses the C# compiler included in Windows and downloads the WebView2 files from NuGet.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The program is created in `app`. To create the installer, open `installer.iss` in [Inno Setup 6](https://jrsoftware.org/isinfo.php) and compile it. The result goes to `dist`.

| Path | Contents |
|---|---|
| `src/SimpleMouseControl.cs` | The program, including the HID++ communication with the mouse |
| `src/mouse.html` | The interface, embedded in the program |
| `build.ps1` | Builds the program |
| `installer.iss`, `installer/` | Builds the installer |
| `docs/` | Download page |

Comments are in English; most names in the code are in Portuguese.

## License

[MIT](LICENSE): free to use, change and share, as long as the copyright notice stays.

---

Independent project, not affiliated with Logitech or Microsoft.
