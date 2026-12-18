; Hilt installer (Inno Setup 6). Built by GitHub Actions: iscc /DMyVersion=1.4.0 installer\Hilt.iss
#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif

[Setup]
AppId={{6E0B6A2C-8C1F-4C4E-9B2A-7B5C1D3E9F41}
AppName=Hilt
AppVersion={#MyVersion}
AppPublisher=Hilt
AppComments=Leadjoy Saber Plus companion
DefaultDirName={localappdata}\Programs\Hilt
DefaultGroupName=Hilt
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Hilt-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Hilt.exe
CloseApplications=yes
RestartApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "autostart"; Description: "Start Hilt with Windows (in the tray)"; GroupDescription: "Startup:"
Name: "getvigem"; Description: "Open the ViGEmBus download page (virtual controller driver - required)"; GroupDescription: "Drivers:"; Check: not ViGEmInstalled
Name: "gethidhide"; Description: "Open the HidHide download page (stops double input - recommended)"; GroupDescription: "Drivers:"; Check: not HidHideInstalled

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Hilt"; Filename: "{app}\Hilt.exe"
Name: "{group}\Uninstall Hilt"; Filename: "{uninstallexe}"
Name: "{userdesktop}\Hilt"; Filename: "{app}\Hilt.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Hilt"; ValueData: """{app}\Hilt.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "https://github.com/nefarius/ViGEmBus/releases/latest"; Flags: shellexec runasoriginaluser postinstall nowait skipifsilent; Description: "Download ViGEmBus"; Tasks: getvigem
Filename: "https://github.com/nefarius/HidHide/releases/latest"; Flags: shellexec runasoriginaluser postinstall nowait skipifsilent; Description: "Download HidHide"; Tasks: gethidhide
Filename: "{app}\Hilt.exe"; Description: "Start Hilt now"; Flags: postinstall nowait

[Code]
function ViGEmInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\ViGEmBus');
end;

function HidHideInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\HidHide');
end;
