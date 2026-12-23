//! Every fixture of `Link/Specs/Fixtures`, twice (Protocol §14, plan §5.2): decode the bytes
//! and compare with the description; encode the description and compare with the bytes.

use link_protocol::channel::*;
use link_protocol::*;
use serde_json::{json, Value as J};
use std::path::{Path, PathBuf};

fn fixtures_folder() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures")
}

fn all_fixtures() -> Vec<PathBuf> {
    let mut out = Vec::new();
    for group in std::fs::read_dir(fixtures_folder()).unwrap() {
        let group = group.unwrap().path();
        if !group.is_dir() {
            continue;
        }
        for f in std::fs::read_dir(&group).unwrap() {
            let f = f.unwrap().path();
            if f.extension().map(|e| e == "hex").unwrap_or(false) {
                out.push(f.with_extension(""));
            }
        }
    }
    out.sort();
    assert!(out.len() >= 32, "found {} fixtures", out.len());
    out
}

/// Reads a `.hex` file: pairs of hexadecimal digits, `#` comments, whitespace ignored.
pub fn read_hex(text: &str) -> Vec<u8> {
    let mut digits = String::new();
    for line in text.lines() {
        let line = line.split('#').next().unwrap();
        digits.extend(line.chars().filter(|c| !c.is_whitespace()));
    }
    assert!(digits.len() % 2 == 0, "odd number of hexadecimal digits");
    (0..digits.len()).step_by(2).map(|i| u8::from_str_radix(&digits[i..i + 2], 16).unwrap()).collect()
}

fn kind_name(k: u8) -> &'static str {
    match k {
        kind::HELLO => "hello",
        kind::WELCOME => "welcome",
        kind::REFUSE => "refuse",
        kind::GOODBYE => "goodbye",
        kind::DESCRIBE => "describe",
        kind::WITHDRAW => "withdraw",
        kind::STREAMS => "streams",
        kind::DEMAND => "demand",
        kind::PING => "ping",
        kind::PONG => "pong",
        kind::CLIENT_STATISTICS => "client-statistics",
        kind::FEED_LIST => "feed-list",
        kind::DECLARE => "declare",
        kind::SUBSCRIBE => "subscribe",
        kind::UNSUBSCRIBE => "unsubscribe",
        kind::FEED_SWITCHED => "feed-switched",
        kind::EVENTS => "events",
        kind::TIME => "time",
        kind::SNAPSHOT => "snapshot",
        kind::CHANGES => "changes",
        kind::SNAPSHOT_REQUEST => "snapshot-request",
        kind::COMMAND => "command",
        kind::COMMAND_RESULT => "command-result",
        _ => "unknown",
    }
}

fn value_to_json(v: &Value) -> J {
    match v {
        Value::Nothing => json!({ "type": "nothing" }),
        Value::Bool(b) => json!({ "type": "bool", "value": b }),
        Value::Int(i) => json!({ "type": "int", "value": i }),
        Value::Float(f) => json!({ "type": "float", "value": f }),
        Value::Text(s) => json!({ "type": "text", "value": s }),
        Value::Colour(c) => json!({ "type": "colour", "value": c }),
        Value::Floats(fs) => json!({ "type": "floats", "value": fs.iter().map(|f| *f as f64).collect::<Vec<_>>() }),
    }
}

fn value_from_json(j: &J) -> Value {
    let v = &j["value"];
    match j["type"].as_str().unwrap() {
        "nothing" => Value::Nothing,
        "bool" => Value::Bool(v.as_bool().unwrap()),
        "int" => Value::Int(v.as_i64().unwrap()),
        "float" => Value::Float(v.as_f64().unwrap()),
        "text" => Value::Text(v.as_str().unwrap().to_string()),
        "colour" => {
            let a = v.as_array().unwrap();
            Value::Colour([0, 1, 2, 3].map(|i| a[i].as_u64().unwrap() as u8))
        }
        "floats" => Value::Floats(v.as_array().unwrap().iter().map(|x| x.as_f64().unwrap() as f32).collect()),
        t => panic!("value type {t}"),
    }
}

fn measure_json(m: &Measure) -> J {
    json!({ "count": m.count, "median": m.median, "p99": m.p99, "worst": m.worst })
}

