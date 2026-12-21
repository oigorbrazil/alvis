//! O motor rodando em segundo plano: servidor ou cliente, com eventos para quem
//! estiver olhando (a linha de comando ou o app).

use crate::index::Index;
use crate::protocol::{Mode, Msg};
use crate::sync::{self, Stats};
use crate::{log, secure, watch};
use anyhow::{Result, bail};
use serde::{Deserialize, Serialize};
use std::net::{TcpListener, TcpStream, UdpSocket};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::sync::mpsc::{self, RecvTimeoutError};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

pub const PORTA_PADRAO: u16 = 47800;
/// Sem avisos, o servidor manda um Ping nesse intervalo para manter a conexão viva.
const PING: Duration = Duration::from_secs(25);

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(tag = "tipo", rename_all = "snake_case")]
pub enum Papel {
    /// Fica esperando o outro PC conectar.
    Servidor { endereco: std::net::SocketAddr },
    /// Conecta no outro PC.
    Cliente { endereco: String, intervalo: u64 },
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct Config {
    pub pasta: PathBuf,
    pub chave: String,
    pub papel: Papel,
}

#[derive(Debug, Clone, Copy, Serialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum Estado {
    Aguardando,
    Sincronizando,
    Sincronizado,
    SemConexao,
}

#[derive(Debug, Clone, Serialize)]
#[serde(tag = "tipo", rename_all = "snake_case")]
pub enum Evento {
    Estado { estado: Estado, detalhe: String },
    Log { texto: String },
    Rodada { stats: Stats },
    /// Quem é o outro PC: ID do dispositivo e endereço.
    Par { dispositivo: String, endereco: String },
}

pub type Emit = Arc<dyn Fn(Evento) + Send + Sync>;

/// Mantém o motor vivo; ao ser descartado (ou com `parar`), as threads encerram.
pub struct Handle {
    stop: Arc<AtomicBool>,
    _watcher: notify::RecommendedWatcher,
}

impl Handle {
    pub fn parar(self) {}
}

impl Drop for Handle {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::SeqCst);
    }
}

/// IP desta máquina na rede local (o UDP "connect" não envia nenhum pacote).
pub fn ip_local() -> Option<String> {
    let s = UdpSocket::bind("0.0.0.0:0").ok()?;
    s.connect("8.8.8.8:80").ok()?;
    Some(s.local_addr().ok()?.ip().to_string())
}

pub fn human(bytes: u64) -> String {
    match bytes {
        b if b >= 1 << 30 => format!("{:.1} GB", b as f64 / (1u64 << 30) as f64),
        b if b >= 1 << 20 => format!("{:.1} MB", b as f64 / (1u64 << 20) as f64),
        b if b >= 1 << 10 => format!("{:.1} KB", b as f64 / 1024.0),
        b => format!("{b} B"),
    }
}

pub fn stats_vazio(s: &Stats) -> bool {
    s.received + s.sent + s.deleted + s.conflicts + s.skipped == 0
}

/// Carrega (ou cria) o índice e grava, para o ID do dispositivo ficar fixo.
pub fn device_id(root: &Path) -> Result<String> {
    let idx = Index::load(root)?;
    idx.save(root)?;
    Ok(idx.device)
}

fn estado(emit: &Emit, estado: Estado, detalhe: impl Into<String>) {
    emit(Evento::Estado { estado, detalhe: detalhe.into() });
}

/// Manda as mensagens do motor desta thread para os eventos.
fn route_logs(emit: &Emit) {
    let e = emit.clone();
    log::set(Arc::new(move |t: &str| e(Evento::Log { texto: t.to_string() })));
}

