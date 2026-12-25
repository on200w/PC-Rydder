; Lager installasjonsprogrammet. Bygg appen med løse filer til publish\installert\ først (se README), og kjør så: ISCC /DVersion=1.2.3 installer.iss
#ifndef Version
  #error Oppgi versjonen med /DVersion=1.2.3
#endif

[Setup]
AppId=PC-Vaktmester
AppName=PC-Vaktmester
AppVersion={#Version}
AppVerName=PC-Vaktmester
VersionInfoVersion={#Version}
AppPublisher=on200w
AppPublisherURL=https://on200w.github.io/PC-Vaktmester/
; Program Files er anbefalt: der kan ikke skadevare på brukerens konto bytte ut filer som senere kjøres som administrator.
; Uten administrator kan brukeren velge sin egen mappe, {localappdata}\Programs
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
; Ellers får de som har appen i sin egen mappe fra før, aldri spørsmålet. Appen oppgir selv valget ved oppdatering
UsePreviousPrivileges=no
DefaultDirName={autopf}\PC-Vaktmester
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
; Samme navn som i App.xaml.cs. Ber brukeren lukke appen før filen byttes eller fjernes
AppMutex=PC-Vaktmester
; Avbrytes en oppdatering midt i kopieringen, legges ikke de gamle filene tilbake. Da blir appen en blanding av to versjoner
AllowCancelDuringInstall=no
SetupIconFile=app.ico
UninstallDisplayIcon={app}\PC-Vaktmester.exe
WizardStyle=modern dynamic
; Programfilen er allerede komprimert
Compression=lzma2/fast
OutputDir=publish
OutputBaseFilename=PC-Vaktmester-Setup

[Languages]
Name: "no"; MessagesFile: "compiler:Languages\Norwegian.isl"

[Messages]
PrivilegesRequiredOverrideText1=%1 bør installeres for alle brukere. Da ligger programmet i Program Files, der skadevare på kontoen din ikke kan bytte det ut. Det krever administrator.%n%nHar du ikke det, kan du installere bare for deg.
ConfirmUninstall=Vil du avinstallere %1?%n%nInnstillinger du har endret i Windows, blir værende. Vil du angre dem, velger du Nei og tilbakestiller dem under Sikkerhetskopi i appen først.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
; Løse filer, ikke én fil: den pakkes ut i brukerens Temp og kjører derfra, og da hjelper det ikke at den ligger i Program Files
Source: "publish\installert\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\PC-Vaktmester"; Filename: "{app}\PC-Vaktmester.exe"
Name: "{autodesktop}\PC-Vaktmester"; Filename: "{app}\PC-Vaktmester.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PC-Vaktmester.exe"; Description: "{cm:LaunchProgram,PC-Vaktmester}"; Flags: nowait postinstall skipifsilent
; Etter en oppdatering fra appen. Uten administrator, hvis den ikke hadde det fra før
Filename: "{app}\PC-Vaktmester.exe"; Flags: nowait runasoriginaluser skipifnotsilent

; Rester etter oppdateringer, og det .NET pakker ut ved oppstart. Sikkerhetskopien i {localappdata}\PC-Vaktmester beholdes
[UninstallDelete]
Type: files; Name: "{app}\PC-Vaktmester.ny.exe"
Type: files; Name: "{app}\PC-Vaktmester.exe.tmp"
Type: filesandordirs; Name: "{%TEMP}\.net\PC-Vaktmester"

[Code]
{ Fjerner utgaven i brukerens egen mappe når appen er lagt i Program Files, så det ikke blir to.
  Den gamle avinstalleringen kan være byttet ut av skadevare, og kjøres derfor aldri som administrator.
  SPAWNWND finnes bare når Setup selv ba om administrator, og da virker ExecAsOriginalUser. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Uninstaller: String;
  Code: Integer;
begin
  if (CurStep <> ssPostInstall) or not IsAdminInstallMode or
     not RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\PC-Vaktmester_is1', 'UninstallString', Uninstaller) then
    Exit;
  if (ExpandConstant('{param:SPAWNWND}') <> '') and
     ExecAsOriginalUser(RemoveQuotes(Uninstaller), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    Exit;
  if not WizardSilent then
    MsgBox('Den gamle utgaven i brukermappen din ble ikke fjernet. Avinstaller den under Installerte apper i Windows. Den har lavest versjonsnummer.', mbInformation, MB_OK);
end;
