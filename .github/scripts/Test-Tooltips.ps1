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
function Assert-SensorMessage($Requested, $Confirmed, [string]$Expected = '') {
    $actual = $type.GetMethod('SensorMessage', $instance).Invoke($tips, @($Requested, $Confirmed))
    if ([string]$actual -cne $Expected) { throw "Unexpected sensor notification '$actual' for $Requested / $Confirmed." }
}
function Assert-WindowsOnly([bool]$Expected) {
    if ($type.GetProperty('PreferWindows', $instance).GetValue($tips) -ne $Expected) {
        throw "Expected Windows-only feedback = $Expected."
    }
}

try {
    $tips = New-TestTooltips
    Assert-SensorMessage $null $true
    Assert-SensorMessage $true $null
    Assert-SensorMessage $false $true
    Assert-SensorMessage $true $true 'Proximity sensor turned on.'
    Assert-SensorMessage $false $false 'Proximity sensor turned off.'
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
    Set-TestOption Sensor $false
    Assert-SensorMessage $true $true
    Assert-ModeMessage Performance 'Switched to Performance mode.'
    Set-TestOption Enabled $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Turbo
    Set-TestOption Sensor $true
    Assert-SensorMessage $false $false
    $tips = New-TestTooltips
    Assert-SensorMessage $true $true
    Set-TestOption Enabled $true
    Assert-WindowsOnly $true
    Assert-ModeMessage Silent # Initial sample after restart.
    Assert-SensorMessage $false $false 'Proximity sensor turned off.'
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
    Set-TestOption Enabled $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Manual
    Set-TestOption Enabled $true
    Set-TestOption HideAsusPopup $false
    Assert-WindowsOnly $false
    Assert-ModeMessage Windows
    [IO.File]::WriteAllText($config, '{"isShowOperatingModeOSD":false}')
    Assert-WindowsOnly $true
    if ($type.GetProperty('HideAsusPopup', $instance).GetValue($tips)) { throw 'HyperFan filtering must not hide ASUS windows.' }
    Assert-ModeMessage Silent 'Switched to Silent mode.'
    Write-Output 'Sensor and mode confirmations, saved choices, HyperFan OSD filtering and duplicate suppression passed.'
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
    $master, $sensor, $modes, $hide, $filter = $boxes[-5..-1]
    if (($master.Text -replace '&') -cne 'Show tooltips' -or $sensor.Margin.Left -ne $modes.Margin.Left -or
        ($hide.Text -replace '&') -cne 'Hide ASUS mode popup' -or $hide.Margin.Left -ne $filter.Margin.Left -or
        $sensor.Margin.Left -le $master.Margin.Left -or $filter.Margin.Left -le $modes.Margin.Left) {
        throw 'Windows notifications should be nested under Show tooltips, with the OSD filter under mode changes.'
    }
    $master.Checked = $true
    $sensor.Checked = $true
    $modes.Checked = $true
    $hide.Checked = $false
    $filter.Checked = $true
    if (!$sensor.Visible -or !$modes.Visible -or !$hide.Visible -or !$filter.Visible) { throw 'Missing expanded choices.' }
    $hide.Checked = $true
    if ($filter.Visible -or !$filter.Checked -or !$hide.Visible) { throw 'Hide should override and remember the HyperFan filter.' }
    $modes.Checked = $false
    if ($hide.Visible -or $filter.Visible -or !$sensor.Visible) { throw 'Both mode options should be hidden.' }
    $modes.Checked = $true
    $master.Checked = $false
    if ($sensor.Visible -or $modes.Visible -or $hide.Visible -or $filter.Visible) { throw 'Master did not hide its children.' }
    $master.Checked = $true
    if (!$hide.Visible -or !$hide.Checked -or $filter.Visible) { throw 'Popup choice was lost.' }
    $hide.Checked = $false
    if (!$filter.Visible -or !$filter.Checked -or !$sensor.Checked -or !$modes.Checked) { throw 'Hidden choices changed.' }
    Write-Output 'Settings notification nesting and preserved selections passed offscreen.'
} finally {
    $panel.Dispose()
    if ($form) { $form.Dispose() }
    $tray.Dispose()
}