pub fn iniciar(cfg: Config, emit: Emit) -> Result<Handle> {
    if cfg.chave.chars().count() < 8 {
        bail!("use uma senha com pelo menos 8 caracteres");
    }
    std::fs::create_dir_all(&cfg.pasta)?;
    let psk = secure::derive_psk(&cfg.chave)?;
    let stop = Arc::new(AtomicBool::new(false));
    let watcher = match cfg.papel.clone() {
        Papel::Servidor { endereco } => servidor(cfg.pasta, psk, endereco, emit, stop.clone())?,
        Papel::Cliente { endereco, intervalo } => cliente(cfg.pasta, psk, endereco, intervalo.max(5), emit, stop.clone())?,
    };
    Ok(Handle { stop, _watcher: watcher })
}

type Subscribers = Arc<Mutex<Vec<mpsc::Sender<()>>>>;

fn servidor(root: PathBuf, psk: [u8; 32], endereco: std::net::SocketAddr, emit: Emit, stop: Arc<AtomicBool>) -> Result<notify::RecommendedWatcher> {
    let device = device_id(&root)?;
    let listener = TcpListener::bind(endereco)?;
    listener.set_nonblocking(true)?;
    let subs: Subscribers = Arc::default();
    let folder_lock = Arc::new(Mutex::new(()));
    let watchers_ativos = Arc::new(AtomicUsize::new(0));
    let watcher_subs = subs.clone();
    let watcher = watch::spawn(root.clone(), move || {
        watcher_subs.lock().unwrap().retain(|s| s.send(()).is_ok());
    })?;
    let esperando = format!("Aguardando o outro PC em {endereco}");
    estado(&emit, Estado::Aguardando, &esperando);

    std::thread::spawn(move || {
        route_logs(&emit);
        while !stop.load(Ordering::SeqCst) {
            let stream = match listener.accept() {
                Ok((s, _)) => s,
                Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                    std::thread::sleep(Duration::from_millis(150));
                    continue;
                }
                Err(e) => {
                    crate::say!("! conexão falhou: {e}");
                    continue;
                }
            };
            let _ = stream.set_nonblocking(false);
            let (root, device, subs, lock, emit, stop, ativos, esperando) = (
                root.clone(),
                device.clone(),
                subs.clone(),
                folder_lock.clone(),
                emit.clone(),
                stop.clone(),
                watchers_ativos.clone(),
                esperando.clone(),
            );
            std::thread::spawn(move || {
                route_logs(&emit);
                let peer = stream.peer_addr().map(|a| a.ip().to_string()).unwrap_or_default();
                let result = sync::open(stream, &psk, false, &device, Mode::Sync).and_then(|(mut conn, their, mode)| {
                    match mode {
                        Mode::Watch => {
                            ativos.fetch_add(1, Ordering::SeqCst);
                            estado(&emit, Estado::Sincronizado, format!("Conectado a {peer}"));
                            let r = serve_watch(conn, &subs, &stop);
                            if ativos.fetch_sub(1, Ordering::SeqCst) == 1 && !stop.load(Ordering::SeqCst) {
                                estado(&emit, Estado::Aguardando, &esperando);
                            }
                            r
                        }
                        Mode::Sync => {
                            emit(Evento::Par { dispositivo: their.clone(), endereco: peer.clone() });
                            let _guard = lock.lock().unwrap_or_else(|e| e.into_inner());
                            let stats = sync::sync_round(&mut conn, &root, &their)?;
                            emit(Evento::Rodada { stats });
                            if ativos.load(Ordering::SeqCst) > 0 {
                                estado(&emit, Estado::Sincronizado, format!("Conectado a {peer}"));
                            }
                            Ok(())
                        }
                    }
                });
                if let Err(err) = result
                    && !stop.load(Ordering::SeqCst)
                {
                    crate::say!("! [{peer}] {err:#}");
                }
            });
        }
    });
    Ok(watcher)
}

