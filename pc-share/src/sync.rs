//! Decide o que fazer com cada arquivo e executa uma rodada de sincronização.

use crate::index::{
    self, Entry, Index, META_DIR, VvOrder, compare, invalid_on_windows, merge, mtime_ms, now_ms,
    safe_join,
};
use crate::protocol::{self, Mode, Msg, WantFile};
use crate::secure::{self, SecureReader, SecureWriter};
use anyhow::{Context, Result, bail};
use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::io::{BufReader, BufWriter, Read, Seek, SeekFrom, Write};
use std::net::TcpStream;
use std::path::{Path, PathBuf};
use std::time::{Duration, UNIX_EPOCH};

#[derive(Debug, Clone, PartialEq)]
pub enum Action {
    /// Baixar a versão remota. `conflict`: antes, guardar a cópia local com outro nome.
    Download { conflict: bool },
    /// Apagar o arquivo local (vai para a lixeira do System Share).
    Delete,
    /// Conteúdo já igual: só atualizar o vetor de versão.
    Adopt,
}

#[derive(Debug, Clone)]
pub struct Planned {
    pub action: Action,
    pub local: Option<Entry>,
    pub remote: Entry,
}

/// Compara o índice local com o remoto. É determinístico: os dois lados chegam
/// à mesma conclusão sobre quem vence cada conflito, então nunca disputam o arquivo.
pub fn plan(
    local: &Index,
    remote: &BTreeMap<String, Entry>,
    remote_device: &str,
) -> BTreeMap<String, Planned> {
    let mut out = BTreeMap::new();
    for (rel, r) in remote {
        let l = local.files.get(rel);
        let action = match l {
            None if r.deleted => Some(Action::Adopt),
            None => Some(Action::Download { conflict: false }),
            Some(l) => match compare(&l.vv, &r.vv) {
                VvOrder::Equal | VvOrder::Greater => None,
                VvOrder::Less => match (l.deleted, r.deleted) {
                    (true, true) => Some(Action::Adopt),
                    (false, true) => Some(Action::Delete),
                    (false, false) if l.hash == r.hash => Some(Action::Adopt),
                    _ => Some(Action::Download { conflict: false }),
                },
                VvOrder::Concurrent => match (l.deleted, r.deleted) {
                    (true, true) => Some(Action::Adopt),
                    // Edição vence exclusão.
                    (true, false) => Some(Action::Download { conflict: false }),
                    (false, true) => None,
                    (false, false) if l.hash == r.hash => Some(Action::Adopt),
                    (false, false) => {
                        // Os dois editaram: vence o mais recente; empate, o maior ID.
                        let remote_wins = (r.mtime, remote_device) > (l.mtime, local.device.as_str());
                        remote_wins.then_some(Action::Download { conflict: true })
                    }
                },
            },
        };
        if let Some(action) = action {
            out.insert(rel.clone(), Planned { action, local: l.cloned(), remote: r.clone() });
        }
    }
    out
}

#[derive(Debug, Default, Clone, serde::Serialize)]
pub struct Stats {
    pub received: usize,
    pub sent: usize,
    pub deleted: usize,
    pub conflicts: usize,
    pub skipped: usize,
    /// Bytes que vieram pela rede, que já existiam aqui, e que foram enviados.
    pub bytes_received: u64,
    pub bytes_reused: u64,
    pub bytes_sent: u64,
}

/// O disco ainda está como o índice diz? Se não, alguém mexeu durante a rodada:
/// não tocamos no arquivo agora, e a próxima rodada resolve.
fn still_matches(path: &Path, local: Option<&Entry>) -> bool {
    match local {
        None => !path.exists(),
        Some(e) if e.deleted => !path.exists(),
        Some(e) => fs::metadata(path).map(|m| m.len() == e.size && mtime_ms(&m) == e.mtime).unwrap_or(false),
    }
}

