#define Product "Pocket Deck Studio"
#define Version "1.1.0"
[Setup]
AppId={{2457FEB0-EEB9-4B60-B71D-E57C76C4C6FD}
AppName={#Product}
AppVersion={#Version}
AppVerName={#Product} {#Version}
AppPublisher={#Product}
VersionInfoVersion={#Version}.0
DefaultDirName={localappdata}\Programs\Pocket Deck Studio
DefaultGroupName={#Product}
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
MinVersion=10.0
OutputDir=..\release
OutputBaseFilename=PocketDeck-Studio-Setup
SetupIconFile=..\release\PocketDeck.ico
UninstallDisplayIcon={app}\PocketDeck.exe
WizardStyle=modern
WizardImageFile=..\release\Welcome.png
WizardSmallImageFile=..\release\Logo.png
Compression=lzma2
SolidCompression=yes
UninstallDisplayName={#Product}
CloseApplications=yes
CloseApplicationsFilter=PocketDeck.exe
RestartApplications=no
UsePreviousAppDir=yes
[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
[Files]
Source: "..\release\PocketDeck.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; DestName: "User Guide.txt"; Flags: ignoreversion
Source: "..\deck.py"; DestDir: "{app}"; DestName: "original-deck.py"; Flags: ignoreversion
[Icons]
Name: "{group}\Pocket Deck Studio"; Filename: "{app}\PocketDeck.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Pocket Deck Studio"; Filename: "{app}\PocketDeck.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\PocketDeck.exe"; Description: "Open Pocket Deck Studio"; Flags: nowait postinstall skipifsilent
[Code]
function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    MsgBox('Pocket Deck Studio requires Microsoft .NET Framework 4.8 or later. Install it and run setup again.', mbError, MB_OK);
end;
