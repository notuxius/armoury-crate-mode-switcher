# Simulate ASUS confirmations and settings without registering a tray icon or displaying notifications.
$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$type = $app.GetType('SwitchTooltips', $true)
$readOsd = $type.GetMethod('ReadHyperFanOsd', $instance)
$option = $app.GetType('TooltipOption', $true)
$mode = $app.GetType('Mode', $true)
$config = [IO.Path]::Combine($env:TEMP, 'acms-config-' + [guid]::NewGuid().ToString('N') + '.json')
$path = 'Software\ACMS-TooltipsTest-' + [guid]::NewGuid().ToString('N')
$key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($path)

function New-TestTooltips {
    [Activator]::CreateInstance($type, $instance, $null, @($key, $config), $null)
}
function Set-TestOption([string]$Name, [bool]$Value) {
    $type.GetMethod('Set', $instance).Invoke($tips, @($key, [Enum]::Parse($option, $Name), $Value))
}
$start = [DateTime]::UtcNow
function Assert-Mode([string]$Name, [bool]$Hide = $false, [bool]$Notify = $false, [int]$Ms = 0, [bool]$Available = $true,
        [Nullable[bool]]$CheckPopup = $null) {
    $selected = $null
    if ($Name) { $selected = $mode.GetField($Name, 'Static, NonPublic').GetValue($null) }
    $hyperFanOff = $readOsd.Invoke($tips, @()) -eq $false
    $result = $type.GetMethod('OnMode', $instance).Invoke($tips, @($Available, $selected, $hyperFanOff, $start.AddMilliseconds($Ms)))
    Assert-Feedback $result $Name $Hide $Notify
    if ($null -ne $CheckPopup -and [bool]([int]$result -band 4) -ne $CheckPopup) {
        throw "Expected a Home popup check = $CheckPopup for '$Name', got $result."
    }
}
function Assert-Feedback($Result, [string]$Name, [bool]$Hide, [bool]$Notify) {
    if ([bool]([int]$Result -band 1) -ne $Hide -or [bool]([int]$Result -band 2) -ne $Notify) {
        throw "Expected hide=$Hide, notify=$Notify for '$Name', got $Result."
    }
    if ($Notify -and $type.GetProperty('Message', $instance).GetValue($tips) -cne "Switched to $Name mode.") {
        throw "Wrong Windows message for $Name."
    }
}
function Assert-FnF5([int]$Pressed, [int]$Delivered, [string]$Name = '', [bool]$Notify = $false) {
    $hyperFanOff = $readOsd.Invoke($tips, @()) -eq $false
    $result = $type.GetMethod('OnFnF5', $instance).Invoke($tips,
        @($start.AddMilliseconds($Pressed), $start.AddMilliseconds($Delivered), $hyperFanOff))
    Assert-Feedback $result $Name ([bool]$Name) $Notify
}
function Assert-HideAll([bool]$Expected) {
    if ($type.GetProperty('HideAsusPopup', $instance).GetValue($tips) -ne $Expected) {
        throw "Expected hide all ASUS mode popups = $Expected."
    }
}
$off = '{"ShowTutorialDialog":true, "isShowOperatingModeOSD" : false}'
$on = '{"isShowOperatingModeOSD":true}'
try {
    $tips = New-TestTooltips
    Assert-Mode Silent -CheckPopup $false
    Assert-Mode Performance -CheckPopup $true
    Assert-Mode Performance -CheckPopup $false
    Set-TestOption ModeChanges $true
    Set-TestOption HideFnF5Popup $true
    Assert-HideAll $false # No ASUS configuration.
    if ($null -ne $readOsd.Invoke($tips, @())) { throw 'A missing config must leave HyperFan OSD status unavailable.' }
    Assert-FnF5 0 2
    Assert-Mode Turbo -Ms 10
    foreach ($json in '{', '{}', $on, '{"isShowOperatingModeOSD":"false"}',
            '{"isShowOperatingModeOSD":0}', '{"nested":{"isShowOperatingModeOSD":false}}') {
        [IO.File]::WriteAllText($config, $json)
        $expected = if ($json -ceq $on) { $true } else { $null }
        if ($expected -ne $readOsd.Invoke($tips, @())) { throw "Incorrect HyperFan OSD status for $json." }
        Assert-HideAll $false
        Assert-FnF5 20 22
        Assert-Mode Silent -Ms 30
        Assert-Mode Performance -Ms 50
        Assert-FnF5 40 52
    }
    [IO.File]::WriteAllText($config, $off)
    # HyperFan OSD off only enables filtering for a matching Fn+F5 press.
    Assert-HideAll $false
    Assert-Mode Performance
    Assert-Mode Windows -Ms 55 -CheckPopup $true
    Assert-FnF5 60 62
    Assert-Mode '' -Ms 65 # Service locked while changing mode.
    Assert-Mode Manual -Ms 70 -Hide $true -Notify $true -CheckPopup $false
    Assert-Mode Manual -Ms 71
    Assert-Mode Windows -Ms 75 # Another switch needs its own key press.
    Assert-Mode Tablet -CheckPopup $false
    Assert-Mode Silent -CheckPopup $false
    Assert-Mode '' -Available $false -CheckPopup $false
    Assert-Mode Turbo -CheckPopup $false
    Assert-Mode Silent -Ms 90
    Assert-FnF5 80 92 Silent $true # Confirmation arrived before the key event.
    [IO.File]::WriteAllText($config, $on)
    Assert-HideAll $false
    # Turning HyperFan OSD on releases Fn+F5 in either event order.
    Assert-FnF5 100 102
    Assert-Mode Performance -Ms 110
    Assert-Mode Silent -Ms 140
    Assert-FnF5 130 142
    [IO.File]::WriteAllText($config, $off)
    Assert-FnF5 160 162
    Assert-Mode Turbo -Ms 170 -Hide $true -Notify $true
    if ($key.GetValue('Tooltips') -ne 45) { throw 'Following HyperFan must not change the saved options.' }

    # A checked HyperFan option has no effect while its parent is unchecked.
    Set-TestOption HideFnF5Popup $false
    Assert-HideAll $false
    Assert-FnF5 0 2
    Assert-Mode Silent -Ms 10
    $tips = New-TestTooltips
    Assert-HideAll $false
    Assert-Mode Silent
    Set-TestOption OnlyIfHidden $false
    Assert-Mode Performance -Notify $true
    Set-TestOption OnlyIfHidden $true
    Set-TestOption HideFnF5Popup $true
    Assert-Mode Turbo -Ms 20
    Assert-FnF5 30 32
    Assert-Mode Performance -Ms 40 -Hide $true -Notify $true
    Set-TestOption ModeChanges $false
    Assert-HideAll $false
    Assert-Mode Turbo -Ms 50
    Assert-FnF5 60 62
    Assert-Mode Silent -Ms 70 -Hide $true

    # Bit 64 was a notification filter. It must not disable the new popup option.
    foreach ($saved in 0..255) {
        $key.SetValue('Tooltips', $saved)
        $tips = New-TestTooltips
        $enabled = ($saved -band 5) -eq 5
        $hide = [bool]($saved -band 16)
        $keyChecked = [bool]($saved -band 32)
        $conditional = !($saved -band 128)
        $fnWhenOn = $hide -or ($keyChecked -and !$conditional)
        $fnWhenOff = $hide -or $keyChecked
        $always = !($saved -band 8)
        $watch = $type.GetMethod('HideFnF5Only', $instance)
        if ($watch.Invoke($tips, @($true)) -ne (!$hide -and $keyChecked) -or
            $watch.Invoke($tips, @($false)) -ne (!$hide -and $keyChecked -and !$conditional)) {
            throw "Unexpected Fn+F5 watcher setting for $saved."
        }
        [IO.File]::WriteAllText($config, $off)
        Assert-HideAll $hide
        Assert-Mode Silent
        Assert-Mode Turbo -Hide $hide -Notify ($enabled -and ($always -or $hide)) -CheckPopup (!$hide)
        Assert-FnF5 20 22
        Assert-Mode Silent -Ms 30 -Hide $fnWhenOff -Notify ($enabled -and ($always -or $fnWhenOff))
        Assert-Mode Manual -Ms 50 -Hide $hide -Notify ($enabled -and ($always -or $hide))
        [IO.File]::WriteAllText($config, $on)
        Assert-HideAll $hide
        Assert-Mode Performance -Ms 80 -Hide $hide -Notify ($enabled -and ($always -or $hide)) -CheckPopup (!$hide)
        Assert-FnF5 100 102
        Assert-Mode Silent -Ms 111 -Hide $fnWhenOn -Notify ($enabled -and ($always -or $fnWhenOn))
        Assert-Mode Turbo -Ms 200 -Hide $hide -Notify ($enabled -and ($always -or $hide))
        Set-TestOption ModeChanges $true
        if ($key.GetValue('Tooltips') -ne (($saved -band 184) -bor 5)) { throw "Enabling changed popup choices for $saved." }
        Set-TestOption ModeChanges $false
        if ($key.GetValue('Tooltips') -ne ($saved -band 184)) { throw "Disabling changed popup choices for $saved." }
    }

    $key.SetValue('Tooltips', 13)
    $tips = New-TestTooltips
    Set-TestOption HideFnF5Popup $true
    Set-TestOption IgnoreHyperFan $true # Unconditional Fn+F5 filtering.
    $tips = New-TestTooltips
    Assert-Mode Silent
    Assert-FnF5 0 2
    Assert-Mode '' -Ms 5
    Assert-Mode Performance -Ms 10 -Hide $true -Notify $true
    Assert-Mode Turbo -Ms 80 # One key must not hide two switches.
    Assert-Mode Silent -Ms 510
    Assert-FnF5 500 530 Silent $true # Registry confirmation arrived first.
    Assert-FnF5 550 551
    Assert-Mode Turbo -Ms 1020 # No change during the match interval.
    Assert-FnF5 1010 1600 # Stale WMI delivery.
    Set-TestOption OnlyIfHidden $false
    Assert-Mode Silent -Ms 1710 -Notify $true
    Assert-FnF5 1700 1720 Silent # Late key must not duplicate a Windows notification.
    Set-TestOption ModeChanges $false
    Assert-Mode Performance -Ms 1910
    Assert-FnF5 1900 1920 Performance
    Set-TestOption HideAsusPopup $true
    Assert-Mode Turbo -Ms 2020 -Hide $true
    Set-TestOption HideAsusPopup $false
    Assert-Mode Manual -Ms 2510
    Assert-FnF5 2500 2520 Manual
    Set-TestOption HideFnF5Popup $false
    Assert-FnF5 2700 2701
    Assert-Mode Turbo -Ms 2710
    # With HyperFan OSD off, clearing its checkbox leaves Fn+F5 filtering intact.
    [IO.File]::WriteAllText($config, $off)
    $key.SetValue('Tooltips', 45)
    $tips = New-TestTooltips
    Assert-HideAll $false
    Set-TestOption IgnoreHyperFan $true
    $tips = New-TestTooltips
    Assert-HideAll $false
    Assert-Mode Silent
    Assert-Mode Turbo -Ms 20
    Assert-FnF5 10 30 Turbo $true
    Assert-Mode Manual -Ms 85
    Set-TestOption OnlyIfHidden $false
    Assert-Mode Performance -Notify $true
    Set-TestOption ModeChanges $false
    Set-TestOption HideAsusPopup $true
    Assert-Mode Turbo -Hide $true
    Set-TestOption HideAsusPopup $false
    Assert-HideAll $false
    Set-TestOption IgnoreHyperFan $false
    Assert-Mode Silent
    $tips = New-TestTooltips
    Assert-HideAll $false
    Write-Output 'All 256 saved values, HyperFan popup choices, Fn+F5 ordering, expiry and independent notifications passed.'
} finally {
    $key.Dispose()
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($path)
    [IO.File]::Delete($config)
}

