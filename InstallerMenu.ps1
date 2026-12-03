function Remove-AsusModeMenuCommands {
    param([AllowEmptyString()][string]$ExistingCommands)
    $modes = @('ASUSModeShortcuts.Silent','ASUSModeShortcuts.Performance','ASUSModeShortcuts.Turbo')
    $commands = @($ExistingCommands -split ';')
    if (-not @($commands | Where-Object { $_ -in $modes }).Count) { return $ExistingCommands }
    $original = @($commands | Where-Object { $_ -and $_ -notin $modes })
    while ($original.Count -gt 0 -and $original[0] -eq '|') { $original = @($original | Select-Object -Skip 1) }
    while ($original.Count -gt 0 -and $original[-1] -eq '|') { $original = @($original | Select-Object -SkipLast 1) }
    return (($original -join ';') -replace '(\|;)+\|','|')
}

function Register-AsusModeDesktopMenu {
    param(
        [string]$Path,
        [string]$Helper,
        [ValidateSet('Auto','Top','Bottom')][string]$Position,
        [bool]$Enabled
    )
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -Path $Path -Force | Out-Null }
    if (-not $Enabled) {
        New-ItemProperty -LiteralPath $Path -Name LegacyDisable -Value '1' -PropertyType String -Force | Out-Null
    }
    New-ItemProperty -LiteralPath $Path -Name ASUSModeShortcuts -Value '1' -PropertyType String -Force | Out-Null
    New-ItemProperty -LiteralPath $Path -Name MUIVerb -Value 'Armoury Crate Modes' -PropertyType String -Force | Out-Null
    New-ItemProperty -LiteralPath $Path -Name Icon -Value ($Helper + ',0') -PropertyType String -Force | Out-Null
    New-ItemProperty -LiteralPath $Path -Name SubCommands -Value 'ASUSModeShortcuts.Silent;ASUSModeShortcuts.Performance;ASUSModeShortcuts.Turbo' -PropertyType String -Force | Out-Null
    if ($Position -eq 'Auto') {
        Remove-ItemProperty -LiteralPath $Path -Name Position -ErrorAction SilentlyContinue
    } else {
        New-ItemProperty -LiteralPath $Path -Name Position -Value $Position -PropertyType String -Force | Out-Null
    }
    New-ItemProperty -LiteralPath $Path -Name ASUSModeShortcutsPosition -Value $Position -PropertyType String -Force | Out-Null
    if ($Enabled -and (Get-Item -LiteralPath $Path).GetValueNames() -contains 'LegacyDisable') {
        Remove-ItemProperty -LiteralPath $Path -Name LegacyDisable
    }
}

function Show-AsusSoftwareNotice {
    param([Drawing.Icon]$Icon)

    $page = New-Object AsusModeSetupDialog
    try {
        $page.Text = 'ASUS software and artwork'
        $page.Icon = $Icon
        $page.Font = [Drawing.Font]::new('Segoe UI', 10)
        $page.AutoScaleDimensions = [Drawing.SizeF]::new(96, 96)
        $page.AutoScaleMode = 'Dpi'
        $page.ClientSize = [Drawing.Size]::new(490, 272)
        $page.FormBorderStyle = 'FixedDialog'
        $page.StartPosition = 'CenterScreen'
        $page.MaximizeBox = $false
        $page.MinimizeBox = $false

        $notice = New-Object Windows.Forms.Label
        $notice.Text = 'Review the terms supplied with your ASUS software.' + [Environment]::NewLine + [Environment]::NewLine +
            'This independent utility uses an undocumented interface in your installed Armoury Crate service.' + [Environment]::NewLine + [Environment]::NewLine +
            "If you enable ASUS mode icons, setup copies and recolors artwork locally from the installed ASUS software. The ASUS artwork is outside the project's MIT license."
        $notice.Location = [Drawing.Point]::new(20, 18)
        $notice.Size = [Drawing.Size]::new(450, 150)

        $terms = New-Object Windows.Forms.LinkLabel
        $terms.Text = "View ASUS's general software license"
        $terms.Location = [Drawing.Point]::new(20, 174)
        $terms.AutoSize = $true
        $terms.Links.Clear()
        [void]$terms.Links.Add(0, $terms.Text.Length, 'https://livechat.asus.com/plugin/static/ASUS_EULA_20251023.pdf#page=1')
        $terms.Add_LinkClicked({
            param($sender, $eventArgs)
            try {
                Start-Process -FilePath ([string]$eventArgs.Link.LinkData) -ErrorAction Stop
            } catch {
                [void][Windows.Forms.MessageBox]::Show($sender.FindForm(), 'Could not open the ASUS software license.', 'Setup')
            }
        })

        $next = New-Object Windows.Forms.Button
        $next.Text = '&Next'
        $next.Location = [Drawing.Point]::new(254, 220)
        $next.Size = [Drawing.Size]::new(100, 32)
        $next.DialogResult = 'OK'
        $cancel = New-Object Windows.Forms.Button
        $cancel.Text = 'Cancel'
        $cancel.Location = [Drawing.Point]::new(366, 220)
        $cancel.Size = [Drawing.Size]::new(100, 32)
        $cancel.DialogResult = 'Cancel'
        $page.Controls.AddRange(@($notice, $terms, $next, $cancel))
        $page.AcceptButton = $next
        $page.CancelButton = $cancel
        return $page.ShowDialog() -eq [Windows.Forms.DialogResult]::OK
    } finally {
        $page.Dispose()
    }
}

