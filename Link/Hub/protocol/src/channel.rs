//! Channel feeds (Protocol §16, since 0.2): a channel's description, demands, and the records
//! of a streams frame, with a reader and a writer that allocate nothing.

use crate::frame::DecodeError;
use crate::wire::*;

/// Access bits of a channel (Protocol §16.1), said from outside its owner.
pub mod access {
    /// The owner sends the channel's streams.
    pub const READABLE: u8 = 0x01;
    /// The owner takes streams the hub sends.
    pub const WRITABLE: u8 = 0x02;
    pub const BOTH: u8 = 0x03;
}

/// Field types (Protocol §16.1), those of Control Channels.
pub mod field_type {
    pub const FLOAT: u8 = 0;
    pub const VECTOR2: u8 = 1;
    pub const VECTOR3: u8 = 2;
    pub const QUATERNION: u8 = 3;
    pub const COLOUR: u8 = 4;
    pub const ID: u8 = 5;

    /// The width in floats of a type, or 0 for a type that does not exist.
    pub fn width(t: u8) -> usize {
        match t {
            FLOAT | ID => 1,
            VECTOR2 => 2,
            VECTOR3 => 3,
            QUATERNION | COLOUR => 4,
            _ => 0,
        }
    }

    pub fn name(t: u8) -> &'static str {
        match t {
            FLOAT => "float",
            VECTOR2 => "vector2",
            VECTOR3 => "vector3",
            QUATERNION => "quaternion",
            COLOUR => "colour",
            ID => "id",
            _ => "unknown",
        }
    }

    pub fn from_name(s: &str) -> Option<u8> {
        Some(match s {
            "float" => FLOAT,
            "vector2" => VECTOR2,
            "vector3" => VECTOR3,
            "quaternion" => QUATERNION,
            "colour" | "color" => COLOUR,
            "id" => ID,
            _ => return None,
        })
    }
}

/// Field modes (Protocol §16.1).
pub mod field_mode {
    pub const FIXED: u8 = 0;
    pub const CHANGING: u8 = 1;
    pub const FINAL: u8 = 2;

    pub fn name(m: u8) -> &'static str {
        match m {
            FIXED => "fixed",
            CHANGING => "changing",
            FINAL => "final",
            _ => "unknown",
        }
    }

    pub fn from_name(s: &str) -> Option<u8> {
        Some(match s {
            "fixed" => FIXED,
            "changing" => CHANGING,
            "final" => FINAL,
            _ => return None,
        })
    }
}

/// Kinds of streams record (Protocol §16.3).
pub mod record_kind {
    pub const BEGIN: u8 = 1;
    pub const SET: u8 = 2;
    pub const END: u8 = 3;
}

/// Reasons of an end (Protocol §16.3), those of Control Channels.
pub mod end_reason {
    pub const RELEASED: u8 = 1;
    pub const KILLED: u8 = 2;
    pub const GATED: u8 = 3;
    pub const TIMED_OUT: u8 = 4;
    pub const STOLEN: u8 = 5;
    pub const SOURCE_LOST: u8 = 6;
    pub const RESET: u8 = 7;
}

/// The most sets a second a channel's owner sends (Protocol §16.3).
pub const MAX_RATE: u8 = 100;

#[derive(Clone, Debug, PartialEq, Eq, Hash)]
pub struct FieldDescription {
    pub name: String,
    pub ty: u8,
    pub mode: u8,
}

impl FieldDescription {
    pub fn new(name: &str, ty: u8, mode: u8) -> Self {
        FieldDescription { name: name.into(), ty, mode }
    }

    pub fn width(&self) -> usize {
        field_type::width(self.ty)
    }
}

/// The range a field's values are expected in (Protocol §16.1, since 0.3).
#[derive(Copy, Clone, Debug, PartialEq, Default)]
pub struct FieldRange {
    /// The field's index.
    pub index: u8,
    pub least: f32,
    pub most: f32,
}

/// What a declare of a channel feed carries after the name (Protocol §16.1).
#[derive(Clone, Debug, PartialEq, Default)]
pub struct ChannelDescription {
    pub access: u8,
    /// The most streams the owner holds for streams the hub writes; 0 when it does not say.
    pub streams: u16,
    pub schema: String,
    pub fields: Vec<FieldDescription>,
    /// The ranges of its fields that have one (since 0.3); sent only when there is one.
    pub ranges: Vec<FieldRange>,
}

