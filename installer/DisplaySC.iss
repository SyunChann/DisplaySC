#ifndef MyAppVersion
  #error MyAppVersion must be set by build-installer.ps1
#endif
#ifndef PayloadDir
  #error PayloadDir must point to the self-contained PC publish directory
#endif
#ifndef InstallerOutput
  #error InstallerOutput must point to an output directory
#endif
[Setup]
AppId={{5FB36DCB-BE2A-4271-AC03-ABF76976D535}
AppName=DisplaySC
AppVersion={#MyAppVersion}
AppPublisher=DisplaySC contributors
AppPublisherURL=https://github.com/SyunChann/DisplaySC
DefaultDirName={autopf}\DisplaySC
DefaultGroupName=DisplaySC
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
AppMutex=Local\DisplaySC.Manager
CloseApplications=no
RestartApplications=no
SetupIconFile=..\windows\TabletDisplay.Manager\Assets\DisplaySC.ico
UninstallDisplayIcon={app}\TabletDisplay.exe
LicenseFile=..\LICENSE
OutputDir={#InstallerOutput}
OutputBaseFilename=DisplaySC-Setup-x64
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: desktopicon; Description: "바탕 화면에 바로 가기 만들기"; GroupDescription: "추가 바로 가기:"; Flags: unchecked
[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\DisplaySC"; Filename: "{app}\TabletDisplay.exe"; WorkingDir: "{app}"
Name: "{group}\DisplaySC 제거"; Filename: "{uninstallexe}"
Name: "{autodesktop}\DisplaySC"; Filename: "{app}\TabletDisplay.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\TabletDisplay.exe"; Description: "DisplaySC 실행"; Flags: postinstall nowait skipifsilent shellexec

[UninstallRun]
Filename: "{app}\TabletDisplay.exe"; Parameters: "--remove-startup"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveDisplaySCStartup"