fn trash(root: &Path, rel: &str, path: &Path) -> Result<()> {
    let mut dest = root.join(META_DIR).join("lixeira").join(now_ms().to_string());
    for part in rel.split('/') {
        dest.push(part);
    }
    fs::create_dir_all(dest.parent().unwrap())?;
    fs::rename(path, &dest)?;
    Ok(())
}

/// Remove pastas que ficaram vazias depois de uma exclusão, sem passar da raiz.
fn prune_empty_parents(root: &Path, path: &Path) {
    let mut dir = path.parent();
    while let Some(d) = dir {
        if d == root || fs::remove_dir(d).is_err() {
            break;
        }
        dir = d.parent();
    }
}

/// `relatorio.docx` -> `relatorio (conflito a1b2c3d4 2026-12-06 14h30).docx`
fn conflict_path(path: &Path, device: &str) -> PathBuf {
    let stem = path.file_stem().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
    let ext = path.extension().map(|e| format!(".{}", e.to_string_lossy())).unwrap_or_default();
    let secs = (now_ms() / 1000) as i64;
    let (y, m, d) = civil_from_days(secs.div_euclid(86_400));
    let tod = secs.rem_euclid(86_400);
    let name = format!(
        "{stem} (conflito {} {y:04}-{m:02}-{d:02} {:02}h{:02}){ext}",
        &device[..device.len().min(8)],
        tod / 3600,
        tod % 3600 / 60
    );
    path.with_file_name(name)
}

/// Dias desde 1970-01-01 -> (ano, mês, dia), em UTC.
fn civil_from_days(z: i64) -> (i64, i64, i64) {
    let z = z + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = doy - (153 * mp + 2) / 5 + 1;
    let m = if mp < 10 { mp + 3 } else { mp - 9 };
    (yoe + era * 400 + i64::from(m <= 2), m, d)
}

pub struct Conn {
    r: BufReader<SecureReader>,
    /// Já agrupa os dados em quadros de até 64 KiB, então dispensa BufWriter.
    w: SecureWriter,
    initiator: bool,
}

impl Conn {
    pub fn send(&mut self, msg: &Msg) -> Result<()> {
        protocol::send(&mut self.w, msg)?;
        self.w.flush()?;
        Ok(())
    }

    pub fn recv(&mut self) -> Result<Msg> {
        protocol::recv(&mut self.r)
    }

    /// Troca uma mensagem em ordem fixa (quem conectou fala primeiro), sem deadlock.
    fn exchange(&mut self, msg: &Msg) -> Result<Msg> {
        if self.initiator {
            self.send(msg)?;
            self.recv()
        } else {
            let theirs = self.recv()?;
            self.send(msg)?;
            Ok(theirs)
        }
    }
}

/// Abre o canal cifrado e troca IDs. A senha já foi verificada no handshake Noise.
/// Devolve a conexão, o ID do outro PC e o modo que ele pediu.
pub fn open(stream: TcpStream, psk: &[u8; 32], initiator: bool, device: &str, mode: Mode) -> Result<(Conn, String, Mode)> {
    stream.set_read_timeout(Some(Duration::from_secs(120)))?;
    stream.set_write_timeout(Some(Duration::from_secs(120)))?;
    stream.set_nodelay(true)?;
    let (reader, writer) = secure::handshake(stream, psk, initiator)?;
    let mut conn = Conn { r: BufReader::with_capacity(64 * 1024, reader), w: writer, initiator };
    let Msg::Hello { device: their_device, mode: their_mode } =
        conn.exchange(&Msg::Hello { device: device.to_string(), mode })?
    else {
        bail!("esperava Hello");
    };
    if their_device.len() != 16 || !their_device.bytes().all(|b| b.is_ascii_hexdigit()) {
        bail!("identificador inválido");
    }
    if their_device == device {
        bail!("o outro lado tem o mesmo ID de dispositivo (pasta copiada com .systemshare?)");
    }
    Ok((conn, their_device, their_mode))
}

