ASUS MODE SHORTCUTS - ARMOURY CRATE SERVICE EDITION

UNOFFICIAL PROJECT
This utility is independently maintained and has no affiliation, sponsorship,
or endorsement from ASUS. References to ASUS and Armoury Crate identify the
hardware and software it works with. ASUS, ROG and Armoury Crate are trademarks
of ASUSTeK Computer Inc. or its affiliates.

For ASUS laptops with compatible Armoury Crate operating-mode services.
Tested on ASUS ROG Zephyrus M16 GU604VZ; other models are not independently tested.

DAILY USE
Right-click an empty area of the desktop, choose Show more options if shown,
then Armoury Crate Modes > Silent, Performance, or Turbo.
Setup offers Automatic, Top, or Bottom placement for this separate submenu.
Automatic uses Nilesoft to place it immediately above ArmouryCrate. If that
menu is hidden, it stays before Unblock or the next NVIDIA/New entry in that
section. Without Nilesoft, Automatic uses the normal Windows menu position.
It works even when Armoury Crate's Game Library menu is disabled or recreated.
Setup offers an optional desktop shortcut to launch the app. Upgrading removes
our three commands from the old Game Library integration while retaining its
other entries.

Ctrl+Alt+Shift+S: Silent.
Ctrl+Alt+Shift+P: Performance.
Ctrl+Alt+Shift+T: Turbo (requires a suitable AC power adapter).
Ctrl+Alt+Shift+W: Windows.
Ctrl+Alt+Shift+M: Manual (configure and apply a profile in Armoury Crate first).
As of v2.0.0, every mode shortcut requires Shift.
The background helper registers the hotkeys directly for an immediate response.
Start > ACMS contains Launch ACMS and Uninstall ACMS.
The background helper starts automatically at sign-in; it has no visible window.
The tray displays the current mode even if the desktop menu is off. Hover for the
full name. Left-click to see the current mode and available hotkeys.
Right-click and choose Launch Armoury Crate to open the ASUS app from Start
without sending a mode request. Click the same mouse button again on the tray
icon to close either menu.
Right-click and select Settings to toggle hotkeys, the desktop submenu, and
startup at sign-in. When the desktop submenu is enabled, choose Automatic,
Top, or Bottom for its position. The choice is saved even if you hide the
submenu and is remembered by setup.
Choose About at the bottom left of Settings to see the installed version
and open the project on GitHub. Press Escape to return to Settings.
Under Left-click menu, check the supported modes to show in the tray picker.
All start checked. The picker grays out unavailable profiles and remembers your
choices across power changes and restarts. Hiding an item leaves the tray
status, hotkeys, Start shortcuts and desktop submenu unchanged.
Hotkeys and the tray can select a profile only when Armoury Crate enables it.
Tablet/Vertical is a read-only indicator for automatic posture changes.
Hotkeys are enabled by default. The Enable hotkeys checkbox
applies immediately and remembers the choice for the next launch.
Changes save immediately. Reopen the desktop menu to refresh it.
Turning off startup leaves the current tray session running. Exit stops the
helper and its hotkeys. Choose Launch ACMS to restart the app, or open
AsusMode.exe in %LOCALAPPDATA%\Programs\Armoury Crate Mode Switcher.
If Windows puts the icon in the overflow menu, drag it next to the clock.
Daily use has no administrator prompt, confirmation dialog or terminal window.
Errors appear as a brief notification.

WINDOWS NOTIFICATIONS AND ASUS MODE POPUPS
Tray Settings has separate sections for Windows notifications and ASUS mode
popups. Turning either one off leaves the other independent. Errors still
appear. Windows can silence banners in Do not disturb.
- Operating mode changes starts unchecked. Enable it to follow switches
  between Silent, Performance, Turbo, Windows and Manual while the tray
  app is running, including changes made in Armoury Crate or with Fn+F5.
  Startup, repeated selections and posture changes stay silent in Windows.
- Only when ASUS mode popups are hidden starts checked. Clear it to receive
  a Windows notification for every confirmed mode change.

Under ASUS mode popups, choose which switches to hide.
- Hide for all mode changes covers every switch the service reports, including
  ACMS, Fn+F5, Armoury Crate and automatic profile changes.
