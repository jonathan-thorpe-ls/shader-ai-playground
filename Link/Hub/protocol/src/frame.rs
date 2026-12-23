//! Frames: the header and the body of each kind (Protocol §3 to §12).

use crate::channel::{self, ChannelDescription, Demand, Streams};
use crate::wire::*;
use crate::{HEADER_SIZE, MAGIC};

/// The numbers of the kinds (Protocol §4).
pub mod kind {
    pub const HELLO: u8 = 0x01;
    pub const WELCOME: u8 = 0x02;
    pub const REFUSE: u8 = 0x03;
    pub const GOODBYE: u8 = 0x04;
    pub const DESCRIBE: u8 = 0x05;
    pub const PING: u8 = 0x10;
    pub const PONG: u8 = 0x11;
    pub const CLIENT_STATISTICS: u8 = 0x12;
    pub const FEED_LIST: u8 = 0x20;
    pub const DECLARE: u8 = 0x21;
    pub const SUBSCRIBE: u8 = 0x22;
    pub const UNSUBSCRIBE: u8 = 0x23;
    pub const FEED_SWITCHED: u8 = 0x24;
    pub const WITHDRAW: u8 = 0x25;
    pub const EVENTS: u8 = 0x30;
    pub const TIME: u8 = 0x40;
    pub const SNAPSHOT: u8 = 0x50;
    pub const CHANGES: u8 = 0x51;
    pub const SNAPSHOT_REQUEST: u8 = 0x52;
    pub const COMMAND: u8 = 0x60;
    pub const COMMAND_RESULT: u8 = 0x61;
    pub const STREAMS: u8 = 0x70;
    pub const DEMAND: u8 = 0x71;
}

/// Roles of a peer in hello (Protocol §6).
pub mod role {
    pub const CLIENT: u8 = 0x01;
    pub const SOURCE: u8 = 0x02;
}

/// Kinds of feed (Protocol §8).
#[derive(Copy, Clone, Debug, PartialEq, Eq, Hash)]
pub enum FeedKind {
    Events = 1,
    Time = 2,
    State = 3,
    /// Since 0.2 (Protocol §16).
    Channel = 4,
}

impl FeedKind {
    pub fn from_u8(v: u8) -> Option<FeedKind> {
        match v {
            1 => Some(FeedKind::Events),
            2 => Some(FeedKind::Time),
            3 => Some(FeedKind::State),
            4 => Some(FeedKind::Channel),
            _ => None,
        }
    }
}

/// Feed flags (Protocol §8).
pub mod feed_flags {
    pub const ON: u8 = 0x01;
    pub const COMMANDS_ON: u8 = 0x02;
    pub const REMOVED: u8 = 0x04;
    pub const SUBSCRIBED: u8 = 0x08;
    pub const YOURS: u8 = 0x10;
    pub const WRITABLE: u8 = 0x20;
    pub const TAKES_COMMANDS: u8 = 0x40;
}

/// A peer's kind in hello (Protocol §6, since 0.2).
pub mod peer_kind {
    pub const OTHER: u8 = 0;
    pub const ENGINE: u8 = 1;
    pub const WORKSTATION: u8 = 2;
    pub const TOOL: u8 = 3;

    pub fn name(k: u8) -> &'static str {
        match k {
            ENGINE => "engine",
            WORKSTATION => "workstation",
            TOOL => "tool",
            _ => "other",
        }
    }
}

/// Refuse reasons (Protocol §6).
pub mod refuse_reason {
    pub const VERSION: u16 = 1;
    pub const NOT_HELLO: u16 = 2;
    pub const FULL: u16 = 3;
    pub const MALFORMED: u16 = 4;
}

/// Goodbye reasons (Protocol §6).
pub mod goodbye_reason {
    pub const CLOSING: u16 = 0;
    pub const HUB_STOPPING: u16 = 1;
    pub const MALFORMED: u16 = 2;
    pub const TOO_SLOW: u16 = 3;
}

/// Segment flags (Protocol §10).
pub mod segment_flags {
    pub const PLAYING: u8 = 0x01;
    pub const JUMP: u8 = 0x02;
}