fn measure_from(j: &J) -> Measure {
    Measure {
        count: j["count"].as_u64().unwrap() as u32,
        median: j["median"].as_i64().unwrap() as i32,
        p99: j["p99"].as_i64().unwrap() as i32,
        worst: j["worst"].as_i64().unwrap() as i32,
    }
}

fn records_json(records: &[Record]) -> J {
    J::Array(
        records
            .iter()
            .map(|r| match r {
                Record::Declare { id, parent, name } => json!({ "record": "declare", "id": id, "parent": parent, "name": name }),
                Record::Set { id, value } => json!({ "record": "set", "id": id, "value": value_to_json(value) }),
                Record::Remove { id } => json!({ "record": "remove", "id": id }),
                Record::Actions { id, actions } => json!({ "record": "actions", "id": id, "actions": actions }),
            })
            .collect(),
    )
}

fn records_from(j: &J) -> Vec<Record> {
    j.as_array()
        .unwrap()
        .iter()
        .map(|r| {
            let id = r["id"].as_u64().unwrap() as u32;
            match r["record"].as_str().unwrap() {
                "declare" => Record::Declare { id, parent: r["parent"].as_u64().unwrap() as u32, name: s(&r["name"]) },
                "set" => Record::Set { id, value: value_from_json(&r["value"]) },
                "remove" => Record::Remove { id },
                "actions" => Record::Actions { id, actions: r["actions"].as_array().unwrap().iter().map(s).collect() },
                t => panic!("record {t}"),
            }
        })
        .collect()
}

/// A float as JSON: a whole number is written as an integer, as the fixtures write it.
fn num(v: f32) -> J {
    if v.fract() == 0.0 && v.abs() < 1e9 {
        json!(v as i64)
    } else {
        json!(v as f64)
    }
}

fn s(j: &J) -> String {
    j.as_str().unwrap().to_string()
}
fn u(j: &J) -> u64 {
    j.as_u64().unwrap()
}
fn i(j: &J) -> i64 {
    j.as_i64().unwrap()
}

/// A frame as the fixtures' description.
pub fn frame_to_json(f: &Frame) -> J {
    let body = match &f.body {
        Body::Hello(h) => {
            let mut j = json!({ "major": h.major, "minor": h.minor, "role": h.role, "name": h.name, "application": h.application });
            if let Some(k) = h.peer_kind {
                j["peerKind"] = json!(k);
            }
            j
        }
        Body::Describe(pairs) => json!({ "pairs": pairs.iter().map(|(k, v)| json!([k, v])).collect::<Vec<_>>() }),
        Body::Withdraw => json!({}),
        Body::Demand(d) => json!({ "wanted": d.wanted as u8, "rate": d.rate, "mask": d.mask }),
        Body::Streams(st) => json!({ "baseTime": st.base_time, "records": st.records.iter().map(|r| {
            let name = ["", "begin", "set", "end"][r.kind as usize];
            let mut j = json!({ "record": name, "stream": r.stream, "offset": r.offset });
            if r.kind == record_kind::END {
                j["reason"] = json!(r.reason);
            }
            j["fields"] = J::Array(r.fields.iter().map(|f| json!({ "index": f.index, "values": f.values.iter().map(|v| num(*v)).collect::<Vec<_>>() })).collect());
            j
        }).collect::<Vec<_>>() }),
        Body::Welcome(w) => json!({ "major": w.major, "minor": w.minor, "hubId": format!("{:016x}", w.hub_id), "peerId": w.peer_id, "hubTime": w.hub_time, "hubName": w.hub_name }),
        Body::Refuse(r) | Body::Goodbye(r) => json!({ "reason": r.reason, "text": r.text }),
        Body::Ping { peer_time } => json!({ "peerTime": peer_time }),
        Body::Pong { peer_time, hub_time } => json!({ "peerTime": peer_time, "hubTime": hub_time }),
        Body::ClientStatistics(c) => json!({ "offset": c.offset, "gaps": c.gaps, "roundTrip": measure_json(&c.round_trip), "arrival": measure_json(&c.arrival), "application": measure_json(&c.application) }),
        Body::FeedList(l) => json!({ "mode": l.mode, "entries": l.entries.iter().map(|e| json!({ "id": e.id, "kind": e.kind, "flags": e.flags, "publisher": e.publisher, "name": e.name })).collect::<Vec<_>>() }),
        Body::Declare(d) => {
            let mut j = json!({ "kind": d.kind, "flags": d.flags, "name": d.name });
            if let Some(c) = &d.channel {
                j["channel"] = json!({ "access": c.access, "streams": c.streams, "schema": c.schema,
                    "fields": c.fields.iter().map(|f| json!({ "name": f.name, "type": f.ty, "mode": f.mode })).collect::<Vec<_>>() });
                if !c.ranges.is_empty() {
                    j["channel"]["ranges"] = json!(c.ranges.iter().map(|r| json!({ "index": r.index, "least": r.least, "most": r.most })).collect::<Vec<_>>());
                }
            }
            j
        }
        Body::Subscribe(sub) => json!({ "pattern": sub.pattern, "paths": sub.paths }),
        Body::Unsubscribe { pattern } => json!({ "pattern": pattern }),
        Body::FeedSwitched { flags } => json!({ "flags": flags }),
        Body::Events(e) => json!({ "baseTime": e.base_time, "records": e.records.iter().map(|r| json!({ "offset": r.offset, "words": r.words().iter().map(|w| format!("{w:08x}")).collect::<Vec<_>>() })).collect::<Vec<_>>() }),
        Body::Time(segs) => json!({ "segments": segs.iter().map(|g| json!({ "time": g.time, "beat": g.beat, "tempo": g.tempo, "barOrigin": g.bar_origin, "numerator": g.numerator, "denominator": g.denominator, "flags": g.flags })).collect::<Vec<_>>() }),
        Body::Snapshot { revision, records } | Body::Changes { revision, records } => json!({ "revision": revision, "records": records_json(records) }),
        Body::SnapshotRequest => json!({}),
        Body::Command(c) => match &c.op {
            CommandOp::Set(v) => json!({ "number": c.number, "node": c.node, "op": "set", "value": value_to_json(v) }),
            CommandOp::Call { action, arguments } => json!({ "number": c.number, "node": c.node, "op": "call", "action": action, "arguments": arguments.iter().map(value_to_json).collect::<Vec<_>>() }),
        },
        Body::CommandResult(r) => {
            let mut j = json!({ "number": r.number, "status": r.status, "reason": r.reason, "text": r.text });
            if let Some(v) = &r.value {
                j["value"] = value_to_json(v);
            }
            j
        }
        Body::Unknown(_) => json!({}),
    };
    json!({ "kind": kind_name(f.kind()), "flags": f.flags, "feed": f.feed, "sequence": f.sequence, "body": body })
}

