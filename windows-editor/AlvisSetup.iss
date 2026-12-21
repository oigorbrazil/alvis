[Setup]
AppId={{D7242295-B4CB-4B6D-B5E1-FB5CA7FEAC54}
AppName=Alvis
AppVersion={#OpusVersion}
AppPublisher=oigorbrazil
AppPublisherURL=https://github.com/oigorbrazil/alvis
AppSupportURL=https://github.com/oigorbrazil/alvis/issues
; The folder was once called Coding Opus. Any other place the person chose is kept.
DefaultDirName={code:AppFolder}
UsePreviousAppDir=no
DefaultGroupName=Alvis
UsePreviousGroup=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
WizardStyle=modern
SetupLogging=yes
Compression=lzma2
SolidCompression=yes
RestartApplications=no
UninstallDisplayIcon={app}\editor\Alvis.exe
OutputBaseFilename=Alvis-Setup-x64
SetupIconFile={#StageDir}\Alvis.ico
VersionInfoDescription=Instalador do Alvis

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "opusskills"; Description: "{cm:OpusSkills}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[CustomMessages]
brazilianportuguese.OpusSkills=Instalar a Alvis Memory no Codex e no Claude Code
english.OpusSkills=Install Alvis Memory in Codex and Claude Code
brazilianportuguese.OpusSetupError=Não foi possível preparar o Alvis. Consulte o log da instalação.
english.OpusSetupError=Alvis could not be prepared. See the setup log.

[Files]
Source: "{#StageDir}\payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Alvis"; Filename: "{app}\editor\Alvis.exe"; WorkingDir: "{app}\editor"
Name: "{userdesktop}\Alvis"; Filename: "{app}\editor\Alvis.exe"; WorkingDir: "{app}\editor"; Tasks: desktopicon

[Registry]
; The app writes this one itself, in Configurações → Funcionamento.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Alvis"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\editor\Alvis.exe"; WorkingDir: "{app}\editor"; Flags: nowait skipifsilent

; Parts that earlier versions installed and this one no longer has.
[InstallDelete]
Type: files; Name: "{app}\coding\scripts\rtk_integration.py"
Type: filesandordirs; Name: "{app}\components\orchestration-opus"

[UninstallDelete]
Type: files; Name: "{app}\editor\launcher.json"

[Code]
// The skill used to keep its own copies of the app. A shortcut left from then would go on opening an old version.
function FormerFolder: String;
begin
  Result := ExpandConstant('{localappdata}\Programs\Coding Opus');
end;

function AppFolder(Param: String): String;
var
  Previous: String;
begin
  Result := ExpandConstant('{localappdata}\Programs\Alvis');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{D7242295-B4CB-4B6D-B5E1-FB5CA7FEAC54}_is1', 'Inno Setup: App Path', Previous) then
    if (Previous <> '') and (CompareText(RemoveBackslashUnlessRoot(Previous), FormerFolder) <> 0) then
      Result := Previous;
end;

procedure FollowApp(Shortcut: String);
var
  Shell, Link: Variant;
  Target: String;
begin
  if not FileExists(Shortcut) then
    Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Link := Shell.CreateShortcut(Shortcut);
    Target := Link.TargetPath;
    if (Pos(Lowercase(ExpandConstant('{localappdata}\Coding Opus\Editor\')), Lowercase(Target)) <> 1) and
       (Pos(Lowercase(FormerFolder + '\'), Lowercase(Target)) <> 1) then
      Exit;
    Link.TargetPath := ExpandConstant('{app}\editor\Alvis.exe');
    Link.WorkingDirectory := ExpandConstant('{app}\editor');
    Link.IconLocation := ExpandConstant('{app}\editor\Alvis.exe') + ',0';
    Link.Save;
    Log('Shortcut updated: ' + Shortcut);
  except
    Log('Shortcut not updated: ' + Shortcut + ': ' + GetExceptionMessage);
  end;
end;

procedure CurStepChanged(CurrentStep: TSetupStep);
var
  ExitCode: Integer;
  Args: String;
  Output: TExecOutput;
  Index: Integer;
  Startup: String;
begin
  if CurrentStep <> ssPostInstall then
    Exit;

  Args := '"' + ExpandConstant('{app}\installer_setup.py') + '"';
  if not WizardIsTaskSelected('opusskills') then
    Args := Args + ' --app-only';
  if not ExecAndCaptureOutput(ExpandConstant('{app}\runtime\python.exe'), Args, ExpandConstant('{app}'),
      SW_HIDE, ewWaitUntilTerminated, ExitCode, Output) or (ExitCode <> 0) then
  begin
    for Index := 0 to GetArrayLength(Output.StdErr) - 1 do
      Log(Output.StdErr[Index]);
    RaiseException(CustomMessage('OpusSetupError'));
  end;

  // Keep the previous launcher usable if the upgrade is interrupted.
  if FileExists(ExpandConstant('{app}\editor\Alvis.exe')) then
  begin
    DeleteFile(ExpandConstant('{app}\editor\Opus Agent.exe'));
    DeleteFile(ExpandConstant('{userprograms}\Opus Agent\Opus Agent.lnk'));
    RemoveDir(ExpandConstant('{userprograms}\Opus Agent'));
    FollowApp(ExpandConstant('{userdesktop}\Alvis.lnk'));
    FollowApp(ExpandConstant('{userprograms}\Alvis.lnk'));
    FollowApp(ExpandConstant('{userappdata}\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Alvis.lnk'));
    if CompareText(ExpandConstant('{app}'), FormerFolder) <> 0 then
    begin
      if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Alvis', Startup) then
        if Pos(Lowercase(FormerFolder + '\'), Lowercase(Startup)) > 0 then
          RegWriteStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Alvis', '"' + ExpandConstant('{app}\editor\Alvis.exe') + '" --background');
      // Only the program is there. What the person has is in other folders.
      if FileExists(FormerFolder + '\unins000.exe') and FileExists(FormerFolder + '\installer_setup.py') then
        DelTree(FormerFolder, True, True, True);
    end;
  end;
end;
