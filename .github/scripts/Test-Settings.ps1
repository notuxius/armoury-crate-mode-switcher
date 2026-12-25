$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$colors = [Activator]::CreateInstance($app.GetType('TrayColors', $true), $true)

# Exercise the custom renderer independently of the runner's Windows theme.
$colors.GetType().GetField('HighContrast', $instance).SetValue($colors, $false)
$inkColor = [Drawing.Color]::Yellow
$colors.GetType().GetField('Text', $instance).SetValue($colors, $inkColor)
$colors.GetType().GetField('ControlOutline', $instance).SetValue($colors, [Drawing.Color]::Gray)
$colors.GetType().GetField('Hover', $instance).SetValue($colors, [Drawing.Color]::Lime)

function Assert-AngledHover([Drawing.Bitmap]$Image, [int]$Dpi, [int]$Left, [int]$Right) {
    $height = [int][Math]::Round(28 * $Dpi / 96.0)
    $cut = [int][Math]::Round(6 * $Dpi / 96.0)
    $top = [int][Math]::Floor(($Image.Height - $height) / 2)
    $bottom = $top + $height - 1
    $ink = [Drawing.Color]::Lime.ToArgb()
    if ($Image.Height -ne [Math]::Round(32 * $Dpi / 96.0) -or
        $Image.GetPixel($Left, $top - 1).ToArgb() -eq $ink -or $Image.GetPixel($Right, $bottom + 1).ToArgb() -eq $ink -or
        $Image.GetPixel($Left, $top).ToArgb() -ne $ink -or $Image.GetPixel($Right, $bottom).ToArgb() -ne $ink) {
        throw 'Expected a centered 28 px highlight on a 32 px row at 100%.'
    }
    # The two diagonals run in opposite corners. Skip their antialiased boundary pixels.
    for ($i = 0; $i -lt $cut; $i++) {
        $x = $cut - $i
        if ($Image.GetPixel($Right - $x, $top + $i).ToArgb() -ne $ink -or
            $Image.GetPixel($Left + $x, $bottom - $i).ToArgb() -ne $ink -or
            ($x -gt 1 -and ($Image.GetPixel($Right - $x + 2, $top + $i).G -ne 0 -or
                            $Image.GetPixel($Left + $x - 2, $bottom - $i).G -ne 0))) {
            throw "Expected 6 px cuts at top right and bottom left at 100% (row $i)."
        }
    }
}

function Assert-TrayRadio([Drawing.Bitmap]$Settings, [int]$Size, [bool]$Checked, [bool]$Enabled) {
    $menu = [Windows.Forms.ContextMenuStrip]::new()
    $image = [Drawing.Bitmap]::new(100, $Settings.Height)
    $graphics = [Drawing.Graphics]::FromImage($image)
    try {
        $menu.ShowCheckMargin = $true
        $menu.Renderer = [Activator]::CreateInstance($app.GetType('TrayMenuRenderer'), $instance, $null, @($colors, $false), $null)
        $item = $menu.Items.Add('Silent')
        $item.AutoSize = $false
        $item.Size = $image.Size
        $item.Checked = $Checked
        $item.Enabled = $Enabled
        $graphics.Clear([Drawing.Color]::Black)
        $menu.Renderer.DrawMenuItemBackground([Windows.Forms.ToolStripItemRenderEventArgs]::new($graphics, $item))
        $left = [int][Math]::Round(14 * $menu.DeviceDpi / 96.0)
        for ($y = 0; $y -lt $image.Height; $y++) {
            for ($x = -1; $x -le $Size; $x++) {
                if ($image.GetPixel($left + $x, $y).ToArgb() -ne $Settings.GetPixel(2 + $x, $y).ToArgb()) {
                    throw "Left-click and Settings radios differ at ($x, $y), checked=$Checked."
                }
            }
        }
    } finally {
        $graphics.Dispose()
        $image.Dispose()
        $menu.Dispose()
    }
}

foreach ($name in 'SettingsCheckBox', 'SettingsRadioButton') {
    $choice = [Activator]::CreateInstance($app.GetType($name, $true), $instance, $null, @($colors), $null)
    $size = [int][Math]::Round(16 * $choice.DeviceDpi / 96.0)
    $stroke = [int][Math]::Round($choice.DeviceDpi / 96.0)
    $choice.Padding = [Windows.Forms.Padding]::new(2)
    $choice.BackColor = [Drawing.Color]::Black
    $choice.Size = [Drawing.Size]::new(100, ($size + 4))
    $image = [Drawing.Bitmap]::new($choice.Width, $choice.Height)
    try {
        $middle = 2 + [int][Math]::Floor($size / 2)
        foreach ($checked in $false, $true) {
            $choice.Checked = $checked
            $choice.DrawToBitmap($image, $choice.ClientRectangle)
            if ($name -eq 'SettingsRadioButton') {
                Assert-TrayRadio $image $size $checked $true
                $dot = if ($checked) { $inkColor } else { [Drawing.Color]::Black }
                if ($image.GetPixel($middle, $middle).ToArgb() -ne $dot.ToArgb()) { throw 'Incorrect radio dot.' }
            } elseif ($checked) {
                # Sample the rising diagonal inside the border, including antialiased pixels.
                $ink = 0
                for ($y = 2 + $stroke; $y -lt 2 + $size - $stroke; $y++) {
                    $pixel = $image.GetPixel((2 + [int]($size * 0.58)), $y)
                    if ($pixel.R -ne $pixel.G -or $pixel.B) { throw 'The checkmark must use the outline color.' }
                    $ink += $pixel.R
                }
                if ([Math]::Abs($ink / (255 * [Math]::Sqrt(2)) - $stroke) -gt 0.25) {
                    throw 'The Settings checkmark must match its outline weight.'
                }
            }
            # Sample both axes across all four edges, including the pixels just outside the glyph.
            foreach ($i in -1..$stroke) {
                $expected = if ($i -ge 0 -and $i -lt $stroke) { $inkColor } else { [Drawing.Color]::Black }
                foreach ($p in (2 + $i), (1 + $size - $i)) {
                    if ($image.GetPixel($middle, $p).ToArgb() -ne $expected.ToArgb() -or $image.GetPixel($p, $middle).ToArgb() -ne $expected.ToArgb()) {
                        throw "$name (checked=$checked) expected a $stroke px outline in the tray icon color at $($choice.DeviceDpi) DPI."
                    }
                }
            }
            $choice.Enabled = $false
            $choice.DrawToBitmap($image, $choice.ClientRectangle)
            if ($image.GetPixel(2, $middle).ToArgb() -ne [Drawing.Color]::Gray.ToArgb()) {
                throw "Disabled $name must keep its muted outline."
            }
            if ($name -eq 'SettingsRadioButton') { Assert-TrayRadio $image $size $checked $false }
            $choice.Enabled = $true
        }
        $image.Dispose()
        $choice.Padding = $app.GetType('SettingsWindow').GetField('ChoicePadding', 'Static, NonPublic').GetValue($null)
        $choice.Height = $choice.PreferredSize.Height
        $image = [Drawing.Bitmap]::new($choice.Width, $choice.Height)
        $choice.GetType().GetMethod('OnMouseEnter', $instance).Invoke($choice, @([EventArgs]::Empty))
        $choice.DrawToBitmap($image, $choice.ClientRectangle)
        Assert-AngledHover $image $choice.DeviceDpi 0 ($image.Width - 1)
        $choice.GetType().GetMethod('OnMouseLeave', $instance).Invoke($choice, @([EventArgs]::Empty))
        $choice.DrawToBitmap($image, $choice.ClientRectangle)
        if ($image.GetPixel(0, [int]($image.Height / 2)).G) { throw 'Settings hover remained after mouse leave.' }
    } finally { $image.Dispose(); $choice.Dispose() }
}
Write-Output 'Checkboxes and radios share their outline color with their marks. Left-click radios match Settings pixel for pixel.'

# Construct the real dialog without showing it or registering hotkeys.
$trayType = $app.GetType('ModeTray', $true)
$tray = [Activator]::CreateInstance($trayType, $instance, $null, @([Action[int]]{}, [Action]{}, $null), $null)
$form = $original = $badged = $null
try {
    $actions = $trayType.GetField('actionMenu', $instance).GetValue($tray)
    $stroke = [Math]::Round($actions.DeviceDpi / 96.0)
    foreach ($index in 0,1,2,4) {
        $icon = $actions.Items[$index].Image
        # Across the left edge, the sensor has two arcs and each other icon has one line.
        $lines = if ($index -eq 1) { 2 } else { 1 }
        $ink = 0
        for ($x = 0; $x -le [Math]::Floor($icon.Width * 0.3); $x++) {
            $ink += $icon.GetPixel($x, [Math]::Floor($icon.Height / 2)).A
        }
        if ([Math]::Abs($ink / (255 * $lines) - $stroke) -gt 0.15) {
            throw "Expected a $stroke px stroke on $($actions.Items[$index].Text)."
        }
    }
    Write-Output 'All four tray action icons and Settings checkmarks match the control outline weight.'
    foreach ($name in 'modeMenu','actionMenu') {
        $menu = $trayType.GetField($name, $instance).GetValue($tray)
        $menu.Renderer = [Activator]::CreateInstance($app.GetType('TrayMenuRenderer'), $instance, $null, @($colors, ($name -eq 'actionMenu')), $null)
        $menu.PerformLayout()
        $item = $menu.Items[0]
        $item.Select()
        $image = [Drawing.Bitmap]::new($item.Width, $item.Height)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.Clear([Drawing.Color]::Black)
            $menu.Renderer.DrawMenuItemBackground([Windows.Forms.ToolStripItemRenderEventArgs]::new($graphics, $item))
            $inset = [int][Math]::Round(5 * $menu.DeviceDpi / 96.0)
            Assert-AngledHover $image $menu.DeviceDpi $inset ($item.Width - $inset)
        } finally { $graphics.Dispose(); $image.Dispose() }
    }
    Write-Output 'Settings and both tray menus share the same angled hover and row height.'
    $icon = $trayType.GetField('appIcon', $instance).GetValue($tray)
    $original = $icon.ToBitmap()
    $hotkeys = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($app.GetType('ModeHotkeys'))
    $form = [Activator]::CreateInstance($app.GetType('SettingsWindow'), $instance, $null, @($icon, $hotkeys, $tray), $null)
    $badged = $form.Icon.ToBitmap()
    if ($form.Icon.Handle -eq $icon.Handle -or $badged.Size -ne $original.Size) { throw 'Settings needs its own full-size icon.' }
    $added = 0
    for ($y = 0; $y -lt $badged.Height; $y++) {
        for ($x = 0; $x -lt $badged.Width; $x++) {
            $before = $original.GetPixel($x, $y)
            $after = $badged.GetPixel($x, $y)
            if ($x -lt $badged.Width / 2 -or $y -lt $badged.Height / 2 - 1) {
                if ($after.A -ne $before.A) { throw "Settings changed the app silhouette outside the badge at $x,$y." }
            } elseif ($before.A -eq 0 -and $after.A -eq 255) { $added++ }
        }
    }
    if (!$added) { throw 'Missing lower-right Settings overlay.' }
    Write-Output 'Settings has a separate icon with the original silhouette and a lower-right overlay.'
} finally {
    if ($badged) { $badged.Dispose() }
    if ($original) { $original.Dispose() }
    if ($form) { $form.Dispose() }
    $tray.Dispose()
}