function Show-AsusModeMenuOptions {
    param(
        [ValidateSet('Auto','Top','Bottom')][string]$DefaultPosition,
        [bool]$Enabled,
        [bool]$Hotkeys,
        [bool]$Startup,
        [bool]$StartApp,
        [bool]$DesktopShortcut,
        [bool]$StartMenuShortcuts,
        [bool]$ArmouryCrateIcons,
        [bool]$ArmouryCrateIconsAvailable,
        [bool]$ArmouryCrateIconsNeedConfirmation
    )
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    # Hidden launchers must hide the console, not this installer-owned dialog.
    if (-not ('AsusModeSetupDialog' -as [type])) {
        Add-Type -ReferencedAssemblies System.Windows.Forms -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
public class AsusModeSetupDialog : Form {
    // Windows PowerShell's Add-Type expects a declared public member.
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        ShowWindow(Handle, 5);
        Activate();
    }
}
'@
    }
    [Windows.Forms.Application]::EnableVisualStyles()
    $form = New-Object AsusModeSetupDialog
    $formIcon = $null
    try {
        $formIcon = [Drawing.Icon]::new((Join-Path $PSScriptRoot 'icons\App.ico'))
        if (-not (Show-AsusSoftwareNotice -Icon $formIcon)) { return $null }
        $form.Icon = $formIcon
        $form.Text = 'Armoury Crate Mode Switcher Setup'
        $form.Font = New-Object Drawing.Font('Segoe UI', 10)
        $form.AutoScaleDimensions = New-Object Drawing.SizeF(96,96)
        $form.AutoScaleMode = 'Dpi'
        $form.ClientSize = New-Object Drawing.Size(490,566)
        $form.FormBorderStyle = 'FixedDialog'
        $form.StartPosition = 'CenterScreen'
        $form.MaximizeBox = $false
        $form.MinimizeBox = $true
        $form.TopMost = $true
        $hotkeysCheck = New-Object Windows.Forms.CheckBox
        $hotkeysCheck.Text = 'Enable &hotkeys (Ctrl+Alt+S/P/T)'
        $hotkeysCheck.Location = New-Object Drawing.Point(20,18)
        $hotkeysCheck.Size = New-Object Drawing.Size(450,30)
        $hotkeysCheck.Checked = $Hotkeys
        $hotkeysCheck.TabIndex = 0
        $menu = New-Object Windows.Forms.CheckBox
        $menu.Text = 'Add mode switcher to the &desktop right-click menu'
        $menu.Location = New-Object Drawing.Point(20,48)
        $menu.Size = New-Object Drawing.Size(450,30)
        $menu.Checked = $Enabled
        $menu.TabIndex = 1
        $placement = New-Object Windows.Forms.Panel
        $placement.Location = New-Object Drawing.Point(38,85)
        $placement.Size = New-Object Drawing.Size(438,114)
        $placement.TabIndex = 2
        $placement.Visible = $Enabled
        $menu.Tag = $placement
        $menu.Add_CheckedChanged({ param($sender, $eventArgs) $sender.Tag.Visible = $sender.Checked })
        $auto = New-Object Windows.Forms.RadioButton
        $auto.Text = '&Automatic - above ArmouryCrate, or in its place'
        $auto.Location = New-Object Drawing.Point(0,0)
        $auto.Size = New-Object Drawing.Size(438,30)
        $auto.TabIndex = 0
        $auto.Checked = $DefaultPosition -eq 'Auto'
        $top = New-Object Windows.Forms.RadioButton
        $top.Text = '&Top of the desktop menu'
        $top.Location = New-Object Drawing.Point(0,38)
        $top.Size = New-Object Drawing.Size(438,30)
        $top.TabIndex = 1
        $bottom = New-Object Windows.Forms.RadioButton
        $bottom.Text = '&Bottom of the desktop menu'
        $bottom.Location = New-Object Drawing.Point(0,76)
        $bottom.Size = New-Object Drawing.Size(438,30)
        $bottom.TabIndex = 2
        $top.Checked = $DefaultPosition -eq 'Top'
        $bottom.Checked = $DefaultPosition -eq 'Bottom'
        $options = @{}
        $optionTop = 202
        $tabIndex = 3
        foreach ($option in @(
            @{ Name = 'Startup'; Text = 'Start with Windows'; Checked = $Startup },
            @{ Name = 'StartApp'; Text = 'Start app after installation'; Checked = $StartApp },
            @{ Name = 'DesktopShortcut'; Text = 'Add a desktop short&cut'; Checked = $DesktopShortcut },
            @{ Name = 'StartMenuShortcuts'; Text = 'Add Start &menu shortcuts'; Checked = $StartMenuShortcuts },
            @{ Name = 'ArmouryCrateIcons'; Text = 'Use Armoury Crate mode &icons'; Checked = $ArmouryCrateIconsAvailable -and $ArmouryCrateIcons }
        )) {
            $check = New-Object Windows.Forms.CheckBox
            $check.Text = $option.Text
            $check.Location = [Drawing.Point]::new(20, $optionTop)
            $check.Size = [Drawing.Size]::new(450, 28)
            $check.TabIndex = $tabIndex
            $check.Checked = $option.Checked
            $options[$option.Name] = $check
            $form.Controls.Add($check)
            $optionTop += 30
            $tabIndex++
        }
        $options.ArmouryCrateIcons.Enabled = $ArmouryCrateIconsAvailable
        $iconNotice = New-Object Windows.Forms.Label
        $iconNotice.Text = "Setup copies and recolors icons locally from the installed ASUS software for the tray and desktop menu. These icons are outside the project's MIT license."
        if ($ArmouryCrateIconsAvailable -and $ArmouryCrateIconsNeedConfirmation) {
            $iconNotice.Text += "`r`n`r`nSelect this checkbox to use ASUS icons after upgrading."
        }
        $iconNotice.Location = [Drawing.Point]::new(40, $optionTop)
        $iconNotice.Size = [Drawing.Size]::new(430, 90)
        $notice = New-Object Windows.Forms.Label
        $notice.Text = 'Unofficial utility for ASUS Armoury Crate. Independently maintained, with no affiliation, sponsorship, or endorsement from ASUS.'
        $notice.Location = New-Object Drawing.Point(20,448)
        $notice.Size = New-Object Drawing.Size(450,48)
        $install = New-Object Windows.Forms.Button
        $install.Text = '&Install'
        $install.Location = New-Object Drawing.Point(254,514)
        $install.Size = New-Object Drawing.Size(100,32)
        $install.DialogResult = 'OK'
        $install.TabIndex = $tabIndex
        $cancel = New-Object Windows.Forms.Button
        $cancel.Text = 'Cancel'
        $cancel.Location = New-Object Drawing.Point(366,514)
        $cancel.Size = New-Object Drawing.Size(100,32)
        $cancel.DialogResult = 'Cancel'
        $cancel.TabIndex = $tabIndex + 1
        $placement.Controls.AddRange(@($auto,$top,$bottom))
        $form.Controls.AddRange(@($hotkeysCheck,$menu,$placement,$iconNotice,$notice,$install,$cancel))
        $form.AcceptButton = $install
        $form.CancelButton = $cancel
        if ($form.ShowDialog() -ne [Windows.Forms.DialogResult]::OK) { return $null }
        $position = if ($top.Checked) { 'Top' } elseif ($bottom.Checked) { 'Bottom' } else { 'Auto' }
        return [pscustomobject]@{
            Position = $position
            Enabled = $menu.Checked
            Hotkeys = $hotkeysCheck.Checked
            Startup = $options.Startup.Checked
            StartApp = $options.StartApp.Checked
            DesktopShortcut = $options.DesktopShortcut.Checked
            StartMenuShortcuts = $options.StartMenuShortcuts.Checked
            ArmouryCrateIcons = $options.ArmouryCrateIcons.Checked
        }
    } finally {
        $form.Dispose()
        if ($formIcon) { $formIcon.Dispose() }
    }
}
