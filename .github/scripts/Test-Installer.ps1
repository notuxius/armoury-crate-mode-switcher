param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$UnsupportedHardware
)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '..\..'
foreach ($script in Get-ChildItem -LiteralPath $source -Filter '*.ps1' -File) {
    $parseErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$null, [ref]$parseErrors)
    if ($parseErrors) { throw ($parseErrors | Out-String) }
}

$installer = Get-Item -LiteralPath (Join-Path $source "dist\Armoury-Crate-Mode-Switcher-v$Version-Setup.exe")
if ($installer.VersionInfo.ProductVersion.Trim() -ne $Version) {
    throw "Installer ProductVersion does not match $Version."
}
$helper = Join-Path $source 'AsusMode.exe'
if ((Get-Item -LiteralPath $helper).VersionInfo.ProductVersion -cne $Version) {
    throw "Mode helper ProductVersion does not match $Version."
}
$log = Join-Path $env:TEMP ('armoury-setup-test-' + [Guid]::NewGuid().ToString('N') + '.log')
if ($UnsupportedHardware -and (Get-CimInstance Win32_ComputerSystem).Manufacturer -match 'ASUS|ASUSTeK') {
    throw 'Run the unsupported-hardware test on a non-ASUS Windows runner.'
}
$position = if ($UnsupportedHardware) { 'Bottom' } else { 'Invalid' }
$expected = if ($UnsupportedHardware) {
    'This package requires 64-bit Windows on an ASUS computer'
} else {
    'MenuPosition must be Auto, Top, or Bottom.'
}
$arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /MenuPosition=' + $position + ' /LOG="' + $log + '"'
$result = Start-Process -FilePath $installer.FullName -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($result.ExitCode -ne 7 -or -not (Select-String -LiteralPath $log -SimpleMatch $expected -Quiet)) {
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log | Out-Host }
    throw "Setup did not reject the test input as expected. Exit code $($result.ExitCode)."
}
if ($UnsupportedHardware -and -not (Select-String -LiteralPath $log -SimpleMatch 'STAGE Checking Windows and ASUS hardware...' -Quiet)) {
    throw 'The installer did not capture the PowerShell compatibility stage.'
}
Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256

# Construct the real menus without registering hotkeys, showing a tray icon or launching ASUS software.
Add-Type -AssemblyName System.Windows.Forms
$trayType = [Reflection.Assembly]::LoadFrom($helper).GetType('ModeTray', $true)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$tray = [Activator]::CreateInstance($trayType, $instance, $null, @([Action[int]]{}, [Action]{}, $null), $null)
try {
    $actions = $trayType.GetField('actionMenu', $instance).GetValue($tray)
    $picker = $trayType.GetField('modeMenu', $instance).GetValue($tray)
    if ($actions.Items.Count -ne 4 -or $actions.Items[0].Text -cne 'Launch Armoury Crate' -or
        $actions.Items[1].Text -cne 'Settings' -or $actions.Items[2] -isnot [Windows.Forms.ToolStripSeparator] -or
        $actions.Items[3].Text -cne 'Exit') {
        throw 'The tray action menu has an unexpected order.'
    }
    $picker.PerformLayout()
    $rowHeight = [Math]::Round(32 * $picker.DeviceDpi / 96.0)
    if ($picker.Items[0].Height -ne $rowHeight) { throw 'The text-only tray row changed height.' }
    # Mode artwork is loaded on installation. Use a same-size action icon to measure a populated row.
    $picker.Items[0].Image = $actions.Items[0].Image
    foreach ($menu in $actions, $picker) {
        $menu.PerformLayout()
        $scale = $menu.DeviceDpi / 96.0
        if ($menu.Font.SizeInPoints -ne [Drawing.SystemFonts]::MenuFont.SizeInPoints -or
            $menu.ImageScalingSize.Height -ne [Math]::Round(20 * $scale) -or
            $menu.Items[0].Height -ne $rowHeight) {
            throw 'Expected both tray menus to use the Windows menu font and 32-pixel rows at 100%.'
        }
    }
    $icon = $actions.Items[0].Image
    if ($icon.Height -ne $actions.ImageScalingSize.Height -or $icon.Width -ne $icon.Height) {
        throw 'The launcher icon is missing or incorrectly sized.'
    }
} finally { $tray.Dispose() }
Write-Output 'Tray action order, launcher icon and menu sizing checks passed.'

