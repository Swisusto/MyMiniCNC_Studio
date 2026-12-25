#define AppName "MyMiniCNC Studio"
#define AppVersion "0.5.17"
[Setup]
AppId={{706B52A4-285D-4F86-9BF8-0579D8F5CFF5}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=MyMiniCNC
AppPublisherURL=https://myminicnc.it
AppSupportURL=https://github.com/Swisusto/MyMiniCNC_Studio/issues
AppUpdatesURL=https://github.com/Swisusto/MyMiniCNC_Studio/releases
DefaultDirName={localappdata}\Programs\MyMiniCNC Studio
DefaultGroupName=MyMiniCNC Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
SetupIconFile=media\studio.ico
UninstallDisplayIcon={app}\MyMiniCNC-Studio.exe
OutputBaseFilename=MyMiniCNC-Studio-Setup
OutputDir=dist
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x86compatible
CloseApplications=yes
RestartApplications=no
LicenseFile=LICENSE

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[CustomMessages]
english.DesktopIcon=Create a desktop shortcut
italian.DesktopIcon=Crea un collegamento sul desktop
english.RunStudio=Launch MyMiniCNC Studio
italian.RunStudio=Avvia MyMiniCNC Studio
english.Donate=Support MyMiniCNC with a voluntary PayPal donation (opens browser)
italian.Donate=Sostieni MyMiniCNC con una donazione volontaria PayPal (apre il browser)
english.BuyPlans=Explore the CNC plans and STL files on Cults3D (opens browser)
italian.BuyPlans=Scopri e acquista i file STL del progetto su Cults3D (apre il browser)

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "MyMiniCNC-Studio.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\MyMiniCNC Studio"; Filename: "{app}\MyMiniCNC-Studio.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\MyMiniCNC Studio"; Filename: "{app}\MyMiniCNC-Studio.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\MyMiniCNC-Studio.exe"; Parameters: "en"; Description: "{cm:RunStudio}"; Languages: english; Flags: nowait postinstall skipifsilent
Filename: "{app}\MyMiniCNC-Studio.exe"; Parameters: "it"; Description: "{cm:RunStudio}"; Languages: italian; Flags: nowait postinstall skipifsilent
Filename: "https://myminicnc.it/dona.php"; Description: "{cm:Donate}"; Flags: shellexec nowait postinstall skipifsilent unchecked
Filename: "https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed"; Description: "{cm:BuyPlans}"; Flags: shellexec nowait postinstall skipifsilent unchecked
