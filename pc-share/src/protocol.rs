//! Mensagens trocadas entre os dois PCs: quadro de 4 bytes (tamanho) + JSON.
//! Os pedaços pedidos de um arquivo vêm logo depois de `FileBlocks`, em bytes crus,
//! na ordem crescente dos índices pedidos.
//! Tudo isso trafega dentro do canal cifrado de `secure`.

use crate::index::Entry;
use anyhow::{Result, bail};
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
use std::io::{Read, Write};

const MAX_FRAME: u32 = 256 * 1024 * 1024;

/// `Sync`: uma rodada de sincronização. `Watch`: conexão longa em que o servidor
/// avisa quando a pasta dele mudou.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum Mode {
    Sync,
    Watch,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct WantFile {
    pub path: String,
    /// Índices dos pedaços que faltam; os demais o receptor já tem.
    pub blocks: Vec<u32>,
}

#[derive(Debug, Serialize, Deserialize)]
#[serde(tag = "tipo")]
pub enum Msg {
    Hello { device: String, mode: Mode },
    Index { files: BTreeMap<String, Entry> },
    Want { files: Vec<WantFile> },
    FileBlocks { path: String },
    FileMissing { path: String },
    Done,
    Changed,
    Ping,
}

pub fn send<W: Write>(w: &mut W, msg: &Msg) -> Result<()> {
    let body = serde_json::to_vec(msg)?;
    w.write_all(&(body.len() as u32).to_be_bytes())?;
    w.write_all(&body)?;
    Ok(())
}

pub fn recv<R: Read>(r: &mut R) -> Result<Msg> {
    let mut len = [0u8; 4];
    r.read_exact(&mut len)?;
    let len = u32::from_be_bytes(len);
    if len > MAX_FRAME {
        bail!("mensagem grande demais ({len} bytes)");
    }
    let mut body = vec![0u8; len as usize];
    r.read_exact(&mut body)?;
    Ok(serde_json::from_slice(&body)?)
}
