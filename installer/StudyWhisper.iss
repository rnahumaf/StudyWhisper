#ifndef PublishDir
  #define PublishDir "..\artifacts\publish-0.1.30"
#endif
#ifndef ArtifactDir
  #define ArtifactDir "..\artifacts"
#endif
[Setup]
AppId={{DA58DA7B-2A51-4F8A-90FA-70637B036A4B}
AppName=StudyWhisper
AppVersion=0.1.30
AppPublisher=StudyWhisper contributors
DefaultDirName={localappdata}\Programs\StudyWhisper
DefaultGroupName=StudyWhisper
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#ArtifactDir}
OutputBaseFilename=StudyWhisper-0.1.30-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE
UninstallDisplayIcon={code:ProgramDir}\StudyWhisper.exe
CloseApplications=yes
RestartApplications=no
[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,StudyWhisper.exe"
Source: "{#PublishDir}\StudyWhisper.exe"; DestDir: "{code:ProgramDir}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\README.md"; DestDir: "{app}"
Source: "..\docs\*"; DestDir: "{app}\docs"; Flags: recursesubdirs createallsubdirs
[Icons]
Name: "{userprograms}\StudyWhisper"; Filename: "{code:ProgramDir}\StudyWhisper.exe"
Name: "{userdesktop}\StudyWhisper"; Filename: "{code:ProgramDir}\StudyWhisper.exe"; WorkingDir: "{code:ProgramDir}"
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "StudyWhisper"; Flags: uninsdeletevalue
[Run]
Filename: "{code:ProgramDir}\StudyWhisper.exe"; Description: "Abrir StudyWhisper (monitoramento pausado)"; Flags: nowait postinstall skipifsilent unchecked

[Code]
// An in-use single-file .NET bundle must stay at its original path.
// Explicit live upgrades select the free location. Normal upgrades keep the existing location.
var
  TargetDir: String;

function ProgramDir(Param: String): String;
var
  Root, Bin: String;
  UseBin: Boolean;
begin
  if TargetDir = '' then
  begin
    Root := ExpandConstant('{app}');
    Bin := Root + '\bin';
    UseBin := FileExists(Bin + '\StudyWhisper.exe');
    if ExpandConstant('{param:KeepSession|0}') = '1' then
      UseBin := FileExists(Root + '\StudyWhisper.exe');
    if UseBin then TargetDir := Bin else TargetDir := Root;
  end;
  Result := TargetDir;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Root: String;
begin
  TargetDir := '';
  Root := ExpandConstant('{app}');
  if (ExpandConstant('{param:KeepSession|0}') = '1') and
    FileExists(Root + '\StudyWhisper.exe') and FileExists(Root + '\bin\StudyWhisper.exe') then
    Result := 'A atualização anterior ainda não foi concluída.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  RunKey, Value, Root: String;
begin
  if CurStep <> ssPostInstall then exit;
  RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
  Root := ExpandConstant('{app}');
  if RegQueryStringValue(HKCU, RunKey, 'StudyWhisper', Value) and
    ((Value = '"' + Root + '\StudyWhisper.exe" --startup') or
     (Value = '"' + Root + '\bin\StudyWhisper.exe" --startup')) then
    RegWriteStringValue(HKCU, RunKey, 'StudyWhisper', '"' + ProgramDir('') + '\StudyWhisper.exe" --startup');
end;
