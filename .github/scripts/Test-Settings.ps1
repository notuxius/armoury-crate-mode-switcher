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
        $menu.Renderer = [Activator]::CreateInstance($app.GetType('TrayMenuRenderer'), $instance, $null, @($colors), $null)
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
    $choice.Padding = [Windows.Forms.Padding]::new(2)
    $choice.BackColor = [Drawing.Color]::Black
    $choice.Size = [Drawing.Size]::new(100, ($size + 4))
    $image = [Drawing.Bitmap]::new($choice.Width, $choice.Height)
    try {
        $middle = 2 + [int][Math]::Floor($size / 2)
        foreach ($checked in $false, $true) {
            $choice.Checked = $checked
            foreach ($dark in $false, $true) {
                $colors.GetType().GetField('Dark', $instance).SetValue($colors, $dark)
                $choice.DrawToBitmap($image, $choice.ClientRectangle)
                if ($name -eq 'SettingsRadioButton') { Assert-TrayRadio $image $size $checked $true }

                # Sample inside both marks, away from the checkmark's antialiased edge.
                $fill = [Drawing.Color]::Lime.ToArgb()
                $mark = if ($checked) { $inkColor.ToArgb() } else { $fill }
                if ($image.GetPixel($middle, ($middle + 1)).ToArgb() -ne $mark -or
                    $image.GetPixel($middle, (2 + [int]($size / 5))).ToArgb() -ne $fill) {
                    throw "$name must use the Close button background and text colors (checked=$checked)."
                }
                $edges = @($image.GetPixel(2, $middle), $image.GetPixel($middle, 2),
                    $image.GetPixel(1 + $size, $middle), $image.GetPixel($middle, (1 + $size)))
                foreach ($pixel in $edges) {
                    if ($pixel.R -ne $pixel.G -or $pixel.G -ne $pixel.B -or ($pixel.B -gt 135) -ne $dark) {
                        throw "$name must keep its shaded neutral gray border (dark=$dark)."
                    }
                }
                if ($edges[1].ToArgb() -eq $edges[3].ToArgb() -or $image.GetPixel(1, $middle).B -or
                    $image.GetPixel((2 + $size), $middle).B) { throw "$name lost its shading or exceeded its bounds." }
            }
            $choice.Enabled = $false
            $choice.DrawToBitmap($image, $choice.ClientRectangle)
            $disabledMark = if ($checked) { [Drawing.Color]::Gray } else { [Drawing.Color]::Black }
            if ($image.GetPixel(2, $middle).ToArgb() -ne [Drawing.Color]::Gray.ToArgb() -or
                $image.GetPixel($middle, ($middle + 1)).ToArgb() -ne $disabledMark.ToArgb()) {
                throw "Disabled $name must keep its muted outline and mark."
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
Write-Output 'Close gray checkboxes and radios passed in both themes. Left-click radios match Settings pixel for pixel.'

# Construct the real dialog without showing it or registering hotkeys.
$trayType = $app.GetType('ModeTray', $true)
$tray = [Activator]::CreateInstance($trayType, $instance, $null, @([Action[int]]{}, [Action]{}, $null), $null)
$form = $original = $badged = $null
try {
    $actions = $trayType.GetField('actionMenu', $instance).GetValue($tray)
    $draw = $colors.GetType().GetMethod('DrawArtwork', $instance)
    $contrast = $colors.GetType().GetField('HighContrast', $instance)
    foreach ($action in $actions.Items) {
        if ($action -is [Windows.Forms.ToolStripSeparator]) { continue }
        $icon = $action.Image
        if ($icon.Width -ne $actions.ImageScalingSize.Height -or $icon.Height -ne $icon.Width) {
            throw "Wrong icon size for $($action.Text)."
        }
        $image = [Drawing.Bitmap]::new($icon.Width, $icon.Height)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            foreach ($highContrast in $false, $true) {
                $contrast.SetValue($colors, $highContrast)
                $graphics.Clear([Drawing.Color]::Transparent)
                $bounds = [Drawing.Rectangle]::new([Drawing.Point]::Empty, $icon.Size)
                $draw.Invoke($colors, @($graphics, $icon, $bounds, $false))
                $shades = @{}
                for ($y = 0; $y -lt $icon.Height; $y++) {
                    for ($x = 0; $x -lt $icon.Width; $x++) {
                        $pixel = $image.GetPixel($x, $y)
                        if ($pixel.A -eq 255) { $shades[$pixel.ToArgb()] = $true }
                    }
                }
                if ($image.GetPixel(0,0).A) { throw 'Expected a transparent icon background.' }
                if ($highContrast) {
                    if ($shades.Count -ne 1 -or !$shades.ContainsKey($inkColor.ToArgb())) { throw 'High contrast lost the menu text color.' }
                } elseif ($shades.Count -lt 3) { throw "Missing shading on $($action.Text)." }
            }
        } finally { $contrast.SetValue($colors, $false); $graphics.Dispose(); $image.Dispose() }
    }
    Write-Output 'All action icons retain shading, transparent backgrounds and high-contrast colors.'
    foreach ($name in 'modeMenu','actionMenu') {
        $menu = $trayType.GetField($name, $instance).GetValue($tray)
        $menu.Renderer = [Activator]::CreateInstance($app.GetType('TrayMenuRenderer'), $instance, $null, @($colors), $null)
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

    $rows = $form.Controls[0]
    $footer = $rows.Controls[$rows.Controls.Count - 1]
    $about = $footer.GetControlFromPosition(0, 0)
    $close = $footer.GetControlFromPosition(1, 0)
    if ($footer.Controls.Count -ne 2 -or $about -isnot [Windows.Forms.Button] -or
        $close -isnot [Windows.Forms.Button] -or ($about.Text -replace '&') -cne 'About' -or
        ($close.Text -replace '&') -cne 'Close' -or $about.Anchor -ne 'Left' -or $close.Anchor -ne 'Right') {
        throw 'Expected About on the left and Close on the right of the Settings footer.'
    }
    if ($about.FlatStyle -eq 'Flat') {
        # Opening the dialog leaves About as the default button without focus.
        $image = [Drawing.Bitmap]::new($about.Width, $about.Height)
        try {
            $about.NotifyDefault($true)
            $about.DrawToBitmap($image, $about.ClientRectangle)
            if ($image.GetPixel(0, [int]($about.Height / 2)).ToArgb() -ne $about.BackColor.ToArgb()) {
                throw 'About gained a rectangular outline while the dialog was open.'
            }
        } finally { $about.NotifyDefault($false); $image.Dispose() }
    }
    $dialog = $form.GetType().GetMethod('CreateAboutDialog', $instance).Invoke($form, @())
    try {
        $content = $dialog.Controls[0].Controls
        $logo = $dialog.Controls[0].GetControlFromPosition(0, 0)
        $title = $dialog.Controls[0].GetControlFromPosition(1, 0)
        $number = $dialog.Controls[0].GetControlFromPosition(1, 1)
        $link = $content | Where-Object { $_ -is [Windows.Forms.LinkLabel] }
        $version = (Get-Item -LiteralPath $app.Location).VersionInfo.ProductVersion
        if ($logo -isnot [Windows.Forms.PictureBox] -or !$logo.Image -or $logo.TabStop -or
            $logo.Width -ne $logo.Height -or $logo.Width -lt 32 -or $dialog.Controls[0].GetRowSpan($logo) -ne 2 -or
            $logo.Right -ge $title.Left -or $title.Left -ne $number.Left -or
            [Math]::Abs($logo.Top + $logo.Bottom - $title.Top - $number.Bottom) -gt 2) {
            throw 'Expected the app icon centered to the left of both About text rows.'
        }
        if ($dialog.ClientSize.Width -lt $dialog.Controls[0].PreferredSize.Width) {
            throw 'About must fit the full application name and Close button.'
        }
        if ($dialog.Text -cne 'About ACMS' -or $dialog.StartPosition -ne 'CenterParent' -or
            $title.Text -cne 'Armoury Crate Mode Switcher' -or $number.Text -cne "Version $version" -or
            ($dialog.CancelButton.Text -replace '&') -cne 'Close' -or $dialog.CancelButton.DialogResult -ne 'Cancel') {
            throw "Expected the ACMS name, version $version and an Escape-enabled Close button in About."
        }
        if (($link.Text -replace '&') -cne "GitHub $([char]0x2197)" -or !$link.TabStop -or
            $link.AccessibleName -cne 'ACMS on GitHub' -or $link.Links.Count -ne 1) {
            throw 'Expected a keyboard-accessible GitHub link with the external link arrow.'
        }
        Write-Output "Settings footer and About dialog passed for version $version."
    } finally { $dialog.Dispose() }
} finally {
    if ($badged) { $badged.Dispose() }
    if ($original) { $original.Dispose() }
    if ($form) { $form.Dispose() }
    $tray.Dispose()
}
