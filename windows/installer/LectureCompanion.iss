[Setup]
AppId=LectureCompanion.Windows
AppName=Lecture Companion
AppVersion={#ReleaseVersion}
DefaultDirName={localappdata}\Programs\Lecture Companion
DefaultGroupName=Lecture Companion
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#ReleaseDir}
OutputBaseFilename=LectureCompanion-Windows-{#ReleaseVersion}-x64-setup
Compression=zip/1
CloseApplications=yes
UninstallDisplayIcon={app}\LectureCompanion.App.exe

[Files]
Source: "{#AppPublishDir}\*"; DestDir: "{app}"; Excludes: "\LocalAI\*"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#EnginePublishDir}\*"; DestDir: "{app}\LocalAI"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\docs\DEPENDENCIES.md"; DestDir: "{app}"; DestName: "Third-party-dependencies.md"; Flags: ignoreversion
Source: "..\..\docs\AI_MODELS.md"; DestDir: "{app}"; DestName: "AI-models.md"; Flags: ignoreversion

[Icons]
Name: "{group}\Lecture Companion"; Filename: "{app}\LectureCompanion.App.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\LectureCompanion.App.exe"; Description: "Deschide Lecture Companion"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent
