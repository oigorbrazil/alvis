# Opus Agent for Windows

O build atual prefere `assets/native-editor.zip`, produzido pelo projeto WPF em
[`native-desktop`](../native-desktop/README.md). Com esse pacote, o instalador inclui
o runtime .NET e não instala WebView2. O código abaixo permanece como fallback legado.

Source of `Opus Agent.exe`, the small WinForms window that shows the editor page through the
Microsoft WebView2 runtime. `skills/coding/scripts/desktop_editor.py` unpacks the built package,
`skills/coding/assets/windows-editor.zip`, into `%LOCALAPPDATA%\Coding Opus\Editor` and registers
the Start menu entry; the app starts `editor_server.py` from its `launcher.json`. No desktop
shortcut is created, but an existing desktop `Coding Opus.lnk` that points at an earlier release is
moved to the new one on each update (one pointing anywhere else is left alone).

Build on Windows with the .NET Framework compiler and the official WebView2 package
(`Microsoft.Web.WebView2` 1.0.4314.35, checked by SHA-256):

```powershell
./build.ps1 -SdkPackage microsoft.web.webview2.1.0.4314.35.nupkg -Output ../skills/coding/assets/windows-editor.zip
```

The icon defaults to `skills/coding/assets/coding-opus-app.png`.

## Instalador

O instalador para Windows x64 usa o mesmo editor WebView2 que a skill. Compile com
PowerShell e Inno Setup 6.7 ou superior:

```powershell
./windows-editor/build-installer.ps1 -InnoCompiler 'C:/caminho/para/ISCC.exe'
```

O arquivo sai em `dist/windows/Opus-Agent-Setup-x64.exe`. O script incorpora o Python
da distribuição embutida oficial, o editor compilado de `skills/coding/assets` e as
revisões fixadas das duas skills. O pacote nativo inclui o runtime .NET. Somente o fallback
legado depende do WebView2.

A instalação é por usuário. O menu Iniciar abre o app, e o atalho na Área de Trabalho
é opcional. A instalação interativa abre o editor ao concluir. A opção para preparar as
duas skills preenche as pastas que ainda estiverem vazias e cria o vault padrão quando ele
estiver ausente. Os chats e o contexto Markdown ficam em cada agente; o Second Brain reúne
as notas. A desinstalação do editor preserva os dados dos agentes, o vault e as skills independentes.
