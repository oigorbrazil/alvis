# Referência do chat do Claude Code

Observação local em 11 de dezembro de 2026, na instalação Windows do Claude 19.9903.1.0. O objetivo é melhorar a leitura e o compositor do Opus Agent, preservando o sistema visual Corbel.

## Evidência e limites

- Janela existente observada por acessibilidade e captura de tela. O chat usa um feed de mensagens, pedidos alinhados à direita, respostas em fluxo sem caixas, ações por mensagem, atividades recolhíveis e compositor inferior. As opções de modelo ficam próximas do campo.
- O REA inspecionou o pacote instalado `app/resources/app.asar`, SHA-256 `85c7ed7770a4ccd6fe24ce6f4daffc78106717f267ad9fd986f5862fa4162201`. Inventário retido: `ev_abed2198b614e7ddcde3473c15c430c8b47e1eab41c40b4ba8f018092ddefc1f`.
- A inspeção encontrou diferenças de integridade em oito componentes, incluindo assinatura Authenticode posterior ao empacotamento, e as registrou com `record-and-continue`. Nenhum componente do Claude foi executado pela análise. O inventário não prova comportamento de runtime.
- A janela revelou um renderer local e a página remota do Claude Code. Sem CDP exposto, não foram extraídos estilos computados nem handlers do chat. As decisões de interface se baseiam na janela observada, com implementação própria no Opus.

## Aplicação no Opus

Respostas em uma coluna de leitura, balões para os pedidos, metadados discretos no rodapé, atividades recolhíveis, Markdown com cópia de código e compositor compacto. Permissões, fila, perguntas, troca de agente e contexto continuam acessíveis. Sem controles decorativos para recursos ainda inexistentes.