/// Onde achar localmente um pedaço pelo hash: arquivo e posição.
type BlockMap = HashMap<String, (PathBuf, u64)>;

fn local_blocks(root: &Path, idx: &Index) -> BlockMap {
    let mut map = HashMap::new();
    for (rel, e) in idx.files.iter().filter(|(_, e)| !e.deleted) {
        let Some(path) = safe_join(root, rel) else { continue };
        let mut offset = 0u64;
        for b in &e.blocks {
            map.entry(b.hash.clone()).or_insert_with(|| (path.clone(), offset));
            offset += u64::from(b.size);
        }
    }
    map
}

fn send_files(conn: &mut Conn, root: &Path, idx: &Index, wanted: &[WantFile], stats: &mut Stats) -> Result<()> {
    for want in wanted {
        let entry = idx.files.get(&want.path).filter(|e| !e.deleted);
        // Só envia se o disco ainda está como no índice que o outro lado recebeu.
        let file = entry.and_then(|e| {
            let path = safe_join(root, &want.path)?;
            let f = fs::File::open(&path).ok()?;
            let meta = f.metadata().ok()?;
            let valid = meta.len() == e.size
                && mtime_ms(&meta) == e.mtime
                && want.blocks.windows(2).all(|w| w[0] < w[1])
                && want.blocks.iter().all(|&i| (i as usize) < e.blocks.len());
            valid.then_some((f, e))
        });
        let Some((file, entry)) = file else {
            conn.send(&Msg::FileMissing { path: want.path.clone() })?;
            continue;
        };
        protocol::send(&mut conn.w, &Msg::FileBlocks { path: want.path.clone() })?;
        let offsets: Vec<u64> = entry
            .blocks
            .iter()
            .scan(0u64, |acc, b| {
                let start = *acc;
                *acc += u64::from(b.size);
                Some(start)
            })
            .collect();
        let mut file = file;
        let mut buf = Vec::new();
        for &i in &want.blocks {
            let size = entry.blocks[i as usize].size as usize;
            buf.resize(size, 0);
            // Se o arquivo mudou no meio do envio, completa com zeros para manter o
            // quadro; o hash não vai bater e o outro lado descarta o arquivo.
            let ok = file.seek(SeekFrom::Start(offsets[i as usize])).is_ok() && file.read_exact(&mut buf).is_ok();
            if !ok {
                buf.fill(0);
            }
            conn.w.write_all(&buf)?;
            stats.bytes_sent += size as u64;
        }
        stats.sent += 1;
    }
    conn.send(&Msg::Done)
}

/// Lê um pedaço de um arquivo local e confere se ainda é o pedaço esperado.
fn read_local_block(
    handles: &mut HashMap<PathBuf, fs::File>,
    source: &(PathBuf, u64),
    buf: &mut [u8],
    expected: &str,
) -> bool {
    let (path, offset) = source;
    if !handles.contains_key(path) {
        match fs::File::open(path) {
            Ok(f) => {
                handles.insert(path.clone(), f);
            }
            Err(_) => return false,
        }
    }
    let f = handles.get_mut(path).unwrap();
    f.seek(SeekFrom::Start(*offset)).is_ok() && f.read_exact(buf).is_ok() && index::block_hash(buf) == expected
}

