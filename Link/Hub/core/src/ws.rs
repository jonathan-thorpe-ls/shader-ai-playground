//! The part of WebSocket (RFC 6455) that Link uses: the opening handshake, and binary frames.
//!
//! The hub writes its own frames rather than going through a WebSocket library, so that a
//! frame is encoded once, WebSocket header included, and the same bytes go to every subscriber
//! (Docs/Link/Design.md §3.3). Server frames are not masked; client frames are. Fragmented
//! messages are joined; text messages are passed up and ignored by the caller; ping is
//! answered; close ends the connection.

use base64::Engine;
use std::io::{self, Read, Write};
use std::net::TcpStream;
use std::sync::Arc;

const GUID: &str = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
/// The largest message read: a snapshot of a large session fits well within it.
pub const MAX_MESSAGE: usize = 16 * 1024 * 1024;

pub const OP_CONTINUATION: u8 = 0x0;
pub const OP_TEXT: u8 = 0x1;
pub const OP_BINARY: u8 = 0x2;
pub const OP_CLOSE: u8 = 0x8;
pub const OP_PING: u8 = 0x9;
pub const OP_PONG: u8 = 0xA;

fn accept_key(key: &str) -> String {
    let mut sha = sha1_smol::Sha1::new();
    sha.update(key.trim().as_bytes());
    sha.update(GUID.as_bytes());
    base64::engine::general_purpose::STANDARD.encode(sha.digest().bytes())
}

/// Reads an HTTP head (up to the blank line) byte by byte, so that nothing after it is taken.
fn read_head(stream: &mut TcpStream) -> io::Result<String> {
    let mut head = Vec::with_capacity(512);
    let mut b = [0u8; 1];
    while !head.ends_with(b"\r\n\r\n") {
        if stream.read(&mut b)? == 0 {
            return Err(io::Error::new(io::ErrorKind::UnexpectedEof, "closed during the handshake"));
        }
        head.push(b[0]);
        if head.len() > 8192 {
            return Err(io::Error::new(io::ErrorKind::InvalidData, "handshake too long"));
        }
    }
    String::from_utf8(head).map_err(|_| io::Error::new(io::ErrorKind::InvalidData, "handshake is not text"))
}

fn header<'a>(head: &'a str, name: &str) -> Option<&'a str> {
    head.lines().skip(1).find_map(|l| {
        let (k, v) = l.split_once(':')?;
        k.trim().eq_ignore_ascii_case(name).then(|| v.trim())
    })
}