- Hide for the ASUS mode key applies only to Fn+F5. Other mode changes
  keep their ASUS popups unless Hide for all mode changes is checked.
  - Only when HyperFan OSD is off starts checked. It hides the Fn+F5 popup
    only when Armoury Crate reports HyperFan OSD is off. Clear this option
    to always hide the Fn+F5 popup. The line below the checkbox shows
    whether HyperFan OSD is on, off or unavailable, even if you clear the
    checkbox. Click Scenario Profiles on that line to open the page in
    Armoury Crate, then choose More options > HyperFan OSD. Unchecking
    Hide for the ASUS mode key hides both lines and deactivates this
    option without clearing its saved value.
Hide for all mode changes and Hide for the ASUS mode key start unchecked.
Hide for all mode changes overrides both other choices and remembers them.
When ASUS popups are hidden, enable Operating mode changes for Windows
notifications alone or disable it for silent switches. Keep ACMS running.
ACMS hotkeys can stay off.
After an upgrade, the previous Hide ASUS mode popup choice applies even if
Windows notifications are off. The previous notification filter carries
over to Only when ASUS mode popups are hidden.
ACMS saves these choices in HKCU\Software\ASUSModeShortcuts\Tooltips.

MODE SWITCHING AND ARMOURY CRATE UI
The helper now requests the whole profile through Armoury Crate's service.
It no longer writes directly to the ASUS driver. The service applies its
normal profile settings and updates the selected mode in the Armoury Crate UI.
ArmouryCrateService and its UserSessionHelper must be running. The Armoury
Crate app window can be closed. Open the app once after installing it so
operating modes are initialized.

The helper uses ASUS's registered external-program message, verified against
the installed ThrottlePlugin, and confirms the result through the service's
published External.SelectedMode state. Locked or unavailable modes are rejected.
Requests select a mode directly; they do not cycle through other modes.
The deliberate one-second confirmation delay has been removed. The helper
continues as soon as ASUS reports the requested mode, with a bounded timeout
if the service does not respond. ASUS still takes time to apply profile settings.
There is no direct-driver fallback that would leave the app out of sync.
This is an undocumented ASUS interface; future ASUS updates may need changes.

MENU SELECTION
With Nilesoft Shell 1.9 or later, the desktop submenu shows a radio dot to
the left of the active mode's icon. The tray mode picker uses the same
radio buttons as Settings.
Setup adds one import for imports/asus-mode-radio.nss to Nilesoft's shell.nss,
backing up the previous config in the support folder. It does not install
Nilesoft or add the retired ASUS Mode root-menu cleanup rule.
After installation, hold Ctrl while opening the desktop context menu once
to reload the configuration. Automatic placement needs Nilesoft; Top/Bottom also work with Windows menus.
Without Nilesoft, the Windows desktop submenu shows a dot after the active
mode's name. The tray picker uses a trailing checkmark.

The watcher uses Windows registry notifications for Armoury Crate mode changes,
with a service health check every 15 seconds. It follows our shortcuts, Armoury
Crate UI selections and Fn+F5. The Armoury Crate app may remain open.
The tray uses External.DisplayModes for both Settings and the picker.
External.EnabledModes controls which profiles you can select. If DisplayModes is absent,
the helper uses EnabledModes for both. It saves unchecked items in the
HiddenTrayModes value under HKCU\Software\ASUSModeShortcuts.
The service accepts Windows, Silent, Performance, Turbo and Manual requests.
Tablet/Vertical follows ASUS posture flags when published. On ROG Flow
systems without these flags, the helper infers tablet posture from an ASUS
mode lock together with the Windows slate indicator. A lock alone is
insufficient. The tray shows the app icon if the mode cannot be identified.
Reopen the context menu to see the updated dot.
Nilesoft reads Armoury Crate's published SelectedMode and IsLocked values
directly whenever the menu opens, avoiding a stale cached menu selection.
The dot disappears while locked or outside the three desktop modes.
If the ASUS service stops, its last published registry value may remain until
it restarts.
The classic desktop dot clears when the service is unavailable, locked
or outside those three modes. This reflects ASUS service state, not independent
firmware telemetry. Changes made directly by a third-party driver tool cannot
be detected reliably. Polling only reads state; mode changes occur only in
response to an explicit hotkey, desktop menu or tray request.

