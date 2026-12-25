# Exercise model matching and DDC/CI packets without accessing a display or writing preferences.
$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
$type = $app.GetType('ProximitySensor', $true)
$static = [Reflection.BindingFlags]'NonPublic, Static'
$instance = [Reflection.BindingFlags]'NonPublic, Instance'
$identify = $type.GetMethod('Identify', $static)
$decode = $type.GetMethod('Decode', $instance)
$set = $type.GetMethod('WithSensor', $instance)
$level = $type.GetMethod('Level', $instance)
$choices = $type.GetProperty('Choices', $instance)
$command = $app.GetType('Pg34Ddc', $true).GetMethod('Command', $static)

function Get-SensorFixture([string]$id) {
    $identify.Invoke($null, @("\\?\DISPLAY#$id#example", '\\.\DISPLAY1', [IntPtr]::Zero))
}

foreach ($id in 'AUS342AB', 'BOE1234', 'AUS0000', 'AUS32F4', '') {
    if ($null -ne (Get-SensorFixture $id)) { throw "Unexpected model match for $id." }
}

foreach ($id in 'aus342a', 'AUS3920', 'AUS32F2') {
    $target = Get-SensorFixture $id
    $mask = [uint32]$(if ($id -eq 'AUS32F2') { 0x0C9F } else { 0x849F })
    if ($null -ne $decode.Invoke($target, @([uint32]0x410, [uint32]0xFFFF)) -or
        $null -ne $decode.Invoke($target, @([uint32]0xFFFF, $mask)) -or
        $null -ne $choices.GetValue($target)) {
        throw "Unknown replies or unprobed sensitivity options accepted for $id."
    }
    foreach ($other in 0, 0x10, ($mask -bxor 0x400)) {
        $off = [uint32]$other
        $on = [uint32]($other -bor 0x0400)
        foreach ($value in $off, $on) {
            if ($decode.Invoke($target, @($value, $mask)) -ne ($value -eq $on) -or
                $set.Invoke($target, @($value, [byte]1)) -ne $on -or
                $set.Invoke($target, @($value, [byte]0)) -ne $off) {
                throw "Sensor change did not preserve other flags for $id."
            }
        }
    }
}

$pg34 = Get-SensorFixture 'AUS342A'
$choices.SetValue($pg34, $type.GetField('Sensitivities', $static).GetValue($null))
foreach ($name in 'High', 'Middle', 'Low') {
    $value = $level.Invoke($pg34, @($name))
    $expected = @{ High = '01-75'; Middle = '02-76'; Low = '03-77' }
    if ([BitConverter]::ToString($command.Invoke($null, @($value))) -ne "51-86-C0-63-00-6F-01-$($expected[$name])") {
        throw "Unexpected $name sensitivity command."
    }
}

foreach ($id in 'AUS27F5', 'AUSAA08', 'AUS27F6', 'AUS274C') {
    $neo = Get-SensorFixture $id
    $choices.SetValue($neo, $type.GetField('Distances', $static).GetValue($null))
    foreach ($invalid in 0x0101, 0x0A04, 0xFFFF, 0x1001) {
        if ($null -ne $decode.Invoke($neo, @([uint32]$invalid, [uint32]0xFFFF))) { throw "Invalid Neo reply for $id." }
    }
    if ($null -ne $decode.Invoke($neo, @([uint32]0x410, [uint32]0x849F))) { throw 'Wrong VCP mask.' }
    foreach ($minutes in 0, 5, 10, 15) {
        $off = [uint32]($minutes -shl 8)
        if ($decode.Invoke($neo, @($off, [uint32]0xFFFF)) -ne $false -or
            $decode.Invoke($neo, @([uint32]($off + 255), [uint32]0xFFFF)) -ne $true) {
            throw "Off or tailored mode decoded incorrectly for $id."
        }
        foreach ($cm in 60, 90, 120) {
            $value = $level.Invoke($neo, @("$cm cm"))
            $on = $set.Invoke($neo, @($off, $value))
            if ($on -ne ($off + 5 - $cm / 30) -or
                $decode.Invoke($neo, @($on, [uint32]0xFFFF)) -ne $true -or
                $set.Invoke($neo, @($on, [byte]0)) -ne $off) {
                throw "Distance or screen-off timer mismatch for $id."
            }
        }
    }
}
Add-Type -AssemblyName System.Windows.Forms
$trayType = $app.GetType('ModeTray', $true)
$tray = [Activator]::CreateInstance($trayType, $instance, $null, @([Action[int]]{}, [Action]{}, $null), $null)
try {
    $item = $trayType.GetField('sensor', $instance).GetValue($tray)
    $show = $trayType.GetMethod('ShowSensor', $instance)
    $sensorTarget = $trayType.GetField('sensorTarget', $instance)
    foreach ($id in 'AUS342A', 'AUS3920', 'AUS32F2') {
        $sensorTarget.SetValue($tray, (Get-SensorFixture $id))
        $show.Invoke($tray, @($false))
        if (-not $item.Available -or $item.Text -cne 'Turn on proximity sensor (High)') { throw "Unexpected toggle-only action for $id." }
        $show.Invoke($tray, @($true))
        if (-not $item.Available -or $item.Text -cne 'Turn off proximity sensor') { throw "Missing off action for $id." }
    }
    foreach ($target in $pg34, $neo) {
        $sensorTarget.SetValue($tray, $target)
        $show.Invoke($tray, @($false))
        $preset = $type.GetProperty('Selection', $instance).GetValue($target)
        if ($item.Text -cne "Turn on proximity sensor ($preset)") { throw "Missing preset $preset." }
    }
    $show.Invoke($tray, @($null))
    if ($item.Available -or $item.Enabled) { throw 'Missing or unreadable sensors must disappear from the menu.' }
} finally { $tray.Dispose() }
Write-Output 'Proximity sensor visibility, models, sensitivity commands, shared flags, Neo distances and timers passed.'
