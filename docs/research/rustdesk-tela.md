# Tela ao vivo entre computadores Windows

## Referência observada

Em 17/12/2026, o REA inspecionou a instalação local do RustDesk 1.5.3+71 em `C:\Program Files\RustDesk`. A biblioteca analisada foi `librustdesk.dll`, x86-64, SHA-256 `05b647cf443bbb2851059d0d0d19fb450fd8096ab453df84c464bf5a9c99e563`. O arquivo local de evidências é `dist/rustdesk-rea.json`, fora da distribuição.

| Evidência do REA | Observação direta no binário | Aplicação no Alvis |
|---|---|---|
| `ev_4f96bd4e86c6da48a035b99786af9baa9fe152b6017a118ee3ce7be5a7af58d2` | Funções exportadas `wire_session_switch_display`, `wire_session_set_image_quality`, `wire_session_set_custom_fps`, `wire_session_get_cursor_shape`, `wire_session_refresh`, `wire_session_take_screenshot`, `wire_session_send_files` e `wire_session_set_confirm_override_file`. | Controles de visualização, cursor, PNG e adição de arquivos na pasta autorizada. |
| `ev_62904a249365e355b95fa5df448cb95196e12c013b41aef78a5183ea2085a76b` | Importações do Windows incluem EnumDisplayMonitors, GetCursorInfo, BitBlt, CreateDXGIFactory1 e D3D11CreateDevice. | Enumeração local de telas, captura GDI e desenho do cursor. |
| `ev_4faa51f1ce313ecc6cc4ceff3271aae4f7d3e4f666d303e0481e94724d862bd6` | Inspeção estática da biblioteca Rust. | Referência para identificar o artefato. |

A confiança é alta nos nomes presentes. A análise estática não determina qual caminho de captura ou codec o RustDesk usa numa sessão, nem sua latência ou protocolo. Não houve conexão do RustDesk, extração de senhas ou incorporação da biblioteca ao Alvis.

## Protocolo próprio

O aplicativo Windows mantém uma imagem em trânsito por sessão cifrada. A captura só começa com uma permissão válida e a barra Parar visível. O acesso por convite continua vinculado à aprovação local. Pela conta, o PC de origem define separadamente tela, entrada automática, troca de monitores e pasta. A verificação local do serviço também encerra a sessão se uma permissão em uso for removida.

O primeiro JPEG inclui um identificador após o fim da imagem. ALV2 indica capacidade de atualização parcial. ALVM inclui dois bytes antes da marca, com o número e o total de monitores quando a troca remota é autorizada. A resposta antiga 1 mantém JPEG completo. A resposta 128–191 reserva os dois bits baixos à qualidade, dois ao limite de FPS, um à atualização completa e um ao próximo monitor. A origem ignora pedidos de troca sem autorização. Os novos visualizadores aceitam JPEG antigo sem enviar preferências.

O emissor compara linhas de pixels e recorta o retângulo alterado, alinhado a blocos de 16 pixels. A atualização leva ALV2 no início, posição X e Y em dois inteiros de 16 bits little-endian e o JPEG da região. Uma tela parada envia apenas os quatro bytes ALV2 como conteúdo do quadro. A cada 15 segundos, na troca de tela, resolução ou qualidade e a pedido, há um quadro completo. O limite de imagem é 2560 × 1600 e 2 MiB por mensagem. O visualizador verifica os limites e atualiza o bitmap em memória. A taxa indicada conta atualizações de imagem e bytes de conteúdo, excluindo o custo do transporte.

O Alvis usa seu transporte de conta e o mecanismo de sincronização adaptado do System Share. O envio manual grava uma cópia temporária sob `.systemshare`, excluída da sincronização, e publica o arquivo por renomeação sem sobrescrever. A confirmação da cópia local antecede o resultado da sincronização.

## Recursos da sessão pela conta