. (Join-Path $source 'InstallerMenu.ps1')
$menuKey = 'HKCU:\Software\ArmouryCrateModesTest-' + [Guid]::NewGuid().ToString('N')
$desktopModes = [ordered]@{ Silent = 2; Performance = 4; Turbo = 8 }
try {
    Register-AsusModeDesktopMenu -Path $menuKey -Helper $helper -Position Bottom -Enabled $false
    $menu = Get-ItemProperty -LiteralPath $menuKey
    if ($menu.LegacyDisable -cne '1' -or $menu.Position -cne 'Bottom' -or $menu.ASUSModeShortcutsPosition -cne 'Bottom') {
        throw 'Setup did not hide the desktop submenu and save its placement.'
    }
    Register-AsusModeDesktopMenu -Path $menuKey -Helper $helper -Position Bottom -Enabled $true
    $menu = Get-ItemProperty -LiteralPath $menuKey
    if ($menu.PSObject.Properties['LegacyDisable'] -or $menu.Position -cne 'Bottom' -or -not $menu.SubCommands) {
        throw 'Setup did not show the desktop submenu at its saved placement.'
    }
    Register-AsusModeDesktopMenu -Path $menuKey -Helper $helper -Position Auto -Enabled $true
    $menu = Get-ItemProperty -LiteralPath $menuKey
    if ($menu.PSObject.Properties['Position'] -or $menu.ASUSModeShortcutsPosition -cne 'Auto') {
        throw 'Automatic placement did not clear the explicit Windows menu position.'
    }

    # Run the watcher's label update against a private CommandStore fixture.
    $refresh = $trayType.Assembly.GetType('ModeMenu').GetMethod('RefreshCommands', [Reflection.BindingFlags]'Static, NonPublic')
    $commands = Get-Item -LiteralPath $menuKey
    foreach ($mode in $desktopModes.Keys) {
        $entry = New-Item -Path "$menuKey\ASUSModeShortcuts.$mode"
        $entry.SetValue('ASUSModeShortcuts', '1')
        $entry.SetValue('MUIVerb', "$mode  $([char]0x2713)")
    }
    foreach ($selected in 'Silent','Performance','Turbo','Windows','Manual','') {
        [void]$refresh.Invoke($null, @($commands.PSObject.BaseObject, $selected))
        foreach ($mode in $desktopModes.Keys) {
            $entry = Get-Item -LiteralPath "$menuKey\ASUSModeShortcuts.$mode"
            $label = if ($selected -eq $mode) { "$mode  $([char]0x25CF)" } else { $mode }
            if ($entry.GetValue('MUIVerb') -cne $label -or $entry.GetValue('') -cne $label) {
                throw "Incorrect Windows dot for $mode with '$selected' selected."
            }
        }
    }
} finally {
    if (Test-Path -LiteralPath $menuKey) { Remove-Item -LiteralPath $menuKey -Recurse }
}

