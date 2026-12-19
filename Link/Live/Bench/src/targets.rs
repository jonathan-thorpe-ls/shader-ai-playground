//! The candidates as the bench reaches them, each in what is natural to it (plan D7): the
//! prototype Remote Script `LinkSpike` (JSON lines over TCP), AbletonOSC (OSC over UDP) and
//! ableton-mcp's Remote Script (JSON over TCP).

use serde_json::{json, Value};
use std::io::{BufRead, BufReader, Read, Write};
use std::net::{TcpStream, UdpSocket};
use std::sync::mpsc::{channel, Receiver, RecvTimeoutError};
use std::time::{Duration, Instant};

// Only a guard against a Live that never answers: a call that changes a large set can hold
// Live for many seconds while the Link device holds its observers (M9).
pub const TIMEOUT: Duration = Duration::from_secs(120);

/// Seconds on the bench's own clock.
pub fn now(origin: Instant) -> f64 {
    origin.elapsed().as_secs_f64()
}

// ---------------------------------------------------------------------------- LinkSpike

/// What LinkSpike pushes without being asked: a listener's change, stamped on Live's thread
/// with Live's Python clock.
#[derive(Debug, Clone)]
pub struct SpikeEvent {
    pub path: String,
    pub value: Value,
    /// Live's Python clock, seconds.
    pub t_live: f64,
    /// The bench's clock when it arrived, seconds.
    pub arrived: f64,
}

/// How requests reach a candidate that speaks LinkSpike's JSON: lines over TCP (LinkSpike,
/// candidate A through Node), or OSC over UDP with the JSON as a string (candidate A2, Max's own
/// network objects: requests to 9882 as /req, answers and changes from 9883 as /a2 rep|ev).
enum Transport {
    Tcp(TcpStream),
    Udp(UdpSocket),
}

pub struct Spike {
    transport: Transport,
    replies: Receiver<(Value, f64)>,
    pub events: Receiver<SpikeEvent>,
    next: u64,
    origin: Instant,
    /// Live's Python clock minus the bench's, from the request with the shortest round trip.
    pub offset: Option<(f64, f64)>,
    /// LinkSpike only: requests carried in a system exclusive message through the hub instead
    /// of the socket, which then carries only the answers.
    pub sysex: Option<crate::wake::Waker>,
}

impl Spike {
    pub fn connect(origin: Instant) -> std::io::Result<Spike> {
        Self::connect_tcp(origin, 9880)
    }

    fn deliver(line: &str, t: f64, rtx: &std::sync::mpsc::Sender<(Value, f64)>, etx: &std::sync::mpsc::Sender<SpikeEvent>) {
        let Ok(v) = serde_json::from_str::<Value>(line) else { return };
        if let Some(path) = v.get("event").and_then(|p| p.as_str()) {
            let _ = etx.send(SpikeEvent { path: path.into(), value: v["value"].clone(), t_live: v["t"].as_f64().unwrap_or(0.0), arrived: t });
        } else {
            let _ = rtx.send((v, t));
        }
    }

    /// Candidate A2: OSC over UDP to Max's network objects in the device.
    pub fn connect_udp(origin: Instant) -> std::io::Result<Spike> {
        let recv = UdpSocket::bind("127.0.0.1:9883")?;
        let send = UdpSocket::bind("127.0.0.1:0")?;
        send.connect("127.0.0.1:9882")?;
        let (rtx, replies) = channel();
        let (etx, events) = channel();
        std::thread::spawn(move || {
            let mut buf = [0u8; 65536];
            loop {
                let Ok(n) = recv.recv(&mut buf) else { return };
                let t = now(origin);
                if let Some((_, args)) = osc_parse(&buf[..n]) {
                    if let Some(Osc::S(text)) = args.get(1) {
                        Self::deliver(text, t, &rtx, &etx);
                    }
                }
            }
        });
        Ok(Spike { transport: Transport::Udp(send), replies, events, next: 0, origin, offset: None, sysex: None })
    }

