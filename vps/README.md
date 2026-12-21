# Alvis no VPS

O VPS executa os agentes e as rotinas mesmo com o PC desligado. O Android usa a conta Alvis e o canal de Sessões. A página Configurações → VPS no Windows exporta este pacote e mostra os aparelhos Linux. Ela não envia comandos SSH.

## Preparação

Use Debian 12 ou Ubuntu 24.04 com systemd, internet de saída (HTTPS e WebSocket), SSH e um usuário comum dedicado ao Alvis. No painel do provedor, mantenha a administração SSH restrita a quem precisa. O serviço não exige abrir outra porta de entrada. Como administrador, instale as dependências e habilite a inicialização do serviço do usuário. Substitua alvis pelo usuário real.

    sudo apt update
    sudo apt install python3 python3-venv git unzip ca-certificates dbus-user-session
    sudo loginctl enable-linger alvis

Entre por SSH como esse usuário. Instale e autentique pelo menos uma CLI de IA no Linux (Codex ou Claude Code). Confira o acesso com o próprio comando do provedor. Se usar Node, mantenha a versão instalada disponível após reiniciar. O Alvis registra as pastas dos executáveis durante a instalação. Rode o instalador novamente se mudar o local das CLIs.

## Instalação

1. Entre no Alvis no Android e abra Sessões com internet.
2. No computador, na pasta do ZIP, envie o arquivo com o comando abaixo. Substitua usuario@servidor pelo seu acesso SSH.

       scp Alvis-VPS.zip usuario@servidor:~/
       ssh usuario@servidor

3. No servidor, execute os comandos abaixo. Use um diretório novo para extrair cada versão.

       unzip Alvis-VPS.zip
       cd Alvis-VPS
       bash install.sh

4. Informe o e-mail da conta do celular. Digite o código recebido. Se receber um link ou usar Google, abra o túnel SSH mostrado pelo instalador em outro terminal no computador antes de abrir o link no mesmo computador. Depois de concluir o login, volte ao instalador, pressione Enter e feche o túnel com Ctrl+C.
5. Escolha o celular e adicione as pastas do **Linux**, por exemplo /home/alvis/projetos/site. Escolha um perfil existente ou crie um. Repita para os outros projetos e selecione os números que o celular poderá acessar. Uma pasta pertence a um único perfil.
6. As permissões extras começam desligadas. Escolha se quer gerenciar agentes e rotinas, solicitar escrita, acessar anotações ou o Second Brain. A seleção vale para todos os projetos liberados. As notas são do servidor inteiro.
7. No Android, atualize Sessões, selecione o nome do VPS e escolha o projeto e o agente. Teste uma mensagem com o PC desligado. Para testar a inicialização automática, confira o serviço novamente depois de reiniciar o servidor.

## Administração por SSH

    ~/.local/bin/alvis-vps doctor
    ~/.local/bin/alvis-vps status
    ~/.local/bin/alvis-vps logs
    loginctl show-user "$(id -un)" -p Linger

Linger deve indicar yes. O diagnóstico verifica componentes locais e executáveis, sem testar o login do provedor. Para reconfigurar ou terminar uma instalação interrompida após a cópia dos arquivos, use

    ~/.local/bin/alvis-vps stop
    ~/.local/bin/alvis-vps setup && systemctl --user enable --now alvis-vps.service

Para interromper o acesso e desabilitar o serviço, use ~/.local/bin/alvis-vps revoke. Para sair da conta Alvis, use ~/.local/bin/alvis-vps logout. Os dois preservam os dados e os logins locais das CLIs. A autorização salva atende um Android por vez. A revogação encerra o serviço e as rotinas dele. A perda temporária da rede inicia reconexão.

## Dados e limites

Os perfis, conversas, agentes, credenciais e arquivos do PC não são copiados. Adicione o código ao servidor separadamente, por exemplo com Git. O servidor tem seu próprio Second Brain. Proteja ~/.local/share/alvis-vps/data e os backups. As credenciais Linux ficam em arquivos privados do usuário. Perfis organizam o trabalho e não isolam processos do mesmo usuário Linux. Use contas Linux distintas para separar ambientes sem confiança mútua. Evite pastas com segredos. Confira o fuso horário do VPS para agendamentos.

O instalador baixa as dependências de requirements.txt em um ambiente Python isolado. A atualização mantém os dados e cria outra pasta em releases. O pacote inclui o Alvis Memory (6f81b93e95f291bc69ab9bfeb08e3543bc74fbf6) com licença em skills/alvis-memory.
