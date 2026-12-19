//! A peer of the hub written in Rust: the mock of Live uses it, and so do the tests, as
//! scripted peers. It connects, says hello, reads on a thread of its own and hands frames over
//! a channel; it keeps an estimate of the hub clock from pings (Protocol §7).

use crate::ws;
use crossbeam_channel::{unbounded, Receiver, RecvTimeoutError};
use link_protocol::*;
use std::collections::HashMap;
use std::io::{self, Write};
use std::net::{Shutdown, TcpStream, ToSocketAddrs};
use std::sync::atomic::{AtomicI64, Ordering};
use std::sync::{Arc, Mutex};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

pub struct Peer {
    stream: Mutex<TcpStream>,
    frames: Receiver<Frame>,
    reader: Option<JoinHandle<()>>,
    pub welcome: Welcome,
    sequences: Mutex<HashMap<u16, u32>>,
    start: Instant,
    /// Hub clock minus the peer's own, from the best pong so far.
    offset: Arc<AtomicI64>,
    best_round_trip: Arc<AtomicI64>,
    mask: Mutex<u32>,
}

impl Peer {
    /// Connects to `host:port`, says hello and waits for the welcome. A refuse is an error.
    pub fn connect(address: &str, hello: Hello, timeout: Duration) -> io::Result<Peer> {
        let addr = address.to_socket_addrs()?.next().ok_or_else(|| io::Error::new(io::ErrorKind::NotFound, "no address"))?;
        let mut stream = TcpStream::connect_timeout(&addr, timeout)?;
        stream.set_nodelay(true)?;
        stream.set_read_timeout(Some(timeout))?;
        ws::connect(&mut stream, address, WEBSOCKET_PATH, SUBPROTOCOL)?;
        let start = Instant::now();
        let peer_writer = stream.try_clone()?;
        let mut mask = 0x9E37_79B9u32;
        let hello_bytes = Frame::connection(Body::Hello(hello)).to_bytes();
        let mut s2 = stream.try_clone()?;
        s2.write_all(&ws::client_frame(ws::OP_BINARY, &hello_bytes, next_mask(&mut mask)))?;
        let mut reader = ws::MessageReader::new();
        let welcome = loop {
            match reader.read(&mut stream)? {
                ws::Incoming::Binary => match Frame::decode(&reader.buffer) {
                    Ok(Frame { body: Body::Welcome(w), .. }) => break w,
                    Ok(Frame { body: Body::Refuse(r), .. }) => return Err(io::Error::new(io::ErrorKind::ConnectionRefused, format!("refused ({}): {}", r.reason, r.text))),
                    _ => continue,
                },
                ws::Incoming::Close => return Err(io::Error::new(io::ErrorKind::ConnectionAborted, "closed before welcome")),
                _ => continue,
            }
        };
        stream.set_read_timeout(None)?;
        let (tx, rx) = unbounded();
        let offset = Arc::new(AtomicI64::new(welcome.hub_time));
        let best = Arc::new(AtomicI64::new(i64::MAX));
        let (o2, b2) = (offset.clone(), best.clone());
        let reader_thread = thread::Builder::new().name("link-peer-read".into()).spawn(move || {
            let mut reader = reader;
            loop {
                match reader.read(&mut stream) {
                    Ok(ws::Incoming::Binary) => {
                        let Ok(frame) = Frame::decode(&reader.buffer) else { continue };
                        if let Body::Pong { peer_time, hub_time } = frame.body {
                            let now = start.elapsed().as_micros() as i64;
                            let rt = now - peer_time;
                            if rt <= b2.load(Ordering::Relaxed).saturating_add(200) {
                                b2.store(rt.min(b2.load(Ordering::Relaxed)), Ordering::Relaxed);
                                o2.store(hub_time - (peer_time + rt / 2), Ordering::Relaxed);
                            }
                        }
                        if tx.send(frame).is_err() {
                            break;
                        }
                    }
                    Ok(ws::Incoming::Close) | Err(_) => break,
                    Ok(_) => {}
                }
            }
        })?;
        let peer = Peer {
            stream: Mutex::new(peer_writer),
            frames: rx,
            reader: Some(reader_thread),
            welcome,
            sequences: Mutex::new(HashMap::new()),
            start,
            offset,
            best_round_trip: best,
            mask: Mutex::new(mask),
        };
        // The welcome's clock is a first estimate (as if no time had passed).
        peer.offset.store(peer.welcome.hub_time - peer.own_now(), Ordering::Relaxed);
        Ok(peer)
    }