/// Command result statuses and reasons (Protocol §12).
pub mod command_status {
    pub const DONE: u8 = 0;
    pub const REFUSED: u8 = 1;
    pub const REPLACED: u8 = 2;
}
pub mod command_reason {
    pub const NONE: u8 = 0;
    pub const COMMANDS_OFF: u8 = 1;
    pub const NO_PUBLISHER: u8 = 2;
    pub const NO_SUCH_NODE: u8 = 3;
    pub const NOT_IN_PART: u8 = 4;
    pub const NO_SUCH_ACTION: u8 = 5;
    pub const BAD_VALUE: u8 = 6;
    pub const READ_ONLY: u8 = 7;
    pub const OTHER: u8 = 8;
}

#[derive(Copy, Clone, Debug, PartialEq, Eq)]
pub enum DecodeError {
    /// Fewer bytes than the fields need.
    Truncated,
    /// Text that is not UTF-8.
    BadText,
    /// A field holds a value the specification does not allow.
    BadValue,
    /// Hello does not start with `SNLK`.
    BadMagic,
}

impl std::fmt::Display for DecodeError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "{self:?}")
    }
}

impl std::error::Error for DecodeError {}

/// A frame's header (Protocol §3).
#[derive(Copy, Clone, Debug, PartialEq, Eq, Default)]
pub struct Header {
    pub kind: u8,
    pub flags: u8,
    pub feed: u16,
    pub sequence: u32,
}

impl Header {
    pub fn read(bytes: &[u8]) -> Result<Header, DecodeError> {
        if bytes.len() < HEADER_SIZE {
            return Err(DecodeError::Truncated);
        }
        Ok(Header {
            kind: bytes[0],
            flags: bytes[1],
            feed: u16::from_le_bytes([bytes[2], bytes[3]]),
            sequence: u32::from_le_bytes([bytes[4], bytes[5], bytes[6], bytes[7]]),
        })
    }

    pub fn write(&self, out: &mut Vec<u8>) {
        out.push(self.kind);
        out.push(self.flags);
        put_u16(out, self.feed);
        put_u32(out, self.sequence);
    }

    /// Writes the header over the first eight bytes of a frame already encoded.
    pub fn patch(&self, frame: &mut [u8]) {
        frame[0] = self.kind;
        frame[1] = self.flags;
        frame[2..4].copy_from_slice(&self.feed.to_le_bytes());
        frame[4..8].copy_from_slice(&self.sequence.to_le_bytes());
    }
}

#[derive(Clone, Debug, PartialEq)]
pub struct Hello {
    pub major: u16,
    pub minor: u16,
    pub role: u8,
    pub name: String,
    pub application: String,
    /// The peer's kind (since 0.2); None when the hello ends before it, which reads as other.
    pub peer_kind: Option<u8>,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Welcome {
    pub major: u16,
    pub minor: u16,
    pub hub_id: u64,
    pub peer_id: u32,
    pub hub_time: i64,
    pub hub_name: String,
}

/// Refuse and goodbye: a reason and a text.
#[derive(Clone, Debug, PartialEq)]
pub struct Reason {
    pub reason: u16,
    pub text: String,
}

#[derive(Copy, Clone, Debug, PartialEq, Eq, Default)]
pub struct Measure {
    pub count: u32,
    pub median: i32,
    pub p99: i32,
    pub worst: i32,
}

#[derive(Clone, Debug, PartialEq, Default)]
pub struct ClientStatistics {
    pub offset: i64,
    pub gaps: u32,
    pub round_trip: Measure,
    pub arrival: Measure,
    pub application: Measure,
}

#[derive(Clone, Debug, PartialEq)]
pub struct FeedEntry {
    pub id: u16,
    pub kind: u8,
    pub flags: u8,
    pub publisher: u32,
    pub name: String,
}

#[derive(Clone, Debug, PartialEq)]
pub struct FeedList {
    /// 0 complete, 1 changes.
    pub mode: u8,
    pub entries: Vec<FeedEntry>,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Declare {
    pub kind: u8,
    pub flags: u8,
    pub name: String,
    /// For a channel feed (since 0.2): its description.
    pub channel: Option<ChannelDescription>,
}

impl Declare {
    /// A declare of a feed of kind 1 to 3.
    pub fn feed(kind: u8, flags: u8, name: &str) -> Declare {
        Declare { kind, flags, name: name.into(), channel: None }
    }
}

#[derive(Clone, Debug, PartialEq)]
pub struct Subscribe {
    pub pattern: String,
    pub paths: Vec<String>,
}

/// One record of an events frame: an offset and one UMP message of 1 to 4 words.
#[derive(Copy, Clone, Debug, PartialEq, Eq, Default)]
pub struct EventRecord {
    pub offset: u32,
    pub words: [u32; 4],
    pub len: u8,
}

impl EventRecord {
    pub fn new(offset: u32, words: &[u32]) -> EventRecord {
        let mut w = [0u32; 4];
        w[..words.len()].copy_from_slice(words);
        EventRecord { offset, words: w, len: words.len() as u8 }
    }

