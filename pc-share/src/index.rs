//! Índice local da pasta: um registro por arquivo com hash, mtime e vetor de versão.

use anyhow::{Context, Result};
use serde::{Deserialize, Serialize};
use std::collections::{BTreeMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};
use std::time::{SystemTime, UNIX_EPOCH};
use unicode_normalization::UnicodeNormalization;

/// Pasta de controle do System Share dentro da pasta sincronizada.
pub const META_DIR: &str = ".systemshare";

/// Vetor de versão: dispositivo -> contador de mudanças feitas por ele.
pub type VersionVector = BTreeMap<String, u64>;

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Entry {
    pub size: u64,
    /// Milissegundos desde a época Unix.
    pub mtime: u64,
    /// Hash BLAKE3 em hex; vazio quando `deleted`.
    pub hash: String,
    /// Tombstone: o arquivo foi apagado, e essa exclusão precisa se propagar.
    pub deleted: bool,
    pub vv: VersionVector,
    /// Pedaços do arquivo (content-defined chunking), na ordem.
    #[serde(default)]
    pub blocks: Vec<Block>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Block {
    /// 128 bits do BLAKE3 do pedaço, em hex.
    pub hash: String,
    pub size: u32,
}

/// Tamanhos do FastCDC: mínimo, médio e máximo de cada pedaço.
const CDC_MIN: usize = 16 * 1024;
const CDC_AVG: usize = 64 * 1024;
const CDC_MAX: usize = 256 * 1024;

pub fn block_hash(data: &[u8]) -> String {
    blake3::hash(data).to_hex()[..32].to_string()
}

/// Lê o arquivo uma vez e devolve o hash completo e a lista de pedaços.
/// Os cortes dependem do conteúdo, então inserir bytes no meio do arquivo só
/// muda os pedaços ao redor da edição; o resto continua igual e não é reenviado.
pub fn chunk_file(path: &Path) -> Result<(String, Vec<Block>)> {
    let file = fs::File::open(path)?;
    let mut total = blake3::Hasher::new();
    let mut blocks = Vec::new();
    for chunk in fastcdc::v2020::StreamCDC::new(file, CDC_MIN, CDC_AVG, CDC_MAX) {
        let chunk = chunk.map_err(|e| anyhow::anyhow!("{e}"))?;
        total.update(&chunk.data);
        blocks.push(Block { hash: block_hash(&chunk.data), size: chunk.length as u32 });
    }
    Ok((total.finalize().to_hex().to_string(), blocks))
}

#[derive(Debug, Default, Serialize, Deserialize)]
pub struct Index {
    pub device: String,
    /// Caminho relativo, separado por '/', normalizado em NFC.
    pub files: BTreeMap<String, Entry>,
}

#[derive(Debug, PartialEq, Eq)]
pub enum VvOrder {
    Equal,
    Greater,
    Less,
    Concurrent,
}

pub fn compare(a: &VersionVector, b: &VersionVector) -> VvOrder {
    let (mut a_ahead, mut b_ahead) = (false, false);
    for key in a.keys().chain(b.keys()) {
        let (x, y) = (a.get(key).copied().unwrap_or(0), b.get(key).copied().unwrap_or(0));
        if x > y {
            a_ahead = true;
        }
        if y > x {
            b_ahead = true;
        }
    }
    match (a_ahead, b_ahead) {
        (false, false) => VvOrder::Equal,
        (true, false) => VvOrder::Greater,
        (false, true) => VvOrder::Less,
        (true, true) => VvOrder::Concurrent,
    }
}

pub fn merge(a: &VersionVector, b: &VersionVector) -> VersionVector {
    let mut out = a.clone();
    for (k, v) in b {
        let slot = out.entry(k.clone()).or_insert(0);
        *slot = (*slot).max(*v);
    }
    out
}

/// Arquivos de sistema que nunca devem ser sincronizados.
pub fn is_ignored(name: &str) -> bool {
    name.eq_ignore_ascii_case(META_DIR)
        || name == ".DS_Store"
        || name == "Thumbs.db"
        || name == "desktop.ini"
        || name.starts_with("._")
}

/// Converte um caminho relativo do índice em caminho real, recusando qualquer
/// coisa que escape da pasta (`..`, caminhos absolutos, barras invertidas).
pub fn safe_join(root: &Path, rel: &str) -> Option<PathBuf> {
    if cfg!(windows) && invalid_on_windows(rel) {
        return None;
    }
    if rel.is_empty() || rel.starts_with('/') || rel.contains('\\') || rel.contains('\0') {
        return None;
    }
    let mut out = root.to_path_buf();
    for part in rel.split('/') {
        if part.is_empty() || part == "." || part == ".." || (cfg!(windows) && part.contains(':')) {
            return None;
        }
        if is_ignored(part) {
            return None;
        }
        out.push(part);
        if linked(&out) {
            return None;
        }
    }
    Some(out)
}

// Junctions and cloud placeholders can lead outside the folder the user picked.
fn linked(path: &Path) -> bool {
    let meta = match fs::symlink_metadata(path) {
        Ok(meta) => meta,
        Err(e) => return e.kind() != std::io::ErrorKind::NotFound,
    };
    #[cfg(windows)]
    {
        use std::os::windows::fs::MetadataExt;
        if meta.file_attributes() & 0x400 != 0 { return true; }
    }
    meta.is_symlink()
}

/// Nome que o Windows não aceita (`<>:"|?*`, nomes reservados, ponto ou espaço no fim).
pub fn invalid_on_windows(rel: &str) -> bool {
    const RESERVED: [&str; 22] = [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7",
        "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];
    rel.split('/').any(|part| {
        let stem = part.split('.').next().unwrap_or("").to_ascii_uppercase();
        part.chars().any(|c| "<>:\"|?*".contains(c) || (c as u32) < 32)
            || part.ends_with('.')
            || part.ends_with(' ')
            || RESERVED.contains(&stem.as_str())
    })
}

pub fn mtime_ms(meta: &fs::Metadata) -> u64 {
    meta.modified()
        .ok()
        .and_then(|t| t.duration_since(UNIX_EPOCH).ok())
        .map(|d| d.as_millis() as u64)
        .unwrap_or(0)
}

pub fn now_ms() -> u64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_millis() as u64).unwrap_or(0)
}

