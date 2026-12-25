$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '..\..'
. (Join-Path $source 'InstallerShortcuts.ps1')

# Check the actual request indices without claiming global keys on a developer's desktop.
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $source 'AsusMode.exe')).Path)
$mode = $app.GetType('Mode', $true)
$hotkeys = $app.GetType('ModeHotkeys', $true)
$keys = $hotkeys.GetField('Keys', 'Static,NonPublic').GetValue($null)
$modifiers = $hotkeys.GetField('Modifiers', 'Static,NonPublic').GetRawConstantValue()
$profiles = $mode.GetField('Shortcuts', 'Static,NonPublic').GetValue($null)
$all = $mode.GetField('All', 'Static,NonPublic').GetValue($null)
$name = $mode.GetField('Name', 'Instance,NonPublic')
$names = ($profiles | ForEach-Object { $name.GetValue($_) }) -join ','
if ($modifiers -ne 0x4007 -or ($keys -join '') -cne 'SPTWM' -or $names -cne 'Silent,Performance,Turbo,Windows,Manual') {
    throw 'Unexpected hotkey mapping.'
}
for ($i = 0; $i -lt $keys.Length; $i++) {
    if ($profiles[$i] -ne $all[$i]) { throw "The tray and hotkey disagree at index $i." }
}

$root = Join-Path $env:TEMP ('acms-shortcuts-' + [guid]::NewGuid().ToString('N'))
$legacy = Join-Path $root 'ASUS Mode Shortcuts'
$start = Join-Path $root 'ACMS'
$options = @{
    Programs = $root
    Desktop = Join-Path $root 'Desktop'
    Launcher = Join-Path $root 'Launcher.exe'
    Helper = Join-Path $root 'AsusMode.exe'
    Uninstaller = Join-Path $root 'unins002.exe'
}
$shell = New-Object -ComObject WScript.Shell
[void][IO.Directory]::CreateDirectory($legacy)
try {
    foreach ($modeName in 'Silent','Performance','Turbo') {
        $link = $shell.CreateShortcut((Join-Path $legacy "ASUS $modeName Mode.lnk"))
        $link.TargetPath = $options.Launcher
        $link.Arguments = "--request $modeName"
        $link.Save()
    }
    $link = $shell.CreateShortcut((Join-Path $legacy 'Armoury Crate Mode Switcher.lnk'))
    $link.TargetPath = $options.Launcher
    $link.Arguments = '--start'
    $link.Save()

    foreach ($pass in 'upgrade', 'reinstall') {
        Set-AsusShortcuts -Changes @(Get-AsusShortcutChanges @options -StartEnabled $true)
        $items = Get-ChildItem -LiteralPath $start -Force | Sort-Object Name
        if (($items.Name -join ',') -cne 'Launch ACMS.lnk,Uninstall ACMS.lnk' -or
            (Test-Path -LiteralPath $legacy) -or (Test-Path -LiteralPath $options.Desktop)) {
            throw "Unexpected shortcut layout after $pass."
        }
        $launch = $shell.CreateShortcut($items[0].FullName)
        $remove = $shell.CreateShortcut($items[1].FullName)
        if ($launch.TargetPath -ne $options.Launcher -or $launch.Arguments -cne '--start' -or
            $remove.TargetPath -ne $options.Uninstaller -or $remove.Arguments -or $launch.Hotkey -or $remove.Hotkey) {
            throw "Incorrect shortcut targets after $pass."
        }
    }
    Set-AsusShortcuts -Changes @(Get-AsusShortcutChanges @options)
    if (Test-Path -LiteralPath $start) { throw 'Disabling Start shortcuts left the ACMS folder.' }

    [void][IO.Directory]::CreateDirectory($start)
    $unrelated = Join-Path $start 'Launch ACMS.lnk'
    $link = $shell.CreateShortcut($unrelated)
    $link.TargetPath = $options.Launcher
    $link.Arguments = '--other'
    $link.Save()
    try {
        Get-AsusShortcutChanges @options -StartEnabled $true
        throw 'An unrelated shortcut would be replaced.'
    } catch {
        if ($_.Exception.Message -notlike 'Setup cannot replace the unrelated shortcut*') { throw }
    }
    Set-AsusShortcuts -Changes @(Get-AsusShortcutChanges @options)
    if (-not (Test-Path -LiteralPath $unrelated)) { throw 'Cleanup deleted an unrelated link.' }
    Write-Output 'Five hotkey mappings, Start menu upgrade, reinstall, cleanup and ownership checks passed.'
} finally {
    foreach ($folder in $legacy, $start) {
        if (Test-Path -LiteralPath $folder) {
            Get-ChildItem -LiteralPath $folder -Filter '*.lnk' -File | Remove-Item
            [IO.Directory]::Delete($folder)
        }
    }
    [IO.Directory]::Delete($root)
}
