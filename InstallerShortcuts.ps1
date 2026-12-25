function Get-AsusUninstaller {
    $key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{0C9C3FF1-2E47-4D40-A351-B25B9CD7487B}_is1'
    $command = (Get-ItemProperty -LiteralPath $key -Name UninstallString -ErrorAction SilentlyContinue).UninstallString
    if (-not $command) { return }
    $path = $command.Trim('"')
    if ((Split-Path -Parent $path) -eq (Join-Path $env:ProgramFiles 'Armoury Crate Mode Switcher') -and
        (Split-Path -Leaf $path) -match '^unins\d+\.exe$' -and (Test-Path -LiteralPath $path -PathType Leaf)) {
        return $path
    }
}

# Resolve ownership before setup takes its rollback snapshot. Disabled entries are removed only if ours.
function Get-AsusShortcutChanges {
    param(
        [string]$Launcher, [string]$Helper, [string]$Uninstaller,
        [bool]$StartEnabled, [bool]$DesktopEnabled,
        [string]$Programs = [Environment]::GetFolderPath('Programs'),
        [string]$Desktop = [Environment]::GetFolderPath('Desktop')
    )
    $shell = New-Object -ComObject WScript.Shell
    $start = Join-Path $Programs 'ACMS'
    $legacy = Join-Path $Programs 'ASUS Mode Shortcuts'
    $links = @(
        @{ Folder = $start; Name = 'Launch ACMS'; Enabled = $StartEnabled; Target = $Launcher; Arguments = '--start' },
        @{ Folder = $legacy; Name = 'Armoury Crate Mode Switcher'; Target = $Launcher; Arguments = '--start' },
        @{ Folder = $Desktop; Name = 'Armoury Crate Mode Switcher'; Enabled = $DesktopEnabled; Target = $Launcher; Arguments = '--start' }
    )
    if ($Uninstaller) {
        $links += @{ Folder = $start; Name = 'Uninstall ACMS'; Enabled = $StartEnabled; Target = $Uninstaller; Arguments = '' }
    }
    foreach ($mode in 'Silent','Performance','Turbo') {
        foreach ($folder in $legacy, $Desktop) {
            $links += @{ Folder = $folder; Name = "ASUS $mode Mode"; Mode = $mode; Target = $Launcher; Arguments = "--request $mode" }
        }
    }
    foreach ($link in $links) {
        $folder = Get-Item -LiteralPath $link.Folder -Force -ErrorAction SilentlyContinue
        if ($folder -and (-not $folder.PSIsContainer -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            if ($link.Enabled) { throw "Setup cannot write shortcuts in $($link.Folder)." }
            continue
        }
        $link.Path = Join-Path $link.Folder ($link.Name + '.lnk')
        $item = Get-Item -LiteralPath $link.Path -Force -ErrorAction SilentlyContinue
        if ($item) {
            $owned = $false
            if (-not ($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint))) {
                $existing = $shell.CreateShortcut($link.Path)
                $owned = $existing.TargetPath -eq $link.Target -and $existing.Arguments -eq $link.Arguments
                if ($link.Mode) {
                    $owned = $owned -or ($existing.TargetPath -eq $Helper -and $existing.Arguments -eq $link.Arguments)
                    if ($existing.TargetPath -eq (Join-Path $env:SystemRoot 'System32\wscript.exe')) {
                        $script = Join-Path (Split-Path -Parent $Helper) ($link.Mode + '.vbs')
                        $oldSilent = Join-Path $env:ProgramData 'ASUS Silent Mode\Silent.vbs'
                        $owned = $existing.Arguments -like ('*"' + $script + '"*') -or
                            ($link.Mode -eq 'Silent' -and $existing.Arguments -like ('*"' + $oldSilent + '"*'))
                    }
                }
            }
            if (-not $owned) {
                if ($link.Enabled) { throw "Setup cannot replace the unrelated shortcut $($link.Path)." }
                continue
            }
        }
        if ($link.Enabled -or $item) {
            $link.RemoveEmptyFolder = $link.Folder -ne $Desktop
            $link
        }
    }
}

function Set-AsusShortcuts {
    param([array]$Changes)
    $shell = New-Object -ComObject WScript.Shell
    foreach ($link in $Changes) {
        if ($link.Enabled) {
            [void][IO.Directory]::CreateDirectory($link.Folder)
            $shortcut = $shell.CreateShortcut($link.Path)
            $shortcut.TargetPath = $link.Target
            $shortcut.Arguments = $link.Arguments
            $shortcut.WorkingDirectory = Split-Path -Parent $link.Target
            $shortcut.Description = if ($link.Arguments -eq '--start') { 'Start Armoury Crate Mode Switcher and its tray icon.' } else { 'Uninstall Armoury Crate Mode Switcher.' }
            $shortcut.Hotkey = ''
            $shortcut.Save()
        } else {
            Remove-Item -LiteralPath $link.Path
            if ($link.RemoveEmptyFolder -and -not (Get-ChildItem -LiteralPath $link.Folder -Force | Select-Object -First 1)) {
                [IO.Directory]::Delete($link.Folder)
            }
        }
    }
}
