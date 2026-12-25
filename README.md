# Armoury Crate Mode Switcher

Use the system tray or keyboard shortcuts to select Silent, Performance, Turbo, Windows, or Manual when available on your ASUS laptop. The desktop context menu offers Silent, Performance, and Turbo. The switcher keeps the selected mode in sync with Armoury Crate and shows the native ASUS on-screen display when available.

[Download the latest Windows installer](https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest)

**Unofficial project.** This utility is independently maintained and has no affiliation, sponsorship, or endorsement from ASUS. References to ASUS and Armoury Crate identify the hardware and software it works with.

**For ASUS laptops whose Armoury Crate service exposes compatible operating modes.** Setup checks the ASUS manufacturer, 64-bit Windows, the running service and session endpoint, and published mode capabilities instead of requiring an exact model. Tested on the ROG Zephyrus M16 GU604VZ; other models have not yet been independently tested. The utility uses an undocumented ASUS interface, which may change with ASUS updates.

## Features

| Action | Shortcut |
| --- | --- |
| Silent | Ctrl+Alt+Shift+S |
| Performance | Ctrl+Alt+Shift+P |
| Turbo | Ctrl+Alt+Shift+T |
| Windows | Ctrl+Alt+Shift+W |
| Manual | Ctrl+Alt+Shift+M |

Starting with v2.0.0, all five shortcuts require Shift. Upgrading releases the previous Ctrl+Alt+S, Ctrl+Alt+P, and Ctrl+Alt+T combinations for other apps.