#[allow(clippy::too_many_arguments)]
fn recv_files(
    conn: &mut Conn,
    root: &Path,
    idx: &mut Index,
    planned: &BTreeMap<String, Planned>,
    requested: &BTreeMap<String, Vec<u32>>,
    blocks: &BlockMap,
    stats: &mut Stats,
) -> Result<()> {
    let tmp_dir = root.join(META_DIR).join("tmp");
    fs::create_dir_all(&tmp_dir)?;
    loop {
        let rel = match conn.recv()? {
            Msg::Done => return Ok(()),
            Msg::FileMissing { path } => {
                crate::say!("  ~ {path}: mudou no outro PC durante a rodada, fica para a próxima");
                stats.skipped += 1;
                continue;
            }
            Msg::FileBlocks { path } => path,
            other => bail!("mensagem inesperada: {other:?}"),
        };
        // Sem saber quais pedaços vêm, não dá para continuar lendo a conexão.
        let (Some(want), Some(p)) = (requested.get(&rel), planned.get(&rel)) else {
            bail!("o outro PC mandou um arquivo não pedido: {rel}");
        };
        let want: HashSet<u32> = want.iter().copied().collect();
        let tmp = tmp_dir.join(format!("{}.part", index::random_nonce()));
        let mut total = blake3::Hasher::new();
        let mut ok = true;
        let (mut net, mut reused) = (0u64, 0u64);
        {
            let mut out = BufWriter::new(fs::File::create(&tmp)?);
            let mut handles = HashMap::new();
            let mut buf = Vec::new();
            for (i, b) in p.remote.blocks.iter().enumerate() {
                anyhow::ensure!(b.size <= 256 * 1024, "bloco grande demais");
                buf.resize(b.size as usize, 0);
                if want.contains(&(i as u32)) {
                    // Sempre consome os bytes da rede, mesmo se o arquivo já falhou.
                    conn.r.read_exact(&mut buf)?;
                    net += u64::from(b.size);
                    ok &= index::block_hash(&buf) == b.hash;
                } else if ok {
                    let found = blocks.get(&b.hash).is_some_and(|src| read_local_block(&mut handles, src, &mut buf, &b.hash));
                    ok &= found;
                    reused += u64::from(b.size);
                }
                if ok {
                    total.update(&buf);
                    out.write_all(&buf)?;
                }
            }
            out.flush()?;
        }
        stats.bytes_received += net;
        stats.bytes_reused += reused;
        let result = if ok {
            place_file(root, idx, p, &rel, &tmp, total.finalize(), stats)
        } else {
            Err(anyhow::anyhow!("pedaços mudaram durante a rodada, fica para a próxima"))
        };
        match result {
            Ok(()) if reused > 0 => crate::say!("  ↓ {rel} ({}% reaproveitado)", reused * 100 / (net + reused)),
            Ok(()) => crate::say!("  ↓ {rel}"),
            Err(err) => {
                crate::say!("  ! {rel}: {err:#}");
                stats.skipped += 1;
            }
        }
        let _ = fs::remove_file(&tmp);
    }
}

fn place_file(root: &Path, idx: &mut Index, p: &Planned, rel: &str, tmp: &Path, hash: blake3::Hash, stats: &mut Stats) -> Result<()> {
    let Action::Download { conflict } = p.action else { bail!("arquivo não pedido, descartado") };
    let size = fs::metadata(tmp)?.len();
    if size != p.remote.size || hash.to_hex().as_str() != p.remote.hash {
        bail!("mudou no outro PC durante o envio, fica para a próxima");
    }
    let path = safe_join(root, rel).context("caminho inválido")?;
    if !still_matches(&path, p.local.as_ref()) {
        bail!("mudou aqui durante a rodada, fica para a próxima");
    }
    if path.exists() {
        if conflict {
            let copy = conflict_path(&path, &idx.device);
            fs::rename(&path, &copy)?;
            let name = copy.file_name().unwrap_or_default().to_string_lossy();
            crate::say!("  ! conflito em {rel}: a versão deste PC foi guardada como \"{name}\"");
            stats.conflicts += 1;
        } else {
            trash(root, rel, &path)?;
        }
    }
    let mtime = UNIX_EPOCH + Duration::from_millis(p.remote.mtime);
    fs::OpenOptions::new().write(true).open(tmp)?.set_modified(mtime)?;
    fs::create_dir_all(path.parent().unwrap())?;
    fs::rename(tmp, &path)?;
    let actual_mtime = mtime_ms(&fs::metadata(&path)?);
    let vv = match &p.local {
        Some(l) => merge(&l.vv, &p.remote.vv),
        None => p.remote.vv.clone(),
    };
    idx.files.insert(
        rel.to_string(),
        Entry { size, mtime: actual_mtime, hash: p.remote.hash.clone(), deleted: false, vv, blocks: p.remote.blocks.clone() },
    );
    stats.received += 1;
    Ok(())
}

