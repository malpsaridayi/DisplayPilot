<p align="center">
  <img src="src/DisplayPilot.App/Assets/DisplayPilot-logo.png" alt="DisplayPilot logo" width="220">
</p>

<h1 align="center">DisplayPilot</h1>

<p align="center">
  Switch between multi-monitor, console (TV) and custom display layouts on Windows 11 — safely.<br>
  <a href="README.tr.md">Türkçe</a> · English
</p>

DisplayPilot is a small WPF app for PCs that drive several monitors and a TV. You pair and name your displays once; after that a single click moves between **Multi-Screen**, **Console** (TV only) and your own **custom layouts**. Every switch is validated first, verified afterwards and rolled back automatically if something goes wrong.

![Overview](docs/images/overview-dark.png)

## Download

Get the latest build from the [**Releases** page](https://github.com/malpsaridayi/DisplayPilot/releases/latest):

- `DisplayPilot-<version>-setup.exe` – installer (recommended). No admin rights needed; installs per user, adds a Start menu entry and an uninstaller.
- `DisplayPilot-<version>-portable.zip` – no installation; unzip and run (the .NET runtime is included).

The executables are not code-signed, so Windows SmartScreen may warn on first run ("More info" → "Run anyway").

## Features

- **Display pairing** – identify each display, give it a name and a role (Monitor or Console/TV). Identical monitor models are told apart by their stored identity, not by model name, order or `\\.\DISPLAYx`.
- **Layouts** – Multi-Screen, Console, any subset of your monitors, and named custom layouts you save from the current setup. Custom profiles can be renamed or deleted.
- **Safe transitions** – pre-validation (`SDC_VALIDATE`), a snapshot of the working layout, post-apply verification and an independent recovery process (`DisplayPilot.Recovery.exe`). A global recovery hotkey (default `Ctrl+Alt+Shift+F12`) restores the layout from before the switch.
- **Startup layout** – each verified selection becomes the Windows startup layout, including the sign-in screen after a normal Restart. The optional tray action saves the three-monitor layout before shutting down so the next physical power-on starts on the monitors. A normal Windows Shut down does not provide this distinction.
- **Audio** – switching to Console selects the TV's audio output; switching back restores the previous one.
- **Tray menu** – a themed pop-up with the current layout and one-click switching.
- **Appearance** – light, dark or follow-Windows themes, six accent palettes, and five languages (Türkçe, English, Deutsch, Français, Español), all switchable at runtime.
- **Phone remote control (optional)** – switch layouts from your phone on the same network; off by default, local network only, QR pairing with approval on the PC.
- **In-app updates** – click the version number to check GitHub for a newer release; the installer is verified (SHA-256) before it runs.
- **Private by design** – no network access unless you ask for it: the optional remote control and the update check when you click the version. Errors, warnings and recoveries are logged locally and pruned after 30 days.

<table>
  <tr>
    <td><img src="docs/images/profiles-dark.png" alt="Monitors and profiles"></td>
    <td><img src="docs/images/settings-light.png" alt="Settings in the light theme"></td>
  </tr>
  <tr>
    <td align="center">Monitor selection, custom profiles, audio</td>
    <td align="center">Settings: themes, palettes, recovery</td>
  </tr>
  <tr>
    <td><img src="docs/images/startup-layout-dialog.png" alt="Startup layout confirmation"></td>
    <td align="center"><img src="docs/images/tray-menu.png" alt="Tray menu"></td>
  </tr>
  <tr>
    <td align="center">Explicit confirmation before touching the startup layout</td>
    <td align="center">Tray menu</td>
  </tr>
</table>

Device model names in the screenshots are blurred.

## Control it from your phone

Turn on **Remote control** in *Settings & Recovery*, scan the QR code with your phone's camera and approve the phone on the PC. The mobile page mirrors the app's theme and palette, and the phone can pick its own language.

<p align="center"><img src="docs/images/phone-overview.jpg" alt="Mobile page" width="280"></p>

- Off by default. Served over HTTPS on your local network only (private addresses); nothing is exposed to the internet.
- Pairing needs a one-time code (valid for 3 minutes) **and** your approval on the PC. Each phone gets its own key that you can remove at any time.
- A phone can switch layouts and request recovery; the next startup follows the selected policy. It cannot delete or rename profiles or pair displays.
- The page opens full screen on your first tap (toggle with the button at the top). It uses a certificate from a small local CA generated on this PC, so the browser asks you to accept it once. To run it as a real installed app without the address bar, download the local CA certificate from the link at the bottom of the page, install it on Android as a **CA certificate**, then choose **Install app** in the browser menu. The CA is restricted (name constraints) to private network addresses and its private key never leaves the PC.
- Windows Firewall may ask for permission the first time; allow private networks.

## Updates

Click the version number at the bottom left. DisplayPilot checks GitHub for a newer release, asks, downloads the installer, verifies its SHA-256 against the value published with the release, installs it silently and restarts. Your profiles and settings are kept. It only contacts GitHub when you click.

## Requirements

- Windows 11, x64
- To build: the .NET 10 SDK

## Build and test

```powershell
dotnet build DisplayPilot.sln -c Release
dotnet test tests\DisplayPilot.Core.Tests
dotnet test tests\DisplayPilot.App.Tests
dotnet test tests\DisplayPilot.Integrations.Tests
```

`tests\DisplayPilot.Windows.Tests` talks to your real display hardware (read and validate only). Run it deliberately; note that a solution-wide `dotnet test` includes it.

To create the release packages (portable and framework-dependent) use `packaging\Build-Release.ps1 -DotnetPath <path to dotnet.exe>`; the installer is built from `packaging\DisplayPilot.iss` with [Inno Setup 6](https://jrsoftware.org/isinfo.php). Usage notes (installation, recovery, logs) are in [`packaging/KULLANIM.md`](packaging/KULLANIM.md) (Turkish).

`DisplayPilot.App.exe` and `DisplayPilot.Recovery.exe` must stay in the same folder.

## Project layout

| Folder | Contents |
|---|---|
| `src/DisplayPilot.Core` | Models, identity matching, profile store, localization |
| `src/DisplayPilot.Windows` | Windows display configuration (CCD) interop, transitions, rollback |
| `src/DisplayPilot.Integrations` | Audio endpoints |
| `src/DisplayPilot.Remote` | Optional phone remote control: HTTPS server, pairing, mobile web page |
| `src/DisplayPilot.App` | WPF user interface |
| `src/DisplayPilot.Recovery` | Independent recovery tool |
| `tests/` | Unit tests |

## Data and privacy

Profiles, settings, paired-phone keys (stored as hashes) and logs live in `%LOCALAPPDATA%\DisplayPilot`. Nothing is uploaded; the only outgoing request is the update check you trigger yourself. Profiles contain your displays' device paths and are never part of this repository.

## Status and limitations

- The unit tests and the hardware tests (`DisplayPilot.Windows.Tests`, read and validate only) pass on the author's own setup (several monitors plus an HDMI TV), and no known issues are open. Other hardware is untested.
- Whether a TV reacts to power or input changes cannot be detected; DisplayPilot only manages Windows' display configuration.
- Translations were written with machine assistance and should be reviewed by native speakers.
- Use at your own risk: changing display topology can leave screens blank. Learn the recovery hotkey before you experiment.

## License

[MIT](LICENSE) © 2026 ALP SARIDAYI
