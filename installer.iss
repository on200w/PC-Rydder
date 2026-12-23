; Lager installasjonsprogrammet. Bygg appen til publish\ først, og kjør så: ISCC /DVersion=1.2.3 installer.iss
#ifndef Version
  #error Oppgi versjonen med /DVersion=1.2.3
#endif

[Setup]
AppId=PC-Vaktmester
AppName=PC-Vaktmester
; Appen retter versjonen i Windows selv etter en oppdatering (Updater.RegisterVersion)
AppVersion={#Version}
AppVerName=PC-Vaktmester
VersionInfoVersion={#Version}
AppPublisher=on200w
AppPublisherURL=https://on200w.github.io/PC-Vaktmester/
; Brukerens egen mappe, slik at verken installasjon eller oppdatering krever administrator
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\PC-Vaktmester
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
; Samme navn som i App.xaml.cs. Ber brukeren lukke appen før filen byttes eller fjernes
AppMutex=PC-Vaktmester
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
ConfirmUninstall=Vil du avinstallere %1?%n%nInnstillinger du har endret i Windows, blir værende. Vil du angre dem, velger du Nei og tilbakestiller dem under Sikkerhetskopi i appen først.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "publish\PC-Vaktmester.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\PC-Vaktmester"; Filename: "{app}\PC-Vaktmester.exe"
Name: "{autodesktop}\PC-Vaktmester"; Filename: "{app}\PC-Vaktmester.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PC-Vaktmester.exe"; Description: "{cm:LaunchProgram,PC-Vaktmester}"; Flags: nowait postinstall skipifsilent

; Rester etter oppdateringer, og det .NET pakker ut ved oppstart. Sikkerhetskopien i {localappdata}\PC-Vaktmester beholdes
[UninstallDelete]
Type: files; Name: "{app}\PC-Vaktmester.ny.exe"
Type: files; Name: "{app}\PC-Vaktmester.exe.tmp"
Type: filesandordirs; Name: "{%TEMP}\.net\PC-Vaktmester"