. (Join-Path $source 'InstallerRadio.ps1')
$fixture = Join-Path $env:TEMP ('armoury-radio-test-' + [Guid]::NewGuid().ToString('N'))
$imports = Join-Path $fixture 'imports'
New-Item -ItemType Directory -Path $imports | Out-Null
$config = Join-Path $fixture 'shell.nss'
$rule = Join-Path $imports 'asus-mode-radio.nss'
$other = "import 'imports/keep.nss'"
$import = "import 'imports/asus-mode-radio.nss'"
$remaining = $other + [Environment]::NewLine
$original = $remaining + $import + [Environment]::NewLine
$utf8 = [Text.UTF8Encoding]::new($true)
[IO.File]::WriteAllText($config, $original, $utf8)
[IO.File]::WriteAllText($rule, '// An unrelated rule')
Remove-AsusRadioMenu -Config $config -BackupFolder $fixture
if ([IO.File]::ReadAllText($config) -cne $original -or -not (Test-Path -LiteralPath $rule)) {
    throw 'Uninstall modified an unrelated rule or its import.'
}
Install-AsusRadioMenu -Config $config -SourceFolder $source -BackupFolder $fixture
$rules = [IO.File]::ReadAllText($rule) -split '(?m)^modify\('
foreach ($mode in $desktopModes.Keys) {
    $row = $rules | Where-Object { $_.StartsWith("in=""Armoury Crate Modes"" find='$mode' title=""$mode""") }
    if (-not $row -or -not $row.Contains("checked=(asus_modes_selected == $($desktopModes[$mode]) ? 2 : 0)") -or
        -not $row.Contains("ASUSModeShortcuts.$mode', (theme.islight ? 'IconLight' : 'IconDark')")) {
        throw "Nilesoft must give $mode a plain title, its full icon and a separate radio dot."
    }
}
Remove-AsusRadioMenu -Config $config -BackupFolder $fixture
$backup = Get-ChildItem -LiteralPath $fixture -Filter 'shell-before-uninstall-*.nss' -File
if ([IO.File]::ReadAllText($config) -cne $remaining -or
    (Test-Path -LiteralPath $rule) -or @($backup).Count -ne 1 -or
    [IO.File]::ReadAllText($backup.FullName) -cne $original) {
    throw 'Uninstall did not back up the config and remove only the package import and rule.'
}

. (Join-Path $source 'InstallerIcons.ps1')
# Require review when a packaged image changes. Only ACMS artwork belongs in the installer.
$images = @{
    'App.ico' = 'AFD4191803AD65B806D137D7304B424433EB694939AE26D9D0D122E8ED0EC4A1'
    'Wizard\Header.png' = '202661DE5C2EA2311CE0A37A2B6F14FBC5B8C88C43E348CA6FC4D1286D942A98'
    'Wizard\Sidebar.png' = '020A9086FCC67E76720F8768120E809E9AF0615850502E40BC86E0A6F65C2DBE'
    'Actions\Exit.png' = '3870B152549259AFDD4CD118627A60AF9676CDD7E46B74523B572756FF304818'
    'Actions\Launch.png' = '91BDC6FC2CD83CBF9103CE40732D8931FB0EC5BB0F5F9FE7680E73484F97B48D'
    'Actions\Settings.png' = 'E92E8D4304CEE81B376283CF10BD7A397384F286F248A502A4D2A0F3EAB3A206'
    'Fallback\Manual.ico' = '43A34621FDA2B9E5F8D378608509EDFDD2BD70E080833408354B9F82D3EE2700'
    'Fallback\Performance.ico' = '067067F7FB0F3DAF03A7C8357A5595E3265C76AF185C2E7A4BBEBB0D920098BE'
    'Fallback\Silent.ico' = '344D882FF2B83A8FB19C6FB0D13C9BBE12CC0BDDCAFF92D1CB09E91C62AEFB3E'
    'Fallback\Tablet.ico' = '58857EFC4B0EA43291A36AEC7DE35727E8BD922CB16C49C4CDF44B120E6C84AA'
    'Fallback\Turbo.ico' = '9A1D7FFE16046AD785966AC1D2989CD0430D851EB7A8E17565144C3EBE4E709B'
    'Fallback\Windows.ico' = '60B99C18113EDB8564EE45CD07D5BCBF473DC0EE90F0FA78985773883D55AD5C'
}
foreach ($path in $images.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $source "icons\$path")).Hash -ne $images[$path]) {
        throw "Review the changed artwork before publication ($path)."
    }
}
# The action images travel inside the helper, outside Inno Setup's file list.
$resources = $trayType.Assembly.GetManifestResourceNames()
$expectedResources = $images.Keys | Where-Object { $_ -like 'Actions\*' } | ForEach-Object { Split-Path $_ -Leaf }
if (Compare-Object $expectedResources $resources -CaseSensitive) { throw 'Unexpected helper resources.' }
foreach ($name in $resources) {
    $stream = $trayType.Assembly.GetManifestResourceStream($name)
    try {
        if ((Get-FileHash -InputStream $stream).Hash -ne $images["Actions\$name"]) {
            throw "The embedded action icon differs from the reviewed image ($name)."
        }
    } finally { $stream.Dispose() }
}
foreach ($line in Get-Content -LiteralPath (Join-Path $source 'Installer.iss')) {
    if ($line -match '^(?:Source:\s*"([^"]+)"|(?:SetupIconFile|Wizard(?:Small)?ImageFile(?:DynamicDark)?)=(.+))') {
        $file = $Matches[1] + $Matches[2]
        if ($file -match '^icons\\(.+)$' -and $images.ContainsKey($Matches[1])) { continue }
        if ($file -notmatch '^(AsusMode\.exe|[A-Za-z]+\.ps1|asus-mode-radio\.nss|LICENSE)$') {
            throw "Unexpected installer input $file."
        }
    }
}
foreach ($file in 'Installer.iss','InstallerMenu.ps1','InstallerIcons.ps1','Setup.ps1','AsusMode.cs') {
    if (Select-String -LiteralPath (Join-Path $source $file) -Pattern 'ATKOSD2Help|Use Armoury Crate mode &?icons|Install-AsusModeArtwork') {
        throw "ASUS extraction or its installer option returned in $file."
    }
}

