$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$service = $app.GetType('ArmouryService', $true)
$read = $service.GetMethod('ReadState', 'Static, NonPublic', $null, @([Microsoft.Win32.RegistryKey]), $null)
$trayType = $app.GetType('ModeTray', $true)
$requests = [Collections.Generic.List[int]]::new()
$tray = [Activator]::CreateInstance($trayType, $instance, $null, @([Action[int]]{ $requests.Add($args[0]) }, [Action]{}, $null), $null)
$picker = $trayType.GetField('modeMenu', $instance).GetValue($tray)
$path = 'Software\ASUSModePickerTest-' + [Guid]::NewGuid().ToString('N')
$key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($path)

function Assert-Picker([int]$Supported, [string]$Labels, [string]$Selected, [int]$Hidden = 0) {
    $state = $read.Invoke($null, @($key))
    if ($state.GetType().GetField('Supported', $instance).GetValue($state) -ne $Supported) {
        throw "Unexpected supported modes for $Labels"
    }
    $trayType.GetField('state', $instance).SetValue($tray, $state)
    $trayType.GetField('hiddenModes', $instance).SetValue($tray, $Hidden)
    $trayType.GetMethod('UpdateModeSelection', $instance).Invoke($tray, @(0))
    $visible = @($picker.Items | Where-Object Available)
    $actual = ($visible.Text -join ',') -replace '  \u2713', ''
    $marked = @($visible | Where-Object Checked).Text -join ','
    if ($actual -cne $Labels -or ($marked -replace '  \u2713', '') -cne $Selected) {
        throw "Expected $Labels with $Selected checked. Got $actual with $marked checked."
    }
}

try {
    $trayType.GetField('serviceAvailable', $instance).SetValue($tray, $true)
    $key.SetValue('SupportPadMode', 0)
    $key.SetValue('DisplayModes', 31)
    $key.SetValue('EnabledModes', 15)
    $key.SetValue('SelectedMode', 4)
    $key.SetValue('IsLocked', 0)
    Assert-Picker 31 'Silent,Performance,Turbo,Windows,Manual' 'Performance'
    if ($picker.Items[4].Enabled) { throw 'Manual must stay disabled until Armoury Crate enables it.' }
    $picker.Items[4].PerformClick()
    if ($requests.Count) { throw 'Disabled Manual dispatched a request.' }
    Assert-Picker 31 'Silent,Performance,Turbo,Windows' 'Performance' -Hidden 16
    $trayType.GetMethod('PrepareModeMenu', $instance).Invoke($tray, @())
    $actions = $trayType.GetField('actionMenu', $instance).GetValue($tray)
    $picker.Items[1].Image = $actions.Items[0].Image # Stand in for installed mode artwork.
    $fourModeWidth = $picker.PreferredSize.Width
    $radio = if ($picker.ShowCheckMargin) { [Math]::Round(24 * $picker.DeviceDpi / 96) } else { 0 }
    $modeText = [Windows.Forms.TextRenderer]::MeasureText($picker.Items[1].Text, $picker.Font).Width
    $actionText = [Windows.Forms.TextRenderer]::MeasureText($actions.Items[0].Text, $actions.Font).Width
    if ($fourModeWidth - $radio - $modeText -ne $actions.PreferredSize.Width - $actionText) {
        throw 'With hotkeys off, both tray menus must leave the same space around the widest label.'
    }
    Assert-Picker 31 'Manual' '' -Hidden 15
    if ($picker.PreferredSize.Width -ge $fourModeWidth) {
        throw 'With hotkeys off, hidden rows must not keep the picker as wide as the Performance row.'
    }
    $key.SetValue('EnabledModes', 7)
    $key.SetValue('SelectedMode', 1)
    Assert-Picker 31 'Silent,Performance,Turbo,Windows,Manual' 'Windows'
    if ($picker.Items[2].Enabled) { throw 'Turbo must stay disabled on battery.' }
    $picker.Items[3].PerformClick()
    $key.SetValue('EnabledModes', 31)
    $key.SetValue('SelectedMode', 16)
    Assert-Picker 31 'Turbo,Windows,Manual' 'Manual' -Hidden 6
    if (-not $picker.Items[4].Enabled) { throw 'Manual did not become selectable.' }
    $picker.Items[4].PerformClick()
    if (($requests -join ',') -cne '3,4') { throw 'Filtering changed the Windows or Manual request index.' }
    Assert-Picker 31 'Choose modes in Settings...' '' -Hidden 31
    $key.SetValue('DisplayModes', 7)
    Assert-Picker 7 'Silent,Performance,Windows' ''
    $key.DeleteValue('DisplayModes')
    $key.SetValue('EnabledModes', 14)
    Assert-Picker 14 'Silent,Performance,Turbo' ''
    $key.SetValue('IsLocked', 1)
    Assert-Picker 14 'No modes available' ''
    $key.SetValue('SupportPadMode', 1)
    $key.SetValue('IsPadMode', 1)
    Assert-Picker 46 'Tablet/Vertical' 'Tablet/Vertical'
    if ($picker.Items[5].Enabled) { throw 'The posture indicator must never dispatch a profile request.' }
    $key.SetValue('IsPadMode', 0)
    $key.SetValue('IsVertical', 1)
    Assert-Picker 46 'Tablet/Vertical' 'Tablet/Vertical'
    Assert-Picker 46 'Choose modes in Settings...' '' -Hidden 32
    $key.SetValue('IsVertical', 0)
    $key.SetValue('IsLocked', 0)
    $key.SetValue('SelectedMode', 4)
    Assert-Picker 46 'Performance,Turbo' 'Performance' -Hidden 2
    Write-Output 'Tray capabilities, filtering, current mode, posture and dispatch checks passed.'
} finally {
    $tray.Dispose()
    $key.Dispose()
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($path)
}