/// A frame from the fixtures' description.
pub fn frame_from_json(j: &J) -> Frame {
    let b = &j["body"];
    let body = match j["kind"].as_str().unwrap() {
        "hello" => Body::Hello(Hello {
            major: u(&b["major"]) as u16,
            minor: u(&b["minor"]) as u16,
            role: u(&b["role"]) as u8,
            name: s(&b["name"]),
            application: s(&b["application"]),
            peer_kind: b.get("peerKind").map(|k| u(k) as u8),
        }),
        "describe" => Body::Describe(b["pairs"].as_array().unwrap().iter().map(|p| (s(&p[0]), s(&p[1]))).collect()),
        "withdraw" => Body::Withdraw,
        "demand" => Body::Demand(Demand { wanted: u(&b["wanted"]) != 0, rate: u(&b["rate"]) as u8, mask: b["mask"].as_array().unwrap().iter().map(|m| u(m) as u8).collect() }),
        "streams" => Body::Streams(Streams {
            base_time: i(&b["baseTime"]),
            records: b["records"]
                .as_array()
                .unwrap()
                .iter()
                .map(|r| StreamRecord {
                    kind: match r["record"].as_str().unwrap() {
                        "begin" => record_kind::BEGIN,
                        "set" => record_kind::SET,
                        _ => record_kind::END,
                    },
                    stream: u(&r["stream"]) as u32,
                    offset: u(&r["offset"]) as u32,
                    reason: r.get("reason").map(|x| u(x) as u8).unwrap_or(0),
                    fields: r["fields"].as_array().unwrap().iter().map(|f| FieldValue { index: u(&f["index"]) as u8, values: f["values"].as_array().unwrap().iter().map(|v| v.as_f64().unwrap() as f32).collect() }).collect(),
                })
                .collect(),
        }),
        "welcome" => Body::Welcome(Welcome {
            major: u(&b["major"]) as u16,
            minor: u(&b["minor"]) as u16,
            hub_id: u64::from_str_radix(b["hubId"].as_str().unwrap(), 16).unwrap(),
            peer_id: u(&b["peerId"]) as u32,
            hub_time: i(&b["hubTime"]),
            hub_name: s(&b["hubName"]),
        }),
        "refuse" => Body::Refuse(Reason { reason: u(&b["reason"]) as u16, text: s(&b["text"]) }),
        "goodbye" => Body::Goodbye(Reason { reason: u(&b["reason"]) as u16, text: s(&b["text"]) }),
        "ping" => Body::Ping { peer_time: i(&b["peerTime"]) },
        "pong" => Body::Pong { peer_time: i(&b["peerTime"]), hub_time: i(&b["hubTime"]) },
        "client-statistics" => Body::ClientStatistics(ClientStatistics {
            offset: i(&b["offset"]),
            gaps: u(&b["gaps"]) as u32,
            round_trip: measure_from(&b["roundTrip"]),
            arrival: measure_from(&b["arrival"]),
            application: measure_from(&b["application"]),
        }),
        "feed-list" => Body::FeedList(FeedList {
            mode: u(&b["mode"]) as u8,
            entries: b["entries"]
                .as_array()
                .unwrap()
                .iter()
                .map(|e| FeedEntry { id: u(&e["id"]) as u16, kind: u(&e["kind"]) as u8, flags: u(&e["flags"]) as u8, publisher: u(&e["publisher"]) as u32, name: s(&e["name"]) })
                .collect(),
        }),
        "declare" => Body::Declare(Declare {
            kind: u(&b["kind"]) as u8,
            flags: u(&b["flags"]) as u8,
            name: s(&b["name"]),
            channel: b.get("channel").map(|c| ChannelDescription {
                access: u(&c["access"]) as u8,
                streams: u(&c["streams"]) as u16,
                schema: s(&c["schema"]),
                fields: c["fields"].as_array().unwrap().iter().map(|f| FieldDescription { name: s(&f["name"]), ty: u(&f["type"]) as u8, mode: u(&f["mode"]) as u8 }).collect(),
                ranges: c
                    .get("ranges")
                    .and_then(|r| r.as_array())
                    .map(|a| a.iter().map(|r| FieldRange { index: u(&r["index"]) as u8, least: r["least"].as_f64().unwrap() as f32, most: r["most"].as_f64().unwrap() as f32 }).collect())
                    .unwrap_or_default(),
            }),
        }),
        "subscribe" => Body::Subscribe(Subscribe { pattern: s(&b["pattern"]), paths: b["paths"].as_array().unwrap().iter().map(s).collect() }),
        "unsubscribe" => Body::Unsubscribe { pattern: s(&b["pattern"]) },
        "feed-switched" => Body::FeedSwitched { flags: u(&b["flags"]) as u8 },
        "events" => Body::Events(Events {
            base_time: i(&b["baseTime"]),
            records: b["records"]
                .as_array()
                .unwrap()
                .iter()
                .map(|r| {
                    let words: Vec<u32> = r["words"].as_array().unwrap().iter().map(|w| u32::from_str_radix(w.as_str().unwrap(), 16).unwrap()).collect();
                    EventRecord::new(u(&r["offset"]) as u32, &words)
                })
                .collect(),
        }),
        "time" => Body::Time(
            b["segments"]
                .as_array()
                .unwrap()
                .iter()
                .map(|g| Segment {
                    time: i(&g["time"]),
                    beat: g["beat"].as_f64().unwrap(),
                    tempo: g["tempo"].as_f64().unwrap(),
                    bar_origin: g["barOrigin"].as_f64().unwrap(),
                    numerator: u(&g["numerator"]) as u8,
                    denominator: u(&g["denominator"]) as u8,
                    flags: u(&g["flags"]) as u8,
                })
                .collect(),
        ),
        "snapshot" => Body::Snapshot { revision: u(&b["revision"]), records: records_from(&b["records"]) },
        "changes" => Body::Changes { revision: u(&b["revision"]), records: records_from(&b["records"]) },
        "snapshot-request" => Body::SnapshotRequest,
        "command" => Body::Command(Command {
            number: u(&b["number"]) as u32,
            node: u(&b["node"]) as u32,
            op: match b["op"].as_str().unwrap() {
                "set" => CommandOp::Set(value_from_json(&b["value"])),
                _ => CommandOp::Call { action: s(&b["action"]), arguments: b["arguments"].as_array().unwrap().iter().map(value_from_json).collect() },
            },
        }),
        "command-result" => Body::CommandResult(CommandResult { number: u(&b["number"]) as u32, status: u(&b["status"]) as u8, reason: u(&b["reason"]) as u8, text: s(&b["text"]), value: b.get("value").map(value_from_json) }),
        k => panic!("kind {k}"),
    };
    Frame { flags: u(&j["flags"]) as u8, feed: u(&j["feed"]) as u16, sequence: u(&j["sequence"]) as u32, body, unknown_kind: 0 }
}