    fn own_now(&self) -> i64 {
        self.start.elapsed().as_micros() as i64
    }

    /// The hub clock now, as this peer estimates it.
    pub fn hub_now(&self) -> i64 {
        self.own_now() + self.offset.load(Ordering::Relaxed)
    }

    /// The shortest round trip seen, in microseconds.
    pub fn best_round_trip(&self) -> Option<i64> {
        let v = self.best_round_trip.load(Ordering::Relaxed);
        (v != i64::MAX).then_some(v)
    }

    /// Sends a frame as it is.
    pub fn send(&self, frame: &Frame) -> io::Result<()> {
        let mask = next_mask(&mut self.mask.lock().unwrap());
        let bytes = ws::client_frame(ws::OP_BINARY, &frame.to_bytes(), mask);
        self.stream.lock().unwrap().write_all(&bytes)
    }

    /// Sends a frame about the connection.
    pub fn send_connection(&self, body: Body) -> io::Result<()> {
        self.send(&Frame::connection(body))
    }

    /// Sends a frame on a feed, with the next sequence number of that feed.
    pub fn send_on(&self, feed: u16, body: Body) -> io::Result<()> {
        let seq = {
            let mut seqs = self.sequences.lock().unwrap();
            let s = seqs.entry(feed).or_insert(0);
            let v = *s;
            *s = s.wrapping_add(1);
            v
        };
        self.send(&Frame::on_feed(feed, seq, body))
    }

    /// Sends a ping stamped with the peer's own clock.
    pub fn ping(&self) -> io::Result<()> {
        self.send_connection(Body::Ping { peer_time: self.own_now() })
    }

    /// Pings `n` times, a few milliseconds apart, and waits for the pongs, to learn the hub clock.
    pub fn synchronise(&self, n: usize) {
        for _ in 0..n {
            let _ = self.ping();
            thread::sleep(Duration::from_millis(3));
        }
        thread::sleep(Duration::from_millis(20));
    }

    pub fn recv(&self, timeout: Duration) -> Option<Frame> {
        match self.frames.recv_timeout(timeout) {
            Ok(f) => Some(f),
            Err(RecvTimeoutError::Timeout) | Err(RecvTimeoutError::Disconnected) => None,
        }
    }

    pub fn try_recv(&self) -> Option<Frame> {
        self.frames.try_recv().ok()
    }

    /// Waits for the first frame that `f` accepts, dropping the others; None after `timeout`.
    pub fn wait_for<T>(&self, timeout: Duration, mut f: impl FnMut(&Frame) -> Option<T>) -> Option<T> {
        let until = Instant::now() + timeout;
        loop {
            let left = until.checked_duration_since(Instant::now())?;
            let frame = self.recv(left)?;
            if let Some(t) = f(&frame) {
                return Some(t);
            }
        }
    }

    /// True while the reading thread runs (the connection is open).
    pub fn is_connected(&self) -> bool {
        self.reader.as_ref().map(|r| !r.is_finished()).unwrap_or(false)
    }

    /// Says goodbye and closes.
    pub fn close(mut self) {
        self.close_inner();
    }

    fn close_inner(&mut self) {
        let _ = self.send_connection(Body::Goodbye(Reason { reason: goodbye_reason::CLOSING, text: String::new() }));
        let _ = self.stream.lock().unwrap().shutdown(Shutdown::Both);
        if let Some(r) = self.reader.take() {
            let _ = r.join();
        }
    }
}

impl Drop for Peer {
    fn drop(&mut self) {
        if self.reader.is_some() {
            self.close_inner();
        }
    }
}

fn next_mask(state: &mut u32) -> [u8; 4] {
    *state ^= *state << 13;
    *state ^= *state >> 17;
    *state ^= *state << 5;
    state.to_le_bytes()
}

/// A hello for a peer of this crate.
pub fn hello(role: u8, name: &str, application: &str) -> Hello {
    Hello { major: MAJOR, minor: MINOR, role, name: name.into(), application: application.into(), peer_kind: Some(peer_kind::TOOL) }
}
