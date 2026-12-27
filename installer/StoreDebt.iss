#ifndef AppVersion
  #error AppVersion must be set by build-installer.ps1
#endif
#define AppTitle "دفتر ديون المحل"
#define MainExe "دفتر_ديون_المحل.exe"
[Setup]
AppId={{0A03A1A8-A917-4A8F-8D38-607E59A6E24F}
AppName={#AppTitle}
AppVersion={#AppVersion}
AppPublisher=Radwan Abd alhady Ahmed
AppPublisherURL=https://rdwan.dev
AppUpdatesURL=https://github.com/rad03i2/mahmood_awad/releases/latest
DefaultDirName={autopf}\StoreDebt Desktop
DefaultGroupName={#AppTitle}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\Installer_Output
OutputBaseFilename=StoreDebt-Setup-x64
SetupIconFile=..\StoreDebt.Desktop\Assets\shop.ico
UninstallDisplayIcon={app}\{#MainExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
AppMutex=Local\StoreDebt.Desktop.v1
AllowNoIcons=no

[Files]
Source: "..\Release_App\{#MainExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{commonprograms}\{#AppTitle}"; Filename: "{app}\{#MainExe}"; WorkingDir: "{app}"
Name: "{commondesktop}\{#AppTitle}"; Filename: "{app}\{#MainExe}"; WorkingDir: "{app}"

[Registry]
; Start for each interactive Windows login. Windows still controls login timing and startup settings.
Root: HKLM64; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "StoreDebtDesktop"; ValueData: """{app}\{#MainExe}"" --startup"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MainExe}"; Description: "تشغيل دفتر ديون المحل"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent runasoriginaluser

; The installer owns application files and shortcuts only.
; Never add deletion rules for either LocalAppData ledger directory or backup folders.