fn random_hex(bytes: usize) -> String {
    let mut buf = vec![0u8; bytes];
    getrandom::getrandom(&mut buf).expect("gerador aleatório do sistema");
    buf.iter().map(|b| format!("{b:02x}")).collect()
}

pub fn random_nonce() -> String {
    random_hex(32)
}

impl Index {
    fn path(root: &Path) -> PathBuf {
        root.join(META_DIR).join("index.json")
    }

    /// Carrega o índice ou cria um novo, com um ID de dispositivo aleatório.
    pub fn load(root: &Path) -> Result<Index> {
        anyhow::ensure!(!linked(root), "Escolha uma pasta local sem links.");
        for entry in ["", "index.json", "index.json.tmp", "tmp", "lixeira", "alvis.lock"] {
            anyhow::ensure!(!linked(&root.join(META_DIR).join(entry)), "Link na pasta de controle.");
        }
        fs::create_dir_all(root.join(META_DIR))?;
        let path = Self::path(root);
        if path.exists() {
            let text = fs::read_to_string(&path)?;
            return serde_json::from_str(&text).context("índice corrompido");
        }
        Ok(Index { device: random_hex(8), files: BTreeMap::new() })
    }

    /// Grava de forma atômica: arquivo temporário e depois rename.
    pub fn save(&self, root: &Path) -> Result<()> {
        let path = Self::path(root);
        let tmp = path.with_extension("json.tmp");
        fs::write(&tmp, serde_json::to_vec_pretty(self)?)?;
        fs::rename(&tmp, &path)?;
        Ok(())
    }

    fn bump(&self, vv: &VersionVector) -> VersionVector {
        let mut vv = vv.clone();
        *vv.entry(self.device.clone()).or_insert(0) += 1;
        vv
    }

