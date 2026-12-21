//! Canal criptografado com o Noise Protocol Framework.
//!
//! Padrão `NNpsk0_25519_ChaChaPoly_BLAKE2s`: os dois lados geram chaves efêmeras
//! (sigilo futuro: uma conversa gravada hoje não é decifrada nem com a senha amanhã)
//! e misturam uma chave pré-compartilhada derivada da senha de pareamento. Quem não
//! sabe a senha não completa o handshake, então autenticação e cifragem vêm juntas.
//!
//! Depois do handshake, cada quadro na rede é `[u16 tamanho][texto cifrado + tag]`.

use anyhow::{Context, Result, anyhow, bail};
use snow::{Builder, StatelessTransportState};
use std::io::{self, Read, Write};
use std::net::TcpStream;
use std::sync::Arc;

const PATTERN: &str = "Noise_NNpsk0_25519_ChaChaPoly_BLAKE2s";
/// Amarra o handshake à versão do protocolo: versões diferentes não se conectam.
const PROLOGUE: &[u8] = b"systemshare protocolo v3";
const MAX_NOISE_MSG: usize = 65_535;
const TAG_LEN: usize = 16;
/// Maior pedaço de texto puro que cabe num quadro Noise.
const CHUNK: usize = MAX_NOISE_MSG - TAG_LEN;

/// Deriva a chave de 32 bytes da senha com Argon2id. É lento de propósito, para
/// encarecer a tentativa de adivinhar a senha a partir de um handshake capturado.
pub fn derive_psk(secret: &str) -> Result<[u8; 32]> {
    let mut out = [0u8; 32];
    argon2::Argon2::default()
        .hash_password_into(secret.as_bytes(), b"systemshare-v2-pareamento", &mut out)
        .map_err(|e| anyhow!("falha ao derivar a chave: {e}"))?;
    Ok(out)
}

fn write_frame(stream: &mut TcpStream, data: &[u8]) -> io::Result<()> {
    stream.write_all(&(data.len() as u16).to_be_bytes())?;
    stream.write_all(data)
}

fn read_frame(stream: &mut TcpStream, buf: &mut [u8]) -> io::Result<usize> {
    let mut len = [0u8; 2];
    stream.read_exact(&mut len)?;
    let len = u16::from_be_bytes(len) as usize;
    stream.read_exact(&mut buf[..len])?;
    Ok(len)
}

/// Faz o handshake e devolve as metades de leitura e escrita do canal cifrado.
pub fn handshake(stream: TcpStream, psk: &[u8; 32], initiator: bool) -> Result<(SecureReader, SecureWriter)> {
    negotiate(stream, psk, initiator, PROLOGUE)
}

pub fn screen_handshake(stream: TcpStream, psk: &[u8; 32], initiator: bool) -> Result<(SecureReader, SecureWriter)> {
    negotiate(stream, psk, initiator, b"alvis display v1")
}

pub fn transfer_handshake(stream: TcpStream, psk: &[u8; 32], initiator: bool) -> Result<(SecureReader, SecureWriter)> {
    negotiate(stream, psk, initiator, b"alvis selected files v1")
}

fn negotiate(mut stream: TcpStream, psk: &[u8; 32], initiator: bool, prologue: &[u8]) -> Result<(SecureReader, SecureWriter)> {
    let builder = Builder::new(PATTERN.parse()?).prologue(prologue)?.psk(0, psk)?;
    let mut hs = if initiator { builder.build_initiator()? } else { builder.build_responder()? };
    let mut msg = vec![0u8; MAX_NOISE_MSG];
    let mut payload = vec![0u8; MAX_NOISE_MSG];

    // -> psk, e      <- e, ee
    if initiator {
        let n = hs.write_message(&[], &mut msg)?;
        write_frame(&mut stream, &msg[..n])?;
        // Com senha errada o outro lado só fecha a conexão, sem responder.
        let n = read_frame(&mut stream, &mut msg)
            .context("o outro PC recusou a conexão (senha de pareamento diferente ou versão incompatível)")?;
        hs.read_message(&msg[..n], &mut payload).context("senha de pareamento diferente")?;
    } else {
        let n = read_frame(&mut stream, &mut msg)?;
        hs.read_message(&msg[..n], &mut payload).context("senha de pareamento diferente")?;
        let n = hs.write_message(&[], &mut msg)?;
        write_frame(&mut stream, &msg[..n])?;
    }
    if !hs.is_handshake_finished() {
        bail!("handshake incompleto");
    }

    let ts = Arc::new(hs.into_stateless_transport_mode()?);
    let reader = SecureReader {
        stream: stream.try_clone()?,
        ts: ts.clone(),
        nonce: 0,
        plain: Vec::new(),
        pos: 0,
        frame: vec![0u8; MAX_NOISE_MSG],
    };
    let writer = SecureWriter { stream, ts, nonce: 0, buf: Vec::with_capacity(CHUNK), frame: vec![0u8; MAX_NOISE_MSG] };
    Ok((reader, writer))
}