impl ChannelDescription {
    /// True when the hub can read it (Protocol §16.1): an access bit, known types and modes,
    /// no two fields of one name.
    pub fn is_valid(&self) -> bool {
        if self.access & access::BOTH == 0 || self.fields.len() > 255 {
            return false;
        }
        for (i, f) in self.fields.iter().enumerate() {
            if f.width() == 0 || f.mode > field_mode::FINAL || f.name.is_empty() {
                return false;
            }
            if self.fields[..i].iter().any(|g| g.name == f.name) {
                return false;
            }
        }
        true
    }

    pub fn readable(&self) -> bool {
        self.access & access::READABLE != 0
    }

    pub fn writable(&self) -> bool {
        self.access & access::WRITABLE != 0
    }

    pub fn field(&self, name: &str) -> Option<(usize, &FieldDescription)> {
        self.fields.iter().enumerate().find(|(_, f)| f.name == name)
    }

    /// The range of a field, when the description gives one that can be read: its index is a
    /// field, its least is not above its most, and no earlier range named the same field.
    pub fn range_of(&self, index: usize) -> Option<(f32, f32)> {
        self.ranges.iter().find(|r| r.index as usize == index).filter(|r| index < self.fields.len() && r.least <= r.most).map(|r| (r.least, r.most))
    }

    pub(crate) fn encode(&self, out: &mut Vec<u8>) {
        out.push(self.access);
        put_u16(out, self.streams);
        put_str8(out, &self.schema);
        let n = self.fields.len().min(255);
        out.push(n as u8);
        for f in &self.fields[..n] {
            put_str8(out, &f.name);
            out.push(f.ty);
            out.push(f.mode);
        }
        // Since 0.3: the ranges, only when there is one, so that a description with none is
        // the same bytes as in 0.2.
        let m = self.ranges.len().min(255);
        if m > 0 {
            out.push(m as u8);
            for r in &self.ranges[..m] {
                out.push(r.index);
                out.extend_from_slice(&r.least.to_le_bytes());
                out.extend_from_slice(&r.most.to_le_bytes());
            }
        }
    }

    pub(crate) fn decode(r: &mut Reader) -> Result<ChannelDescription, DecodeError> {
        let access = r.u8()?;
        let streams = r.u16()?;
        let schema = r.str8()?;
        let n = r.u8()?;
        let mut fields = Vec::with_capacity(n as usize);
        for _ in 0..n {
            fields.push(FieldDescription { name: r.str8()?, ty: r.u8()?, mode: r.u8()? });
        }
        // Since 0.3. A block cut short is read as far as it goes: what follows the fields is
        // what an older reader would ignore (Protocol §5).
        let mut ranges = Vec::new();
        if r.remaining() > 0 {
            let m = r.u8()?;
            for _ in 0..m {
                if r.remaining() < 9 {
                    break;
                }
                let index = r.u8()?;
                let least = f32::from_le_bytes(r.take(4)?.try_into().unwrap());
                let most = f32::from_le_bytes(r.take(4)?.try_into().unwrap());
                if !ranges.iter().any(|x: &FieldRange| x.index == index) {
                    ranges.push(FieldRange { index, least, most });
                }
            }
        }
        Ok(ChannelDescription { access, streams, schema, fields, ranges })
    }
}

/// What the hub asks of the owner of a readable channel (Protocol §16.2).
#[derive(Clone, Debug, PartialEq, Eq, Default)]
pub struct Demand {
    pub wanted: bool,
    pub rate: u8,
    pub mask: Vec<u8>,
}

impl Demand {
    pub fn none() -> Demand {
        Demand { wanted: false, rate: MAX_RATE, mask: Vec::new() }
    }

    /// True when field `index` is asked for.
    pub fn asks(&self, index: usize) -> bool {
        self.mask.get(index / 8).map(|b| b & (1 << (index % 8)) != 0).unwrap_or(false)
    }

    /// A mask of `fields` bits with the given ones set.
    pub fn mask_of(fields: usize, asked: impl Fn(usize) -> bool) -> Vec<u8> {
        let mut m = vec![0u8; fields.div_ceil(8)];
        for i in 0..fields {
            if asked(i) {
                m[i / 8] |= 1 << (i % 8);
            }
        }
        m
    }

