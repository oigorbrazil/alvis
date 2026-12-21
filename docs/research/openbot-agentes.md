# Agentes, grupos e pastas no Alvis

Em 17/12/2026, examinei o OpenBot instalado no Windows para entender a navegação. Usei o REA em quatro funções isoladas do pacote local `out/renderer/assets/index-DW89rx3t.js`. A análise estática do pacote inteiro excedeu o limite de representação do REA. A amostra analisada tem SHA-256 `d7dfe18cddeea54941c44770f732a17674f1b0d73847f12c99f32559b0e61520`. Os pontos de entrada foram o resolvedor de seções, o editor de canal, a busca lateral e o diálogo de criação.

O menu oferece a criação de agente, canal em grupo e seção da barra lateral. O editor permite procurar participantes e escolher o líder. A referência de seção organiza a lista recolhível. Essa observação cobre a interface do OpenBot. A lógica das respostas e a chamada de voz foram desenvolvidas no Alvis conforme as escolhas do usuário.

No Alvis para Windows, a pasta é uma seção visual por perfil. Ela não concede acesso a diretórios. A conversa direta retoma o histórico ativo mais recente na primeira abertura e depois mantém seu identificador. O menu do agente dá acesso aos registros anteriores. Cada grupo mantém suas mensagens separadamente. Os membros usam o provedor configurado em modo de leitura, com o pedido e o contexto recente do grupo, sem retomar sessões individuais. A seleção padrão chama o líder e depois os demais, um por vez. É possível dirigir uma rodada a um único participante.

O reconhecimento de fala utiliza o modelo de voz do Alvis. Cada resposta é anunciada pelo nome do agente e lida com a voz configurada no aplicativo. Os testes usam um executor simulado e uma fila de falas, sem abrir o microfone real.