/// Aplica o que não precisa de transferência. Com `deletes = false` só ajusta
/// versões; as exclusões rodam depois da transferência, porque o arquivo apagado
/// pode ser a fonte dos pedaços de outro (é o que acontece num renomear).
fn apply_local(root: &Path, idx: &mut Index, planned: &BTreeMap<String, Planned>, stats: &mut Stats, deletes: bool) {
    for (rel, p) in planned {
        if deletes != (p.action == Action::Delete) {
            continue;
        }
        let vv = match &p.local {
            Some(l) => merge(&l.vv, &p.remote.vv),
            None => p.remote.vv.clone(),
        };
        match p.action {
            Action::Adopt => {
                let base = p.local.clone().unwrap_or_else(|| p.remote.clone());
                idx.files.insert(rel.clone(), Entry { vv, ..base });
            }
            Action::Delete => {
                let Some(path) = safe_join(root, rel) else { continue };
                if !still_matches(&path, p.local.as_ref()) {
                    stats.skipped += 1;
                    continue;
                }
                if let Err(err) = trash(root, rel, &path) {
                    crate::say!("  ! {rel}: não consegui apagar: {err}");
                    stats.skipped += 1;
                    continue;
                }
                prune_empty_parents(root, &path);
                idx.files.insert(rel.clone(), Entry { vv, ..p.remote.clone() });
                crate::say!("  ✕ {rel}");
                stats.deleted += 1;
            }
            Action::Download { .. } => {}
        }
    }
}