    /// The rate as a receiver reads it: outside 1 to 100 is 100.
    pub fn effective_rate(&self) -> u8 {
        if self.rate == 0 || self.rate > MAX_RATE {
            MAX_RATE
        } else {
            self.rate
        }
    }
}

/// One field of a record, owned: for fixtures and tests.
#[derive(Clone, Debug, PartialEq)]
pub struct FieldValue {
    pub index: u8,
    pub values: Vec<f32>,
}

/// One record of a streams frame, owned: for fixtures and tests. The hub's path uses
/// [`StreamsReader`] and [`StreamsWriter`].
#[derive(Clone, Debug, PartialEq)]
pub struct StreamRecord {
    pub kind: u8,
    pub stream: u32,
    pub offset: u32,
    /// For an end; 0 otherwise.
    pub reason: u8,
    pub fields: Vec<FieldValue>,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Streams {
    pub base_time: i64,
    pub records: Vec<StreamRecord>,
}

/// A record read in place: its header, and its fields as bytes to walk with [`FieldsIter`].
#[derive(Copy, Clone, Debug)]
pub struct RecordRef<'a> {
    pub kind: u8,
    pub stream: u32,
    pub offset: u32,
    pub reason: u8,
    pub field_count: u8,
    fields: &'a [u8],
}

impl<'a> RecordRef<'a> {
    pub fn fields(&self) -> FieldsIter<'a> {
        FieldsIter { bytes: self.fields, left: self.field_count }
    }
}

/// A field read in place: its index and its floats.
#[derive(Copy, Clone, Debug)]
pub struct FieldRef<'a> {
    pub index: u8,
    bytes: &'a [u8],
}

impl<'a> FieldRef<'a> {
    pub fn len(&self) -> usize {
        self.bytes.len() / 4
    }

    pub fn is_empty(&self) -> bool {
        self.bytes.is_empty()
    }

    pub fn get(&self, i: usize) -> f32 {
        f32::from_le_bytes(self.bytes[i * 4..i * 4 + 4].try_into().unwrap())
    }

    /// Copies the floats into `out`, as many as both hold; returns how many.
    pub fn copy_to(&self, out: &mut [f32]) -> usize {
        let n = self.len().min(out.len());
        for (i, o) in out.iter_mut().enumerate().take(n) {
            *o = self.get(i);
        }
        n
    }
}

pub struct FieldsIter<'a> {
    bytes: &'a [u8],
    left: u8,
}

impl<'a> Iterator for FieldsIter<'a> {
    type Item = FieldRef<'a>;
    fn next(&mut self) -> Option<FieldRef<'a>> {
        if self.left == 0 || self.bytes.len() < 2 {
            return None;
        }
        self.left -= 1;
        let index = self.bytes[0];
        let n = self.bytes[1] as usize * 4;
        let floats = &self.bytes[2..2 + n];
        self.bytes = &self.bytes[2 + n..];
        Some(FieldRef { index, bytes: floats })
    }
}

/// Reads the records of a streams body after its base time, in place, allocating nothing.
/// The whole body is checked first, so a truncated frame gives an error and no record.
pub struct StreamsReader<'a> {
    bytes: &'a [u8],
}

impl<'a> StreamsReader<'a> {
    /// `body` is the frame's body (after the header): the base time, then the records.
    pub fn new(body: &'a [u8]) -> Result<(i64, StreamsReader<'a>), DecodeError> {
        if body.len() < 8 {
            return Err(DecodeError::Truncated);
        }
        let base = i64::from_le_bytes(body[..8].try_into().unwrap());
        let rest = &body[8..];
        // Check every record's length now.
        let mut at = 0;
        while at < rest.len() {
            at = Self::record_end(rest, at)?;
        }
        Ok((base, StreamsReader { bytes: rest }))
    }

    fn record_end(b: &[u8], mut at: usize) -> Result<usize, DecodeError> {
        let need = |at: usize, n: usize| if b.len() < at + n { Err(DecodeError::Truncated) } else { Ok(()) };
        need(at, 9)?;
        let kind = b[at];
        if !(record_kind::BEGIN..=record_kind::END).contains(&kind) {
            return Err(DecodeError::BadValue);
        }
        at += 9;
        if kind == record_kind::END {
            need(at, 1)?;
            at += 1;
        }
        need(at, 1)?;
        let n = b[at];
        at += 1;
        for _ in 0..n {
            need(at, 2)?;
            let w = b[at + 1] as usize;
            at += 2;
            need(at, w * 4)?;
            at += w * 4;
        }
        Ok(at)
    }
}