No PC de origem, as permissões de mouse, teclado, áudio e área de transferência são booleanas, individuais e inicialmente falsas. Dependem de Ver a tela. Ao salvar, o aplicativo encerra a sessão correspondente e o serviço de transporte também verifica as permissões em uso. A barra visível mostra o PC e os recursos concedidos. A ativação do áudio no visualizador inicia a captura WASAPI da saída padrão. O microfone fica fora do fluxo.

O trailer ALVR antes de ALV2 ou ALVM anuncia os controles disponíveis. A origem sempre aplica as permissões locais. O aplicativo recebe os eventos direcionados à imagem com foco e envia posição normalizada, botões, rolagem e teclas virtuais do Windows. O foco local, Esc e a parada da sessão liberam as teclas e os botões remotos retidos. O controle usa a sessão interativa atual do Windows e não realiza elevação.

Na conexão interativa, pc-share/src/main.rs separa a leitura e a escrita de cada direção. Mensagens de entrada e áudio podem circular enquanto uma imagem aguarda confirmação. O fluxo de áudio é PCM de 16 bits, mono, 24 kHz, em pacotes de 40 ms. O receptor usa uma fila limitada. A imagem e o áudio dividem o mesmo transporte, portanto congestionamento pode causar cortes ou atraso. Convites locais mantêm o protocolo de visualização.

## Área de transferência na tela ao vivo

O bit 8 de ALVR anuncia a permissão local `clipboard`. Os comandos 13 e 14 solicitam ativação e parada. A origem precisa ter a permissão salva, sessão autorizada e barra visível. A resposta 4 confirma a ativação e 5 informa indisponibilidade. Só uma sessão por instância pode compartilhar. O visualizador começa desligado. Bloqueio do Windows, encerramento e revogação liberam o recurso.

O canal interativo usa a etiqueta 3 no sentido da origem e o bit 30 do tamanho no sentido do visualizador. Cada bloco de até 32 KiB viaja no transporte Noise existente. O tipo 1 leva identificador, posição e tamanho total. O tipo 2 confirma a próxima posição após até oito blocos ou recusa o item. O receptor confere os limites antes de publicar. Uma nova cópia local invalida a anterior. A sequência do Windows evita eco. O código não aceita objetos OLE remotos, comandos para abrir arquivos nem caminhos de destino. O receptor monta a lista de arquivos em pasta temporária própria e grava Zone.Identifier.

### Ctrl+C de pastas e arquivos locais

ClipboardTree.cs percorre diretórios e envia um componente de nome por vez. O tipo 7 contém identificador, sequência de 64 bits, operação e dados. As operações abrem e fecham diretórios, declaram arquivos com tamanho de 64 bits e transportam blocos, finalização ou cancelamento. O tipo 8 confirma sequências em janelas de 16 registros ou recusa a seleção. ClipboardStream.cs usa o canal Noise da sessão autorizada e preserva a ordem sem montar um arquivo inteiro na memória. O destino só publica a lista para o Explorador após receber todos os bytes e fechar todas as pastas. As duas pontas precisam estar atualizadas. O leitor legado de listas pequenas serve para receber de versões antigas.

## Validação

- Usar `tests/test_pc_share.py` para consentimento e protocolo local e `mobile/test_pc_relay.py` para identidade, escopo e revogação. Os testes opcionais de internet usam pares descartáveis.
- Em Windows, `tests/test_native_desktop.py NativeDesktopTest.test_pc_screen_and_file_staging` testa o aplicativo real sobre uma tela sintética, sem ler a área de trabalho. ClipboardSmoke usa dois objetos simulados, dados WPF em memória e arquivos descartáveis, sem tocar na área de transferência do usuário.
- A validação automatizada usa uma função de teste para registrar eventos, sinais de áudio sintéticos e dois pares de transporte sem abrir dispositivos físicos. Em dois computadores físicos, ainda é preciso verificar teclados com layouts diferentes, cursores com diferentes escalas, troca de monitor, visibilidade da barra Parar, bloqueio do Windows, reprodução de áudio e desempenho sob redes distintas.
