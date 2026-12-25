function Get-AsusModeArtworkPath {
    Join-Path $env:ProgramData 'ASUS\ASUS System Control Interface\AsusOptimization\ASUS Keyboard Hotkeys\ATKOSD2Help.dll'
}

function Test-AsusModeArtworkAvailable {
    (Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services\ArmouryCrateService') -and
        (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'ASUS\Armoury Crate Service\ArmouryCrate.UserSessionHelper.exe') -PathType Leaf) -and
        (Test-Path -LiteralPath (Get-AsusModeArtworkPath) -PathType Leaf)
}

function Install-AsusModeIcons {
    param([string]$Destination, [switch]$UseArmouryCrateIcons)

    foreach ($mode in @('Silent', 'Performance', 'Turbo', 'Windows', 'Manual', 'Tablet')) {
        $source = Join-Path $PSScriptRoot "icons\Fallback\$mode.ico"
        $icon = Join-Path $Destination "$mode-menu-asus6.ico"
        Copy-Item -LiteralPath $source -Destination $icon -Force
    }
    Install-AsusModeArtwork -Destination $Destination -Enabled:($UseArmouryCrateIcons -and (Test-AsusModeArtworkAvailable))
}

function New-AsusModeRadioIcons {
    param([string]$IconPath, [string]$OutputPrefix, [string]$Theme)

    Add-Type -AssemblyName System.Drawing
    # Decode the 32 px PNG frame directly. .NET Framework's Icon bitmap conversion can corrupt its colors.
    $iconBytes = [IO.File]::ReadAllBytes($IconPath)
    $frame = $null
    $frameCount = [BitConverter]::ToUInt16($iconBytes, 4)
    for ($i = 0; $i -lt $frameCount; $i++) {
        $entry = 6 + 16 * $i
        if ($iconBytes[$entry] -eq 32 -and $iconBytes[$entry + 1] -eq 32) {
            $frame = [IO.MemoryStream]::new($iconBytes, [BitConverter]::ToInt32($iconBytes, $entry + 12),
                [BitConverter]::ToInt32($iconBytes, $entry + 8), $false)
            break
        }
    }
    if (-not $frame) { throw "The mode icon has no 32 px frame: $IconPath" }
    try {
        $artwork = [Drawing.Bitmap]::new($frame)
        try { Save-AsusModeRadioImages -Artwork $artwork -OutputPrefix $OutputPrefix -Theme $Theme }
        finally { $artwork.Dispose() }
    } finally { $frame.Dispose() }
}

