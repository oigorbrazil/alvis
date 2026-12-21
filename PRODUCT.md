# Alvis

<!-- impeccable:product-schema 1 -->

## Platform

Aplicativo nativo WPF no Windows e Avalonia no macOS (mac-desktop, com as áreas principais), com o mesmo serviço Python local. O cliente Android em mobile usa uma sessão temporária pareada com o computador.

## Users

Pessoas que trabalham com agentes de código em mais de um projeto e alternam entre Codex e Claude. Podem manter mais de um perfil, como trabalho e pessoal.

## Product Purpose

Abrir um projeto, escolher um agente, acompanhar o trabalho e retomar uma conversa com o contexto registrado, inclusive ao trocar de provedor.

## Direction

Decidido em 2026-12-12: o foco do Alvis é ser um aplicativo de agente pessoal. O trabalho em projetos de código com Codex e Claude, descrito acima, é o que o aplicativo faz hoje. Novas propostas partem desse foco.

## Capabilities and Constraints

- Cada perfil organiza agentes e projetos. Cada agente tem conversas e contexto compartilhado. A associação a uma pasta de projeto é opcional.
- Em um projeto, três pedidos somente leitura rodam ao mesmo tempo, ou de um a seis, à escolha da pessoa. Quem altera arquivos roda sozinho.
- Conversas podem ser renomeadas, fixadas no topo e arquivadas. Um novo pedido desarquiva a conversa.
- Quando a cota de um provedor acaba, a conversa oferece continuar no outro. A troca depende do clique da pessoa, a menos que ela escolha a troca automática em Uso e limites.
- Uso e limites mostra o custo estimado pela tabela da API, os tokens e o cache por dia, provedor, modelo e agente, contados no próprio computador. Quem usa assinatura não paga esse valor; pedidos sem tokens e modelos sem preço aparecem como tais, nunca como zero.
- Cada agente guarda permissão padrão, esforço e avisos. Um agente novo começa em somente leitura.
- A busca em tudo (Ctrl+K) alcança todos os perfis deste computador e informa quando o resultado é de outro. Pedidos privados aparecem só pelo título da conversa.
- Excluir um agente, perfil ou conversa o manda para a Lixeira por 30 dias, prazo que pode ser mudado em Dados. Uma conversa na Lixeira sai do contexto do agente. Ao excluir um perfil, os agentes podem ir para outro. Pastas de projeto vinculadas nunca são apagadas.
- O histórico e os checkpoints ficam nas conversas de cada agente. O Second Brain organiza as notas.
- O aplicativo do PC agenda por workflows. O celular também cria pedidos com horário, que usam as instruções e a fila do agente e respondem em uma conversa dele.
- Contas, integrações e workflows têm seus próprios fluxos.
- Cada perfil tem um texto sobre a pessoa, escrito por ela, que todos os agentes do perfil leem em cada pedido. As instruções do agente prevalecem.
- O Alvis é o agente principal, um só para todos os perfis, com contexto e jeito de falar próprios. Ele conversa, passa as tarefas para os agentes e não altera arquivos. A pessoa pode trocar o nome dele.
- Uma tarefa só sai do Alvis para o agente que a pessoa disse ou escolheu, com a permissão padrão desse agente. Um agente que altera arquivos sempre espera um sim.
- Um workflow liga agentes, condições, aprovações e saídas em um quadro. Cada bloco de agente usa as instruções, a fila e as conversas desse agente e começa só com leitura. A agenda só vale depois que a pessoa a ativa, um horário perdido não é recuperado, e uma falha ou recusa para o que vem depois.
- Em Tarefas, a pessoa passa um pedido direto para um agente e vê em um só lugar o que precisa dela. Nada é enviado nos primeiros 6 segundos, e a permissão aparece junto do campo.
- Em Ideias, o aplicativo sugere o que os agentes podem fazer e mostra antes o pedido, o agente e a permissão. Nada começa sem a pessoa confirmar, e o Alvis só gasta cota com ideias quando ela pede ou liga a renovação diária. O que ela dispensa não volta, e o motivo orienta as próximas.
- Em Criar um espaço, a pessoa descreve o que quer organizar e a IA que ela escolher, com modelo e esforço, cria um site de verdade com os dados dela, que abre no navegador. O site fica no computador, sem acesso à internet nem aos outros espaços. A IA não inventa dados, a última mudança pode ser desfeita e cada pedido usa a cota do provedor escolhido.
- Em Conectores, a pessoa liga os serviços que já usa, com o login no site de cada um. Consultar começa permitido e alterar começa perguntando, com o conteúdo à vista no chat. Em serviços que envolvem dinheiro, nenhuma mudança é liberada para sempre. Os agentes nunca recebem a chave de acesso, e o que vem de fora é tratado como informação, não como instrução.
- O Cérebro mostra as notas do Second Brain e as ligações que a pessoa escreveu nelas. Os assuntos saem dessas ligações e das etiquetas, no próprio computador, sem usar cota nem alterar as notas.
- A Biblioteca reúne os arquivos enviados pela pessoa e criados pelos agentes sem mover nada no computador. Cada agente tem as suas pastas, que guardam só os arquivos dele; excluir uma pasta nunca apaga arquivo. Excluir pede confirmação e usa a Lixeira do Windows. As pastas de trabalho aparecem só para leitura, sem os itens ocultos, e um script só abre para leitura ou pela pasta dele.
- Dizer “Hey” e o nome do agente principal, ou segurar a tecla para falar, abre a conversa por voz. O áudio é entendido no computador e não é gravado. O chamado começa desligado.
- O que muda no dia (câmbio, clima e notícias) é buscado só quando o pedido fala disso, e o texto do pedido não vai para esses sites. A pessoa pode desligar.
- Senhas, chaves, documentos, telefones e e-mails nunca são lidos em voz alta. A única voz é a natural, que roda neste computador, é baixada quando a pessoa pede e não envia nada.
- A engrenagem reúne as preferências do aplicativo. Cada agente mantém suas configurações de modelo, instruções, conhecimento e contexto junto dos seus chats; as pastas continuam pertencendo ao projeto.
- O redesenho mantém os caminhos de acesso e as autorizações dos fluxos existentes.

## Brand Commitments

Nome Alvis. OpenBot e Claude são as referências visuais escolhidas pelo usuário; `DESIGN.md` registra o que vem de cada uma. Os rostos dos agentes e a marca são próprios do Alvis.

## Operating Context

O desktop concentra a gestão do projeto e a conversa. O agente trabalha no mesmo computador.

## Tela inicial

O aplicativo abre no Dashboard: o pedido para o Alvis e, abaixo, um painel de todos os perfis, com o que espera resposta, o que está em andamento, os agentes, as últimas conversas, a cota e os pedidos por dia.

A área Agentes tem um campo de pedido com escolha do agente e a lista de conversas para retomar. A coluna lateral traz o perfil e a busca; a barra superior alterna entre agentes e projetos. O pedido feito ali abre uma conversa nova em modo somente leitura.