/// Uma rodada completa sobre uma conexão já aberta: escaneia, troca índices,
/// transfere só os pedaços que faltam e grava o índice.
pub fn sync_round(conn: &mut Conn, root: &Path, their_device: &str) -> Result<Stats> {
    let mut idx = Index::load(root)?;
    let changed = idx.scan(root)?;
    if changed > 0 {
        crate::say!("  {changed} mudança(s) local(is) detectada(s)");
    }
    idx.save(root)?;

    let Msg::Index { files: remote } = conn.exchange(&Msg::Index { files: idx.files.clone() })? else {
        bail!("esperava Index");
    };
    let planned = plan(&idx, &remote, their_device);
    let mut stats = Stats::default();
    let blocks = local_blocks(root, &idx);
    apply_local(root, &mut idx, &planned, &mut stats, false);
    idx.save(root)?;

    let mut requested = BTreeMap::new();
    for (rel, p) in planned.iter().filter(|(_, p)| matches!(p.action, Action::Download { .. })) {
        if safe_join(root, rel).is_none() || (cfg!(windows) && invalid_on_windows(rel)) {
            crate::say!("  ! {rel}: nome não permitido neste sistema, ignorado");
            continue;
        }
        let missing: Vec<u32> = p
            .remote
            .blocks
            .iter()
            .enumerate()
            .filter(|(_, b)| !blocks.contains_key(&b.hash))
            .map(|(i, _)| i as u32)
            .collect();
        requested.insert(rel.clone(), missing);
    }
    let wants: Vec<WantFile> =
        requested.iter().map(|(path, blocks)| WantFile { path: path.clone(), blocks: blocks.clone() }).collect();
    let Msg::Want { files: their_wants } = conn.exchange(&Msg::Want { files: wants })? else {
        bail!("esperava Want");
    };

    if conn.initiator {
        send_files(conn, root, &idx, &their_wants, &mut stats)?;
        recv_files(conn, root, &mut idx, &planned, &requested, &blocks, &mut stats)?;
    } else {
        recv_files(conn, root, &mut idx, &planned, &requested, &blocks, &mut stats)?;
        send_files(conn, root, &idx, &their_wants, &mut stats)?;
    }
    apply_local(root, &mut idx, &planned, &mut stats, true);
    idx.save(root)?;
    Ok(stats)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::index::VersionVector;

    fn entry(hash: &str, mtime: u64, vv: &[(&str, u64)]) -> Entry {
        let vv: VersionVector = vv.iter().map(|(k, v)| (k.to_string(), *v)).collect();
        Entry { size: 1, mtime, hash: hash.into(), deleted: hash.is_empty(), vv, blocks: vec![] }
    }

    fn local(files: &[(&str, Entry)]) -> Index {
        Index { device: "a".into(), files: files.iter().map(|(k, e)| (k.to_string(), e.clone())).collect() }
    }

    fn remote(files: &[(&str, Entry)]) -> BTreeMap<String, Entry> {
        files.iter().map(|(k, e)| (k.to_string(), e.clone())).collect()
    }

    #[test]
    fn baixa_arquivo_novo_e_versao_mais_nova() {
        let l = local(&[("x", entry("h1", 1, &[("a", 1)]))]);
        let r = remote(&[("x", entry("h2", 2, &[("a", 1), ("b", 1)])), ("y", entry("h3", 1, &[("b", 1)]))]);
        let p = plan(&l, &r, "b");
        assert_eq!(p["x"].action, Action::Download { conflict: false });
        assert_eq!(p["y"].action, Action::Download { conflict: false });
    }

    #[test]
    fn propaga_exclusao() {
        let l = local(&[("x", entry("h1", 1, &[("a", 1)]))]);
        let r = remote(&[("x", entry("", 2, &[("a", 1), ("b", 1)]))]);
        assert_eq!(plan(&l, &r, "b")["x"].action, Action::Delete);
    }

    #[test]
    fn edicao_vence_exclusao_concorrente() {
        let l = local(&[("x", entry("h2", 5, &[("a", 2)]))]);
        let r = remote(&[("x", entry("", 9, &[("a", 1), ("b", 1)]))]);
        assert!(plan(&l, &r, "b").is_empty(), "local editado vence; o outro lado baixa");
        let l2 = local(&[("x", entry("", 9, &[("a", 2)]))]);
        let r2 = remote(&[("x", entry("h2", 5, &[("a", 1), ("b", 1)]))]);
        assert_eq!(plan(&l2, &r2, "b")["x"].action, Action::Download { conflict: false });
    }

    #[test]
    fn conflito_e_decidido_igual_dos_dois_lados() {
        let ea = entry("ha", 10, &[("a", 2)]);
        let eb = entry("hb", 20, &[("a", 1), ("b", 1)]);
        let lado_a = plan(&local(&[("x", ea.clone())]), &remote(&[("x", eb.clone())]), "b");
        let mut idx_b = local(&[("x", eb)]);
        idx_b.device = "b".into();
        let lado_b = plan(&idx_b, &remote(&[("x", ea)]), "a");
        assert_eq!(lado_a["x"].action, Action::Download { conflict: true });
        assert!(lado_b.is_empty(), "b venceu e não faz nada");
    }

    #[test]
    fn mesmo_conteudo_so_ajusta_versao() {
        let l = local(&[("x", entry("h", 1, &[("a", 1)]))]);
        let r = remote(&[("x", entry("h", 2, &[("b", 1)]))]);
        assert_eq!(plan(&l, &r, "b")["x"].action, Action::Adopt);
    }

    #[test]
    fn data_civil() {
        assert_eq!(civil_from_days(0), (1970, 1, 1));
        assert_eq!(civil_from_days(20_428), (2025, 12, 6));
    }
}
