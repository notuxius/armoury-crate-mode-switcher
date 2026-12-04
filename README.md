# Armoury Crate Mode Switcher

Switch directly between Silent, Performance, and Turbo on compatible ASUS laptops using the system tray, hotkeys, Start menu shortcuts, or desktop context menu. The switcher keeps the selected mode in sync with Armoury Crate and shows the native ASUS on-screen display when available.

[Download the latest Windows installer](https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest)

**Unofficial project.** This utility is independently maintained and has no affiliation, sponsorship, or endorsement from ASUS. References to ASUS and Armoury Crate identify the hardware and software it works with.

**For ASUS laptops whose Armoury Crate service exposes compatible operating modes.** Setup checks the ASUS manufacturer, 64-bit Windows, the running service and session endpoint, and published mode capabilities instead of requiring an exact model. Tested on the ROG Zephyrus M16 GU604VZ; other models have not yet been independently tested. The utility uses an undocumented ASUS interface, which may change with ASUS updates.

## Features

| Action | Shortcut |
| --- | --- |
| Silent | Ctrl+Alt+S |
| Performance | Ctrl+Alt+P |
| Turbo | Ctrl+Alt+T |

- Direct mode selection without cycling through intermediate modes.
- A windowless background helper starts at sign-in by default and handles requests immediately.
- The system tray displays the current mode even when the desktop right-click menu is disabled. Hover for its name. Left-click to choose a mode. Right-click for **Settings** or **Exit**. Click the same button again to close its menu. If Windows puts the icon in the overflow menu, drag it next to the clock to keep it visible.
- Daily switching has no administrator prompt, confirmation dialog, or terminal window. Installation requires elevation once.
- The native ASUS on-screen display labels the Performance profile **Performance**.
- The independent **Armoury Crate Modes** submenu works even when Armoury Crate's Game Library menu is disabled. Choose **Automatic**, **Top**, or **Bottom** in setup or tray settings. With Nilesoft, Automatic places the submenu directly above ArmouryCrate when visible. It falls back to Unblock, an NVIDIA menu, or New, in that order, then to the middle if none are present.
- With Nilesoft Shell 1.9 or later, a filled badge marks the active mode in the desktop submenu, and a radio button marks it in the tray picker. Without Nilesoft, both menus use a trailing checkmark and Automatic uses Windows' default placement.
- Selection follows changes made through Armoury Crate and Fn+F5. The classic-menu watcher uses registry notifications, with a periodic service health check. Reopen the context menu to see the current selection.
- If several requests arrive during a switch, the helper applies the newest pending request after the current switch finishes.

## Tray settings

Right-click the tray icon and choose **Settings**. Changes save as you make them.

| Setting | Effect |
| --- | --- |
| **Enable hotkeys** | Controls Ctrl+Alt+S/P/T. The change takes effect immediately and is saved for the next launch. Hotkeys are enabled by default. |
| **Desktop right-click menu** | Shows or hides the **Armoury Crate Modes** submenu. When enabled, choose **Automatic**, **Top**, or **Bottom**. Your choice is saved when you hide the submenu and is remembered by setup. Reopen the desktop menu to see the change. |
| **Start with Windows** | Starts the switcher at sign-in. Turning it off leaves the current tray session running. Use an installed shortcut to reopen the app after signing out or choosing **Exit**. |

## Requirements

- 64-bit Windows on an ASUS computer with the compatible Armoury Crate operating-mode interface.
- ASUS System Control Interface, Armoury Crate, and their service/hotkey components installed and initialized.
- ASUS Optimization / AsusOSD enabled for the original popup.
- An administrator account for setup; a suitable AC adapter for Turbo mode.
- Windows .NET Framework, used by the prebuilt helper.

The Armoury Crate app window can remain closed after initialization, but its service and UserSessionHelper must be running. Nilesoft is optional and is not installed by this project. G-Helper is not required.

## Install

1. Install the ASUS prerequisites and open Armoury Crate once. Its Game Library right-click menu can remain disabled.
2. Download `Armoury-Crate-Mode-Switcher-v*-Setup.exe` from the [latest GitHub release](https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest).
3. Sign in to the Windows administrator account that will use the shortcuts, run the installer, and approve the Windows setup prompt. Review **ASUS software and artwork** for details on the service interface and local icon extraction, plus a link to ASUS's general software license. This page appears with either icon choice.
4. Choose your hotkey and desktop menu preferences. Under **Installation options**, choose your shortcuts and opt in to **Use Armoury Crate mode icons** if you want the installed ASUS artwork. On **Ready to Install**, set **Start with Windows** and **Start app after installation**, then click **Install**. Setup applies your startup choice and starts the tray app before showing **Finish** if you selected that option.
5. If Nilesoft is installed, hold Ctrl while right-clicking the desktop once to reload its configuration.
6. Left-click the tray icon to choose a mode or use Ctrl+Alt+S/P/T. If you enabled **Armoury Crate Modes**, open it from the desktop right-click menu. On the default Windows 11 menu, choose **Show more options** first.