fn load(stem: &Path) -> (Vec<u8>, J) {
    let bytes = read_hex(&std::fs::read_to_string(stem.with_extension("hex")).unwrap());
    let desc: J = serde_json::from_str(&std::fs::read_to_string(stem.with_extension("json")).unwrap()).unwrap();
    (bytes, desc)
}

#[test]
fn every_fixture_decodes_to_its_description() {
    for stem in all_fixtures() {
        let (bytes, desc) = load(&stem);
        let frame = Frame::decode(&bytes).unwrap_or_else(|e| panic!("{}: {e}", stem.display()));
        assert_eq!(frame_to_json(&frame), desc, "{}", stem.display());
    }
}

#[test]
fn every_description_encodes_to_its_fixture() {
    for stem in all_fixtures() {
        let (bytes, desc) = load(&stem);
        let encoded = frame_from_json(&desc).to_bytes();
        assert_eq!(encoded, bytes, "{}", stem.display());
    }
}

#[test]
fn unknown_kinds_are_skipped_and_extra_bytes_ignored() {
    let f = Frame::decode(&[0x7F, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3]).unwrap();
    assert_eq!(f.body, Body::Unknown(vec![1, 2, 3]));
    let mut bytes = Frame::connection(Body::Ping { peer_time: 5 }).to_bytes();
    bytes.extend_from_slice(&[9, 9, 9]);
    assert_eq!(Frame::decode(&bytes).unwrap().body, Body::Ping { peer_time: 5 });
}