    pub fn words(&self) -> &[u32] {
        &self.words[..self.len as usize]
    }
}

#[derive(Clone, Debug, PartialEq)]
pub struct Events {
    pub base_time: i64,
    pub records: Vec<EventRecord>,
}

/// A segment of musical time (Protocol §10).
#[derive(Copy, Clone, Debug, PartialEq, Default)]
pub struct Segment {
    pub time: i64,
    pub beat: f64,
    pub tempo: f64,
    pub bar_origin: f64,
    pub numerator: u8,
    pub denominator: u8,
    pub flags: u8,
}

/// A value of a state node (Protocol §11).
#[derive(Clone, Debug, PartialEq)]
pub enum Value {
    Nothing,
    Bool(bool),
    Int(i64),
    Float(f64),
    Text(String),
    Colour([u8; 4]),
    Floats(Vec<f32>),
}

/// A record of a snapshot or a changes frame (Protocol §11).
#[derive(Clone, Debug, PartialEq)]
pub enum Record {
    Declare { id: u32, parent: u32, name: String },
    Set { id: u32, value: Value },
    Remove { id: u32 },
    Actions { id: u32, actions: Vec<String> },
}

impl Record {
    pub fn id(&self) -> u32 {
        match self {
            Record::Declare { id, .. } | Record::Set { id, .. } | Record::Remove { id } | Record::Actions { id, .. } => *id,
        }
    }
}

#[derive(Clone, Debug, PartialEq)]
pub enum CommandOp {
    Set(Value),
    Call { action: String, arguments: Vec<Value> },
}

#[derive(Clone, Debug, PartialEq)]
pub struct Command {
    pub number: u32,
    pub node: u32,
    pub op: CommandOp,
}

#[derive(Clone, Debug, PartialEq)]
pub struct CommandResult {
    pub number: u32,
    pub status: u8,
    pub reason: u8,
    pub text: String,
    /// What the action gives, since 0.4: left out when it gives nothing (Protocol §12).
    pub value: Option<Value>,
}

/// The body of a frame, by kind.
#[derive(Clone, Debug, PartialEq)]
pub enum Body {
    Hello(Hello),
    Welcome(Welcome),
    Refuse(Reason),
    Goodbye(Reason),
    /// Since 0.2: what a peer says of itself, as pairs.
    Describe(Vec<(String, String)>),
    Ping { peer_time: i64 },
    Pong { peer_time: i64, hub_time: i64 },
    ClientStatistics(ClientStatistics),
    FeedList(FeedList),
    Declare(Declare),
    Subscribe(Subscribe),
    Unsubscribe { pattern: String },
    FeedSwitched { flags: u8 },
    /// Since 0.2.
    Withdraw,
    Events(Events),
    Time(Vec<Segment>),
    Snapshot { revision: u64, records: Vec<Record> },
    Changes { revision: u64, records: Vec<Record> },
    SnapshotRequest,
    Command(Command),
    CommandResult(CommandResult),
    /// Since 0.2.
    Streams(Streams),
    /// Since 0.2.
    Demand(Demand),
    /// A kind this implementation does not know: skipped (Protocol §5).
    Unknown(Vec<u8>),
}

impl Body {
    pub fn kind(&self, unknown_kind: u8) -> u8 {
        match self {
            Body::Hello(_) => kind::HELLO,
            Body::Welcome(_) => kind::WELCOME,
            Body::Refuse(_) => kind::REFUSE,
            Body::Goodbye(_) => kind::GOODBYE,
            Body::Describe(_) => kind::DESCRIBE,
            Body::Ping { .. } => kind::PING,
            Body::Pong { .. } => kind::PONG,
            Body::ClientStatistics(_) => kind::CLIENT_STATISTICS,
            Body::FeedList(_) => kind::FEED_LIST,
            Body::Declare(_) => kind::DECLARE,
            Body::Subscribe(_) => kind::SUBSCRIBE,
            Body::Unsubscribe { .. } => kind::UNSUBSCRIBE,
            Body::FeedSwitched { .. } => kind::FEED_SWITCHED,
            Body::Withdraw => kind::WITHDRAW,
            Body::Events(_) => kind::EVENTS,
            Body::Time(_) => kind::TIME,
            Body::Snapshot { .. } => kind::SNAPSHOT,
            Body::Changes { .. } => kind::CHANGES,
            Body::SnapshotRequest => kind::SNAPSHOT_REQUEST,
            Body::Command(_) => kind::COMMAND,
            Body::CommandResult(_) => kind::COMMAND_RESULT,
            Body::Streams(_) => kind::STREAMS,
            Body::Demand(_) => kind::DEMAND,
            Body::Unknown(_) => unknown_kind,
        }
    }
}

/// A frame: a header and a body.
#[derive(Clone, Debug, PartialEq)]
pub struct Frame {
    pub flags: u8,
    pub feed: u16,
    pub sequence: u32,
    pub body: Body,
    /// The kind of an unknown body; ignored otherwise.
    pub unknown_kind: u8,
}

impl Frame {
    /// A frame about the connection: feed 0, sequence 0.
    pub fn connection(body: Body) -> Frame {
        Frame { flags: 0, feed: 0, sequence: 0, body, unknown_kind: 0 }
    }

