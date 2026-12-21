# Alvis para Android 0.12

## Ver a tela do Android no Windows

1. Abra o Alvis nos dois aparelhos e entre na mesma conta. Não é preciso cadastrar projetos para transmitir a tela.
2. No PC, abra **Dispositivos** e clique em **Ver tela** ao lado do celular.
3. No Android, abra **Sessões**. Se necessário, toque em **Verificar agora**. Escolha **Mostrar minha tela em** com o nome do PC, permita as notificações e confirme o compartilhamento do Android. Cada sessão pede uma nova confirmação.
4. Para encerrar, clique em **Parar** no PC ou use o botão no Android ou na notificação. Abrir outra aba no PC também encerra a visualização do celular.

A transmissão é só para visualização, sem áudio ou controle remoto. O Alvis mantém em memória o quadro mais recente e registra o acesso no histórico do PC. São até quatro imagens por segundo, com até 1.152 pixels no lado maior. O envio usa internet e pode consumir dados móveis. Evite expor notificações e informações pessoais. Telas protegidas pelo Android podem ficar pretas.

## Anotações

Abra **Anotações** na barra inferior do Android ou na barra lateral do PC. A lista é a mesma em todos os projetos. Para liberar apenas as anotações, marque **Anotações** nas permissões do aparelho no PC. A autorização antiga por agente não libera o novo caderno. O celular precisa de uma sessão conectada ao PC.

O texto é salvo automaticamente em Markdown em 10-Projetos/alvis/anotacoes/. As notas antigas dos agentes aparecem na mesma lista e continuam nos arquivos originais. O editor oferece busca no título e texto, títulos de seção, marcadores e itens de verificação. Use o botão de item na mesma linha para marcar a tarefa. Fixar destaca a nota e arquivar a mantém disponível em **Arquivadas**. O Cérebro mostra os mesmos arquivos. Ao trocar de dispositivo, espere a indicação **Salva no Cérebro** e atualize a lista no outro aparelho. Em caso de conflito, salve uma cópia antes de revisar as duas versões.

O computador executa os pedidos e guarda as conversas. O Android 7 ou superior pode usar Wi-Fi ou dados móveis. As duas pontas precisam de internet.

Os painéis abrem na parte inferior da tela. Toque no X ou arraste a alça para baixo para fechar. Em **Conectores**, toque no serviço para ver as instruções de conexão ou preparar um pedido para revisar no chat.

## Entrar e acessar o PC

1. No PC, abra **Configurações → Conta** e entre na conta do Alvis. Crie ao menos um agente com pasta de projeto.
2. Instale o APK e entre com o mesmo e-mail pelo Google ou por link. Abra o link no navegador do próprio celular e volte ao Alvis. Em **Sessões** aparecem os computadores da conta e o identificador deste celular.
3. Aguarde alguns segundos e, em **Sessões**, toque em **Verificar agora**. Escolha o computador e o projeto. Todos os Androids da mesma conta podem consultar os projetos com pasta e conversar com os agentes. O PC usa Python 3 e prepara as bibliotecas na primeira conexão.
4. Em **Configurações → Conta** no PC, use **Permissões** ao lado de cada Android para liberar gestão de projetos, edição, Anotações ou Second Brain. Permissões adicionais salvas anteriormente continuam restritas aos projetos originais até você salvar uma nova seleção. Atualize a sessão após alterar as permissões.
5. Para manter o PC disponível após fechar a janela, ative **Continuar em segundo plano** em Funcionamento. Um computador em suspensão ou sem rede fica indisponível. Pode levar até 90 segundos para o status mudar. Para desvincular um dispositivo, use **Remover** ao lado dele. Os pedidos já enviados podem continuar. Um novo login vincula o aparelho novamente.

O VPS mantém a configuração explícita por SSH descrita em [Alvis no VPS](../vps/README.md).

## Transporte

A conta do Alvis usa Supabase Auth com PKCE. A lista em devices é restrita pela conta. O campo system contém também a chave pública do aparelho, com marcador |op1|. A chave privada da janela é temporária. A sessão e a chave privada do Android são cifradas com uma chave do Android Keystore. O assistente verifica o registro e a chave do celular antes de cada pedido. A troca de dados usa Supabase Realtime com mensagens cifradas na origem (ECDH P-256, HKDF-SHA256 e AES-GCM), em um canal de broadcast sem conversas gravadas no banco de contas. O serviço ainda observa horários e volumes. Mantenha os relógios dos aparelhos sincronizados.

## Alternativa local

Para conectar sem conta, use **Conectar celular.cmd** do pacote extraído e escolha **Usar rede local** no assistente e no Android. Esse modo separado requer Python 3 com Tk e mantém a janela do assistente aberta. Selecione o endereço privado no PC e gere o QR de uso único, válido por cinco minutos. A sessão local dura até oito horas. Não publique portas na internet.

## O que funciona