#[test]
fn hello_without_the_name_is_refused() {
    let mut bytes = Frame::connection(Body::Hello(Hello { major: 0, minor: 1, role: 1, name: "a".into(), application: "b".into(), peer_kind: None })).to_bytes();
    bytes[8] = b'X';
    assert_eq!(Frame::decode(&bytes), Err(DecodeError::BadMagic));
}

#[test]
fn streams_are_read_and_written_in_place() {
    let mut w = StreamsWriter::new();
    w.begin_frame(3, 0, 1_000_000);
    w.record(record_kind::BEGIN, 1, 1_000_000, 0);
    w.field(0, &[60.0]);
    w.field(1, &[0.5]);
    w.field(2, &[1.0, 0.5, 0.0, 1.0]);
    let (bytes, desc) = load(&fixtures_folder().join("channels/streams-begin"));
    assert_eq!(w.bytes(), &bytes[..]);
    let _ = desc;
    let (base, reader) = StreamsReader::new(&bytes[HEADER_SIZE..]).unwrap();
    assert_eq!(base, 1_000_000);
    let records: Vec<_> = reader.collect();
    assert_eq!(records.len(), 1);
    let fields: Vec<_> = records[0].fields().collect();
    assert_eq!(fields.len(), 3);
    assert_eq!((fields[2].index, fields[2].len(), fields[2].get(1)), (2, 4, 0.5));
    // A truncated frame gives an error and no record.
    assert!(StreamsReader::new(&bytes[HEADER_SIZE..bytes.len() - 1]).is_err());
}

#[test]
fn a_reader_of_0_1_skips_what_0_2_adds() {
    // A hello of 0.2 read by a reader that stops after the application: the kind is extra bytes,
    // ignored (Protocol §5); a hello of 0.1 reads as kind other.
    let (bytes, _) = load(&fixtures_folder().join("connection/hello"));
    match Frame::decode(&bytes).unwrap().body {
        Body::Hello(h) => assert_eq!(h.peer_kind, None),
        b => panic!("{b:?}"),
    }
    assert_eq!(FeedKind::from_u8(4), Some(FeedKind::Channel));
    assert_eq!(FeedKind::from_u8(5), None);
}
