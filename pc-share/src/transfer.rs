//! On-demand copies. The local picker is private to the client. Only relative
//! paths beneath the explicitly granted directory cross the encrypted stream.
use crate::Session;
use anyhow::{Context, Result, bail, ensure};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::fs::{self, File};
use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, mpsc};
use std::time::{Duration, Instant};
use systemshare::{index, secure};

#[derive(Deserialize)]
struct Command {
    action: String,
    #[serde(default)]
    remote: String,
    #[serde(default)]
    local: PathBuf,
    #[serde(default)]
    names: Vec<String>,
}

#[derive(Serialize, Deserialize)]
struct Entry {
    name: String,
    dir: bool,
    size: u64,
}

#[derive(Serialize, Deserialize)]
enum Message {
    Root(String),
    List(String),
    Items(Vec<Entry>),
    Get(String),
    Put(String, u64),
    Mkdir(String),
    Size(u64),
    Ready,
    Done,
    Exists,
    Denied,
}

struct Channel(secure::SecureReader, secure::SecureWriter);
impl Channel {
    fn write(&mut self, msg: Message) -> Result<()> {
        let data = serde_json::to_vec(&msg)?;
        ensure!(data.len() <= 8_388_608, "Pasta grande demais para listar.");
        self.1.write_all(&(data.len() as u32).to_be_bytes())?;
        self.1.write_all(&data)?;
        self.1.flush()?;
        Ok(())
    }
    fn read(&mut self) -> Result<Message> {
        let mut header = [0; 4];
        self.0.read_exact(&mut header)?;
        let n = u32::from_be_bytes(header) as usize;
        ensure!((1..=8_388_608).contains(&n), "Resposta inválida.");
        let mut data = vec![0; n];
        self.0.read_exact(&mut data)?;
        Ok(serde_json::from_slice(&data)?)
    }
    fn ask(&mut self, msg: Message) -> Result<Message> {
        self.write(msg)?;
        self.read()
    }
}

// Reject links and junctions on every lookup, including a replaced grant root.
fn path(root: &Path, rel: &str) -> Result<PathBuf> {
    ensure!(root.is_absolute() && root.is_dir(), "Pasta indisponível.");
    for ancestor in root.ancestors() {
        let meta = fs::symlink_metadata(ancestor)?;
        ensure!(!meta.is_symlink(), "Link não permitido.");
        #[cfg(windows)]
        {
            use std::os::windows::fs::MetadataExt;
            ensure!(meta.file_attributes() & 0x400 == 0, "Junção não permitida.");
        }
    }
    if rel.is_empty() {
        return Ok(root.to_owned());
    }
    ensure!(
        rel.len() <= 32768
            && rel.split('/').count() <= 128
            && !index::invalid_on_windows(rel)
            && !rel
                .split('/')
                .any(|p| p.to_ascii_lowercase().starts_with(".alvis-part-")),
        "Caminho inválido."
    );
    let p = index::safe_join(root, rel).context("Item fora da pasta permitida.")?;
    ensure!(
        p.parent().is_some_and(Path::is_dir),
        "Pasta de destino inexistente."
    );
    Ok(p)
}

fn child(parent: &str, name: &str) -> Result<String> {
    ensure!(
        !name.is_empty()
            && !name.contains(['/', '\\', ':', '\0'])
            && name != "."
            && name != ".."
            && !index::invalid_on_windows(name)
            && !index::is_ignored(name)
            && !name.to_ascii_lowercase().starts_with(".alvis-part-"),
        "Nome inválido."
    );
    Ok(if parent.is_empty() {
        name.into()
    } else {
        format!("{parent}/{name}")
    })
}

fn list(root: &Path, rel: &str) -> Result<Vec<Entry>> {
    let mut items = vec![];
    let dir = path(root, rel)?;
    for entry in fs::read_dir(&dir)? {
        let e = entry?;
        let Ok(name) = e.file_name().into_string() else {
            continue;
        };
        if child("", &name).is_err() || index::safe_join(&dir, &name).is_none() {
            continue;
        }
        let meta = e.metadata()?;
        if meta.is_file() || meta.is_dir() {
            items.push(Entry {
                name,
                dir: meta.is_dir(),
                size: if meta.is_file() { meta.len() } else { 0 },
            });
        }
        ensure!(items.len() <= 50000, "Pasta grande demais para listar.");
    }
    items.sort_by_cached_key(|e| (!e.dir, e.name.to_lowercase()));
    Ok(items)
}

struct Temporary(PathBuf);
impl Drop for Temporary {
    fn drop(&mut self) {
        let _ = fs::remove_file(&self.0);
    }
}

