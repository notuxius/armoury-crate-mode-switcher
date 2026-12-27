param(
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version = '0.0.0'
)
$ErrorActionPreference = 'Stop'
$asusCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $asusCompiler)) { throw 'The Windows .NET Framework compiler is unavailable.' }
$asusIcon = Join-Path $PSScriptRoot 'icons\App.ico'
$asusActionIcons = foreach ($action in 'Launch','Settings','Exit') {
    '/resource:' + (Join-Path $PSScriptRoot "icons\Actions\$action.png")
}
$asusVersionSource = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($asusVersionSource, "[assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]")
    & $asusCompiler /nologo /target:winexe /platform:anycpu /optimize+ /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.ServiceProcess.dll /reference:Microsoft.CSharp.dll @asusActionIcons ('/win32icon:' + $asusIcon) ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')) ('/out:' + (Join-Path $PSScriptRoot 'AsusMode.exe')) (Join-Path $PSScriptRoot 'AsusMode.cs') $asusVersionSource
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the windowless mode helper.' }
} finally {
    Remove-Item -LiteralPath $asusVersionSource
}
