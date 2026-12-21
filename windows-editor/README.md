# Instalador do Alvis para Windows

O instalador para Windows x64 usa o aplicativo de [`native-desktop`](../native-desktop/README.md),
empacotado em `skills/coding/assets/native-editor.zip` com o runtime .NET. Compile com PowerShell,
o SDK do .NET 10, Rust estável com Cargo para Windows x64 e o Inno Setup 6.7 ou superior:

```powershell
./windows-editor/build-installer.ps1 -InnoCompiler 'C:/caminho/para/ISCC.exe'
```

O arquivo sai em `dist/windows/Alvis-Setup-x64.exe`. O script incorpora o Python da
distribuição embutida oficial, as dependências do compartilhamento de computadores e celulares, o aplicativo e as revisões fixadas das duas skills. Os pacotes de conexão para Python 3.13 x64 são verificados por SHA-256 e ficam em `runtime/pc-libs`.

A instalação é por usuário. O menu Iniciar abre o app, e o atalho na Área de Trabalho
é opcional. A instalação interativa abre o aplicativo ao concluir. A opção para preparar as
duas skills preenche as pastas que ainda estiverem vazias e cria o vault padrão quando ele
estiver ausente. Os chats e o contexto Markdown ficam em cada agente; o Second Brain reúne
as notas. A desinstalação preserva os dados dos agentes, o vault e as skills independentes.