#[cfg(windows)]
fn publish(source: &Path, target: &Path) -> Result<()> {
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn MoveFileW(from: *const u16, to: *const u16) -> i32;
    }
    let wide = |p: &Path| p.as_os_str().encode_wide().chain([0]).collect::<Vec<_>>();
    let (a, b) = (wide(source), wide(target));
    // MoveFileW fails if the destination appeared during the transfer.
    if unsafe { MoveFileW(a.as_ptr(), b.as_ptr()) } == 0 {
        return Err(std::io::Error::last_os_error().into());
    }
    Ok(())
}
#[cfg(not(windows))]
fn publish(source: &Path, target: &Path) -> Result<()> {
    Ok(fs::hard_link(source, target)?)
}

fn copy(
    input: &mut impl Read,
    output: &mut impl Write,
    size: u64,
    progress: Option<&str>,
) -> Result<blake3::Hash> {
    let mut hash = blake3::Hasher::new();
    let mut buf = vec![0; 65519];
    let mut done = 0u64;
    let mut tick = Instant::now();
    while done < size {
        let n = (size - done).min(buf.len() as u64) as usize;
        input.read_exact(&mut buf[..n])?;
        output.write_all(&buf[..n])?;
        hash.update(&buf[..n]);
        done += n as u64;
        if let Some(name) = progress
            && (done == size || tick.elapsed() >= Duration::from_millis(160))
        {
            println!(
                "{}",
                json!({"tipo":"progress","name":name,"bytes":done,"size":size})
            );
            tick = Instant::now();
        }
    }
    Ok(hash.finalize())
}
fn send(wire: &mut Channel, mut file: File, size: u64, progress: Option<&str>) -> Result<()> {
    let digest = copy(&mut file, &mut wire.1, size, progress)?;
    wire.1.write_all(digest.as_bytes())?;
    wire.1.flush()?;
    Ok(())
}
fn receive(
    wire: &mut Channel,
    root: &Path,
    rel: &str,
    size: u64,
    progress: Option<&str>,
) -> Result<()> {
    let target = path(root, rel)?;
    let mut random = [0u8; 16];
    getrandom::getrandom(&mut random).map_err(|_| anyhow::anyhow!("Falha no nome temporário."))?;
    let temp = target.with_file_name(format!(".alvis-part-{:032x}", u128::from_le_bytes(random)));
    let file = File::create_new(&temp)?;
    let guard = Temporary(temp);
    let mut file = file;
    let digest = copy(&mut wire.0, &mut file, size, progress)?;
    let mut expected = [0u8; 32];
    wire.0.read_exact(&mut expected)?;
    ensure!(
        digest.as_bytes() == &expected,
        "O arquivo chegou incompleto."
    );
    file.sync_all()?;
    drop(file);
    publish(&guard.0, &path(root, rel)?)?;
    Ok(())
}

fn serve(wire: &mut Channel, root: &Path) -> Result<()> {
    loop {
        let request = wire.read()?;
        let rel = match &request {
            Message::List(p) | Message::Get(p) | Message::Put(p, _) | Message::Mkdir(p) => p,
            _ => bail!("Pedido inválido."),
        };
        let Ok(target) = path(root, rel) else {
            wire.write(Message::Denied)?;
            continue;
        };
        match request {
            Message::List(ref dir) => wire.write(
                list(root, dir)
                    .map(Message::Items)
                    .unwrap_or(Message::Denied),
            )?,
            Message::Get(_) if target.is_file() => {
                let Ok(file) = File::open(&target) else {
                    wire.write(Message::Denied)?;
                    continue;
                };
                let size = file.metadata()?.len();
                wire.write(Message::Size(size))?;
                send(wire, file, size, None)?;
            }
            Message::Mkdir(_) | Message::Put(_, _) if target.exists() => {
                wire.write(Message::Exists)?
            }
            Message::Mkdir(_) => wire.write(if fs::create_dir(target).is_ok() {
                Message::Done
            } else {
                Message::Denied
            })?,
            Message::Put(ref file, size) => {
                wire.write(Message::Ready)?;
                receive(wire, root, file, size, None)?;
                wire.write(Message::Done)?;
            }
            _ => wire.write(Message::Denied)?,
        }
    }
}

#[derive(Default)]
struct Totals {
    files: u64,
    folders: u64,
    skipped: u64,
}
fn remote_list(wire: &mut Channel, rel: &str) -> Result<Vec<Entry>> {
    let Message::Items(items) = wire.ask(Message::List(rel.into()))? else {
        bail!("Não foi possível abrir a pasta remota.")
    };
    for e in &items {
        child("", &e.name)?;
    }
    Ok(items)
}