function Save-AsusModeRadioImages {
    param([Drawing.Bitmap]$Artwork, [string]$OutputPrefix, [string]$Theme)

    $bitmap = [Drawing.Bitmap]::new(32, 32, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $ink = if ($Theme -eq 'Light') { [Drawing.Color]::FromArgb(68, 68, 68) } else { [Drawing.Color]::FromArgb(186, 186, 186) }
    $pen = [Drawing.Pen]::new($ink, 2)
    $fill = [Drawing.SolidBrush]::new($ink)
    try {
        # Nilesoft has one custom image slot. Leave a clear patch for the badge beside the mode art.
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.DrawImage($Artwork, [Drawing.Rectangle]::new(6, 0, 26, 26), 0, 0, $Artwork.Width, $Artwork.Height, [Drawing.GraphicsUnit]::Pixel)
        $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.FillRectangle([Drawing.Brushes]::Transparent, 0, 16, 16, 16)
        $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceOver
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $outline = [Drawing.PointF[]]@(
            [Drawing.PointF]::new(1, 18), [Drawing.PointF]::new(9, 18), [Drawing.PointF]::new(13, 22),
            [Drawing.PointF]::new(13, 30), [Drawing.PointF]::new(5, 30), [Drawing.PointF]::new(1, 26)
        )
        $graphics.DrawPolygon($pen, $outline)
        $bitmap.Save("$OutputPrefix-off.png", [Drawing.Imaging.ImageFormat]::Png)
        $graphics.FillRectangle($fill, 4.5, 21.5, 5, 5)
        $bitmap.Save("$OutputPrefix-on.png", [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $fill.Dispose(); $pen.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
    }
}

function New-AsusModeIcon {
    param([byte[]]$Png, [byte]$Ink)

    $asusSourceStream = [IO.MemoryStream]::new($Png, $false)
    $asusOutput = [IO.MemoryStream]::new()
    $asusWriter = [IO.BinaryWriter]::new($asusOutput)
    try {
        $asusSource = [Drawing.Image]::FromStream($asusSourceStream, $false, $true)
        try {
            if ($asusSource.RawFormat.Guid -ne [Drawing.Imaging.ImageFormat]::Png.Guid) {
                throw 'The ASUS icon resource is not a PNG.'
            }
            $asusSizes = @(16,20,24,32,40,48,64,256)
            $asusImages = [Collections.Generic.List[byte[]]]::new()
            $asusAttributes = [Drawing.Imaging.ImageAttributes]::new()
            try {
                # Use the ASUS shape as an alpha mask for a single foreground color.
                $asusMatrix = [Drawing.Imaging.ColorMatrix]::new()
                $asusMatrix.Matrix00 = $asusMatrix.Matrix11 = $asusMatrix.Matrix22 = 0
                $asusMatrix.Matrix40 = $asusMatrix.Matrix41 = $asusMatrix.Matrix42 = $Ink / 255.0
                $asusAttributes.SetColorMatrix($asusMatrix)
                foreach ($asusSize in $asusSizes) {
                    $asusBitmap = [Drawing.Bitmap]::new($asusSize,$asusSize,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
                    $asusGraphics = [Drawing.Graphics]::FromImage($asusBitmap)
                    $asusFrame = [IO.MemoryStream]::new()
                    try {
                        $asusGraphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
                        $asusGraphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                        $asusGraphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                        $asusRect = [Drawing.Rectangle]::new(0,0,$asusSize,$asusSize)
                        $asusGraphics.DrawImage($asusSource,$asusRect,0,0,$asusSource.Width,$asusSource.Height,[Drawing.GraphicsUnit]::Pixel,$asusAttributes)
                        $asusBitmap.Save($asusFrame,[Drawing.Imaging.ImageFormat]::Png)
                        $asusImages.Add($asusFrame.ToArray())
                    } finally {
                        $asusFrame.Dispose(); $asusGraphics.Dispose(); $asusBitmap.Dispose()
                    }
                }
            } finally { $asusAttributes.Dispose() }
        } finally { $asusSource.Dispose() }

        # PNG-backed ICO frames preserve transparency at all menu and shortcut sizes.
        $asusWriter.Write([UInt16]0); $asusWriter.Write([UInt16]1); $asusWriter.Write([UInt16]$asusSizes.Count)
        $asusOffset = 6 + 16 * $asusSizes.Count
        for ($asusIndex = 0; $asusIndex -lt $asusSizes.Count; $asusIndex++) {
            $asusDimension = $asusSizes[$asusIndex] % 256
            $asusWriter.Write([byte]$asusDimension); $asusWriter.Write([byte]$asusDimension)
            $asusWriter.Write([byte]0); $asusWriter.Write([byte]0)
            $asusWriter.Write([UInt16]1); $asusWriter.Write([UInt16]32)
            $asusWriter.Write([UInt32]$asusImages[$asusIndex].Length); $asusWriter.Write([UInt32]$asusOffset)
            $asusOffset += $asusImages[$asusIndex].Length
        }
        foreach ($asusImage in $asusImages) { $asusWriter.Write([byte[]]$asusImage) }
        return ,($asusOutput.ToArray())
    } finally {
        $asusWriter.Dispose(); $asusSourceStream.Dispose()
    }
}

function Install-AsusModeArtwork {
    param([string]$Destination, [bool]$Enabled)

    $asusDll = Get-AsusModeArtworkPath
    $asusCanExtract = $false
    try {
        if ($Enabled) {
            $asusSignature = Get-AuthenticodeSignature -LiteralPath $asusDll
            if ($asusSignature.Status -eq 'Valid' -and $asusSignature.SignerCertificate.GetNameInfo('SimpleName', $false) -eq 'ASUSTeK COMPUTER INC.') {
                Add-Type -AssemblyName System.Drawing
                if (-not ('AsusModeIconResource' -as [type])) {
                    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class AsusModeIconResource {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindResource(IntPtr module, string name, string type);
    [DllImport("kernel32.dll")]
    static extern uint SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);

    public static byte[] Read(string path, string name) {
        // Map the DLL as data and resources. Never initialize or execute its code.
        IntPtr module = LoadLibraryEx(path, IntPtr.Zero, 0x02 | 0x20);
        if (module == IntPtr.Zero) return null;
        try {
            IntPtr resource = FindResource(module, name, "4K");
            if (resource == IntPtr.Zero) return null;
            uint size = SizeofResource(module, resource);
            if (size < 8 || size > 4 * 1024 * 1024) return null;
            IntPtr loaded = LoadResource(module, resource);
            if (loaded == IntPtr.Zero) return null;
            IntPtr data = LockResource(loaded);
            if (data == IntPtr.Zero) return null;
            byte[] png = new byte[(int)size];
            Marshal.Copy(data, png, 0, png.Length);
            return png;
        } finally {
            FreeLibrary(module);
        }
    }
}
'@
                }
                $asusCanExtract = $true
            }
        }
    } catch {
        Write-Verbose ('ASUS icon source unavailable: ' + $_.Exception.Message)
    }

    $asusResources = [ordered]@{ Silent = 'SILENT'; Performance = 'DEFAULT'; Turbo = 'TURBO' }
    $asusInk = @{ light = 23; dark = 245 }
    foreach ($asusMode in $asusResources.Keys) {
        $asusIcons = @{}
        if ($asusCanExtract) {
            try {
                $asusPng = [AsusModeIconResource]::Read($asusDll, "THROTTLEGEAR_$($asusResources[$asusMode])6")
                if ($asusPng) {
                    foreach ($asusTheme in $asusInk.Keys) {
                        $asusIcons[$asusTheme] = New-AsusModeIcon -Png $asusPng -Ink $asusInk[$asusTheme]
                    }
                }
            } catch {
                $asusIcons.Clear()
                Write-Verbose ('ASUS icon unavailable for ' + $asusMode + ': ' + $_.Exception.Message)
            }
        }
        foreach ($asusTheme in $asusInk.Keys) {
            $asusIconPath = Join-Path $Destination "$asusMode-$asusTheme-asus6.ico"
            if ($asusIcons.ContainsKey($asusTheme)) {
                [IO.File]::WriteAllBytes($asusIconPath, $asusIcons[$asusTheme])
            } else {
                [IO.File]::Delete($asusIconPath)
            }
        }
        [IO.File]::Delete((Join-Path $Destination "$asusMode-tray-asus6.ico"))
    }
}
