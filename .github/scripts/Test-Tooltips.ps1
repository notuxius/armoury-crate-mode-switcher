# Simulate ASUS confirmations and settings without registering a tray icon or displaying notifications.
$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$type = $app.GetType('SwitchTooltips', $true)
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
function Assert-ModeMessage([string]$Name, [string]$Expected = '', [bool]$Available = $true) {
    $selected = $null
    if ($Name) { $selected = $mode.GetField($Name, 'Static, NonPublic').GetValue($null) }
    $actual = $type.GetMethod('ModeMessage', $instance).Invoke($tips, @($Available, $selected))
    if ([string]$actual -cne $Expected) { throw "Unexpected notification for '$Name'. Expected '$Expected', got '$actual'." }
}
function Assert-WindowsOnly([bool]$Expected) {
    if ($type.GetProperty('PreferWindows', $instance).GetValue($tips) -ne $Expected) {
        throw "Expected Windows-only feedback = $Expected."
    }
}

try {
    $tips = New-TestTooltips
    Assert-ModeMessage Silent
    Assert-ModeMessage Performance
    Set-TestOption ModeChanges $true
    Assert-WindowsOnly $false # No ASUS configuration.
    if ($type.GetProperty('HideAsusPopup', $instance).GetValue($tips)) { throw 'Popup hiding should be opt-in.' }
    Assert-ModeMessage Turbo
    foreach ($json in '{', '{}', '{"isShowOperatingModeOSD":true}', '{"isShowOperatingModeOSD":"false"}',
            '{"isShowOperatingModeOSD":0}', '{"nested":{"isShowOperatingModeOSD":false}}') {
        [IO.File]::WriteAllText($config, $json)
        Assert-WindowsOnly $false
        Assert-ModeMessage Silent
        Assert-ModeMessage Performance
    }
    [IO.File]::WriteAllText($config, '{"ShowTutorialDialog":true, "isShowOperatingModeOSD" : false}')
    Assert-WindowsOnly $true
    Assert-ModeMessage Performance
    Assert-ModeMessage '' # Service locked while changing mode.
    Assert-ModeMessage Windows 'Switched to Windows mode.'
    Assert-ModeMessage Windows
    Assert-ModeMessage Manual 'Switched to Manual mode.'
    Assert-ModeMessage Tablet
    Assert-ModeMessage Silent
    Assert-ModeMessage '' '' $false
    Assert-ModeMessage Turbo
    Assert-ModeMessage Silent 'Switched to Silent mode.'
    Assert-ModeMessage Performance 'Switched to Performance mode.'
    Set-TestOption ModeChanges $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Turbo
    $tips = New-TestTooltips
    Assert-WindowsOnly $false
    Set-TestOption ModeChanges $true
    Assert-WindowsOnly $true
    Assert-ModeMessage Silent # Initial sample after restart.
    Set-TestOption OnlyIfOsdOff $false
    Assert-WindowsOnly $false
    [IO.File]::WriteAllText($config, '{"isShowOperatingModeOSD":true}')
    Assert-ModeMessage Turbo 'Switched to Turbo mode.'
    [IO.File]::Delete($config)
    Assert-ModeMessage Windows 'Switched to Windows mode.'
    Set-TestOption ModeChanges $false
    Assert-ModeMessage Silent
    Set-TestOption HideAsusPopup $true
    Assert-WindowsOnly $false
    Assert-ModeMessage Turbo
    Set-TestOption ModeChanges $true
    Assert-WindowsOnly $true
    Assert-ModeMessage Performance 'Switched to Performance mode.'
    Set-TestOption OnlyIfOsdOff $true
    $tips = New-TestTooltips
    Assert-WindowsOnly $true
    Assert-ModeMessage Performance
    Assert-ModeMessage ''
    Assert-ModeMessage Silent 'Switched to Silent mode.'
    Assert-ModeMessage Silent
    [IO.File]::WriteAllText($config, '{"isShowOperatingModeOSD":true}')
    Assert-WindowsOnly $true
    Assert-ModeMessage Turbo 'Switched to Turbo mode.'
    Set-TestOption ModeChanges $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Manual
    Set-TestOption ModeChanges $true
    Set-TestOption HideAsusPopup $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Windows
    [IO.File]::WriteAllText($config, '{"isShowOperatingModeOSD":false}')
    Assert-WindowsOnly $true
    if ($type.GetProperty('HideAsusPopup', $instance).GetValue($tips)) { throw 'HyperFan filtering must not hide ASUS windows.' }
    Assert-ModeMessage Silent 'Switched to Silent mode.'
    # Legacy settings had a master switch (1) and a separate mode checkbox (4).
    # All 32 combinations must keep the same behavior after an upgrade.
    foreach ($saved in 0..31) {
        $key.SetValue('Tooltips', $saved)
        $tips = New-TestTooltips
        $enabled = ($saved -band 5) -eq 5
        $hide = $enabled -and ($saved -band 16)
        if ($type.GetProperty('HideAsusPopup', $instance).GetValue($tips) -ne $hide) {
            throw "Popup preference changed for saved value $saved."
        }
        Assert-WindowsOnly ($hide -or ($enabled -and ($saved -band 8)))
        Assert-ModeMessage Silent
        $expected = if ($enabled) { 'Switched to Turbo mode.' } else { '' }
        Assert-ModeMessage Turbo $expected
        Set-TestOption ModeChanges $true
        if ($key.GetValue('Tooltips') -ne (($saved -band 24) -bor 5)) { throw "Unexpected enabled settings for $saved." }
        Set-TestOption ModeChanges $false
        if ($key.GetValue('Tooltips') -ne ($saved -band 24)) { throw "Unexpected disabled settings for $saved." }
    }
    Write-Output 'Mode confirmations, all 32 legacy preferences, HyperFan OSD filtering and duplicate suppression passed.'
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
    $form = [Activator]::CreateInstance($app.GetType('SettingsWindow'), $instance, $null, @($null, $hotkeys, $tray), $null)
    $rows = $form.Controls[0]
    $panel.Controls.Add($rows)
    if ($rows.Controls[0].Text -cne 'General' -or ($rows.Controls[1].Text -replace '&') -cne 'Enable hotkeys') {
        throw 'Settings should start with the General heading above the hotkey option.'
    }
    $boxes = @($rows.Controls | Where-Object { $_ -is [Windows.Forms.CheckBox] })
    $modes, $hide, $filter = $boxes[-3..-1]
    if ($boxes.Count -ne 6 -or ($modes.Text -replace '&') -cne 'Operating mode changes' -or
        ($hide.Text -replace '&') -cne 'Hide ASUS mode popup' -or $hide.Margin.Left -ne $filter.Margin.Left -or
        $modes.Margin.Left -ne 0 -or $filter.Margin.Left -le $modes.Margin.Left) {
        throw 'Windows notifications should have one mode switch with two nested popup options.'
    }
    $modes.Checked = $true
    $hide.Checked = $false
    $filter.Checked = $true
    if (!$modes.Visible -or !$hide.Visible -or !$filter.Visible) { throw 'Missing expanded choices.' }
    $hide.Checked = $true
    if ($filter.Visible -or !$filter.Checked -or !$hide.Visible) { throw 'Hide should override and remember the HyperFan filter.' }
    $modes.Checked = $false
    if ($hide.Visible -or $filter.Visible -or !$modes.Visible) { throw 'Both mode options should be hidden.' }
    $modes.Checked = $true
    if (!$hide.Visible -or !$hide.Checked -or $filter.Visible) { throw 'Popup choice was lost.' }
    $hide.Checked = $false
    if (!$filter.Visible -or !$filter.Checked -or !$modes.Checked) { throw 'Hidden choices changed.' }
    Write-Output 'Settings notification nesting and preserved selections passed offscreen.'
} finally {
    $panel.Dispose()
    if ($form) { $form.Dispose() }
    $tray.Dispose()
}