NATIVE ASUS POPUP AND MENU ICONS
The installed ASUS AsusOSD component draws the popup with its built-in artwork,
layout and animation. If a service popup was observed during the request, the
helper does not request another. Otherwise it requests the original popup
only after the service confirms the selected mode. No imitation popup is used.
ASUS Optimization / AsusOSD must remain enabled to display it.
The popup uses its own ASUS resources, not images in this package.
On Armoury Crate's Home page, the tray app requests the native popup as
soon as the service confirms each new selection. It reuses a visible ASUS
indicator and updates its own previous Home label on rapid clicks.
Clicking the active mode again has no effect. The 150 ms hold below still
applies while ACMS is actively filtering Fn+F5.
ACMS checks the foreground app, so automatic changes while Armoury Crate
is in front can also trigger this behavior.
When hiding all mode popups, the running tray app skips its own popup request
and ignores repeat selections of the active mode.
To hide a popup, ACMS pairs a confirmed mode change with a show event from the
same-session AsusOSD window (CNewOsd) within 450 ms in either order.
If Fn+F5 arrives after a Home popup request, ACMS can hide both the request
and the key's own indicator. A new allowed selection ends that suppression.
ACMS gives the idle window an empty region before the first frame. A
matched popup is dismissed while still masked. ACMS reveals an unmatched
indicator after about 150 ms and restores the mask when the window hides.
Windows mode notifications do not wait for this timer. A confirmation
arriving after 150 ms may allow a flash. An unrelated indicator coinciding
with a mode change can be hidden. ACMS leaves existing custom regions alone.
Exiting normally removes the mask. If ACMS was
forcibly stopped, relaunch it to recover any mask left on the ASUS window.

In Armoury Crate 6.7.8, Assistant > Scenario Profiles > More options > HyperFan
OSD controls popups for scenario profiles. The Settings link launches the
installed app with the argument "ArmouryCrate e:ScenarioProfilePage".
If another version opens Home, use the path above.

ACMS reads the shared isShowOperatingModeOSD value from the app's
LocalState\ScenarioProfile\Config\CacheConfig.json file for all scenario
profiles. The link opens the page without selecting or applying a profile.
Only when HyperFan OSD is off requires an explicit false. A missing or
unreadable setting leaves the other popup rules in effect. ACMS never
changes Armoury Crate's preference.

Fn+F5 filtering uses AsusAtkWmiEvent 174 in root\wmi. The key event and a
confirmed switch must match within 450 ms. Models without that ASUS event
can still use Hide for all mode changes. It uses service state directly
and requires no key event.

The helper executable, setup dialog, and Armoury Crate Modes submenu use the
project's original app icon in icons\App.ico.

Version 3.0.2 adds silver mode and tray action icons. The radio buttons in
the tray picker and Settings share a faceted outline with the checkboxes
in Settings. The app logo and native ASUS popup are unchanged.

Starting with v3.0.0, the tray, mode picker and desktop menu use only the
project's mode icons. Upgrading removes icon copies made by earlier versions
and clears the old icon preferences. Remove -ArmouryCrateIcons from scripts
that call Setup.ps1. The native ASUS popup remains available.

The project's original code, documentation and icons are covered by the MIT
License in LICENSE. The popup artwork belongs to ASUS or its licensors and
is outside that license.

INSTALLATION AND WINDOWS REINSTALL
1. Download the Setup.exe asset from the GitHub releases page and keep a backup.
   https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest
2. Install the ASUS System Control Interface driver and Armoury Crate for the
   laptop, including its service and ASUS hotkey/OSD components. Restart if asked.
3. Open Armoury Crate once. Its Game Library right-click menu can stay disabled.
4. Sign in to the Windows administrator account that will use these shortcuts.
   Run the setup executable and approve Windows' one-time
   setup prompt. Setup also supports updates of an existing installation.
   Review ASUS software and trademarks, which links to ASUS's general software
   license.
   On Hotkeys and desktop right-click menu, choose whether to enable hotkeys
   and show the submenu. Choose Automatic, Top, or Bottom for its placement.
   New installations show it by default. On Installation options, choose
   which shortcuts to add. On Ready to Install, choose Start
   with Windows and Start app after installation before clicking Install.
   Setup applies the Windows startup choice and, if selected, starts the
   tray app before showing Finish.
   Setup removes the old launcher and mode links from ASUS Mode Shortcuts
   and keeps unrelated entries. The Start menu option adds the ACMS folder.
   Hotkeys, Windows startup, launch after setup, and Start menu shortcuts are
   checked by default. The desktop shortcut starts unchecked. Select it during
   an upgrade to keep an existing shortcut created by setup. Setup remembers
   the other preferences. Launch after setup applies to the current run.
5. Use the five hotkeys, tray or Armoury Crate Modes submenu. Other applications
   can reserve the same keys; watcher-status.txt lists each registration result.
   The helper retries keys that are temporarily unavailable.

