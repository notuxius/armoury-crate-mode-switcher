function Save-AsusSetupState {
    param([string[]]$Files, [string[]]$RegistryKeys, [string[]]$Tasks, [string[]]$GameLibraryKeys)
    $snapshot = [pscustomobject]@{ Files = @(); Registry = @(); Tasks = @(); GameLibrary = @() }
    foreach ($file in $Files | Select-Object -Unique) {
        $item = Get-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        if ($item -and ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw "Setup cannot replace this file: $file"
        }
        $bytes = if ($item) { ,([IO.File]::ReadAllBytes($file)) }
        $snapshot.Files += @{ Path = $file; Bytes = $bytes; Exists = [bool]$item }
    }
    foreach ($path in $RegistryKeys) {
        $name = $path.Replace('HKLM:', 'HKLM').Replace('HKCU:', 'HKCU')
        $content = $null
        if (Test-Path -LiteralPath $path) {
            $export = [IO.Path]::GetTempFileName()
            try {
                & reg.exe export $name $export /y | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "Could not back up $path." }
                $content = [IO.File]::ReadAllBytes($export)
            } finally { [IO.File]::Delete($export) }
        }
        $snapshot.Registry += @{ Name = $name; Path = $path; Content = $content }
    }
    foreach ($path in $GameLibraryKeys) {
        $key = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
        if (-not $key) { continue }
        foreach ($name in 'SubCommands','ASUSModeShortcutsPosition') {
            $exists = $name -in $key.GetValueNames()
            $snapshot.GameLibrary += @{
                Path = $path; Name = $name; Exists = $exists
                Value = $key.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                Kind = if ($exists) { [string]$key.GetValueKind($name) }
            }
        }
    }
    foreach ($name in $Tasks) {
        $task = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction SilentlyContinue
        $xml = if ($task) { Export-ScheduledTask -TaskName $name -TaskPath '\' }
        $snapshot.Tasks += @{ Name = $name; Xml = $xml }
    }
    return $snapshot
}

function Restore-AsusSetupState {
    param($Snapshot)
    $errors = @()
    foreach ($file in $Snapshot.Files) {
        try {
            if ($file.Exists) {
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file.Path))
                [IO.File]::WriteAllBytes($file.Path, $file.Bytes)
            } else {
                [IO.File]::Delete($file.Path)
            }
        } catch { $errors += $_.Exception.Message }
    }
    foreach ($key in $Snapshot.Registry) {
        try {
            if (Test-Path -LiteralPath $key.Path) {
                & reg.exe delete $key.Name /f | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "Could not reset $($key.Path)." }
            }
            if ($null -ne $key.Content) {
                $export = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString() + '.reg')
                try {
                    [IO.File]::WriteAllBytes($export, $key.Content)
                    & reg.exe import $export | Out-Null
                    if ($LASTEXITCODE -ne 0) { throw "Could not restore $($key.Path)." }
                } finally { [IO.File]::Delete($export) }
            }
        } catch { $errors += $_.Exception.Message }
    }
    foreach ($value in $Snapshot.GameLibrary) {
        try {
            if ($value.Exists) {
                New-ItemProperty -LiteralPath $value.Path -Name $value.Name -Value $value.Value -PropertyType $value.Kind -Force | Out-Null
            } elseif ((Get-Item -LiteralPath $value.Path).GetValueNames() -contains $value.Name) {
                Remove-ItemProperty -LiteralPath $value.Path -Name $value.Name
            }
        } catch { $errors += $_.Exception.Message }
    }
    foreach ($task in $Snapshot.Tasks) {
        try {
            if ($task.Xml) {
                Register-ScheduledTask -TaskName $task.Name -TaskPath '\' -Xml $task.Xml -Force | Out-Null
            } elseif (Get-ScheduledTask -TaskName $task.Name -TaskPath '\' -ErrorAction SilentlyContinue) {
                Unregister-ScheduledTask -TaskName $task.Name -TaskPath '\' -Confirm:$false
            }
        } catch { $errors += $_.Exception.Message }
    }
    if ($errors) { throw ($errors -join "`r`n") }
}