# Host the options offscreen. Only Click saves preferences, so vary Checked directly.
Add-Type -AssemblyName System.Windows.Forms
$hotkeys = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($app.GetType('ModeHotkeys'))
$tray = [Activator]::CreateInstance($app.GetType('ModeTray'), $instance, $null, @([Action[int]]{}, [Action]{}, $null), $null)
$panel = [Windows.Forms.Panel]::new()
$form = $null
try {
    $code = $app.GetType('NativeAsusOsd').GetMethod('DisplayCode', [Reflection.BindingFlags]'Static, NonPublic')
    $labels = @{ Silent = 202; Performance = 207; Turbo = 201; Windows = 204; Manual = 203 }
    foreach ($name in $labels.Keys) {
        $selected = $mode.GetField($name, 'Static, NonPublic').GetValue($null)
        if ($code.Invoke($null, @($selected)).ToUInt32() -ne (($labels[$name] -shl 16) -bor 0xAE)) {
            throw "Wrong native popup code for $name."
        }
    }
    Write-Output 'All five native ASUS display codes passed.'

    $form = [Activator]::CreateInstance($app.GetType('SettingsWindow'), $instance, $null, @($null, $hotkeys, $tray), $null)
    $rows = $form.Controls[0]
    $panel.Controls.Add($rows)
    if ($rows.Controls[0].Text -cne 'General' -or ($rows.Controls[1].Text -replace '&') -cne 'Enable hotkeys') {
        throw 'Settings should start with the General heading above the hotkey option.'
    }
    $boxes = @($rows.Controls | Where-Object { $_ -is [Windows.Forms.CheckBox] })
    $modes, $filter, $hide, $fn, $hyperFan = $boxes[-5..-1]
    $heading = @($rows.Controls | Where-Object Text -eq 'ASUS mode popups')[0]
    if ($boxes.Count -ne 8 -or ($modes.Text -replace '&') -cne 'Operating mode changes' -or
        ($filter.Text -replace '&') -cne 'Only when ASUS mode popups are hidden' -or
        ($hyperFan.Text -replace '&') -cne 'Only when HyperFan OSD is off' -or
        ($hide.Text -replace '&') -cne 'Hide for all mode changes' -or ($fn.Text -replace '&') -cne 'Hide for the ASUS mode key' -or
        $modes.Margin.Left -ne 0 -or $filter.Margin.Left -le 0 -or $hide.Margin.Left -ne 0 -or $fn.Margin.Left -ne 0 -or
        !$heading -or $rows.Controls.IndexOf($heading) -ne ($rows.Controls.IndexOf($hide) - 1)) {
        throw 'Windows notifications and ASUS mode popups need separate settings.'
    }
    if ($rows.Controls.IndexOf($hyperFan) -ne ($rows.Controls.IndexOf($fn) + 1) -or
        $hyperFan.Margin.Left -ne $filter.Margin.Left) {
        throw 'The HyperFan checkbox must be indented directly under the ASUS mode key checkbox.'
    }
    $filter.Checked = $true
    $hint = $rows.Controls[$rows.Controls.IndexOf($hyperFan) + 1]
    $refresh = $form.GetType().GetMethod('UpdateHyperFan', $instance)
    if ($hyperFan.Visible -ne $fn.Checked -or $hint.Visible -ne $fn.Checked -or !$hint.Text) {
        throw 'The HyperFan status must appear with its checkbox on opening Settings.'
    }
    if ($hint -isnot [Windows.Forms.LinkLabel]) { throw 'Expected a link beside the HyperFan status.' }
    $profilesLink = $hint.Links[0]
    $link = "Scenario Profiles $([char]0x2197)"
    $states = @(
        @{ Enabled = $true; Text = 'on' }
        @{ Enabled = $false; Text = 'off' }
        @{ Enabled = $null; Text = 'unavailable' }
    )
    foreach ($enabled in $false, $true, $false) {
        $modes.Checked = $enabled
        $hyperFan.Checked = $enabled # Exercise both saved choices across collapse and expansion.
        foreach ($keyChecked in $true, $false, $true) {
            $fn.Checked = $keyChecked
            if ($hyperFan.Visible -ne $keyChecked -or $hint.Visible -ne $keyChecked) {
                throw 'The HyperFan option and status must expand and collapse together.'
            }
            foreach ($all in $false, $true, $false) {
                $hide.Checked = $all
                if (!$modes.Visible -or $filter.Visible -ne $enabled -or !$filter.Checked -or
                    $hyperFan.Visible -ne $keyChecked -or $hyperFan.Enabled -eq $all -or $hyperFan.Checked -ne $enabled -or
                    !$hide.Visible -or !$hide.Enabled -or !$fn.Visible -or $fn.Enabled -eq $all -or $fn.Checked -ne $keyChecked) {
                    throw "Unexpected popup choices. Modes=$enabled, all=$all, mode key=$keyChecked."
                }
                foreach ($state in $states) {
                    $refresh.Invoke($form, @($state.Enabled))
                    $prefix = "HyperFan OSD is $($state.Text) $([char]0xB7) "
                    if ($hint.Visible -ne $keyChecked -or $hint.Text -cne ($prefix + $link) -or
                        !$hint.TabStop -or !$hint.Enabled -or $hint.Links.Count -ne 1 -or
                        $hint.LinkArea.Start -ne $prefix.Length -or $hint.LinkArea.Length -ne $link.Length) {
                        throw "Expected the $($state.Text) status and only Scenario Profiles linked below the HyperFan checkbox."
                    }
                    if (![object]::ReferenceEquals($profilesLink, $hint.Links[0])) {
                        throw 'Refreshing the status must keep the same link to preserve keyboard focus.'
                    }
                }
            }
        }
    }
    Write-Output 'Settings notification nesting, preserved selections and the Scenario Profiles link passed offscreen.'
} finally {
    $panel.Dispose()
    if ($form) { $form.Dispose() }
    $tray.Dispose()
}
