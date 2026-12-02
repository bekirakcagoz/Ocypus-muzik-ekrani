; Build: dotnet publish -c Release -o publish, then ISCC.exe setup.iss
[Setup]
AppId={{7C1E6B0A-52B5-4C0E-9B0B-6B8C2C0E4D11}
AppName=Müzik Ekranı
AppVersion=1.0.0
AppVerName=Müzik Ekranı 1.0.0
DefaultDirName={autopf}\MuzikEkrani
DefaultGroupName=Müzik Ekranı
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=app.ico
UninstallDisplayIcon={app}\MuzikEkrani.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=.
OutputBaseFilename=MuzikEkrani-Setup
; The program lives in the tray and has no window to close, see PrepareToInstall.
CloseApplications=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstüne kısayol ekle"
Name: "autostart"; Description: "Windows açılınca kendiliğinden başlat (Ocypus Display'in otomatik başlaması kapalı olmalı)"; Flags: unchecked

[Files]
Source: "publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\Müzik Ekranı"; Filename: "{app}\MuzikEkrani.exe"
Name: "{autodesktop}\Müzik Ekranı"; Filename: "{app}\MuzikEkrani.exe"; Tasks: desktopicon
Name: "{userstartup}\Müzik Ekranı"; Filename: "{app}\MuzikEkrani.exe"; Tasks: autostart

[Run]
Filename: "{app}\MuzikEkrani.exe"; Description: "Müzik Ekranı'nı şimdi başlat"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im MuzikEkrani.exe"; Flags: runhidden; RunOnceId: "StopApp"

[UninstallDelete]
Type: files; Name: "{localappdata}\MuzikEkrani.log"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im MuzikEkrani.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