    pub fn connect_tcp(origin: Instant, port: u16) -> std::io::Result<Spike> {
        let stream = TcpStream::connect(("127.0.0.1", port))?;
        stream.set_nodelay(true)?;
        let reader = stream.try_clone()?;
        let (rtx, replies) = channel();
        let (etx, events) = channel();
        std::thread::spawn(move || {
            let mut r = BufReader::new(reader);
            let mut line = String::new();
            loop {
                line.clear();
                if r.read_line(&mut line).unwrap_or(0) == 0 {
                    return;
                }
                let t = now(origin);
                Self::deliver(&line, t, &rtx, &etx);
            }
        });
        Ok(Spike { transport: Transport::Tcp(stream), replies, events, next: 0, origin, offset: None, sysex: None })
    }

    /// Sends a request; returns the reply, when it was sent and when it came, on the bench's
    /// clock.
    pub fn send(&mut self, mut req: Value) -> std::io::Result<u64> {
        self.next += 1;
        req["id"] = json!(self.next);
        if let Some(w) = &self.sysex {
            let mut data = vec![0x7D, 0x4C, 0x4B, b'R'];
            data.extend(serde_json::to_vec(&req).unwrap()); // ASCII: serde_json escapes nothing above 0x7F here
            w.sysex(&data);
            return Ok(self.next);
        }
        match &mut self.transport {
            Transport::Tcp(stream) => {
                let mut b = serde_json::to_vec(&req).unwrap();
                b.push(b'\n');
                stream.write_all(&b)?;
            }
            Transport::Udp(socket) => {
                socket.send(&osc_message("/req", &[Osc::S(req.to_string())]))?;
            }
        }
        Ok(self.next)
    }

    pub fn wait(&mut self, id: u64) -> Result<(Value, f64), String> {
        loop {
            match self.replies.recv_timeout(TIMEOUT) {
                Ok((v, t)) if v["id"].as_u64() == Some(id) => {
                    if let Some(e) = v.get("error") {
                        return Err(e.to_string());
                    }
                    return Ok((v, t));
                }
                Ok(_) => continue,
                Err(RecvTimeoutError::Timeout) => return Err("no reply".into()),
                Err(e) => return Err(e.to_string()),
            }
        }
    }

    /// A request and its reply; keeps the clock offset of the shortest round trip.
    pub fn request(&mut self, req: Value, before_send: impl FnOnce()) -> Result<(Value, f64, f64), String> {
        let sent = now(self.origin);
        let id = self.send(req).map_err(|e| e.to_string())?;
        before_send();
        let (v, got) = self.wait(id)?;
        let rt = got - sent;
        if let Some(start) = v["start"].as_f64() {
            let off = start - (sent + got) / 2.0;
            if self.offset.map_or(true, |(best, _)| rt < best) {
                self.offset = Some((rt, off));
            }
        }
        Ok((v, sent, got))
    }

    /// A time of Live's Python clock on the bench's clock.
    pub fn to_bench(&self, t_live: f64) -> f64 {
        t_live - self.offset.map_or(0.0, |o| o.1)
    }
}

// ---------------------------------------------------------------------------- OSC

fn pad(b: &mut Vec<u8>) {
    b.push(0);
    while b.len() % 4 != 0 {
        b.push(0);
    }
}

#[derive(Debug, Clone, PartialEq)]
pub enum Osc {
    I(i32),
    F(f32),
    S(String),
}

pub fn osc_message(addr: &str, args: &[Osc]) -> Vec<u8> {
    let mut b = addr.as_bytes().to_vec();
    pad(&mut b);
    let mut tags = String::from(",");
    for a in args {
        tags.push(match a {
            Osc::I(_) => 'i',
            Osc::F(_) => 'f',
            Osc::S(_) => 's',
        });
    }
    b.extend_from_slice(tags.as_bytes());
    pad(&mut b);
    for a in args {
        match a {
            Osc::I(v) => b.extend_from_slice(&v.to_be_bytes()),
            Osc::F(v) => b.extend_from_slice(&v.to_be_bytes()),
            Osc::S(s) => {
                b.extend_from_slice(s.as_bytes());
                pad(&mut b);
            }
        }
    }
    b
}