/// Conexão longa de um cliente: avisa a cada mudança na pasta do servidor.
fn serve_watch(mut conn: sync::Conn, subs: &Subscribers, stop: &AtomicBool) -> Result<()> {
    let (tx, rx) = mpsc::channel();
    subs.lock().unwrap().push(tx);
    let mut last = Instant::now();
    while !stop.load(Ordering::SeqCst) {
        let msg = match rx.recv_timeout(Duration::from_secs(1)) {
            Ok(()) => {
                while rx.try_recv().is_ok() {}
                Msg::Changed
            }
            Err(RecvTimeoutError::Timeout) if last.elapsed() >= PING => Msg::Ping,
            Err(RecvTimeoutError::Timeout) => continue,
            Err(RecvTimeoutError::Disconnected) => break,
        };
        conn.send(&msg)?;
        last = Instant::now();
    }
    Ok(())
}

enum Trigger {
    Change,
}

/// Mantém aberta a conexão de avisos com o servidor, reconectando se cair.
fn watch_remote(addr: String, psk: [u8; 32], device: String, tx: mpsc::Sender<Trigger>, stop: Arc<AtomicBool>) {
    while !stop.load(Ordering::SeqCst) {
        let result = TcpStream::connect(&addr).map_err(anyhow::Error::from).and_then(|stream| {
            let (mut conn, _, _) = sync::open(stream, &psk, true, &device, Mode::Watch)?;
            while !stop.load(Ordering::SeqCst) {
                match conn.recv()? {
                    Msg::Changed => {
                        if tx.send(Trigger::Change).is_err() {
                            break;
                        }
                    }
                    Msg::Ping => {}
                    other => bail!("mensagem inesperada: {other:?}"),
                }
            }
            Ok(())
        });
        if result.is_err() {
            for _ in 0..50 {
                if stop.load(Ordering::SeqCst) {
                    return;
                }
                std::thread::sleep(Duration::from_millis(100));
            }
        }
    }
}

fn cliente(
    root: PathBuf,
    psk: [u8; 32],
    addr: String,
    interval: u64,
    emit: Emit,
    stop: Arc<AtomicBool>,
) -> Result<notify::RecommendedWatcher> {
    let device = device_id(&root)?;
    let (tx, rx) = mpsc::channel();
    let local_tx = tx.clone();
    let watcher = watch::spawn(root.clone(), move || {
        let _ = local_tx.send(Trigger::Change);
    })?;
    {
        let (addr, device, stop) = (addr.clone(), device.clone(), stop.clone());
        std::thread::spawn(move || watch_remote(addr, psk, device, tx, stop));
    }
    estado(&emit, Estado::Sincronizando, format!("Conectando a {addr}"));
    std::thread::spawn(move || {
        route_logs(&emit);
        while !stop.load(Ordering::SeqCst) {
            let result = TcpStream::connect(&addr)
                .map_err(anyhow::Error::from)
                .and_then(|stream| sync::open(stream, &psk, true, &device, Mode::Sync))
                .and_then(|(mut conn, their, _)| {
                    emit(Evento::Par { dispositivo: their.clone(), endereco: addr.clone() });
                    estado(&emit, Estado::Sincronizando, format!("Sincronizando com {addr}"));
                    sync::sync_round(&mut conn, &root, &their)
                });
            match result {
                Ok(stats) => {
                    emit(Evento::Rodada { stats });
                    estado(&emit, Estado::Sincronizado, format!("Conectado a {addr}"));
                }
                Err(err) => estado(&emit, Estado::SemConexao, format!("{err:#}")),
            }
            // Espera uma mudança (local ou aviso do servidor) ou o intervalo.
            let deadline = Instant::now() + Duration::from_secs(interval);
            while !stop.load(Ordering::SeqCst) && Instant::now() < deadline {
                match rx.recv_timeout(Duration::from_millis(500)) {
                    Ok(Trigger::Change) => {
                        while rx.try_recv().is_ok() {}
                        break;
                    }
                    Err(RecvTimeoutError::Timeout) => {}
                    Err(RecvTimeoutError::Disconnected) => return,
                }
            }
        }
    });
    Ok(watcher)
}
