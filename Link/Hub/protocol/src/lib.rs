//! The Link protocol, as `Link/Specs/Protocol.md` specifies it (version 0.2).
//!
//! This crate encodes and decodes frames and does nothing else: no input, no output, no
//! thread. The hub and the mock share it, and its tests read the fixtures of
//! `Link/Specs/Fixtures`.

pub mod channel;
pub mod frame;
pub mod pattern;
pub mod time;
pub mod ump;
mod wire;

pub use frame::*;

/// The protocol's major version (Protocol §5).
pub const MAJOR: u16 = 0;
/// The protocol's minor version (Protocol §5).
pub const MINOR: u16 = 4;
/// The protocol's name at the head of hello (Protocol §6).
pub const MAGIC: [u8; 4] = *b"SNLK";
/// The WebSocket request path (Protocol §2).
pub const WEBSOCKET_PATH: &str = "/link";
/// The WebSocket subprotocol (Protocol §2).
pub const SUBPROTOCOL: &str = "sonosthesia-link";
/// The hub's default port (Protocol §2).
pub const DEFAULT_PORT: u16 = 47400;
/// The DNS-SD service type (Protocol §13).
pub const SERVICE_TYPE: &str = "_sonosthesia._tcp.local.";
/// The size of a frame's header (Protocol §3).
pub const HEADER_SIZE: usize = 8;
