function Install-AsusModeIcons {
    param([string]$Destination)

    foreach ($mode in 'Silent','Performance','Turbo','Windows','Manual','Tablet') {
        $source = Join-Path $PSScriptRoot "icons\Fallback\$mode.ico"
        Copy-Item -LiteralPath $source -Destination (Join-Path $Destination "$mode-menu-asus6.ico") -Force

        # Remove only files created by earlier versions of the switcher.
        foreach ($theme in 'light','dark') {
            [IO.File]::Delete((Join-Path $Destination "$mode-$theme-asus6.ico"))
        }
        if ($mode -in 'Silent','Performance','Turbo') {
            [IO.File]::Delete((Join-Path $Destination "$mode-tray-asus6.ico"))
            foreach ($theme in 'Light','Dark') {
                [IO.File]::Delete((Join-Path $Destination "$mode-radio-$theme-on.png"))
                [IO.File]::Delete((Join-Path $Destination "$mode-radio-$theme-off.png"))
            }
        }
    }
}