fn transfer(wire: &mut Channel, cmd: &Command) -> Result<Totals> {
    let upload = cmd.action == "send";
    ensure!(upload || cmd.action == "receive", "Operação inválida.");
    ensure!(!cmd.names.is_empty(), "Selecione arquivos ou pastas.");
    let mut totals = Totals::default();
    let remote = if upload {
        vec![]
    } else {
        remote_list(wire, &cmd.remote)?
    };
    let mut pending = vec![];
    for name in &cmd.names {
        let local = child("", name)?;
        let other = child(&cmd.remote, name)?;
        let dir = if upload {
            path(&cmd.local, &local)?.is_dir()
        } else {
            remote
                .iter()
                .find(|e| e.name == *name)
                .context("Item remoto indisponível.")?
                .dir
        };
        pending.push((local, other, dir));
    }
    while let Some((local, other, dir)) = pending.pop() {
        let target = path(&cmd.local, &local)?;
        if !upload && target.exists() {
            totals.skipped += 1;
            continue;
        }
        if dir {
            let items = if upload {
                match wire.ask(Message::Mkdir(other.clone()))? {
                    Message::Done => list(&cmd.local, &local)?,
                    Message::Exists => {
                        totals.skipped += 1;
                        continue;
                    }
                    _ => bail!("Não foi possível criar a pasta remota."),
                }
            } else {
                let items = remote_list(wire, &other)?;
                fs::create_dir(&target)?;
                items
            };
            totals.folders += 1;
            for e in items {
                pending.push((child(&local, &e.name)?, child(&other, &e.name)?, e.dir));
            }
            continue;
        }
        if upload {
            ensure!(target.is_file(), "Arquivo indisponível.");
            let file = File::open(target)?;
            let size = file.metadata()?.len();
            match wire.ask(Message::Put(other, size))? {
                Message::Exists => {
                    totals.skipped += 1;
                    continue;
                }
                Message::Ready => send(wire, file, size, Some(&local))?,
                _ => bail!("Não foi possível gravar no outro PC."),
            }
            ensure!(
                matches!(wire.read()?, Message::Done),
                "A gravação não foi confirmada."
            );
        } else {
            let Message::Size(size) = wire.ask(Message::Get(other))? else {
                bail!("Arquivo remoto indisponível.")
            };
            receive(wire, &cmd.local, &local, size, Some(&local))?;
        }
        totals.files += 1;
    }
    Ok(totals)
}

pub(super) fn run(
    cfg: Session,
    input: mpsc::Receiver<String>,
    cancel: Arc<Mutex<Option<TcpStream>>>,
) -> Result<()> {
    let key = secure::derive_psk(&cfg.key)?;
    let stream = if cfg.host {
        path(&cfg.folder, "")?;
        let listener = TcpListener::bind(cfg.address)?;
        println!("{}", json!({"tipo":"listening"}));
        listener.accept()?.0
    } else {
        TcpStream::connect_timeout(&cfg.address, Duration::from_secs(10))?
    };
    *cancel.lock().unwrap() = Some(stream.try_clone()?);
    stream.set_nodelay(true)?;
    stream.set_read_timeout(Some(Duration::from_secs(25)))?;
    stream.set_write_timeout(Some(Duration::from_secs(25)))?;
    let socket = stream.try_clone()?;
    let (read, write) = secure::transfer_handshake(stream, &key, !cfg.host)?;
    let mut wire = Channel(read, write);
    if cfg.host {
        let name = cfg
            .folder
            .file_name()
            .and_then(|s| s.to_str())
            .context("Selecione uma subpasta.")?;
        wire.write(Message::Root(name.to_owned()))?;
        socket.set_read_timeout(None)?;
        return serve(&mut wire, &cfg.folder);
    }
    let Message::Root(name) = wire.read()? else {
        bail!("Pasta não identificada.")
    };
    child("", &name)?;
    println!("{}", json!({"tipo":"ready","root":name}));
    while let Ok(line) = input.recv() {
        let cmd: Command = serde_json::from_str(&line)?;
        if cmd.action == "list" {
            let items = remote_list(&mut wire, &cmd.remote)?;
            println!(
                "{}",
                json!({"tipo":"items","remote":cmd.remote,"items":items})
            );
        } else {
            let result = transfer(&mut wire, &cmd)?;
            println!(
                "{}",
                json!({"tipo":"done","files":result.files,"folders":result.folders,"skipped":result.skipped})
            );
        }
    }
    Ok(())
}
