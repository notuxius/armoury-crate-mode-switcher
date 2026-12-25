#ifndef AppVersion
  #error Specify AppVersion using Build-Installer.ps1.
#endif
#define AppName "Armoury Crate Mode Switcher"
#define AppFolder "{commonpf}\Armoury Crate Mode Switcher"
#define AppURL "https://github.com/notuxius/armoury-crate-mode-switcher"
#define ASUSTermsURL "https://livechat.asus.com/plugin/static/ASUS_EULA_20251023.pdf#page=1"

[Setup]
AppId={{0C9C3FF1-2E47-4D40-A351-B25B9CD7487B}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=notuxius
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
DefaultDirName={#AppFolder}
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableStartupPrompt=yes
DisableWelcomePage=no
UsePreviousAppDir=no
UninstallDisplayIcon={commonappdata}\ASUS Mode Shortcuts\AsusMode.exe
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible or arm64
ArchitecturesInstallIn64BitMode=x64compatible or arm64
SetupMutex=Global\ArmouryCrateModeSwitcherSetup
CloseApplications=no
ChangesAssociations=yes
AllowCancelDuringInstall=no
WizardStyle=modern dynamic
SetupIconFile=icons\App.ico
WizardSmallImageFile=icons\Wizard\Header.png
WizardSmallImageFileDynamicDark=icons\Wizard\Header.png
WizardImageFile=icons\Wizard\Sidebar.png
WizardImageFileDynamicDark=icons\Wizard\Sidebar.png
WizardImageBackColor=white
WizardImageBackColorDynamicDark=#2b2b2b
VersionInfoVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription=Armoury Crate Mode Switcher Setup
Compression=lzma2
SolidCompression=yes
OutputDir=dist
OutputBaseFilename=Armoury-Crate-Mode-Switcher-v{#AppVersion}-Setup

[Messages]
SetupWindowTitle=Setup - %1 v{#AppVersion}
WelcomeLabel2=Unofficial utility for ASUS Armoury Crate.%n%nNo ASUS affiliation, sponsorship, or endorsement.
FinishedLabelNoIcons=When the mode switcher is running, left-click its tray icon to switch modes or right-click it to open Settings.%n%nIf you use Nilesoft Shell, hold Ctrl while right-clicking the desktop once to reload its menu.

[Files]
Source: "Setup.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "AsusMode.exe"; DestDir: "{tmp}"; Flags: dontcopy
Source: "InstallerMenu.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "InstallerShortcuts.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "InstallerIcons.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "InstallerRollback.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "InstallerRadio.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "asus-mode-radio.nss"; DestDir: "{tmp}"; Flags: dontcopy
Source: "icons\Fallback\Silent.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "icons\Fallback\Performance.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "icons\Fallback\Turbo.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "icons\Fallback\Windows.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "icons\Fallback\Manual.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "icons\Fallback\Tablet.ico"; DestDir: "{tmp}\icons\Fallback"; Flags: dontcopy
Source: "Uninstall.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "InstallerShortcuts.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "InstallerRadio.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Code]
const
  MenuKey = 'Software\Classes\Directory\Background\shell\ArmouryCrateModes';
  LegacyMenuKey = 'Software\Classes\DesktopBackground\Shell\ASUSModes';
  GameLibraryKey = 'Software\Classes\Directory\Background\shell\GameLibrary';
  PreferencesKey = 'Software\ASUSModeShortcuts';
  StartupOption = 0;
  StartAppOption = 1;
  DesktopShortcutOption = 0;
  StartMenuShortcutsOption = 1;
  ArmouryCrateIconsOption = 2;
  StagePrefix = 'STAGE ';
var
  AsusSoftwarePage: TWizardPage;
  PlacementPage: TInputOptionWizardPage;
  OptionsPage: TInputOptionWizardPage;
  StartupChoices: TNewCheckListBox;
  HotkeysCheck: TNewCheckBox;
  DesktopMenuCheck: TNewCheckBox;
  PreflightPage: TOutputMarqueeProgressWizardPage;
  WizardWaitTimer: UINT_PTR;
  WizardWasMinimized: Boolean;
  CheckingRequirements: Boolean;
  RequestedPosition: String;
  PayloadExtracted: Boolean;
  SetupError: String;

function SetTimer(Window: HWND; TimerId: UINT_PTR; Interval: UINT; Callback: UINT_PTR): UINT_PTR;
  external 'SetTimer@user32.dll stdcall';
function KillTimer(Window: HWND; TimerId: UINT_PTR): BOOL;
  external 'KillTimer@user32.dll stdcall';
function EnableWindow(Window: HWND; Enabled: BOOL): BOOL;
  external 'EnableWindow@user32.dll stdcall';
function IsIconic(Window: HWND): BOOL;
  external 'IsIconic@user32.dll stdcall';
function ShowWindow(Window: HWND; Command: Integer): BOOL;
  external 'ShowWindow@user32.dll stdcall';

function TryReadPlacement(Root: Integer; Key: String; var Value: String): Boolean;
begin
  Result := False;
  if RegQueryStringValue(Root, Key, 'ASUSModeShortcutsPosition', Value) then
    Result := (Value = 'Auto') or (Value = 'Top') or (Value = 'Bottom');
end;

function ReadPlacement: String;
var
  Value: String;
begin
  Result := 'Auto';
  if TryReadPlacement(HKLM64, GameLibraryKey, Value) then Result := Value;
  if TryReadPlacement(HKCU, LegacyMenuKey, Value) then Result := Value;
  if TryReadPlacement(HKLM64, MenuKey, Value) then Result := Value;
end;

procedure UpdatePlacementOptions(Sender: TObject);
begin
  PlacementPage.CheckListBox.Visible := DesktopMenuCheck.Checked;
end;

function ReadPreference(Name: String; DefaultEnabled: Boolean): Boolean;
var
  Value: Cardinal;
begin
  Result := DefaultEnabled;
  if RegQueryDWordValue(HKCU, PreferencesKey, Name, Value) then
    Result := Value <> 0;
end;

function ReadStartup: Boolean;
var
  Scheduler, Triggers, Trigger: Variant;
  I: Integer;
begin
  Result := True;
  try
    Scheduler := CreateOleObject('Schedule.Service');
    Scheduler.Connect;
    Triggers := Scheduler.GetFolder('\').GetTask('ASUS Mode Checkmark Watcher').Definition.Triggers;
    for I := 1 to Triggers.Count do begin
      Trigger := Triggers.Item(I);
      if IDispatchInvoke(Trigger, False, 'Type', []) = 9 then begin
        Result := Trigger.Enabled;
        Exit;
      end;
    end;
  except
    { A new installation has no watcher task. }
  end;
end;

function HasArmouryCrateIcons: Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\ArmouryCrateService') and
    FileExists(ExpandConstant('{commonpf64}\ASUS\Armoury Crate Service\ArmouryCrate.UserSessionHelper.exe')) and
    FileExists(ExpandConstant('{commonappdata}\ASUS\ASUS System Control Interface\AsusOptimization\ASUS Keyboard Hotkeys\ATKOSD2Help.dll'));
end;

procedure OpenSetupLink(Sender: TObject; const Link: String; LinkType: TSysLinkType);
var
  ErrorCode: Integer;
begin
  if not ShellExecAsOriginalUser('open', Link, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode) then
    MsgBox('Could not open the link. ' + SysErrorMessage(ErrorCode), mbError, MB_OK);
end;

procedure InitializeWizard;
var
  Value: String;
  HeaderInset: Integer;
  WelcomeText: TNewLinkLabel;
  AsusSoftwareText: TNewLinkLabel;
  IconNotice: TNewStaticText;
begin
  HeaderInset := ScaleX(12);
  WizardForm.WizardSmallBitmapImage.Left := WizardForm.WizardSmallBitmapImage.Left - HeaderInset;
  WizardForm.PageNameLabel.Width := WizardForm.PageNameLabel.Width - HeaderInset;
  WizardForm.PageDescriptionLabel.Width := WizardForm.PageDescriptionLabel.Width - HeaderInset;

  WelcomeText := TNewLinkLabel.Create(WizardForm);
  WelcomeText.Parent := WizardForm.WelcomeLabel2.Parent;
  WelcomeText.AutoSize := False;
  WelcomeText.Left := WizardForm.WelcomeLabel2.Left;
  WelcomeText.Top := WizardForm.WelcomeLabel2.Top;
  WelcomeText.Width := WizardForm.WelcomeLabel2.Width;
  WelcomeText.Anchors := WizardForm.WelcomeLabel2.Anchors;
  WelcomeText.UseVisualStyle := HighContrastActive;
  WelcomeText.Caption := SetupMessage(msgWelcomeLabel2) + #13#10#13#10 +
    '<a href="{#AppURL}">GitHub</a>' + #13#10#13#10 + SetupMessage(msgClickNext);
  WelcomeText.OnLinkClick := @OpenSetupLink;
  WelcomeText.AdjustHeight;
  WizardForm.WelcomeLabel2.Visible := False;

  AsusSoftwarePage := CreateCustomPage(wpWelcome, 'ASUS software and artwork',
    'Review the terms supplied with your ASUS software.');
  AsusSoftwareText := TNewLinkLabel.Create(AsusSoftwarePage);
  AsusSoftwareText.Parent := AsusSoftwarePage.Surface;
  AsusSoftwareText.AutoSize := False;
  AsusSoftwareText.Width := AsusSoftwarePage.SurfaceWidth;
  AsusSoftwareText.UseVisualStyle := HighContrastActive;
  AsusSoftwareText.Caption := 'The switcher uses an undocumented interface in your installed Armoury Crate service.' + #13#10#13#10 +
    'If you enable ASUS mode icons, setup copies and recolors artwork locally from the installed ASUS software. ' +
    'The ASUS artwork is outside the project''s MIT license.' + #13#10#13#10 +
    '<a href="{#ASUSTermsURL}">View ASUS''s general software license</a>';
  AsusSoftwareText.OnLinkClick := @OpenSetupLink;
  AsusSoftwareText.AdjustHeight;

  RequestedPosition := ExpandConstant('{param:MenuPosition|}');
  Value := RequestedPosition;
  if Value = '' then Value := ReadPlacement;
  PlacementPage := CreateInputOptionPage(AsusSoftwarePage.ID, 'Hotkeys and desktop right-click menu',
    'Choose whether to enable hotkeys and add the Armoury Crate Modes submenu.', '', True, False);
  HotkeysCheck := TNewCheckBox.Create(PlacementPage);
  HotkeysCheck.Parent := PlacementPage.Surface;
  HotkeysCheck.Caption := 'Enable &hotkeys (Ctrl+Alt+Shift+S/P/T/W/M)';
  HotkeysCheck.Width := PlacementPage.SurfaceWidth;
  HotkeysCheck.Height := ScaleY(20);
  HotkeysCheck.TabOrder := 0;
  HotkeysCheck.Checked := ReadPreference('HotkeysEnabled', True);
  DesktopMenuCheck := TNewCheckBox.Create(PlacementPage);
  DesktopMenuCheck.Parent := PlacementPage.Surface;
  DesktopMenuCheck.Caption := 'Add mode switcher to the &desktop right-click menu';
  DesktopMenuCheck.Top := HotkeysCheck.Height + ScaleY(6);
  DesktopMenuCheck.Width := PlacementPage.SurfaceWidth;
  DesktopMenuCheck.Height := ScaleY(20);
  DesktopMenuCheck.TabOrder := 1;
  DesktopMenuCheck.Checked := not RegValueExists(HKLM64, MenuKey, 'LegacyDisable');
  DesktopMenuCheck.OnClick := @UpdatePlacementOptions;
  PlacementPage.CheckListBox.Top := DesktopMenuCheck.Top + DesktopMenuCheck.Height + ScaleY(8);
  PlacementPage.CheckListBox.Left := ScaleX(16);
  PlacementPage.CheckListBox.Width := PlacementPage.SurfaceWidth - ScaleX(16);
  PlacementPage.CheckListBox.Height := PlacementPage.SurfaceHeight - PlacementPage.CheckListBox.Top;
  PlacementPage.CheckListBox.Enabled := RequestedPosition = '';
  PlacementPage.Add('&Automatic');
  PlacementPage.Add('&Top');
  PlacementPage.Add('&Bottom');
  PlacementPage.SelectedValueIndex := 0;
  if CompareText(Value, 'Top') = 0 then PlacementPage.SelectedValueIndex := 1;
  if CompareText(Value, 'Bottom') = 0 then PlacementPage.SelectedValueIndex := 2;
  UpdatePlacementOptions(DesktopMenuCheck);
  OptionsPage := CreateInputOptionPage(PlacementPage.ID, 'Installation options',
    'Choose shortcuts and mode artwork.', '', False, False);
  OptionsPage.Add('Add a &desktop shortcut');
  OptionsPage.Add('Add Launch ACMS and Uninstall ACMS to the Start &menu');
  OptionsPage.Add('Use Armoury Crate mode &icons');
  OptionsPage.Values[DesktopShortcutOption] := False;
  OptionsPage.Values[StartMenuShortcutsOption] := ReadPreference('StartMenuShortcutsEnabled', True);
  OptionsPage.CheckListBox.ItemEnabled[ArmouryCrateIconsOption] := HasArmouryCrateIcons;
  OptionsPage.Values[ArmouryCrateIconsOption] := OptionsPage.CheckListBox.ItemEnabled[ArmouryCrateIconsOption] and
    ReadPreference('ArmouryCrateIconsOptIn', False);
  OptionsPage.CheckListBox.MinItemHeight := ScaleY(22);
  OptionsPage.CheckListBox.Height := ScaleY(70);
  IconNotice := TNewStaticText.Create(OptionsPage);
  IconNotice.Parent := OptionsPage.Surface;
  IconNotice.AutoSize := False;
  IconNotice.WordWrap := True;
  IconNotice.Left := ScaleX(20);
  IconNotice.Top := OptionsPage.CheckListBox.Top + OptionsPage.CheckListBox.Height + ScaleY(4);
  IconNotice.Width := OptionsPage.SurfaceWidth - IconNotice.Left;
  IconNotice.Caption := 'Setup makes local light and dark copies of the installed ASUS icons for the tray and desktop menu.';
  if OptionsPage.CheckListBox.ItemEnabled[ArmouryCrateIconsOption] and
    ReadPreference('UseArmouryCrateIcons', FileExists(ExpandConstant('{commonappdata}\ASUS Mode Shortcuts\AsusMode.exe'))) and
    not RegValueExists(HKCU, PreferencesKey, 'ArmouryCrateIconsOptIn') then
    IconNotice.Caption := IconNotice.Caption + #13#10#13#10 +
      'Select this checkbox to use ASUS icons after upgrading.';
  WizardForm.AdjustLabelHeight(IconNotice);
  Log(Format('Armoury Crate icon option: available=%d, selected=%d.', [
    Ord(OptionsPage.CheckListBox.ItemEnabled[ArmouryCrateIconsOption]), Ord(OptionsPage.Values[ArmouryCrateIconsOption])]));
  StartupChoices := TNewCheckListBox.Create(WizardForm);
  StartupChoices.Parent := WizardForm.ReadyMemo.Parent;
  StartupChoices.BorderStyle := bsNone;
  StartupChoices.ParentColor := True;
  StartupChoices.WantTabs := True;
  StartupChoices.Left := WizardForm.ReadyMemo.Left;
  StartupChoices.Width := WizardForm.ReadyMemo.Width;
  StartupChoices.MinItemHeight := ScaleY(22);
  StartupChoices.Height := ScaleY(48);
  StartupChoices.AddCheckBox('Start with Windows', '', 0, ReadStartup, True, False, False, nil);
  StartupChoices.AddCheckBox('Start app after installation', '', 0, True, True, False, False, nil);
  WizardForm.ReadyMemo.Top := WizardForm.ReadyMemo.Top + StartupChoices.Height + ScaleY(8);
  WizardForm.ReadyMemo.Height := WizardForm.ReadyMemo.Height - StartupChoices.Height - ScaleY(8);
  if not WizardSilent then
    PreflightPage := CreateOutputMarqueeProgressPage('Checking installation requirements',
      'Setup will check this computer before installing the mode switcher.');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := WizardSilent and ((PageID = AsusSoftwarePage.ID) or
    ((PageID = PlacementPage.ID) and (RequestedPosition <> '')));
end;

function SelectedPlacement: String;
begin
  case PlacementPage.SelectedValueIndex of
    1: Result := 'Top';
    2: Result := 'Bottom';
  else
    Result := 'Auto';
  end;
end;

function OptionArgument(Name: String; Enabled: Boolean): String;
begin
  Result := ' -' + Name + ' ';
  if Enabled then Result := Result + 'Enabled'
  else Result := Result + 'Disabled';
end;

function InstallerArguments: String;
begin
  Result := ' -MenuPosition ' + SelectedPlacement +
    OptionArgument('DesktopMenu', DesktopMenuCheck.Checked) +
    OptionArgument('Hotkeys', HotkeysCheck.Checked) +
    OptionArgument('StartWithWindows', StartupChoices.Checked[StartupOption]) +
    OptionArgument('StartApp', WizardSilent or StartupChoices.Checked[StartAppOption]) +
    OptionArgument('DesktopShortcut', OptionsPage.Values[DesktopShortcutOption]) +
    OptionArgument('StartMenuShortcuts', OptionsPage.Values[StartMenuShortcutsOption]);
  if not WizardSilent and OptionsPage.CheckListBox.ItemEnabled[ArmouryCrateIconsOption] then
    Result := Result + OptionArgument('ArmouryCrateIcons', OptionsPage.Values[ArmouryCrateIconsOption]);
end;

procedure ShowSetupStage(const Stage: String);
begin
  Log(StagePrefix + Stage);
  if CheckingRequirements then begin
    if PreflightPage <> nil then PreflightPage.SetText(Stage, '');
  end else
    WizardForm.StatusLabel.Caption := Stage;
end;

procedure LogSetupOutput(const Line: String; const Error, FirstLine: Boolean);
begin
  if not Error and (Copy(Line, 1, Length(StagePrefix)) = StagePrefix) then
    ShowSetupStage(Copy(Line, Length(StagePrefix) + 1, Length(Line)))
  else
    Log(Line);
end;

procedure EnableWizardDuringWait(Window: HWND; Message: UINT; TimerId: UINT_PTR; Time: DWORD);
begin
  if TimerId <> WizardWaitTimer then Exit;
  KillTimer(0, TimerId);
  WizardWaitTimer := 0;
  { ExecAndLogOutput disables the window before pumping messages. The progress pages already lock navigation. }
  EnableWindow(WizardForm.Handle, True);
end;

function RunPowerShell(Script, Arguments, ErrorFile: String): String;
var
  ExitCode: Integer;
  PowerShell, Parameters: String;
  Started: Boolean;
  ErrorLines: TArrayOfString;
begin
  Result := '';
  DeleteFile(ErrorFile);
  PowerShell := ExpandConstant('{sysnative}\WindowsPowerShell\v1.0\powershell.exe');
  Parameters := '-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File "' + Script + '" ' + Arguments;
  if IsUninstaller then
    Started := Exec(PowerShell, Parameters, ExtractFileDir(Script), SW_HIDE, ewWaitUntilTerminated, ExitCode)
  else begin
    try
      if WizardForm.Visible then
        WizardWaitTimer := SetTimer(0, 0, 10, CreateCallback(@EnableWizardDuringWait));
      Started := ExecAndLogOutput(PowerShell, Parameters, ExtractFileDir(Script), SW_HIDE,
        ewWaitUntilTerminated, ExitCode, @LogSetupOutput);
    finally
      if WizardWaitTimer <> 0 then begin
        KillTimer(0, WizardWaitTimer);
        WizardWaitTimer := 0;
      end;
    end;
  end;
  if not Started then
    Result := 'Could not start Windows PowerShell. ' + SysErrorMessage(ExitCode)
  else if ExitCode <> 0 then begin
    Result := 'The setup script exited with code ' + IntToStr(ExitCode) + '.';
    if LoadStringsFromFile(ErrorFile, ErrorLines) and (GetArrayLength(ErrorLines) > 0) then
      Result := ErrorLines[0];
    Log(Result);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{#AppFolder}')) <> 0 then begin
    Result := 'Setup uses the standard Program Files folder.';
    Exit;
  end;
  if (RequestedPosition <> '') and (CompareText(RequestedPosition, SelectedPlacement) <> 0) then begin
    Result := 'MenuPosition must be Auto, Top, or Bottom.';
    Exit;
  end;
  CheckingRequirements := True;
  try
    if PreflightPage <> nil then begin
      PreflightPage.SetText('Preparing installer files...', '');
      PreflightPage.Show;
      PreflightPage.ProgressBar.Style := npbstMarquee;
    end;
    if not PayloadExtracted then begin
      ShowSetupStage('Preparing installer files...');
      ExtractTemporaryFiles('{tmp}\*');
      PayloadExtracted := True;
    end;
    ShowSetupStage('Starting the compatibility checks...');
    Result := RunPowerShell(ExpandConstant('{tmp}\Setup.ps1'),
      '-CheckOnly -Packaged' + InstallerArguments, ExpandConstant('{tmp}\setup-error.txt'));
  finally
    CheckingRequirements := False;
    if PreflightPage <> nil then PreflightPage.Hide;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  { Inno Setup restores the wizard after preflight and again before Finish. }
  if (CurStep = ssInstall) and WizardWasMinimized then
    ShowWindow(WizardForm.Handle, SW_SHOWMINNOACTIVE);
  if CurStep = ssPostInstall then begin
    ShowSetupStage('Starting the mode switcher setup...');
    WizardForm.FilenameLabel.Caption := '';
    WizardForm.ProgressGauge.Style := npbstMarquee;
    try
      SetupError := RunPowerShell(ExpandConstant('{tmp}\Setup.ps1'),
        '-Packaged' + InstallerArguments, ExpandConstant('{tmp}\setup-error.txt'));
    finally
      WizardForm.ProgressGauge.Style := npbstNormal;
      WizardWasMinimized := IsIconic(WizardForm.Handle);
    end;
  end;
end;

procedure CurPageChanged(PageID: Integer);
begin
  if PageID = wpInstalling then
    WizardWasMinimized := IsIconic(WizardForm.Handle);
  if PageID = wpReady then
    StartupChoices.Top := WizardForm.ReadyMemo.Top - StartupChoices.Height - ScaleY(8);
  if PageID = wpFinished then begin
    if WizardWasMinimized then ShowWindow(WizardForm.Handle, SW_SHOWMINNOACTIVE);
    if SetupError <> '' then begin
      WizardForm.FinishedHeadingLabel.Caption := 'Setup could not finish';
      WizardForm.FinishedLabel.Caption := SetupError + #13#10#13#10 +
        'See setup-result.txt in %LOCALAPPDATA%\ASUS Mode Shortcuts. You can run Setup again or remove the app from Installed apps.';
    end;
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if SetupError <> '' then Result := 1;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ErrorFile, ErrorMessage: String;
begin
  if CurUninstallStep = usUninstall then begin
    ErrorFile := ExpandConstant('{tmp}\uninstall-error.txt');
    ErrorMessage := RunPowerShell(ExpandConstant('{app}\Uninstall.ps1'), '-ErrorFile "' + ErrorFile + '"', ErrorFile);
    if ErrorMessage <> '' then RaiseException(ErrorMessage);
  end;
end;