- Direct mode selection without cycling through intermediate modes.
- A windowless background helper starts at sign-in by default and handles requests immediately.
- The system tray displays the current mode even when the desktop right-click menu is disabled. Hover for its name. Left-click to choose a mode and see its registered hotkey. Right-click for **Launch Armoury Crate**, **Settings**, or **Exit**. Click the same button again to close its menu. If Windows puts the icon in the overflow menu, drag it next to the clock to keep it visible.
- On a [compatible ROG monitor](#proximity-sensor), right-click the tray icon to turn the proximity sensor off or on. The action is independent of the laptop's operating mode.
- Daily switching has no administrator prompt, confirmation dialog, or terminal window. Installation requires elevation once.
- The native ASUS on-screen display labels the Performance profile **Performance**.
- The independent **Armoury Crate Modes** submenu works even when Armoury Crate's Game Library menu is disabled. Choose **Automatic**, **Top**, or **Bottom** in setup or tray settings. With Nilesoft, Automatic places the submenu directly above ArmouryCrate when visible. It falls back to Unblock, an NVIDIA menu, or New, in that order, then to the middle if none are present.
- The desktop submenu marks the active mode with a dot. Nilesoft Shell 1.9 or later places it to the left of the mode icon. The standard Windows menu shows it after the mode name, for example **Performance  ●**. The tray picker uses radio buttons with Nilesoft and a trailing checkmark without it.
- Selection follows changes made through Armoury Crate and Fn+F5. The classic-menu watcher uses registry notifications, with a periodic service health check. Reopen the context menu to see the current selection.
- If several requests arrive during a switch, the helper applies the newest pending request after the current switch finishes.

## Tray settings

Right-click the tray icon and choose **Settings**. Changes save as you make them.

| Setting | Effect |
| --- | --- |
| **Enable hotkeys** | Controls all five shortcuts. The change takes effect immediately and is saved for the next launch. Hotkeys are enabled by default. |
| **Desktop right-click menu** | Shows or hides the **Armoury Crate Modes** submenu. When enabled, choose **Automatic**, **Top**, or **Bottom**. Your choice is saved when you hide the submenu and is remembered by setup. Reopen the desktop menu to see the change. |
| **Start with Windows** | Starts the switcher at sign-in. Turning it off leaves the current tray session running. Use **Start → ACMS → Launch ACMS** to reopen the app after signing out or choosing **Exit**. |
| **Left-click menu** | Check the supported modes you want to see. Profiles that Armoury Crate temporarily disables stay visible in gray. This leaves hotkeys, Start shortcuts, the desktop submenu, and the current mode indicator unchanged. |
| **Proximity sensor sensitivity** or **Proximity sensor distance** | Choose the setting to use the next time you turn the sensor on from the tray. The choice saves immediately and leaves the current monitor setting alone. |
| **Show tooltips** | Enables Windows notifications for successful changes. Turn it off to hide the choices below and keep their saved values. Errors still appear. |
| ↳ **Proximity sensor changes** | On by default. Shows a notification after the monitor confirms that you turned the sensor on or off from the tray. |
| ↳ **Operating mode changes** | Off by default. Shows a notification when the running tray app detects a switch to Silent, Performance, Turbo, Windows, or Manual, including switches made with Fn+F5 or Armoury Crate. |
| ↳ ↳ **Hide ASUS mode popup** | Off by default. Keeps the ASUS window hidden for mode changes, including Fn+F5, and sends a Windows notification. Other indicators in the same window wait about 150 ms. Overrides the HyperFan OSD filter while checked. |
| ↳ ↳ **Only when HyperFan OSD is off** | Appears when mode notifications are enabled and **Hide ASUS mode popup** is unchecked. Checked by default. ACMS sends the notification only if Armoury Crate explicitly reports HyperFan OSD is off. |

All supported modes start checked. For example, Turbo can appear grayed out on battery. If **Manual** is gray, configure and apply a Manual profile in Armoury Crate. The switcher uses that profile without editing fan curves or power limits. Manual becomes selectable as soon as the ASUS service enables it. If you hide everything, left-clicking offers a link back to Settings.

**Tablet/Vertical** appears as a checked, read-only item when ASUS detects that posture. The service controls it automatically on compatible devices. See [ASUS operating modes](https://www.asus.com/support/faq/1050463/) for model and power requirements.

## Proximity sensor

Enable **DDC/CI** on the monitor. The tray action appears only when ACMS detects one supported active display and reads a valid sensor state. The Settings section appears only when the sensor also supports preset selection. Reopen the tray menu after changing the monitor connection or DDC/CI setting.

| ROG display | Control | Verification |
| --- | --- | --- |
| PG34WCDM | **Low**, **Middle** (default), **High** on firmware MCM108 through a compatible NVIDIA display driver. With only the standard toggle available, turning on selects High. | Tested on hardware with MCM108 |
| PG39WCDM, PG32UCDM | On/off only. The tray shows **Turn on proximity sensor (High)** when the sensor is off. | High is expected from firmware analysis and has not been confirmed on hardware. |
| PG27UCDM, PG32UCDMR, XG27UCDMG, XG27AQDPG | Neo detection distance of **60 cm**, **90 cm** (default), or **120 cm**. The screen-off timer is preserved. | Experimental, based on firmware and simulated replies |

The tray shows the next preset when the sensor is off. The PG34WCDM reports only on/off over its standard interface, so ACMS cannot display the current sensitivity selected with the monitor joystick.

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
6. Left-click the tray icon to choose a mode or press Ctrl+Alt+Shift and the mode's first letter. If you enabled **Armoury Crate Modes**, open it from the desktop right-click menu. On the default Windows 11 menu, choose **Show more options** first.

By default, setup enables hotkeys and Windows startup, starts the app after installation, and adds Start menu shortcuts. The desktop shortcut starts unchecked every time you run setup. Select it during an upgrade to keep an existing shortcut created by setup. Setup remembers the hotkey, Windows startup, Start menu shortcut, and desktop menu preferences when you rerun it. The app launch checkbox applies to the current installation. The installer accepts `/MenuPosition=Auto`, `/MenuPosition=Top`, or `/MenuPosition=Bottom` and the standard Inno Setup silent switches.

To remove the utility, choose **Start → ACMS → Uninstall ACMS** or **Settings → Apps → Installed apps → Armoury Crate Mode Switcher → Uninstall** from the account that installed it. If you use Nilesoft, reload its menu afterward by holding Ctrl while right-clicking the desktop.

## Build

Run `Build.ps1` with Windows PowerShell to compile the windowless `AsusMode.exe`. To build the installer, install Inno Setup 6.6 or later and run `./Build-Installer.ps1 -Version 2.0.0`. The resulting installer is in `dist` and includes the compiled helper. Setup prepares the menu icons during installation.

On GitHub, the release workflow tests the installer and publishes it with the release notes from the annotated version tag.

## Selection and troubleshooting

The helper tracks the mode published by the ASUS service. The tray shows the app icon when the service is unavailable or the current mode cannot be identified. Changes made directly by another driver tool are not reliably tracked. Nilesoft reads the published mode when the menu opens. If the ASUS service stops, its last published value can remain visible.

The switcher stores diagnostic logs under `%LOCALAPPDATA%\ASUS Mode Shortcuts`. Logs stay on your PC after uninstall and can contain local file paths.

- `setup-result.txt`: timestamped setup stages and the installation result.
- `last-result.txt`: latest mode request and confirmation. Successful requests include `DispatchMs`, `ConfirmMs`, and `OsdMs`.
- `watcher-status.txt`: background listener and hotkey registration status.
- `watcher-error.txt`: watcher, menu, and diagnostics errors.

Other applications can reserve the same keyboard shortcuts. The helper retries unavailable hotkeys. The separate modes menu does not depend on ASUS maintaining its Game Library menu registration.

The Start menu option adds **Launch ACMS** and **Uninstall ACMS** under **Start → ACMS**. Upgrading removes the old launcher and individual mode shortcuts from **ASUS Mode Shortcuts**. If you skip both shortcut options, open `%LOCALAPPDATA%\Programs\Armoury Crate Mode Switcher\AsusMode.exe` to start the app manually. The elevated background helper and its support files stay under `%ProgramData%\ASUS Mode Shortcuts`. Full implementation notes, diagnostic commands, and removal instructions are in [README.txt](README.txt).

## Menu icons and ASUS popup

The helper executable, setup dialog, and **Armoury Crate Modes** submenu use the project's original app icon.

Setup uses the project's original mode icons by default. Select **Use Armoury Crate mode icons** under **Installation options** to copy and recolor available mode icons locally from the installed, ASUS-signed keyboard hotkey component. The ASUS icons follow the light or dark theme of the desktop submenu, tray icon, and tray mode picker. The option works with the desktop submenu disabled.

Setup remembers your icon choice and may ask you to confirm it during an upgrade. Silent setup uses ASUS icons only if you previously opted in. If the source is missing, setup disables the checkbox and uses the original icons. Clearing the checkbox and completing setup removes the locally extracted copies.

For Windows notifications alone, right-click the tray icon and open **Settings → Show tooltips → Operating mode changes → Hide ASUS mode popup**. This works while ACMS is running, including for changes made with Fn+F5 or in Armoury Crate. ACMS hotkeys can stay off. Selecting the active mode again does nothing.

ACMS keeps the shared ASUS popup window hidden before it draws. When ASUS shows an indicator, ACMS waits about 150 ms for a matching mode change before revealing it. A match keeps the popup hidden. Windows notifications go out as soon as ACMS detects the switch. An unusually late confirmation can still let a popup appear, and another indicator at the same instant can be hidden. Exiting ACMS or clearing the checkbox restores normal display.

Uncheck **Hide ASUS mode popup** to restore your saved HyperFan filter. In Armoury Crate 6.7.8, find **HyperFan OSD** under **Assistant → Scenario Profiles → ⋯**. This ASUS setting controls scenario profiles.

When conditional mode notifications are enabled and HyperFan OSD is off, ACMS uses a Windows notification and skips its extra ASUS popup request. ASUS may still display a popup independently. If the setting is on or unreadable, ACMS keeps the usual ASUS popup behavior. Uncheck **Only when HyperFan OSD is off** to receive Windows notifications alongside ASUS popups. Windows notification settings and Do not disturb can silence banners.

## License

The project’s original code, documentation, and icons are available under the [MIT License](LICENSE). The locally extracted mode icons and the native popup artwork come from the installed ASUS software and are outside the project's MIT license.

### Historical releases

The v1.0.0 and v1.1.0 source archives predate this project's MIT license and omit the ASUS icon files mentioned in their READMEs. The installer ZIPs for both versions have been retired.

The v1.12.0 and v1.12.4 installers can enable ASUS mode icons by default when the installed artwork is available. The [current installer](https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest) requires an opt-in.
