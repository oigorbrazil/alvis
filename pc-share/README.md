# Computadores

O [guia do Alvis](../README.md#computadores) descreve as sessões. A interface usa a conta pela internet. Os componentes legados de convite local e sincronização de pasta permanecem disponíveis para testes de protocolo, sem entrada na interface nem escuta automática de pastas.

Os dois clientes validam as identidades dos aparelhos. A origem verifica as permissões locais protegidas pelo Windows. Para equipes, o par depende das duas publicações ativas em uma mesma equipe. Ocultar um PC ou remover um participante invalida o vínculo. Se houver mais de uma equipe em comum, o diretório escolhe uma por par, em ordem de identificador.

O agente usa as mesmas verificações, com conexão separada e mensagens cifradas. O projeto é selecionado na origem e vinculado ao perfil, ao identificador do projeto e ao caminho. O visualizador não recebe o catálogo de projetos. A origem deve mostrar a barra Parar antes de aceitar a tarefa.

## Verificação no Windows

```powershell
cargo test --release --locked --manifest-path pc-share/Cargo.toml
cargo clippy --release --locked --all-targets --manifest-path pc-share/Cargo.toml -- -D warnings
dotnet build native-desktop/Alvis.csproj -c Release
py -3 tests/test_pc_share.py -v
py -3 -m unittest discover -s mobile -p test_pc_relay.py -v
py -3 -m unittest discover -s tests -p test_native_desktop.py
```

Os testes usam dois processos locais, pastas temporárias e quadros sintéticos. Os testes de rede exigem as bibliotecas do auxiliar Android no PYTHONPATH. Defina ALVIS_LIVE_PC=1 para incluir os testes pelo serviço Realtime configurado, com cadastros simulados. Para validar em duas máquinas, confira o monitor, a barra de interrupção, o bloqueio do Windows e a transferência de um arquivo descartável nos dois sentidos.