    /// Compara o disco com o índice. Arquivos novos, alterados ou apagados ganham
    /// uma nova versão deste dispositivo. Retorna quantas entradas mudaram.
    pub fn scan(&mut self, root: &Path) -> Result<usize> {
        let mut seen = HashSet::new();
        let mut changed = 0;
        let walker = walkdir::WalkDir::new(root)
            .min_depth(1)
            .into_iter()
            .filter_entry(|e| !is_ignored(&e.file_name().to_string_lossy()));
        for item in walker {
            let item = item?;
            anyhow::ensure!(!linked(item.path()), "Escolha uma pasta sem links ou arquivos sob demanda.");
            if !item.file_type().is_file() {
                continue;
            }
            let rel_path = item.path().strip_prefix(root)?;
            let rel: String = rel_path
                .components()
                .map(|c| c.as_os_str().to_string_lossy().into_owned())
                .collect::<Vec<_>>()
                .join("/")
                .nfc()
                .collect();
            let meta = item.metadata()?;
            let (size, mtime) = (meta.len(), mtime_ms(&meta));
            seen.insert(rel.clone());

            if let Some(old) = self.files.get(&rel)
                && !old.deleted
                && (old.size == 0 || !old.blocks.is_empty())
                && old.size == size
                && old.mtime == mtime
            {
                continue;
            }
            let (hash, blocks) = match chunk_file(item.path()) {
                Ok(h) => h,
                Err(err) => {
                    crate::say!("aviso: não consegui ler {rel}: {err}");
                    continue;
                }
            };
            let old = self.files.get(&rel).cloned();
            let entry = match old {
                // Só o mtime mudou: atualiza sem criar versão nova.
                Some(old) if !old.deleted && old.hash == hash => Entry { size, mtime, blocks, ..old },
                Some(old) => {
                    changed += 1;
                    Entry { size, mtime, hash, deleted: false, vv: self.bump(&old.vv), blocks }
                }
                None => {
                    changed += 1;
                    Entry { size, mtime, hash, deleted: false, vv: self.bump(&BTreeMap::new()), blocks }
                }
            };
            self.files.insert(rel, entry);
        }

        let gone: Vec<String> = self
            .files
            .iter()
            .filter(|(rel, e)| !e.deleted && !seen.contains(*rel))
            .map(|(rel, _)| rel.clone())
            .collect();
        for rel in gone {
            let old = &self.files[&rel];
            let tomb = Entry {
                size: 0,
                mtime: now_ms(),
                hash: String::new(),
                deleted: true,
                vv: self.bump(&old.vv),
                blocks: Vec::new(),
            };
            self.files.insert(rel, tomb);
            changed += 1;
        }
        Ok(changed)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn vv(pairs: &[(&str, u64)]) -> VersionVector {
        pairs.iter().map(|(k, v)| (k.to_string(), *v)).collect()
    }

    #[test]
    fn compara_vetores() {
        assert_eq!(compare(&vv(&[("a", 1)]), &vv(&[("a", 1)])), VvOrder::Equal);
        assert_eq!(compare(&vv(&[("a", 2)]), &vv(&[("a", 1)])), VvOrder::Greater);
        assert_eq!(compare(&vv(&[("a", 1)]), &vv(&[("a", 1), ("b", 1)])), VvOrder::Less);
        assert_eq!(compare(&vv(&[("a", 2)]), &vv(&[("a", 1), ("b", 1)])), VvOrder::Concurrent);
    }

    #[test]
    fn recusa_caminhos_perigosos() {
        let root = Path::new("raiz");
        assert!(safe_join(root, "../fora.txt").is_none());
        assert!(safe_join(root, "/abs").is_none());
        assert!(safe_join(root, "a\\b").is_none());
        assert!(safe_join(root, ".systemshare/index.json").is_none());
        assert!(safe_join(root, ".SystemShare/index.json").is_none());
        assert!(safe_join(root, "docs/ok.txt").is_some());
    }

    #[test]
    fn edicao_no_meio_reaproveita_quase_todos_os_pedacos() {
        let dir = std::env::temp_dir().join(format!("systemshare-cdc-{}", random_nonce()));
        fs::create_dir_all(&dir).unwrap();
        // 4 MB pseudoaleatórios (xorshift), sem dependência extra.
        let mut x: u64 = 0x9E37_79B9_7F4A_7C15;
        let mut data: Vec<u8> = (0..4_000_000)
            .map(|_| {
                x ^= x << 13;
                x ^= x >> 7;
                x ^= x << 17;
                x as u8
            })
            .collect();
        let path = dir.join("f.bin");
        fs::write(&path, &data).unwrap();
        let (_, antes) = chunk_file(&path).unwrap();
        data.splice(2_000_000..2_000_000, b"INSERIDO NO MEIO".iter().copied());
        fs::write(&path, &data).unwrap();
        let (_, depois) = chunk_file(&path).unwrap();
        let velhos: HashSet<_> = antes.iter().map(|b| &b.hash).collect();
        let novos = depois.iter().filter(|b| !velhos.contains(&b.hash)).count();
        fs::remove_dir_all(&dir).ok();
        assert!(antes.len() > 30, "esperava dezenas de pedaços, veio {}", antes.len());
        assert!(novos <= 2, "só os pedaços em volta da edição deveriam mudar, mudaram {novos}");
    }

    #[test]
    fn detecta_nomes_invalidos_no_windows() {
        assert!(invalid_on_windows("foto:1.jpg"));
        assert!(invalid_on_windows("pasta/CON.txt"));
        assert!(invalid_on_windows("nome."));
        assert!(!invalid_on_windows("ação/relatório.docx"));
    }
}
