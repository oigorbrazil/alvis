//! Private child process of Alvis. Configuration and frames only travel over
//! inherited pipes. EOF from the parent also ends a blocked listener.
use anyhow::{Result, bail, ensure};
use base64::{Engine, engine::general_purpose::STANDARD};
use serde::Deserialize;
use serde_json::json;
use std::io::{self, BufRead, Read, Write};
use std::net::{SocketAddr, TcpListener, TcpStream};
use std::path::PathBuf;
use std::sync::{Arc, mpsc};
use std::time::Duration;
use systemshare::{engine, secure};
mod transfer;

#[derive(Deserialize)]
struct Session {
    mode: String,
    host: bool,
    address: SocketAddr,
    key: String,
    folder: PathBuf,
    #[serde(default)]
    interactive: bool,
}

fn folders(cfg: Session, input: mpsc::Receiver<String>) -> Result<()> {
    ensure!(cfg.folder.is_dir(), "Selecione uma pasta existente.");
    // Two account peers must not race to replace the same local index.
    systemshare::index::Index::load(&cfg.folder)?;
    let lock = std::fs::File::options()
        .create(true)
        .truncate(false)
        .write(true)
        .open(
            cfg.folder
                .join(systemshare::index::META_DIR)
                .join("alvis.lock"),
        )?;
    ensure!(
        lock.try_lock().is_ok(),
        "Esta pasta já está sincronizando com outro computador."
    );
    let papel = if cfg.host {
        engine::Papel::Servidor {
            endereco: cfg.address,
        }
    } else {
        engine::Papel::Cliente {
            endereco: cfg.address.to_string(),
            intervalo: 60,
        }
    };
    let emit = Arc::new(|event| println!("{}", serde_json::to_string(&event).unwrap()));
    let _sync = engine::iniciar(
        engine::Config {
            pasta: cfg.folder,
            chave: cfg.key,
            papel,
        },
        emit,
    )?;
    let _ = input.recv();
    Ok(())
}

const MAX_FRAME: usize = 2 * 1024 * 1024;
const AUDIO: u32 = 1 << 31;
const MAX_SOUND: usize = 9600;
const CONTROL: u8 = 2;
const CLIP: u8 = 3;
const CLIP_TAG: u32 = 1 << 30;
const MAX_CLIP: usize = 32768;

fn read_clip(read: &mut secure::SecureReader, size: usize) -> Result<()> {
    ensure!((1..=MAX_CLIP).contains(&size), "Bloco inválido.");
    let mut data = vec![0; size];
    read.read_exact(&mut data)?;
    println!("{}", json!({"tipo":"clip","data":STANDARD.encode(data)}));
    Ok(())
}

fn preferences(cmd: &str) -> Result<u8> {
    match cmd.strip_prefix("next ") {
        Some(value) => {
            let prefs = value.parse::<u8>()?;
            ensure!((128..=191).contains(&prefs), "Preferências inválidas.");
            Ok(prefs)
        }
        None if cmd == "next" => Ok(1),
        _ => bail!("Sessão encerrada."),
    }
}

// One writer owns the Noise nonce for each direction. Input and audio can
// cross the connection even while a screen frame is awaiting acknowledgement.
fn interactive_write(
    mut output: secure::SecureWriter,
    input: mpsc::Receiver<String>,
    host: bool,
) -> Result<()> {
    loop {
        let cmd = input.recv()?;
        if let Some(message) = cmd.strip_prefix("clip ") {
            let data = STANDARD.decode(message)?;
            ensure!((1..=MAX_CLIP).contains(&data.len()), "Bloco inválido.");
            if host {
                output.write_all(&(CLIP_TAG | data.len() as u32).to_be_bytes())?;
            } else {
                output.write_all(&[CLIP])?;
                output.write_all(&(data.len() as u16).to_be_bytes())?;
            }
            output.write_all(&data)?;
        } else if host {
            let sound = cmd.strip_prefix("sound ");
            let data = STANDARD.decode(sound.unwrap_or(&cmd))?;
            let size = data.len();
            let header = if sound.is_some() {
                ensure!(
                    (2..=MAX_SOUND).contains(&size) && size.is_multiple_of(2),
                    "Áudio inválido."
                );
                AUDIO | size as u32
            } else {
                ensure!((1..=MAX_FRAME).contains(&size), "Imagem inválida.");
                size as u32
            };
            output.write_all(&header.to_be_bytes())?;
            output.write_all(&data)?;
        } else if let Some(message) = cmd.strip_prefix("control ") {
            let data = STANDARD.decode(message)?;
            ensure!((1..=255).contains(&data.len()), "Controle inválido.");
            output.write_all(&[CONTROL, data.len() as u8])?;
            output.write_all(&data)?;
        } else {
            output.write_all(&[preferences(&cmd)?])?;
        }
        output.flush()?;
    }
}