Copying only .lnk shortcuts is insufficient. Setup recreates their scheduled
tasks and support files.
Setup checks for ASUS hardware, 64-bit Windows, the running Armoury Crate
service/session endpoint and published operating-mode capabilities. It does not
require an exact model. This is not a universal fan controller: incompatible
service interfaces are rejected, and unavailable modes are rejected per request.
The ASUS OSD is optional at runtime and may differ across ASUS software versions.

The installer accepts /MenuPosition=Auto, /MenuPosition=Top, or
/MenuPosition=Bottom to preselect the placement. For unattended setup, use
/VERYSILENT /SUPPRESSMSGBOXES /NORESTART. It uses the saved preferences and
starts the app after installation.
The one-time Windows elevation prompt may still appear during installation.

IMPLEMENTATION AND DIAGNOSTICS
Start menu launcher: %LOCALAPPDATA%\Programs\Armoury Crate Mode Switcher.
Elevated background helper and support files: %ProgramData%\ASUS Mode Shortcuts.
The ASUS Mode Checkmark Watcher task starts --watch at login when its sign-in
trigger is enabled. The Start entry can run the task on demand. The resident
helper registers Ctrl+Alt+Shift+S/P/T/W/M directly with Windows when enabled. Desktop
menu entries use --request to signal its per-user, per-session request slot.
The current user and SYSTEM can submit a fixed profile index. During a switch,
the newest pending request replaces older pending requests. The background
worker calls Armoury Crate's service and requests the OSD when enabled. Error
popups run independently so the worker can take the next request immediately.
Three on-demand scheduled mode tasks remain as a recovery path if the resident
helper is absent. They have no automatic triggers and are not used for normal
switches. No shell or script interpreter runs during daily use, and no G-Helper
or additional third-party app is required.

The installer includes a windowless helper built for Windows .NET Framework.
Setup protects the installed files and creates the tasks and shortcuts. It uses
native 64-bit Windows PowerShell. Setup requires
the initialized Armoury Crate service endpoint and its published mode state.
During unattended installation, setup confirms the watcher is listening with
the chosen hotkey setting.
It does not patch ASUS binaries, edit ASUS's selected-mode registry values,
or stop/restart ASUS services to force a refresh.

Logs under %LOCALAPPDATA%\ASUS Mode Shortcuts:
setup-result.txt: installation result.
last-result.txt: most recent mode request, including DispatchMs (from the hotkey
handler or helper entry to worker dispatch), ConfirmMs (dispatch to ASUS mode
confirmation), and OsdMs (extra time to observe or request the native OSD).
These timings start inside the helper and end before hardware settling.
watcher-status.txt: request listener status, process ID and hotkey status.
watcher-error.txt: watcher, menu, and diagnostics errors.

--check validates the service endpoint and mode information without switching.
--osd-test Silent/Performance/Turbo displays only a popup, with no mode change.
The diagnostic's exit code 0 confirms that the native popup window was visible.

REMOVAL
Sign in to the Windows account that installed the utility.
Select Start > ACMS > Uninstall ACMS or open Settings,
choose Apps > Installed apps > Armoury Crate Mode Switcher and select Uninstall.
If you use Nilesoft, hold Ctrl while opening the desktop context menu once
after removal. Diagnostic logs and Nilesoft configuration backups remain on disk.

For an older installation made with Install.cmd, upgrade with the new installer
to register it in Installed apps. For manual removal of a legacy installation:

Open Task Scheduler as administrator, end and delete ASUS Mode Checkmark
Watcher, then delete these three tasks from the
Task Scheduler Library: ASUS Silent Mode, ASUS Performance Mode, ASUS Turbo Mode.
Remove this app's links from ACMS or ASUS Mode Shortcuts in the current user's
Start menu Programs folder. Delete Armoury Crate Mode Switcher from
%LOCALAPPDATA%\Programs and the ASUS Mode Shortcuts folder under ProgramData.
To remove the modes submenu, delete this package-owned key:
HKEY_LOCAL_MACHINE\Software\Classes\Directory\Background\shell\ArmouryCrateModes
It has the ASUSModeShortcuts ownership marker and title Armoury Crate Modes.
Do not delete ASUS's GameLibrary key.
Remove these three package command keys under
HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell:
ASUSModeShortcuts.Silent, ASUSModeShortcuts.Performance, ASUSModeShortcuts.Turbo.
No ASUS driver needs to be removed.
If Nilesoft is installed, also remove the imports/asus-mode-radio.nss import
from shell.nss and the package-owned asus-mode-radio.nss file, then reload it.