/// Cada sentido tem seu contador de nonce, então leitura e escrita são independentes.
pub struct SecureReader {
    stream: TcpStream,
    ts: Arc<StatelessTransportState>,
    nonce: u64,
    plain: Vec<u8>,
    pos: usize,
    frame: Vec<u8>,
}

impl Read for SecureReader {
    fn read(&mut self, out: &mut [u8]) -> io::Result<usize> {
        if out.is_empty() {
            return Ok(0);
        }
        if self.pos == self.plain.len() {
            let n = read_frame(&mut self.stream, &mut self.frame)?;
            self.plain.resize(MAX_NOISE_MSG, 0);
            let len = self
                .ts
                .read_message(self.nonce, &self.frame[..n], &mut self.plain)
                .map_err(|_| io::Error::new(io::ErrorKind::InvalidData, "quadro adulterado ou fora de ordem"))?;
            self.nonce += 1;
            self.plain.truncate(len);
            self.pos = 0;
        }
        let n = out.len().min(self.plain.len() - self.pos);
        out[..n].copy_from_slice(&self.plain[self.pos..self.pos + n]);
        self.pos += n;
        Ok(n)
    }
}

pub struct SecureWriter {
    stream: TcpStream,
    ts: Arc<StatelessTransportState>,
    nonce: u64,
    buf: Vec<u8>,
    frame: Vec<u8>,
}

impl SecureWriter {
    fn send_chunk(&mut self, len: usize) -> io::Result<()> {
        let n = self
            .ts
            .write_message(self.nonce, &self.buf[..len], &mut self.frame)
            .map_err(|e| io::Error::other(e.to_string()))?;
        self.nonce += 1;
        write_frame(&mut self.stream, &self.frame[..n])?;
        self.buf.drain(..len);
        Ok(())
    }
}

impl Write for SecureWriter {
    fn write(&mut self, data: &[u8]) -> io::Result<usize> {
        let n = data.len().min(CHUNK - self.buf.len());
        self.buf.extend_from_slice(&data[..n]);
        if self.buf.len() == CHUNK {
            self.send_chunk(CHUNK)?;
        }
        Ok(n)
    }

    fn flush(&mut self) -> io::Result<()> {
        if !self.buf.is_empty() {
            self.send_chunk(self.buf.len())?;
        }
        self.stream.flush()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;

    type Connection = Result<(SecureReader, SecureWriter)>;
    fn pair(psk_a: [u8; 32], psk_b: [u8; 32]) -> (Connection, Connection) {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let addr = listener.local_addr().unwrap();
        let server = std::thread::spawn(move || {
            let (s, _) = listener.accept().unwrap();
            handshake(s, &psk_b, false)
        });
        let client = handshake(TcpStream::connect(addr).unwrap(), &psk_a, true);
        (client, server.join().unwrap())
    }

    #[test]
    fn transmite_dados_grandes_cifrados() {
        let (client, server) = pair([7; 32], [7; 32]);
        let (_, mut w) = client.unwrap();
        let (mut r, _) = server.unwrap();
        let data: Vec<u8> = (0..300_000u32).map(|i| (i % 251) as u8).collect();
        let expected = data.clone();
        let t = std::thread::spawn(move || {
            w.write_all(&data).unwrap();
            w.flush().unwrap();
        });
        let mut got = vec![0u8; expected.len()];
        r.read_exact(&mut got).unwrap();
        t.join().unwrap();
        assert_eq!(got, expected);
    }

    #[test]
    fn senha_diferente_falha_no_handshake() {
        let (client, server) = pair([1; 32], [2; 32]);
        assert!(server.is_err(), "o servidor deve recusar a chave errada");
        // O cliente fica sem resposta (conexão fechada) ou falha ao ler.
        assert!(client.is_err());
    }
}