By default, setup enables hotkeys and Windows startup, starts the app after installation, and adds Start menu shortcuts. The desktop shortcut starts unchecked every time you run setup. Select it during an upgrade to keep an existing shortcut created by setup. Setup remembers the hotkey, Windows startup, Start menu shortcut, and desktop menu preferences when you rerun it. The app launch checkbox applies to the current installation. The installer accepts `/MenuPosition=Auto`, `/MenuPosition=Top`, or `/MenuPosition=Bottom` and the standard Inno Setup silent switches.

To remove the utility, use **Settings → Apps → Installed apps → Armoury Crate Mode Switcher → Uninstall** from the account that installed it. If you use Nilesoft, reload its menu afterward by holding Ctrl while right-clicking the desktop.

## Build

Run `Build.ps1` with Windows PowerShell to compile the windowless `AsusMode.exe`. To build the release installer, install Inno Setup 6.6 or later and run `./Build-Installer.ps1 -Version 1.13.10` for this release. The resulting installer is in `dist` and includes the compiled helper. Setup prepares the menu icons during installation.

On GitHub, the release workflow tests the installer and publishes it with the release notes from the annotated version tag.

## Selection and troubleshooting

The helper tracks the mode published by the ASUS service rather than measuring firmware state independently. The tray shows the app icon while the service is unavailable, the mode is locked, or a profile such as Windows or Manual is selected. Changes made directly by another driver tool are not reliably tracked. Nilesoft reads the published mode when the menu opens; if the ASUS service stops, its last published value can remain visible.

The switcher stores diagnostic logs under `%LOCALAPPDATA%\ASUS Mode Shortcuts`. Logs stay on your PC after uninstall and can contain local file paths.

- `setup-result.txt`: timestamped setup stages and the installation result.
- `last-result.txt`: latest mode request and confirmation. Successful requests include `DispatchMs`, `ConfirmMs`, and `OsdMs`.
- `watcher-status.txt`: background listener and hotkey registration status.
- `watcher-error.txt`: watcher, menu, and diagnostics errors.

Other applications can reserve the same keyboard shortcuts. The helper retries unavailable hotkeys. The separate modes menu does not depend on ASUS maintaining its Game Library menu registration.

The Start menu option adds the app launcher and Silent, Performance, and Turbo shortcuts under **Start → ASUS Mode Shortcuts**. If you skip both shortcut options, open `%LOCALAPPDATA%\Programs\Armoury Crate Mode Switcher\AsusMode.exe` to start the app manually. The elevated background helper and its support files stay under `%ProgramData%\ASUS Mode Shortcuts`. Full implementation notes, diagnostic commands, and removal instructions are in [README.txt](README.txt).

## Menu icons and ASUS popup

The helper executable, setup dialog, and **Armoury Crate Modes** submenu use the project's original app icon.

Setup uses the project's original mode icons by default. Select **Use Armoury Crate mode icons** under **Installation options** to copy and recolor the Silent, Performance, and Turbo icons locally from the installed, ASUS-signed keyboard hotkey component. The ASUS icons follow the light or dark theme of the desktop submenu, tray icon, and tray mode picker. The option works with the desktop submenu disabled. Start shortcuts use the project's original icons.

Setup remembers your icon choice and may ask you to confirm it during an upgrade. Silent setup uses ASUS icons only if you previously opted in. If the source is missing, setup disables the checkbox and uses the original icons. Clearing the checkbox and completing setup removes the locally extracted copies.

Armoury Crate can show a popup when its service processes a shortcut or tray request. Armoury Crate 6.7.6 also has a **HyperFan OSD** toggle in the **⋯** menu under **Assistant → Scenario Profiles**. That ASUS setting applies to changes made by scenario profiles.

## License

The project’s original code, documentation, and icons are available under the [MIT License](LICENSE). The locally extracted mode icons and the native popup artwork come from the installed ASUS software and are outside the project's MIT license.

### Historical releases

The v1.0.0 and v1.1.0 source archives predate this project's MIT license and omit the ASUS icon files mentioned in their READMEs. The installer ZIPs for both versions have been retired.

The v1.12.0 and v1.12.4 installers can enable ASUS mode icons by default when the installed artwork is available. The [current installer](https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest) requires an opt-in.