    /// A frame of a feed.
    pub fn on_feed(feed: u16, sequence: u32, body: Body) -> Frame {
        Frame { flags: 0, feed, sequence, body, unknown_kind: 0 }
    }

    pub fn kind(&self) -> u8 {
        self.body.kind(self.unknown_kind)
    }

    pub fn header(&self) -> Header {
        Header { kind: self.kind(), flags: self.flags, feed: self.feed, sequence: self.sequence }
    }

    /// Encodes the frame into a new vector.
    pub fn to_bytes(&self) -> Vec<u8> {
        let mut out = Vec::with_capacity(64);
        self.encode(&mut out);
        out
    }

    /// Appends the frame's bytes to `out`.
    pub fn encode(&self, out: &mut Vec<u8>) {
        self.header().write(out);
        encode_body(&self.body, out);
    }

    /// Decodes a frame. A kind it does not know gives `Body::Unknown`; bytes after the
    /// fields it knows are ignored (Protocol §5).
    pub fn decode(bytes: &[u8]) -> Result<Frame, DecodeError> {
        let header = Header::read(bytes)?;
        let body = decode_body(header.kind, &bytes[HEADER_SIZE..])?;
        Ok(Frame { flags: header.flags, feed: header.feed, sequence: header.sequence, body, unknown_kind: header.kind })
    }
}

// ---------------------------------------------------------------------------- values and records

pub fn encode_value(v: &Value, out: &mut Vec<u8>) {
    match v {
        Value::Nothing => out.push(0),
        Value::Bool(b) => {
            out.push(1);
            out.push(*b as u8);
        }
        Value::Int(i) => {
            out.push(2);
            put_i64(out, *i);
        }
        Value::Float(f) => {
            out.push(3);
            put_f64(out, *f);
        }
        Value::Text(s) => {
            out.push(4);
            put_str16(out, s);
        }
        Value::Colour(c) => {
            out.push(5);
            out.extend_from_slice(c);
        }
        Value::Floats(fs) => {
            out.push(6);
            let n = fs.len().min(65535);
            put_u16(out, n as u16);
            for f in &fs[..n] {
                put_f32(out, *f);
            }
        }
    }
}

fn decode_value(r: &mut Reader) -> Result<Value, DecodeError> {
    Ok(match r.u8()? {
        0 => Value::Nothing,
        1 => Value::Bool(r.u8()? != 0),
        2 => Value::Int(r.i64()?),
        3 => Value::Float(r.f64()?),
        4 => Value::Text(r.str16()?),
        5 => {
            let b = r.take(4)?;
            Value::Colour([b[0], b[1], b[2], b[3]])
        }
        6 => {
            let n = r.u16()? as usize;
            let mut v = Vec::with_capacity(n);
            for _ in 0..n {
                v.push(r.f32()?);
            }
            Value::Floats(v)
        }
        _ => return Err(DecodeError::BadValue),
    })
}

pub fn encode_record(rec: &Record, out: &mut Vec<u8>) {
    match rec {
        Record::Declare { id, parent, name } => {
            out.push(1);
            put_u32(out, *id);
            put_u32(out, *parent);
            put_str8(out, name);
        }
        Record::Set { id, value } => {
            out.push(2);
            put_u32(out, *id);
            encode_value(value, out);
        }
        Record::Remove { id } => {
            out.push(3);
            put_u32(out, *id);
        }
        Record::Actions { id, actions } => {
            out.push(4);
            put_u32(out, *id);
            let n = actions.len().min(255);
            out.push(n as u8);
            for a in &actions[..n] {
                put_str8(out, a);
            }
        }
    }
}

fn decode_records(r: &mut Reader) -> Result<Vec<Record>, DecodeError> {
    let mut records = Vec::new();
    while r.remaining() > 0 {
        let tag = r.u8()?;
        let id = r.u32()?;
        records.push(match tag {
            1 => Record::Declare { id, parent: r.u32()?, name: r.str8()? },
            2 => Record::Set { id, value: decode_value(r)? },
            3 => Record::Remove { id },
            4 => {
                let n = r.u8()?;
                let mut actions = Vec::with_capacity(n as usize);
                for _ in 0..n {
                    actions.push(r.str8()?);
                }
                Record::Actions { id, actions }
            }
            _ => return Err(DecodeError::BadValue),
        });
    }
    Ok(records)
}

fn put_measure(out: &mut Vec<u8>, m: &Measure) {
    put_u32(out, m.count);
    put_i32(out, m.median);
    put_i32(out, m.p99);
    put_i32(out, m.worst);
}

fn read_measure(r: &mut Reader) -> Result<Measure, DecodeError> {
    Ok(Measure { count: r.u32()?, median: r.i32()?, p99: r.i32()?, worst: r.i32()? })
}

/// Writes one events record. `words` must be the message's full length.
pub fn encode_event_record(rec: &EventRecord, out: &mut Vec<u8>) {
    put_u32(out, rec.offset);
    for w in rec.words() {
        put_u32(out, *w);
    }
}

/// Reads the records of an events body after its base time, without allocating:
/// calls `f` for each record, in order.
pub fn read_event_records(body_after_base: &[u8], mut f: impl FnMut(EventRecord)) -> Result<(), DecodeError> {
    let mut at = 0;
    while at < body_after_base.len() {
        if body_after_base.len() - at < 8 {
            return Err(DecodeError::Truncated);
        }
        let offset = u32::from_le_bytes(body_after_base[at..at + 4].try_into().unwrap());
        let w0 = u32::from_le_bytes(body_after_base[at + 4..at + 8].try_into().unwrap());
        let n = crate::ump::word_count(w0);
        if body_after_base.len() - at < 4 + 4 * n {
            return Err(DecodeError::Truncated);
        }
        let mut words = [0u32; 4];
        for (i, w) in words.iter_mut().enumerate().take(n) {
            let p = at + 4 + 4 * i;
            *w = u32::from_le_bytes(body_after_base[p..p + 4].try_into().unwrap());
        }
        f(EventRecord { offset, words, len: n as u8 });
        at += 4 + 4 * n;
    }
    Ok(())
}

fn encode_body(body: &Body, out: &mut Vec<u8>) {
    match body {
        Body::Hello(h) => {
            out.extend_from_slice(&MAGIC);
            put_u16(out, h.major);
            put_u16(out, h.minor);
            out.push(h.role);
            put_str8(out, &h.name);
            put_str8(out, &h.application);
            if let Some(k) = h.peer_kind {
                out.push(k);
            }
        }
        Body::Welcome(w) => {
            put_u16(out, w.major);
            put_u16(out, w.minor);
            put_u64(out, w.hub_id);
            put_u32(out, w.peer_id);
            put_i64(out, w.hub_time);
            put_str8(out, &w.hub_name);
        }
        Body::Refuse(r) | Body::Goodbye(r) => {
            put_u16(out, r.reason);
            put_str16(out, &r.text);
        }
        Body::Describe(pairs) => {
            let n = pairs.len().min(255);
            out.push(n as u8);
            for (k, v) in &pairs[..n] {
                put_str8(out, k);
                put_str16(out, v);
            }
        }
        Body::Ping { peer_time } => put_i64(out, *peer_time),
        Body::Pong { peer_time, hub_time } => {
            put_i64(out, *peer_time);
            put_i64(out, *hub_time);
        }
        Body::ClientStatistics(s) => {
            put_i64(out, s.offset);
            put_u32(out, s.gaps);
            put_measure(out, &s.round_trip);
            put_measure(out, &s.arrival);
            put_measure(out, &s.application);
        }
        Body::FeedList(l) => {
            out.push(l.mode);
            put_u16(out, l.entries.len() as u16);
            for e in &l.entries {
                put_u16(out, e.id);
                out.push(e.kind);
                out.push(e.flags);
                put_u32(out, e.publisher);
                put_str8(out, &e.name);
            }
        }
        Body::Declare(d) => {
            out.push(d.kind);
            out.push(d.flags);
            put_str8(out, &d.name);
            if let Some(c) = &d.channel {
                c.encode(out);
            }
        }
        Body::Subscribe(s) => {
            put_str8(out, &s.pattern);
            let n = s.paths.len().min(255);
            out.push(n as u8);
            for p in &s.paths[..n] {
                put_str8(out, p);
            }
        }
        Body::Unsubscribe { pattern } => put_str8(out, pattern),
        Body::FeedSwitched { flags } => out.push(*flags),
        Body::Withdraw => {}
        Body::Streams(st) => channel::encode_streams(st, out),
        Body::Demand(d) => {
            out.push(d.wanted as u8);
            out.push(d.rate);
            let n = d.mask.len().min(255);
            out.push(n as u8);
            out.extend_from_slice(&d.mask[..n]);
        }
        Body::Events(e) => {
            put_i64(out, e.base_time);
            for r in &e.records {
                encode_event_record(r, out);
            }
        }
        Body::Time(segments) => {
            let n = segments.len().min(255);
            out.push(n as u8);
            for s in &segments[..n] {
                put_i64(out, s.time);
                put_f64(out, s.beat);
                put_f64(out, s.tempo);
                put_f64(out, s.bar_origin);
                out.push(s.numerator);
                out.push(s.denominator);
                out.push(s.flags);
                out.push(0);
            }
        }
        Body::Snapshot { revision, records } | Body::Changes { revision, records } => {
            put_u64(out, *revision);
            for r in records {
                encode_record(r, out);
            }
        }
        Body::SnapshotRequest => {}
        Body::Command(c) => {
            put_u32(out, c.number);
            put_u32(out, c.node);
            match &c.op {
                CommandOp::Set(v) => {
                    out.push(1);
                    encode_value(v, out);
                }
                CommandOp::Call { action, arguments } => {
                    out.push(2);
                    put_str8(out, action);
                    let n = arguments.len().min(255);
                    out.push(n as u8);
                    for a in &arguments[..n] {
                        encode_value(a, out);
                    }
                }
            }
        }
        Body::CommandResult(r) => {
            put_u32(out, r.number);
            out.push(r.status);
            out.push(r.reason);
            put_str8(out, &r.text);
            if let Some(v) = &r.value {
                encode_value(v, out);
            }
        }
        Body::Unknown(bytes) => out.extend_from_slice(bytes),
    }
}

fn decode_body(k: u8, bytes: &[u8]) -> Result<Body, DecodeError> {
    let mut r = Reader::new(bytes);
    Ok(match k {
        kind::HELLO => {
            if r.take(4)? != MAGIC {
                return Err(DecodeError::BadMagic);
            }
            let (major, minor, role, name, application) = (r.u16()?, r.u16()?, r.u8()?, r.str8()?, r.str8()?);
            let peer_kind = if r.remaining() > 0 { Some(r.u8()?) } else { None };
            Body::Hello(Hello { major, minor, role, name, application, peer_kind })
        }
        kind::WELCOME => Body::Welcome(Welcome {
            major: r.u16()?,
            minor: r.u16()?,
            hub_id: r.u64()?,
            peer_id: r.u32()?,
            hub_time: r.i64()?,
            hub_name: r.str8()?,
        }),
        kind::REFUSE => Body::Refuse(Reason { reason: r.u16()?, text: r.str16()? }),
        kind::GOODBYE => Body::Goodbye(Reason { reason: r.u16()?, text: r.str16()? }),
        kind::DESCRIBE => {
            let n = r.u8()?;
            let mut pairs = Vec::with_capacity(n as usize);
            for _ in 0..n {
                pairs.push((r.str8()?, r.str16()?));
            }
            Body::Describe(pairs)
        }
        kind::PING => Body::Ping { peer_time: r.i64()? },
        kind::PONG => Body::Pong { peer_time: r.i64()?, hub_time: r.i64()? },
        kind::CLIENT_STATISTICS => Body::ClientStatistics(ClientStatistics {
            offset: r.i64()?,
            gaps: r.u32()?,
            round_trip: read_measure(&mut r)?,
            arrival: read_measure(&mut r)?,
            application: read_measure(&mut r)?,
        }),
        kind::FEED_LIST => {
            let mode = r.u8()?;
            let n = r.u16()?;
            let mut entries = Vec::with_capacity(n as usize);
            for _ in 0..n {
                entries.push(FeedEntry { id: r.u16()?, kind: r.u8()?, flags: r.u8()?, publisher: r.u32()?, name: r.str8()? });
            }
            Body::FeedList(FeedList { mode, entries })
        }
        kind::DECLARE => {
            let (k, flags, name) = (r.u8()?, r.u8()?, r.str8()?);
            let channel = if k == FeedKind::Channel as u8 { Some(ChannelDescription::decode(&mut r)?) } else { None };
            Body::Declare(Declare { kind: k, flags, name, channel })
        }
        kind::SUBSCRIBE => {
            let pattern = r.str8()?;
            let n = r.u8()?;
            let mut paths = Vec::with_capacity(n as usize);
            for _ in 0..n {
                paths.push(r.str8()?);
            }
            Body::Subscribe(Subscribe { pattern, paths })
        }
        kind::UNSUBSCRIBE => Body::Unsubscribe { pattern: r.str8()? },
        kind::FEED_SWITCHED => Body::FeedSwitched { flags: r.u8()? },
        kind::WITHDRAW => Body::Withdraw,
        kind::STREAMS => Body::Streams(channel::decode_streams(bytes)?),
        kind::DEMAND => {
            let (wanted, rate, n) = (r.u8()? != 0, r.u8()?, r.u8()?);
            Body::Demand(Demand { wanted, rate, mask: r.take(n as usize)?.to_vec() })
        }
        kind::EVENTS => {
            let base_time = r.i64()?;
            let rest = r.take(r.remaining())?;
            let mut records = Vec::new();
            read_event_records(rest, |rec| records.push(rec))?;
            Body::Events(Events { base_time, records })
        }
        kind::TIME => {
            let n = r.u8()?;
            let mut segments = Vec::with_capacity(n as usize);
            for _ in 0..n {
                let s = Segment {
                    time: r.i64()?,
                    beat: r.f64()?,
                    tempo: r.f64()?,
                    bar_origin: r.f64()?,
                    numerator: r.u8()?,
                    denominator: r.u8()?,
                    flags: r.u8()?,
                };
                r.u8()?;
                segments.push(s);
            }
            Body::Time(segments)
        }
        kind::SNAPSHOT => {
            let revision = r.u64()?;
            Body::Snapshot { revision, records: decode_records(&mut r)? }
        }
        kind::CHANGES => {
            let revision = r.u64()?;
            Body::Changes { revision, records: decode_records(&mut r)? }
        }
        kind::SNAPSHOT_REQUEST => Body::SnapshotRequest,
        kind::COMMAND => {
            let number = r.u32()?;
            let node = r.u32()?;
            let op = match r.u8()? {
                1 => CommandOp::Set(decode_value(&mut r)?),
                2 => {
                    let action = r.str8()?;
                    let n = r.u8()?;
                    let mut arguments = Vec::with_capacity(n as usize);
                    for _ in 0..n {
                        arguments.push(decode_value(&mut r)?);
                    }
                    CommandOp::Call { action, arguments }
                }
                _ => return Err(DecodeError::BadValue),
            };
            Body::Command(Command { number, node, op })
        }
        kind::COMMAND_RESULT => {
            let (number, status, reason, text) = (r.u32()?, r.u8()?, r.u8()?, r.str8()?);
            let value = if r.remaining() > 0 { Some(decode_value(&mut r)?) } else { None };
            Body::CommandResult(CommandResult { number, status, reason, text, value })
        }
        _ => Body::Unknown(bytes.to_vec()),
    })
}