impl<'a> Iterator for StreamsReader<'a> {
    type Item = RecordRef<'a>;
    fn next(&mut self) -> Option<RecordRef<'a>> {
        if self.bytes.is_empty() {
            return None;
        }
        let b = self.bytes;
        let end = Self::record_end(b, 0).ok()?;
        let kind = b[0];
        let stream = u32::from_le_bytes(b[1..5].try_into().unwrap());
        let offset = u32::from_le_bytes(b[5..9].try_into().unwrap());
        let mut at = 9;
        let reason = if kind == record_kind::END {
            at += 1;
            b[9]
        } else {
            0
        };
        let field_count = b[at];
        let fields = &b[at + 1..end];
        self.bytes = &b[end..];
        Some(RecordRef { kind, stream, offset, reason, field_count, fields })
    }
}

/// Writes a streams frame into a buffer it keeps: [`begin_frame`](Self::begin_frame), then
/// records, each [`record`](Self::record) followed by its [`field`](Self::field)s.
/// Allocates only when a frame is larger than any before it.
pub struct StreamsWriter {
    pub buf: Vec<u8>,
    count_at: usize,
    base: i64,
    records: usize,
}

impl Default for StreamsWriter {
    fn default() -> Self {
        Self::new()
    }
}

impl StreamsWriter {
    pub fn new() -> Self {
        StreamsWriter { buf: Vec::with_capacity(512), count_at: 0, base: 0, records: 0 }
    }

    /// Clears the buffer and writes the header and the base time.
    pub fn begin_frame(&mut self, feed: u16, sequence: u32, base_time: i64) {
        self.buf.clear();
        crate::Header { kind: crate::kind::STREAMS, flags: 0, feed, sequence }.write(&mut self.buf);
        put_i64(&mut self.buf, base_time);
        self.base = base_time;
        self.records = 0;
        self.count_at = 0;
    }

    pub fn base_time(&self) -> i64 {
        self.base
    }

    pub fn records(&self) -> usize {
        self.records
    }

    pub fn is_empty(&self) -> bool {
        self.records == 0
    }

    /// Starts a record at a time on the hub clock (not before the base time).
    pub fn record(&mut self, kind: u8, stream: u32, time: i64, reason: u8) {
        self.buf.push(kind);
        put_u32(&mut self.buf, stream);
        put_u32(&mut self.buf, (time - self.base).clamp(0, u32::MAX as i64) as u32);
        if kind == record_kind::END {
            self.buf.push(reason);
        }
        self.count_at = self.buf.len();
        self.buf.push(0);
        self.records += 1;
    }

    /// Adds a field to the record started last.
    pub fn field(&mut self, index: u8, values: &[f32]) {
        self.buf[self.count_at] += 1;
        self.buf.push(index);
        self.buf.push(values.len() as u8);
        for v in values {
            put_f32(&mut self.buf, *v);
        }
    }

    /// The frame's bytes.
    pub fn bytes(&self) -> &[u8] {
        &self.buf
    }
}

pub(crate) fn encode_streams(s: &Streams, out: &mut Vec<u8>) {
    put_i64(out, s.base_time);
    for r in &s.records {
        out.push(r.kind);
        put_u32(out, r.stream);
        put_u32(out, r.offset);
        if r.kind == record_kind::END {
            out.push(r.reason);
        }
        out.push(r.fields.len().min(255) as u8);
        for f in r.fields.iter().take(255) {
            out.push(f.index);
            out.push(f.values.len() as u8);
            for v in &f.values {
                put_f32(out, *v);
            }
        }
    }
}

pub(crate) fn decode_streams(body: &[u8]) -> Result<Streams, DecodeError> {
    let (base_time, reader) = StreamsReader::new(body)?;
    let records = reader
        .map(|r| StreamRecord {
            kind: r.kind,
            stream: r.stream,
            offset: r.offset,
            reason: r.reason,
            fields: r
                .fields()
                .map(|f| FieldValue { index: f.index, values: (0..f.len()).map(|i| f.get(i)).collect() })
                .collect(),
        })
        .collect();
    Ok(Streams { base_time, records })
}
