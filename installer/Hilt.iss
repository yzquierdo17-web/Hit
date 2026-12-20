; Spartan Controller Pro installer (Inno Setup 6). Internal name stays Hilt (exe + install folder) so HidHide and updates keep working. Built by GitHub Actions: iscc /DMyVersion=1.4.0 installer\Hilt.iss
#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif

[Setup]
AppId={{6E0B6A2C-8C1F-4C4E-9B2A-7B5C1D3E9F41}
AppName=Spartan Controller Pro
AppVersion={#MyVersion}
AppPublisher=Spartan Controller Pro
AppComments=Pro controller tuner for Saber Plus, DualSense and more
DefaultDirName={localappdata}\Programs\Hilt
DefaultGroupName=Spartan Controller Pro
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=SpartanControllerPro-setup
SetupIconFile=..\src\Hilt.App\Assets\spartan.ico
; Makes Windows refresh its icon cache after install, so shortcuts/taskbar pins pick up the new icon
ChangesAssociations=yes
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
Name: "autostart"; Description: "Start Spartan Controller Pro with Windows (in the tray)"; GroupDescription: "Startup:"
Name: "getvigem"; Description: "Open the ViGEmBus download page (virtual controller driver - required)"; GroupDescription: "Drivers:"; Check: not ViGEmInstalled
Name: "gethidhide"; Description: "Open the HidHide download page (stops double input - recommended)"; GroupDescription: "Drivers:"; Check: not HidHideInstalled

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; old "Hilt" shortcuts from before the rename
Type: files; Name: "{userdesktop}\Hilt.lnk"
Type: filesandordirs; Name: "{userprograms}\Hilt"

[Icons]
Name: "{group}\Spartan Controller Pro"; Filename: "{app}\Hilt.exe"; IconFilename: "{app}\Hilt.exe"; AppUserModelID: "SpartanControllerPro.App"
Name: "{group}\Uninstall Spartan Controller Pro"; Filename: "{uninstallexe}"
Name: "{userdesktop}\Spartan Controller Pro"; Filename: "{app}\Hilt.exe"; IconFilename: "{app}\Hilt.exe"; AppUserModelID: "SpartanControllerPro.App"; Tasks: desktopicon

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
