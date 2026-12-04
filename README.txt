ASUS MODE SHORTCUTS - ARMOURY CRATE SERVICE EDITION

UNOFFICIAL PROJECT
This utility is independently maintained and has no affiliation, sponsorship,
or endorsement from ASUS. References to ASUS and Armoury Crate identify the
hardware and software it works with.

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

Ctrl+Alt+S: Silent.
Ctrl+Alt+P: Performance.
Ctrl+Alt+T: Turbo (requires a suitable AC power adapter).
The background helper registers the hotkeys directly for an immediate response.
Start > ASUS Mode Shortcuts also contains clickable mode entries.
The background helper starts automatically at sign-in; it has no visible window.
The tray displays the current mode even if the desktop menu is off. Hover for the
full name. Left-click to open the mode picker with the current mode marked.
Click the same mouse button again to close its tray menu.
Right-click and select Settings to toggle hotkeys, the desktop submenu, and
startup at sign-in. When the desktop submenu is enabled, choose Automatic,
Top, or Bottom for its position. The choice is saved even if you hide the
submenu and is remembered by setup.
Hotkeys are enabled by default. The Enable hotkeys checkbox
applies immediately and remembers the choice for the next launch.
Changes save immediately. Reopen the desktop menu to refresh it.
Turning off startup leaves the current tray session running. Exit stops the
helper and its hotkeys. Use an installed shortcut to restart the app, or open
AsusMode.exe in %LOCALAPPDATA%\Programs\Armoury Crate Mode Switcher.
If Windows puts the icon in the overflow menu, drag it next to the clock.
Daily use has no administrator prompt, confirmation dialog or terminal window.
Errors appear as a brief notification.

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

MENU CHECKMARK
With Nilesoft Shell 1.9 or later installed, a clipped-square badge on each
desktop submenu icon indicates selection. The tray mode picker uses the same
radio buttons as Settings. A filled center marks the active mode.
Setup adds one import for imports/asus-mode-radio.nss to Nilesoft's shell.nss,
backing up the previous config in the support folder. It does not install
Nilesoft or add the retired ASUS Mode root-menu cleanup rule.
After installation, hold Ctrl while opening the desktop context menu once
to reload the configuration. Automatic placement needs Nilesoft; Top/Bottom also work with Windows menus.
Without Nilesoft, both menus show a trailing text checkmark.

The watcher uses Windows registry notifications for Armoury Crate mode changes,
with a service health check every 15 seconds. It follows our shortcuts, Armoury
Crate UI selections and Fn+F5. The Armoury Crate app may remain open.
The tray follows the same state and shows the app icon for locked or unsupported
profiles or when the service is unavailable.
Reopen the context menu to see the updated checkmark.
Nilesoft reads Armoury Crate's published SelectedMode and IsLocked values
directly whenever the menu opens, avoiding a stale cached menu selection.
Every badge is hollow while IsLocked is set or Windows/Manual is selected.
If the ASUS service stops, its last published registry value may remain until
it restarts.
The mark clears when the service is unavailable, changing/locking its mode,
or reports Windows or Manual. This reflects ASUS service state, not independent
firmware telemetry. Changes made directly by a third-party driver tool cannot
be detected reliably. Polling only reads state; mode changes occur only in
response to an explicit hotkey, menu, tray or Start-entry request.

NATIVE ASUS POPUP AND MENU ICONS
The installed ASUS AsusOSD component draws the popup with its built-in artwork,
layout and animation. If a service popup was observed during the request, the
helper does not request another. Otherwise it requests the original popup
only after the service confirms the selected mode. No imitation popup is used.
ASUS Optimization / AsusOSD must remain enabled to display it.
The popup uses its own ASUS resources, not images in this package.
In Armoury Crate 6.7.6, Assistant > Scenario Profiles > More options > HyperFan
OSD controls popups for changes made by scenario profiles.

The helper executable, setup dialog, and Armoury Crate Modes submenu use the
project's original app icon in icons\App.ico.

Setup uses original project icons by default. Select Use Armoury Crate mode
icons to copy and recolor artwork locally from the installed, ASUS-signed
keyboard hotkey component for the desktop submenu, tray, and tray mode picker.
The option works with the desktop submenu off. Start shortcuts use original
project icons. Setup disables the option if the ASUS source is missing.

Setup remembers your icon choice and may ask you to confirm it during an
upgrade. Unattended setup uses ASUS icons only after an earlier opt-in.
Clear the box and finish setup to remove the extracted copies.

The original code, documentation, and icons are covered by the MIT License in
LICENSE. The extracted mode icons and native popup artwork come from installed
ASUS software and are outside the project's MIT license.

INSTALLATION AND WINDOWS REINSTALL
1. Download the Setup.exe asset from the GitHub releases page and keep a backup.
   https://github.com/notuxius/armoury-crate-mode-switcher/releases/latest
2. Install the ASUS System Control Interface driver and Armoury Crate for the
   laptop, including its service and ASUS hotkey/OSD components. Restart if asked.
3. Open Armoury Crate once. Its Game Library right-click menu can stay disabled.
4. Sign in to the Windows administrator account that will use these shortcuts.
   Run the setup executable and approve Windows' one-time
   setup prompt. Setup also supports updates of an existing installation.
   Review ASUS software and artwork, which links to ASUS's general software
   license.
   On Hotkeys and desktop right-click menu, choose whether to enable hotkeys
   and show the submenu. Choose Automatic, Top, or Bottom for its placement.
   New installations show it by default. On Installation options, choose
   which shortcuts and mode artwork to use. On Ready to Install, choose Start
   with Windows and Start app after installation before clicking Install.
   Setup applies the Windows startup choice and, if selected, starts the
   tray app before showing Finish.
   The Start menu option includes the app and all three mode shortcuts. Hotkeys,
   Windows startup, launch after setup, and Start menu shortcuts are checked by
   default. The desktop shortcut starts unchecked on every run. Select it during
   an upgrade to keep an existing shortcut created by setup. Setup remembers
   the other preferences. Launch after setup applies to the current run.
5. Use the three hotkeys or Armoury Crate Modes submenu entries. Other applications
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
helper registers Ctrl+Alt+S/P/T directly with Windows when enabled. Start links
and menu entries use --request to signal its per-user, per-session request slot.
The current user and SYSTEM can submit one of the three fixed modes. During a switch,
the newest pending request replaces older pending requests. The background
worker calls Armoury Crate's service and displays its original OSD. Error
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
Sign in to the Windows account that installed the utility. Open Settings,
choose Apps > Installed apps > Armoury Crate Mode Switcher and select Uninstall.
If you use Nilesoft, hold Ctrl while opening the desktop context menu once
after removal. Diagnostic logs and Nilesoft configuration backups remain on disk.

For an older installation made with Install.cmd, upgrade with the new installer
to register it in Installed apps. For manual removal of a legacy installation:

Open Task Scheduler as administrator, end and delete ASUS Mode Checkmark
Watcher, then delete these three tasks from the
Task Scheduler Library: ASUS Silent Mode, ASUS Performance Mode, ASUS Turbo Mode.
Delete ASUS Mode Shortcuts from the current user's Start menu Programs folder,
Armoury Crate Mode Switcher from %LOCALAPPDATA%\Programs, and the ASUS Mode
Shortcuts support folder under ProgramData.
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
