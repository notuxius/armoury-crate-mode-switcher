$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../InstallerRollback.ps1')
$root = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$registry = 'HKCU:\Software\ASUSModeRollbackTest-' + [guid]::NewGuid().ToString('N')
$otherKey = $registry + '-thirdparty'
[void][IO.Directory]::CreateDirectory($root)
$existing = Join-Path $root 'old.exe'
$added = Join-Path $root 'new.ico'
$script:mockTasks = @{ Existing = '<old-task />' }
function Get-ScheduledTask($TaskName,$TaskPath) { if ($script:mockTasks.ContainsKey($TaskName)) { $script:mockTasks[$TaskName] } }
function Export-ScheduledTask($TaskName,$TaskPath) { $script:mockTasks[$TaskName] }
function Register-ScheduledTask($TaskName,$TaskPath,$Xml,[switch]$Force) { $script:mockTasks[$TaskName] = $Xml }
function Unregister-ScheduledTask($TaskName,$TaskPath,[switch]$Confirm) { $script:mockTasks.Remove($TaskName) }
try {
    [IO.File]::WriteAllBytes($existing, [byte[]]@(1, 2, 3))
    New-Item -Path $registry | Out-Null
    New-Item -Path $otherKey | Out-Null
    New-ItemProperty -Path $registry -Name Owner -Value 'Original' | Out-Null
    New-ItemProperty -Path $otherKey -Name SubCommands -Value 'Vendor' | Out-Null
    $state = Save-AsusSetupState @($existing,$added) @($registry) @('Existing','New') @($otherKey)
    [IO.File]::WriteAllBytes($existing, [byte[]]@(5))
    [IO.File]::WriteAllBytes($added, [byte[]]@(6))
    Set-ItemProperty -Path $registry -Name Owner -Value 'Changed'
    New-ItemProperty -Path $registry -Name Added -Value 'Changed' | Out-Null
    Set-ItemProperty -Path $otherKey -Name SubCommands -Value 'Changed'
    New-ItemProperty -Path $otherKey -Name Unrelated -Value 'Keep' | Out-Null
    $script:mockTasks.Existing = '<new-task />'
    $script:mockTasks.New = '<added-task />'
    Restore-AsusSetupState $state
    $owned = Get-ItemProperty -LiteralPath $registry
    $thirdParty = Get-ItemProperty -LiteralPath $otherKey
    if (([IO.File]::ReadAllBytes($existing) -join ',') -ne '1,2,3' -or (Test-Path $added) -or
        $owned.Owner -ne 'Original' -or $null -ne $owned.Added -or
        $thirdParty.SubCommands -ne 'Vendor' -or $thirdParty.Unrelated -ne 'Keep' -or
        $script:mockTasks.Existing -ne '<old-task />' -or $script:mockTasks.ContainsKey('New')) { throw 'Rollback did not restore the package state.' }
    'Rollback restores previous files, registry values and task definitions.'
} finally {
    if (Test-Path -LiteralPath $registry) { Remove-Item -LiteralPath $registry }
    if (Test-Path -LiteralPath $otherKey) { Remove-Item -LiteralPath $otherKey }
    [IO.File]::Delete($existing)
    [IO.File]::Delete($added)
    [IO.Directory]::Delete($root)
}