$icons = Join-Path $fixture 'icons'
New-Item -ItemType Directory -Path $icons | Out-Null
$modes = @('Silent', 'Performance', 'Turbo', 'Windows', 'Manual', 'Tablet')
$oldIcon = Join-Path $icons 'Silent-menu-asus6.ico'
[IO.File]::WriteAllText($oldIcon, 'Legacy icon')
[IO.File]::WriteAllText((Join-Path $icons 'Performance-radio-Dark-on.png'), 'Legacy badge')
[IO.File]::WriteAllText((Join-Path $icons 'Turbo-radio-Light-off.png'), 'Legacy badge')
foreach ($mode in $modes) {
    foreach ($theme in 'light','dark') {
        [IO.File]::WriteAllText((Join-Path $icons "$mode-$theme-asus6.ico"), 'Stale artwork')
    }
}
[IO.File]::WriteAllText((Join-Path $icons 'Silent-tray-asus6.ico'), 'Old tray icon')
$unrelated = Join-Path $icons 'Other-light-asus6.ico'
[IO.File]::WriteAllText($unrelated, 'Keep')
Install-AsusModeIcons -Destination $icons
Install-AsusModeIcons -Destination $icons
if ([IO.File]::ReadAllText($unrelated) -cne 'Keep') { throw 'Upgrade changed an unrelated icon.' }
Remove-Item -LiteralPath $unrelated
if (Get-ChildItem -LiteralPath $icons -Filter '*-radio-*.png') {
    throw 'Setup left the obsolete desktop badges behind.'
}
foreach ($mode in $modes) {
    $installed = Join-Path $icons "$mode-menu-asus6.ico"
    $originalIcon = Join-Path $source "icons\Fallback\$mode.ico"
    if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $originalIcon).Hash) {
        throw "Setup did not install the project's original $mode icon."
    }
    foreach ($variant in 'tray', 'light', 'dark') {
        if (Test-Path -LiteralPath (Join-Path $icons "$mode-$variant-asus6.ico")) {
            throw "Setup left $variant artwork for $mode after the upgrade."
        }
    }
    Remove-Item -LiteralPath $installed
}
[IO.Directory]::Delete($icons)

Remove-Item -LiteralPath $config, $backup.FullName, $log
[IO.Directory]::Delete($imports)
[IO.Directory]::Delete($fixture)
Write-Output 'Installer version, preflight refusal, mode icons, radio indicators, desktop menu settings, and Nilesoft cleanup checks passed.'