/// The server side of the handshake. Accepts a request for `path` (or any path when `path`
/// is empty) and answers with the subprotocol when the client asked for it.
pub fn accept(stream: &mut TcpStream, path: &str, subprotocol: &str) -> io::Result<()> {
    let head = read_head(stream)?;
    let request = head.lines().next().unwrap_or("");
    let mut parts = request.split_whitespace();
    let (method, target) = (parts.next().unwrap_or(""), parts.next().unwrap_or(""));
    let key = header(&head, "Sec-WebSocket-Key");
    let target_path = target.split('?').next().unwrap_or("");
    if method != "GET" || key.is_none() || (!path.is_empty() && target_path != path) {
        let _ = stream.write_all(b"HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        return Err(io::Error::new(io::ErrorKind::InvalidData, format!("not a Link request: {request}")));
    }
    let asked = header(&head, "Sec-WebSocket-Protocol")
        .map(|p| p.split(',').any(|s| s.trim() == subprotocol))
        .unwrap_or(false);
    let mut answer = format!(
        "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {}\r\n",
        accept_key(key.unwrap())
    );
    if asked {
        answer.push_str(&format!("Sec-WebSocket-Protocol: {subprotocol}\r\n"));
    }
    answer.push_str("\r\n");
    stream.write_all(answer.as_bytes())
}

/// The client side of the handshake.
pub fn connect(stream: &mut TcpStream, host: &str, path: &str, subprotocol: &str) -> io::Result<()> {
    let mut nonce = [0u8; 16];
    getrandom::fill(&mut nonce).map_err(|e| io::Error::other(e.to_string()))?;
    let key = base64::engine::general_purpose::STANDARD.encode(nonce);
    let request = format!(
        "GET {path} HTTP/1.1\r\nHost: {host}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Protocol: {subprotocol}\r\n\r\n"
    );
    stream.write_all(request.as_bytes())?;
    let head = read_head(stream)?;
    if !head.starts_with("HTTP/1.1 101") {
        return Err(io::Error::new(io::ErrorKind::ConnectionRefused, head.lines().next().unwrap_or("").to_string()));
    }
    if header(&head, "Sec-WebSocket-Accept") != Some(accept_key(&key).as_str()) {
        return Err(io::Error::new(io::ErrorKind::InvalidData, "bad Sec-WebSocket-Accept"));
    }
    Ok(())
}

/// A binary message as an unmasked frame (what a server sends): header and payload in one
/// buffer, so that one write sends both. Shared between subscribers.
pub fn server_frame(payload: &[u8]) -> Arc<[u8]> {
    let mut out = Vec::with_capacity(payload.len() + 10);
    put_header(&mut out, OP_BINARY, payload.len(), false);
    out.extend_from_slice(payload);
    out.into()
}

/// The offset of the payload in a frame made by [`server_frame`].
pub fn payload_offset(frame: &[u8]) -> usize {
    match frame[1] & 0x7F {
        126 => 4,
        127 => 10,
        _ => 2,
    }
}

fn put_header(out: &mut Vec<u8>, opcode: u8, len: usize, masked: bool) {
    out.push(0x80 | opcode);
    let m = if masked { 0x80 } else { 0 };
    if len < 126 {
        out.push(m | len as u8);
    } else if len <= 0xFFFF {
        out.push(m | 126);
        out.extend_from_slice(&(len as u16).to_be_bytes());
    } else {
        out.push(m | 127);
        out.extend_from_slice(&(len as u64).to_be_bytes());
    }
}

/// A masked frame (what a client sends).
pub fn client_frame(opcode: u8, payload: &[u8], mask: [u8; 4]) -> Vec<u8> {
    let mut out = Vec::with_capacity(payload.len() + 14);
    put_header(&mut out, opcode, payload.len(), true);
    out.extend_from_slice(&mask);
    out.extend(payload.iter().enumerate().map(|(i, b)| b ^ mask[i & 3]));
    out
}

/// A control frame from a server.
pub fn server_control(opcode: u8, payload: &[u8]) -> Vec<u8> {
    let mut out = Vec::with_capacity(payload.len() + 2);
    put_header(&mut out, opcode, payload.len(), false);
    out.extend_from_slice(payload);
    out
}

/// What a read gives.
pub enum Incoming {
    Binary,
    Text,
    Ping,
    Close,
}

/// Reads messages from a stream into a buffer that it keeps, joining fragments.
pub struct MessageReader {
    pub buffer: Vec<u8>,
    control: Vec<u8>,
}

impl Default for MessageReader {
    fn default() -> Self {
        Self::new()
    }
}

impl MessageReader {
    pub fn new() -> Self {
        MessageReader { buffer: Vec::with_capacity(4096), control: Vec::with_capacity(128) }
    }

    /// Reads the next message. For `Binary` and `Text`, the payload is in `buffer`; for `Ping`,
    /// in `control()`.
    pub fn read(&mut self, stream: &mut impl Read) -> io::Result<Incoming> {
        self.buffer.clear();
        let mut message_op = None;
        loop {
            let mut h = [0u8; 2];
            stream.read_exact(&mut h)?;
            let fin = h[0] & 0x80 != 0;
            let op = h[0] & 0x0F;
            let masked = h[1] & 0x80 != 0;
            let mut len = (h[1] & 0x7F) as u64;
            if len == 126 {
                let mut b = [0u8; 2];
                stream.read_exact(&mut b)?;
                len = u16::from_be_bytes(b) as u64;
            } else if len == 127 {
                let mut b = [0u8; 8];
                stream.read_exact(&mut b)?;
                len = u64::from_be_bytes(b);
            }
            if len as usize > MAX_MESSAGE || self.buffer.len() + len as usize > MAX_MESSAGE {
                return Err(io::Error::new(io::ErrorKind::InvalidData, "message too large"));
            }
            let mut mask = [0u8; 4];
            if masked {
                stream.read_exact(&mut mask)?;
            }
            let target = if op >= 0x8 { &mut self.control } else { &mut self.buffer };
            if op >= 0x8 {
                target.clear();
            }
            let start = target.len();
            target.resize(start + len as usize, 0);
            stream.read_exact(&mut target[start..])?;
            if masked {
                for (i, b) in target[start..].iter_mut().enumerate() {
                    *b ^= mask[i & 3];
                }
            }
            match op {
                OP_CLOSE => return Ok(Incoming::Close),
                OP_PING => return Ok(Incoming::Ping),
                OP_PONG => continue,
                OP_CONTINUATION => {}
                _ => message_op = Some(op),
            }
            if fin {
                return Ok(match message_op {
                    Some(OP_TEXT) => Incoming::Text,
                    _ => Incoming::Binary,
                });
            }
        }
    }

    pub fn control(&self) -> &[u8] {
        &self.control
    }
}