- **Chat, Tarefas, Criar e Anotações** ficam na barra inferior. O botão do computador abre Sessões. O menu lateral reúne projetos, agentes, conversas e ferramentas.
- **Início** mostra o projeto e o perfil, o estado das tarefas, as pendências e a busca por título ou agente. Toque no cartão do projeto para alternar entre os projetos autorizados.
- **Agentes** abre as conversas. Use os três pontos para iniciar um chat ou uma tarefa, consultar o contexto disponível e configurar o agente. O botão + cria agentes na pasta atual quando a gestão está liberada.
- **Chat** permite mudar o modelo de um pedido dentro da conversa, consultar o resumo, ditar, interromper um pedido e responder perguntas. Leia a transcrição antes de enviar. Toque no nome do agente no topo para ver essas opções ou no **+** ao lado da mensagem para escolher o modelo e as permissões. Com gestão de projetos, também é possível fixar ou renomear a conversa. Se um pedido falhar, Revisar pedido recupera o texto sem reenviar. As aprovações de conectores valem para uma ação por vez.
- **Durante o trabalho**, a mensagem chega ao agente no próximo passo, sem interromper. A linha acima do campo avisa quando isso é possível e permite escolher **Esperar na fila**. Vale para pedidos feitos no celular ou, com gestão de projetos, para qualquer pedido da conversa. Se o agente estiver editando arquivos, o celular precisa da permissão de edição. O que ele não ler antes de terminar vira o próximo pedido. Outro modelo também espera na fila.
- **Tarefas** envia um pedido ao agente indicado no topo. Use o filtro para ver abertas ou concluídas. Abra a conversa e toque no nome do agente no topo para concluir ou reabrir uma tarefa.
- **Meu espaço** reúne o perfil, os projetos e as ferramentas. Toque nas iniciais do perfil no canto superior direito. O ícone de grade ao lado abre os conectores. Em telas de 720 dp ou mais, use a barra lateral.
- **Gerenciar projetos** libera configurações dos agentes, consulta de arquivos de texto de até 128 KB, alterações Git, gestão de conversas, respostas a solicitações e rotinas de leitura. No Android, crie, pause ou retome automações. O agendador deve estar ativo no PC. As rotinas salvas continuam no PC mesmo após o fim do acesso.
- **Permitir edição pelos agentes** libera o modo Edição no campo de mensagem. A escolha vale somente para o próximo envio. As execuções seguintes voltam para Leitura.
- **Anotações** libera a aba pessoal inteira, incluindo as notas da versão anterior.
- **Second Brain completo** libera as notas de todo o cofre, inclusive fora dos projetos selecionados. A área **Cérebro** busca, abre e edita notas. Notas novas ficam na 00-Inbox. Uma revisão antiga é recusada para não sobrescrever uma versão mais recente.
- **Criar** oferece quatro modelos de texto. Escreva o tema, revise o rascunho e envie. As criações recentes são referências locais a conversas. Essa tela não publica sites nem gera arquivos de apresentação automaticamente.
- **Conectores** lista os 44 serviços do catálogo, permite pesquisar e preparar um pedido. Configure os logins e as permissões no PC.
- **Sessões** mostra os computadores da conta. Em Detalhes, use Trabalhar aqui para abrir o projeto e Acesso do Alvis para consultar as permissões. Há uma conexão por vez. O pareamento por QR independe do login por e-mail. Não há execução na nuvem.

A alternativa local usa HTTPS com certificado temporário conferido pelo código. O celular pode consultar os chats de todos os agentes da pasta principal escolhida, exceto conversas com turnos marcados como privados, conversas arquivadas e itens da lixeira. A pasta não é um navegador de arquivos. Os novos pedidos usam o modo de leitura do agente. Não compartilhe projetos sensíveis com dispositivos de terceiros. Os pedidos usam as contas, cotas e integrações do computador.

## Compilação para desenvolvimento

O arquivo `build.py` usa JDK 21, Android SDK Platform 35, Build Tools 35.0.0 e Python 3. Configure `JAVA_HOME` e `ANDROID_HOME`. Rode `py -3 mobile/build.py` na raiz. O build verifica as bibliotecas ZXing Core e nv-websocket-client, compila os fontes Java e grava o APK em `dist/mobile`. A assinatura de teste fica em `~/.opus-android-signing`, fora do projeto. Preserve a chave para atualizar o APK. Para distribuição pública use uma chave de lançamento gerida separadamente.

Para testar, instale as dependências indicadas no lançador em ambiente isolado e rode `py -3 mobile/test_bridge.py`. O teste de transporte `py -3 mobile/tests/integration.py` requer `JSON_JAR` apontando para org.json 20250517. Usa loopback e um executor simulado.

O teste opcional `py -3 mobile/tests/cloud_check.py` usa Realtime pela internet com dispositivos e agente simulados. Requer o build e JSON_JAR. Nenhuma sessão de usuário é necessária.

O teste `py -3 mobile/test_phone_service.py` verifica autorização, retomada, troca de identidade, revogação e encerramento do processo conectado ao app.
