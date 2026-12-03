// ASUS Mode Shortcuts: radio selection for the independent Armoury Crate Modes submenu.
modify(type="desktop|dir.back" find='Armoury Crate Modes' vis=hidden
    where=str.equals(this.title,'Armoury Crate Modes') && reg.get('HKLM\Software\Classes\Directory\Background\shell\ArmouryCrateModes','LegacyDisable') == '1')
// Auto placement follows the visible ASUS menu, then its usual following entries.
modify(type="desktop|dir.back" mode="none" find='Armoury Crate Modes'
    where=str.equals(this.title,'Armoury Crate Modes') && reg.get('HKLM\Software\Classes\Directory\Background\shell\ArmouryCrateModes','ASUSModeShortcutsPosition') == 'Auto'
        && reg.get('HKLM\Software\Classes\Directory\Background\shell\ArmouryCrateModes','LegacyDisable') != '1'
    pos=indexof('ArmouryCrate|Unblock|NVIDIA App|NVIDIA Control Panel|New', 0, pos.middle))
// Each image combines the installed mode artwork with a clipped-square indicator.
$asus_modes_icons = sys.programdata + '\ASUS Mode Shortcuts\icons'
$asus_modes_external = 'HKLM\SOFTWARE\ASUS\ARMOURY CRATE Service\ThrottlePlugin\External'
$asus_modes_selected = reg.get(asus_modes_external, 'IsLocked') == 0 ? reg.get(asus_modes_external, 'SelectedMode') : 0
modify(in="Armoury Crate Modes" find='Silent' title="Silent"
    where=reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Silent','ASUSModeShortcuts') == '1' && str.equals(this.title,reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Silent','MUIVerb'))
    image=(asus_modes_icons + '\Silent-radio-' + (theme.islight ? 'Light-' : 'Dark-') + (asus_modes_selected == 2 ? 'on.png' : 'off.png')))
modify(in="Armoury Crate Modes" find='Performance' title="Performance"
    where=reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Performance','ASUSModeShortcuts') == '1' && str.equals(this.title,reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Performance','MUIVerb'))
    image=(asus_modes_icons + '\Performance-radio-' + (theme.islight ? 'Light-' : 'Dark-') + (asus_modes_selected == 4 ? 'on.png' : 'off.png')))
modify(in="Armoury Crate Modes" find='Turbo' title="Turbo"
    where=reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Turbo','ASUSModeShortcuts') == '1' && str.equals(this.title,reg.get('HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\ASUSModeShortcuts.Turbo','MUIVerb'))
    image=(asus_modes_icons + '\Turbo-radio-' + (theme.islight ? 'Light-' : 'Dark-') + (asus_modes_selected == 8 ? 'on.png' : 'off.png')))
