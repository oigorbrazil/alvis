# Alvis para macOS

Aplicativo nativo em C# com Avalonia. Usa o mesmo serviço local em Python do Windows (`skills/coding/scripts`) e o mesmo visual. Inclui agentes locais, chat, Dispositivos, agentes hospedados no Windows, Tarefas, Anotações, Biblioteca e Configurações.

Ficam para as próximas etapas: voz, pet, controle do computador, compartilhamento de tela e arquivos entre computadores, hospedagem de agentes no Mac, Cérebro, Ideias, Workflows, avisos do sistema e ligação com o celular.

## Instalar

Requer macOS 14 ou mais novo e Python 3.9 ou mais novo. Escolha o pacote do processador do Mac: **Apple-Silicon** (M1 em diante) ou **Intel**.

1. Extraia o `.zip` e arraste o **Alvis** para **Aplicativos**.
2. O aplicativo ainda não tem a assinatura paga da Apple, e o Mac bloqueia a primeira abertura. Libere somente o Alvis pelo Terminal:

   ```sh
   xattr -dr com.apple.quarantine /Applications/Alvis.app
   ```

3. Se o Alvis pedir o Python, rode `xcode-select --install`.
4. Em **Configurações → IAs**, veja se o Claude e o Codex estão prontos. O login é feito por eles, no Terminal.

As conversas ficam em `~/.config/coding-opus`. As anotações são arquivos Markdown em `Documentos/second brain`.

## Conectar ao Windows

1. Em **Dispositivos** no Mac, informe o e-mail da conta que já usa no Alvis do Windows. Abra o link no Mac ou informe o código. O canal usa CPython padrão de 3.9 a 3.14, da mesma arquitetura do aplicativo.
2. No Windows, abra **Dispositivos**, atualize a lista e clique em **Permissões** ao lado do nome do Mac. Selecione o projeto, habilite **Criar agentes neste PC** e escolha o limite de acesso. As permissões ficam no Windows.
3. No Mac, clique em **Novo agente** ou **Ver agentes** no computador online. A lista inclui agentes criados ou transferidos para o projeto pelo canal remoto. Os agentes locais comuns permanecem privados.
4. Escolha Codex ou Claude, configurado no Windows. O chat abre em somente leitura. Acesso total exige confirmação no Windows para cada pedido. Parar ou sair da conversa durante a execução solicita interrupção. Mantenha os dois aplicativos abertos.

## O que saber

- **Enter** envia e **Shift+Enter** quebra a linha. Durante o trabalho, a mensagem orienta o agente no próximo passo; **Pôr na fila** deixa para depois.
- **Command+1 a 5** troca de área, **Command+N** cria o item da área aberta e **Command+,** abre as configurações.
- Documentos abrem no programa deles e textos no editor padrão. Outros arquivos são apenas mostrados no Finder: o aplicativo não executa o que um agente criou.
- Se uma anotação mudar em outro programa, o Alvis pergunta antes de salvar e nunca escreve por cima.

## Desenvolvimento

Requer .NET SDK 10 e Python 3. Funciona no Windows, no Linux e no macOS.

```sh
py mac-desktop/tests/check.py   # abre todas as telas sem monitor, com dados e agente simulados; capturas em dist/mac-checks
py mac-desktop/build.py         # gera os dois pacotes em dist/mac
```

`build.py` usa o Alvis Memory baixado por `vps/build.py` e confere a assinatura de cada programa nativo do pacote para Apple Silicon. `Alvis.icns` vem de `dotnet tests/bin/Release/net10.0/Alvis.Mac.Checks.dll --icon Alvis.icns`.

A checagem usa o Avalonia sem janela. Barra de título, menus do sistema, seletor de arquivos, Finder e a liberação do macOS precisam ser vistos em um Mac.
