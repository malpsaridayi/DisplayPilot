; DisplayPilot kurulum sihirbazı (Inno Setup 6).
; Derleme: ISCC.exe /DSourceDir=<portable klasörü> /DAppVersion=1.4.4 /O<çıktı klasörü> DisplayPilot.iss
#ifndef AppVersion
  #define AppVersion "1.4.4"
#endif
#ifndef SourceDir
  #define SourceDir "..\release\DisplayPilot-" + AppVersion + "-portable"
#endif

[Setup]
AppId={{6B1D2C57-6C0A-4E1B-9F0E-5D8C1B7A3E41}
AppName=DisplayPilot
AppVersion={#AppVersion}
AppVerName=DisplayPilot {#AppVersion}
AppPublisher=ALP SARIDAYI
AppPublisherURL=https://github.com/malpsaridayi/DisplayPilot
AppSupportURL=https://github.com/malpsaridayi/DisplayPilot/issues
AppUpdatesURL=https://github.com/malpsaridayi/DisplayPilot/releases
AppCopyright=Copyright (c) 2026 ALP SARIDAYI
DefaultDirName={localappdata}\Programs\DisplayPilot
DefaultGroupName=DisplayPilot
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=DisplayPilot-{#AppVersion}-setup
SetupIconFile=..\src\DisplayPilot.App\Assets\DisplayPilot.ico
UninstallDisplayIcon={app}\DisplayPilot.App.exe
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
AppMutex=Local\DisplayPilot.App.SingleInstance
VersionInfoVersion={#AppVersion}
VersionInfoCompany=ALP SARIDAYI
VersionInfoDescription=DisplayPilot Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\DisplayPilot.App.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DisplayPilot.Recovery.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DisplayPilot.Recovery.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourceDir}\KULLANIM.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\DisplayPilot"; Filename: "{app}\DisplayPilot.App.exe"
Name: "{autodesktop}\DisplayPilot"; Filename: "{app}\DisplayPilot.App.exe"; Tasks: desktopicon
; "Windows ile başlat" açıksa kısayol güncellemede yeni yola çevrilir (yoksa oluşturulmaz).
Name: "{userstartup}\DisplayPilot Auto Start"; Filename: "{app}\DisplayPilot.App.exe"; Parameters: "--startup"; Check: StartupShortcutExists

[Run]
Filename: "{app}\DisplayPilot.App.exe"; Description: "{cm:LaunchProgram,DisplayPilot}"; Flags: nowait postinstall skipifsilent

; Uygulama içi güncelleme sessiz kurulum sonunda DisplayPilot'u yeniden açar (/RELAUNCH=1).
Filename: "{app}\DisplayPilot.App.exe"; Flags: nowait; Check: ShouldRelaunch

[UninstallRun]
; Oturum açılışında başlatan zamanlanmış görevi kaldırır (varsa).
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""DisplayPilot Auto Start"" /F"; Flags: runhidden; RunOnceId: "DelStartupTask"

[UninstallDelete]
; Uygulamanın "Windows ile başlat" ayarının oluşturduğu kısayol. Profiller ve ayarlar (%LOCALAPPDATA%\DisplayPilot) korunur.
Type: files; Name: "{userstartup}\DisplayPilot Auto Start.lnk"

[Code]
function StartupShortcutExists: Boolean;
begin
  Result := FileExists(ExpandConstant('{userstartup}\DisplayPilot Auto Start.lnk'));
end;

function ShouldRelaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;
