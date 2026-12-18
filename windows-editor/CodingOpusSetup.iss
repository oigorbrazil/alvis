[Setup]
AppId={{D7242295-B4CB-4B6D-B5E1-FB5CA7FEAC54}
AppName=Opus Agent
AppVersion={#OpusVersion}
AppPublisher=oigorbrazil
AppPublisherURL=https://github.com/oigorbrazil/coding-opus
AppSupportURL=https://github.com/oigorbrazil/coding-opus/issues
DefaultDirName={localappdata}\Programs\Coding Opus
DefaultGroupName=Opus Agent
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
UninstallDisplayIcon={app}\editor\Opus Agent.exe
OutputBaseFilename=Opus-Agent-Setup-x64
SetupIconFile={#StageDir}\CodingOpus.ico
VersionInfoDescription=Instalador do Opus Agent

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "opusskills"; Description: "{cm:OpusSkills}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[CustomMessages]
brazilianportuguese.OpusSkills=Instalar Alvis Memory e Orchestration Opus no Codex e no Claude Code
english.OpusSkills=Install Alvis Memory and Orchestration Opus in Codex and Claude Code
brazilianportuguese.WebViewError=O Microsoft Edge WebView2 é necessário. Conecte-se à internet e execute o instalador novamente.
english.WebViewError=Microsoft Edge WebView2 is required. Connect to the internet and run setup again.
brazilianportuguese.OpusSetupError=Não foi possível preparar o Opus Agent. Consulte o log da instalação.
english.OpusSetupError=Opus Agent could not be prepared. See the setup log.

[Files]
Source: "{#StageDir}\payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifndef NativeEditor
Source: "{#StageDir}\MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy
#endif

[Icons]
Name: "{group}\Opus Agent"; Filename: "{app}\editor\Opus Agent.exe"; WorkingDir: "{app}\editor"
Name: "{userdesktop}\Opus Agent"; Filename: "{app}\editor\Opus Agent.exe"; WorkingDir: "{app}\editor"; Tasks: desktopicon

[Run]
Filename: "{app}\editor\Opus Agent.exe"; WorkingDir: "{app}\editor"; Flags: nowait skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\editor\launcher.json"

[Code]
function HasWebView2(): Boolean;
var
  ExitCode: Integer;
begin
  Result := Exec(ExpandConstant('{app}\editor\Opus Agent.exe'), '--check-runtime', '',
    SW_HIDE, ewWaitUntilTerminated, ExitCode) and (ExitCode = 0);
end;

procedure CurStepChanged(CurrentStep: TSetupStep);
var
  ExitCode: Integer;
  Args: String;
  Output: TExecOutput;
  Index: Integer;
begin
  if CurrentStep <> ssPostInstall then
    Exit;

#ifndef NativeEditor
  if not HasWebView2() then
  begin
    ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '',
        SW_HIDE, ewWaitUntilTerminated, ExitCode) or not HasWebView2() then
      RaiseException(CustomMessage('WebViewError'));
  end;
#endif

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
end;