fn duplex(
    host: bool,
    socket: TcpStream,
    mut read: secure::SecureReader,
    write: secure::SecureWriter,
    input: mpsc::Receiver<String>,
) -> Result<()> {
    let timeout = socket.try_clone()?;
    std::thread::spawn(move || {
        if interactive_write(write, input, host).is_err() {
            let _ = socket.shutdown(std::net::Shutdown::Both);
        }
    });
    if host {
        println!("{}", json!({"tipo":"ready","prefs":1}));
        loop {
            let mut byte = [0];
            read.read_exact(&mut byte)?;
            match byte[0] {
                CLIP => {
                    let mut length = [0; 2];
                    read.read_exact(&mut length)?;
                    read_clip(&mut read, u16::from_be_bytes(length) as usize)?;
                }
                CONTROL => {
                    read.read_exact(&mut byte)?;
                    ensure!(byte[0] > 0, "Controle vazio.");
                    let mut data = vec![0; byte[0] as usize];
                    read.read_exact(&mut data)?;
                    println!("{}", json!({"tipo":"control","data":STANDARD.encode(data)}));
                }
                1 | 128..=191 => println!("{}", json!({"tipo":"ready","prefs":byte[0]})),
                _ => bail!("Resposta inválida."),
            }
        }
    }
    loop {
        let mut header = [0; 4];
        read.read_exact(&mut header)?;
        timeout.set_read_timeout(Some(Duration::from_secs(12)))?;
        let tag = u32::from_be_bytes(header);
        if tag & CLIP_TAG != 0 {
            read_clip(&mut read, (tag & !CLIP_TAG) as usize)?;
            continue;
        }
        let size = (tag & !AUDIO) as usize;
        let sound = tag & AUDIO != 0;
        if sound {
            ensure!(
                (2..=MAX_SOUND).contains(&size) && size.is_multiple_of(2),
                "Áudio inválido."
            );
        } else {
            ensure!((1..=MAX_FRAME).contains(&size), "Imagem inválida.");
        }
        let mut bytes = vec![0; size];
        read.read_exact(&mut bytes)?;
        if sound {
            println!("{}", json!({"tipo":"sound","data":STANDARD.encode(bytes)}));
        } else {
            println!("frame {}", STANDARD.encode(bytes));
        }
    }
}

fn screen(cfg: Session, input: mpsc::Receiver<String>) -> Result<()> {
    let key = secure::derive_psk(&cfg.key)?;
    let stream = if cfg.host {
        let listener = TcpListener::bind(cfg.address)?;
        println!("{}", json!({"tipo":"listening"}));
        listener.accept()?.0
    } else {
        TcpStream::connect_timeout(&cfg.address, Duration::from_secs(10))?
    };
    let peer = stream.peer_addr()?.ip();
    stream.set_nodelay(true)?;
    stream.set_write_timeout(Some(Duration::from_secs(10)))?;
    stream.set_read_timeout(Some(Duration::from_secs(10)))?;
    let socket = stream.try_clone()?;
    let (mut read, mut write) = secure::screen_handshake(stream, &key, !cfg.host)?;
    if cfg.host {
        println!("{}", json!({"tipo":"approval","peer":peer}));
        ensure!(
            input.recv_timeout(Duration::from_secs(60))? == "allow",
            "Sessão recusada."
        );
        if cfg.interactive {
            return duplex(true, socket, read, write, input);
        }
        // Only the viewer's display preferences can travel back. A legacy
        // viewer always acknowledges with 1 and gets full JPEG frames.
        let mut prefs = 1;
        loop {
            println!("{}", json!({"tipo":"ready", "prefs":prefs}));
            let frame = STANDARD.decode(input.recv_timeout(Duration::from_secs(12))?)?;
            ensure!(
                (1..=MAX_FRAME).contains(&frame.len()),
                "Imagem grande demais."
            );
            write.write_all(&(frame.len() as u32).to_be_bytes())?;
            write.write_all(&frame)?;
            write.flush()?;
            let mut ack = [0];
            read.read_exact(&mut ack)?;
            prefs = ack[0];
            ensure!(matches!(prefs, 1 | 128..=191), "Resposta inválida.");
        }
    } else {
        println!("{}", json!({"tipo":"waiting"}));
        socket.set_read_timeout(Some(Duration::from_secs(75)))?;
        if cfg.interactive {
            return duplex(false, socket, read, write, input);
        }
        loop {
            let mut len = [0; 4];
            read.read_exact(&mut len)?;
            socket.set_read_timeout(Some(Duration::from_secs(12)))?;
            let size = u32::from_be_bytes(len) as usize;
            ensure!((1..=MAX_FRAME).contains(&size), "Imagem inválida.");
            let mut bytes = vec![0; size];
            read.read_exact(&mut bytes)?;
            println!("frame {}", STANDARD.encode(bytes));
            let cmd = input.recv_timeout(Duration::from_secs(12))?;
            let ack = preferences(&cmd)?;
            write.write_all(&[ack])?;
            write.flush()?;
        }
    }
}

fn run() -> Result<()> {
    let (tx, rx) = mpsc::sync_channel(1);
    let cancel = Arc::new(std::sync::Mutex::new(None::<TcpStream>));
    let socket = cancel.clone();
    std::thread::spawn(move || {
        for line in io::stdin().lock().lines().map_while(Result::ok) {
            if tx.send(line).is_err() {
                return;
            }
        }
        // Wake any pending file I/O and let the temporary file guard run.
        if let Some(stream) = socket.lock().unwrap().as_ref() {
            let _ = stream.shutdown(std::net::Shutdown::Both);
            return;
        }
        std::process::exit(0);
    });
    let cfg: Session = serde_json::from_str(&rx.recv()?)?;
    ensure!(cfg.key.chars().count() >= 8, "Chave inválida.");
    match cfg.mode.as_str() {
        "folder" => folders(cfg, rx),
        "screen" => screen(cfg, rx),
        "transfer" => transfer::run(cfg, rx, cancel),
        _ => bail!("Modo inválido."),
    }
}

fn main() {
    if let Err(err) = run() {
        println!("{}", json!({"tipo":"error","detail":err.to_string()}));
        std::process::exit(1);
    }
}