pub fn osc_parse(d: &[u8]) -> Option<(String, Vec<Osc>)> {
    let end = d.iter().position(|&c| c == 0)?;
    let addr = String::from_utf8_lossy(&d[..end]).to_string();
    let mut p = (end / 4 + 1) * 4;
    let tend = p + d[p..].iter().position(|&c| c == 0)?;
    let tags = String::from_utf8_lossy(&d[p + 1..tend]).to_string();
    p = (tend / 4 + 1) * 4;
    let mut out = Vec::new();
    for t in tags.chars() {
        match t {
            'i' => {
                out.push(Osc::I(i32::from_be_bytes(d.get(p..p + 4)?.try_into().ok()?)));
                p += 4;
            }
            'f' => {
                out.push(Osc::F(f32::from_be_bytes(d.get(p..p + 4)?.try_into().ok()?)));
                p += 4;
            }
            's' => {
                let e = p + d[p..].iter().position(|&c| c == 0)?;
                out.push(Osc::S(String::from_utf8_lossy(&d[p..e]).to_string()));
                p = (e / 4 + 1) * 4;
            }
            // True, false and nil carry no bytes.
            'T' => out.push(Osc::I(1)),
            'F' => out.push(Osc::I(0)),
            'N' => out.push(Osc::S(String::new())),
            'd' => {
                out.push(Osc::F(f64::from_be_bytes(d.get(p..p + 8)?.try_into().ok()?) as f32));
                p += 8;
            }
            'h' => {
                out.push(Osc::I(i64::from_be_bytes(d.get(p..p + 8)?.try_into().ok()?) as i32));
                p += 8;
            }
            _ => return None,
        }
    }
    Some((addr, out))
}

pub struct AbletonOsc {
    send: UdpSocket,
    pub incoming: Receiver<(String, Vec<Osc>, f64)>,
}

impl AbletonOsc {
    pub fn connect(origin: Instant) -> std::io::Result<AbletonOsc> {
        let recv = UdpSocket::bind("127.0.0.1:11001")?;
        let send = UdpSocket::bind("127.0.0.1:0")?;
        send.connect("127.0.0.1:11000")?;
        let (tx, incoming) = channel();
        std::thread::spawn(move || {
            let mut buf = [0u8; 65536];
            loop {
                let Ok(n) = recv.recv(&mut buf) else { return };
                let t = now(origin);
                if let Some((a, v)) = osc_parse(&buf[..n]) {
                    let _ = tx.send((a, v, t));
                }
            }
        });
        Ok(AbletonOsc { send, incoming })
    }

    pub fn send(&self, addr: &str, args: &[Osc]) -> std::io::Result<()> {
        self.send.send(&osc_message(addr, args)).map(|_| ())
    }

    /// Waits for a message at this address.
    pub fn wait(&self, addr: &str) -> Result<(Vec<Osc>, f64), String> {
        let deadline = Instant::now() + TIMEOUT;
        loop {
            let left = deadline.saturating_duration_since(Instant::now());
            match self.incoming.recv_timeout(left) {
                Ok((a, v, t)) if a == addr => return Ok((v, t)),
                Ok(_) => continue,
                Err(_) => return Err(format!("no reply at {addr}")),
            }
        }
    }
}

// ---------------------------------------------------------------------------- ableton-mcp

pub struct AbletonMcp {
    stream: TcpStream,
}

impl AbletonMcp {
    pub fn connect() -> std::io::Result<AbletonMcp> {
        let stream = TcpStream::connect("127.0.0.1:9877")?;
        stream.set_nodelay(true)?;
        stream.set_read_timeout(Some(TIMEOUT))?;
        Ok(AbletonMcp { stream })
    }

    /// One command and its whole reply (the script answers one JSON object per command).
    pub fn command(&mut self, kind: &str, params: Value) -> Result<Value, String> {
        let b = serde_json::to_vec(&json!({"type": kind, "params": params})).unwrap();
        self.stream.write_all(&b).map_err(|e| e.to_string())?;
        let mut buf = Vec::new();
        let mut chunk = [0u8; 65536];
        loop {
            let n = self.stream.read(&mut chunk).map_err(|e| e.to_string())?;
            if n == 0 {
                return Err("closed".into());
            }
            buf.extend_from_slice(&chunk[..n]);
            if let Ok(v) = serde_json::from_slice::<Value>(&buf) {
                if v["status"] == "error" {
                    return Err(v["message"].to_string());
                }
                return Ok(v["result"].clone());
            }
        }
    }
}
