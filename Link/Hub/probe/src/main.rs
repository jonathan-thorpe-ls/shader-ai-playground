//! `link-probe`: a peer of the hub for demos and measurements (Docs/Link/Done/Phase3-ChannelsAndRouting.md
//! §5.8). It describes itself as a tool, shares channels that a script plays (strokes on a
//! `touch` or `pointer` channel, strikes on a `collision` channel), takes channels the hub
//! writes and prints what arrives with its delay, and prints each demand it is given.
//!
//! What it sends follows the rules of an owner (Protocol §16.3): nothing until wanted, only
//! the fields demanded, only what changed, and sets no more often than the demand's rate.
//!
//! ```text
//! link-probe --share touch:pad --take lights:guest --for 10
//! ```

use clap::Parser;
use link_channels::{FieldSet, Schema};
use link_hub_core::peer::{hello, Peer};
use link_protocol::channel::*;
use link_protocol::*;
use std::time::{Duration, Instant};

#[derive(Parser, Debug)]
#[command(name = "link-probe", version, about = "A peer of the Link hub that shares scripted channels and prints what it is sent")]
struct Args {
    /// The hub's address.
    #[arg(long, default_value = "127.0.0.1:47400")]
    address: String,
    /// The peer's name: its channels are `channel/<name>/<channel>`.
    #[arg(long, default_value = "Probe")]
    name: String,
    /// A readable channel played by a script, as `<schema>:<channel>`: touch, pointer or
    /// collision. Repeat for more.
    #[arg(long)]
    share: Vec<String>,
    /// A writable channel, as `<schema>:<channel>`: a schema the hub knows (touch, pointer,
    /// collision, note) or `lights`. Repeat for more.
    #[arg(long)]
    take: Vec<String>,
    /// Seconds between two strokes or strikes.
    #[arg(long, default_value_t = 2.0)]
    every: f64,
    /// Stop after this many seconds.
    #[arg(long = "for")]
    run_for: Option<f64>,
    /// Print only the demands and a summary each second, not each record.
    #[arg(long)]
    quiet: bool,
}

/// The `lights` schema of the demos: a key, a level, a tint and a fade.
fn lights() -> Schema {
    use field_mode::*;
    use field_type::*;
    Schema::new("lights", &[("key", ID, FIXED), ("level", FLOAT, CHANGING), ("tint", COLOUR, CHANGING), ("fade", FLOAT, FINAL)])
}

fn schema_of(name: &str) -> Option<Schema> {
    if name == "lights" {
        return Some(lights());
    }
    Schema::known(name)
}

struct OutStream {
    number: u32,
    begin: i64,
    row: Vec<f32>,
    sent: Vec<f32>,
    /// Fields sent for this stream since its begin (a field newly demanded is not).
    told: FieldSet,
}

/// A readable channel the probe shares.
struct Shared {
    feed: u16,
    channel: String,
    schema: Schema,
    demand: Demand,
    stream: Option<OutStream>,
    next_number: u32,
    stroke: u64,
    last_sets: i64,
    sent_frames: u64,
}

/// A writable channel the probe takes.
struct Taken {
    feed: u16,
    channel: String,
    schema: Schema,
    records: u64,
    delays: Vec<i64>,
}

fn set(schema: &Schema, row: &mut [f32], name: &str, values: &[f32]) {
    if let Some(f) = schema.field(name) {
        let n = values.len().min(f.width);
        row[f.offset..f.offset + n].copy_from_slice(&values[..n]);
    }
}

/// The script: the row of a stream `t` seconds after its begin, and whether it has ended.
fn play(schema: &Schema, stroke: u64, t: f64, row: &mut [f32]) -> bool {
    let collision = schema.name == "collision";
    let length = if collision { 0.08 } else { 1.5 };
    let p = (t / length).min(1.0) as f32;
    let pitch_like = (stroke % 8) as f32 / 8.0;
    set(schema, row, "source", &[1.0 + (stroke % 4) as f32]);
    set(schema, row, "actor", &[100.0]);
    if collision {
        let speed = 1.0 + 3.0 * pitch_like;
        set(schema, row, "point", &[pitch_like - 0.5, 0.0, 0.0]);
        set(schema, row, "normal", &[0.0, 1.0, 0.0]);
        set(schema, row, "speed", &[speed]);
        set(schema, row, "approachSpeed", &[speed]);
        set(schema, row, "impulse", &[0.2 * speed]);
        set(schema, row, "mass", &[0.2]);
        set(schema, row, "momentum", &[0.2 * speed]);
        set(schema, row, "incidence", &[1.0]);
        set(schema, row, "force", &[(1.0 - p) * 10.0]);
        set(schema, row, "contacts", &[1.0]);
        set(schema, row, "partSpeed", &[0.5 * speed]);
    } else {
        // Across the range the schema declares for a position: 0 to 1 for a pointer, -0.5 to
        // 0.5 for a touch (Channels.md §2.1).
        let (least, most) = schema.field("position").and_then(|f| f.range).unwrap_or((0.0, 1.0));
        let y = least + pitch_like * (most - least);
        set(schema, row, "startPosition", &[least, y, 0.0]);
        set(schema, row, "position", &[least + p * (most - least), y, 0.0]);
        set(schema, row, "velocity", &[1.0 / length as f32, 0.0, 0.0]);
        set(schema, row, "speed", &[1.0 / length as f32]);
        set(schema, row, "distance", &[p]);
        set(schema, row, "depth", &[0.02 * (std::f32::consts::PI * p).sin()]);
        set(schema, row, "pressure", &[(std::f32::consts::PI * p).sin()]);
        set(schema, row, "partSpeed", &[0.3]);
    }
    t >= length
}

fn field_names(schema: &Schema, d: &Demand) -> String {
    schema.fields.iter().enumerate().filter(|(i, _)| d.asks(*i)).map(|(_, f)| f.name.as_str()).collect::<Vec<_>>().join(", ")
}

/// Writes the fields of `set` that the demand asks for.
fn write_fields(w: &mut StreamsWriter, schema: &Schema, s: &mut OutStream, fields: impl Iterator<Item = usize>) {
    for i in fields {
        let f = &schema.fields[i];
        w.field(i as u8, &s.row[f.offset..f.offset + f.width]);
        s.sent[f.offset..f.offset + f.width].copy_from_slice(&s.row[f.offset..f.offset + f.width]);
        s.told.insert(i);
    }
}

fn step(peer: &Peer, sh: &mut Shared, every: f64, start: Instant, w: &mut StreamsWriter) {
    let now = peer.hub_now();
    let n = sh.schema.fields.len();
    let wanted = sh.demand.wanted;
    let asked = |i: usize| sh.demand.asks(i);
    let modes: Vec<u8> = sh.schema.fields.iter().map(|f| f.mode).collect();
    w.begin_frame(sh.feed, 0, now);
    // The script, which plays whether or not the hub wants it.
    let elapsed = start.elapsed().as_secs_f64();
    let due = (elapsed / every) as u64;
    if sh.stream.is_none() && due >= sh.stroke {
        sh.stroke = due + 1;
        let mut row = vec![0.0; sh.schema.width];
        sh.schema.write_defaults(&mut row);
        sh.next_number += 1;
        let mut s = OutStream { number: sh.next_number, begin: now, sent: row.clone(), row, told: FieldSet::default() };
        play(&sh.schema, sh.stroke, 0.0, &mut s.row);
        if wanted {
            w.record(record_kind::BEGIN, s.number, now, 0);
            write_fields(w, &sh.schema, &mut s, (0..n).filter(|&i| asked(i) && modes[i] != field_mode::FINAL));
        }
        sh.stream = Some(s);
    } else if let Some(s) = sh.stream.as_mut() {
        let t = (now - s.begin) as f64 / 1e6;
        let ended = play(&sh.schema, sh.stroke, t, &mut s.row);
        if wanted {
            // Sets: the changed fields, and those newly demanded, at the demand's rate; all
            // that waits goes before an end.
            let interval = 1_000_000 / sh.demand.effective_rate() as i64;
            if ended || now - sh.last_sets >= interval {
                let changed: Vec<usize> = (0..n)
                    .filter(|&i| asked(i) && modes[i] != field_mode::FINAL)
                    .filter(|&i| {
                        let f = &sh.schema.fields[i];
                        !s.told.contains(i) || s.row[f.offset..f.offset + f.width] != s.sent[f.offset..f.offset + f.width]
                    })
                    .collect();
                if !changed.is_empty() {
                    w.record(record_kind::SET, s.number, now, 0);
                    write_fields(w, &sh.schema, s, changed.into_iter());
                    sh.last_sets = now;
                }
            }
            if ended {
                w.record(record_kind::END, s.number, now, end_reason::RELEASED);
                write_fields(w, &sh.schema, s, (0..n).filter(|&i| asked(i) && modes[i] == field_mode::FINAL));
            }
        }
        if ended {
            sh.stream = None;
        }
    }
    if !w.is_empty() {
        // The header's sequence: the feed's next.
        let seq = sh.sent_frames as u32;
        w.buf[4..8].copy_from_slice(&seq.to_le_bytes());
        sh.sent_frames += 1;
        let frame = Frame::decode(w.bytes()).expect("a frame of our own");
        let _ = peer.send(&frame);
    }
}

fn parse_pair(s: &str) -> (String, String) {
    match s.split_once(':') {
        Some((a, b)) => (a.to_string(), b.to_string()),
        None => (s.to_string(), s.to_string()),
    }
}

fn declare(peer: &Peer, name: &str, channel: &str, schema: &Schema, access: u8) -> Option<u16> {
    let full = format!("channel/{}/{channel}", link_hub_core::hub::owner_segment(name));
    let d = schema.to_description(access, 16);
    peer.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: full.clone(), channel: Some(d) })).ok()?;
    peer.wait_for(Duration::from_secs(2), |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == full && e.flags & feed_flags::REMOVED == 0 && e.flags & feed_flags::YOURS != 0).map(|e| e.id),
        _ => None,
    })
}

fn main() {
    let args = Args::parse();
    let peer = match Peer::connect(&args.address, hello(role::CLIENT, &args.name, "link-probe"), Duration::from_secs(2)) {
        Ok(p) => p,
        Err(e) => {
            eprintln!("link-probe: cannot reach a hub at {}: {e}", args.address);
            std::process::exit(1);
        }
    };
    let _ = peer.send_connection(Body::Describe(vec![
        ("product".into(), "link-probe".into()),
        ("product.version".into(), env!("CARGO_PKG_VERSION").into()),
        ("os".into(), std::env::consts::OS.into()),
    ]));
    peer.synchronise(8);
    println!("link-probe: {} connected to {} as peer {}", args.name, peer.welcome.hub_name, peer.welcome.peer_id);
    let mut shared = Vec::new();
    for s in &args.share {
        let (schema, channel) = parse_pair(s);
        let Some(sc) = schema_of(&schema).filter(|x| matches!(x.name.as_str(), "touch" | "pointer" | "collision")) else {
            eprintln!("link-probe: no script plays a channel of schema '{schema}'");
            continue;
        };
        match declare(&peer, &args.name, &channel, &sc, access::READABLE) {
            Some(feed) => {
                println!("shares {channel} ({schema}) as feed {feed}");
                shared.push(Shared { feed, channel, schema: sc, demand: Demand::none(), stream: None, next_number: 0, stroke: 0, last_sets: i64::MIN / 2, sent_frames: 0 });
            }
            None => eprintln!("link-probe: the hub refused the channel {channel}"),
        }
    }
    let mut taken = Vec::new();
    for s in &args.take {
        let (schema, channel) = parse_pair(s);
        let Some(sc) = schema_of(&schema) else {
            eprintln!("link-probe: no schema '{schema}'");
            continue;
        };
        match declare(&peer, &args.name, &channel, &sc, access::WRITABLE) {
            Some(feed) => {
                println!("takes {channel} ({schema}) as feed {feed}");
                taken.push(Taken { feed, channel, schema: sc, records: 0, delays: Vec::new() });
            }
            None => eprintln!("link-probe: the hub refused the channel {channel}"),
        }
    }
    let start = Instant::now();
    let mut w = StreamsWriter::new();
    let mut next_summary = Instant::now() + Duration::from_secs(1);
    let mut tick: u32 = 0;
    loop {
        if args.run_for.map(|s| start.elapsed().as_secs_f64() >= s).unwrap_or(false) || !peer.is_connected() {
            break;
        }
        while let Some(f) = peer.try_recv() {
            match f.body {
                Body::Demand(d) => {
                    if let Some(sh) = shared.iter_mut().find(|s| s.feed == f.feed) {
                        println!("demand on {}: {} at {} a second, fields [{}]", sh.channel, if d.wanted { "wanted" } else { "not wanted" }, d.effective_rate(), field_names(&sh.schema, &d));
                        let newly = d.wanted && !sh.demand.wanted;
                        sh.demand = d;
                        if newly {
                            // Newly wanted with a stream in flight: it begins now (Protocol §16.3).
                            if let Some(s) = sh.stream.as_mut() {
                                s.told = FieldSet::default();
                                s.begin = peer.hub_now();
                            }
                            if let Some(mut s) = sh.stream.take() {
                                let now = peer.hub_now();
                                w.begin_frame(sh.feed, sh.sent_frames as u32, now);
                                w.record(record_kind::BEGIN, s.number, now, 0);
                                let n = sh.schema.fields.len();
                                let modes: Vec<u8> = sh.schema.fields.iter().map(|x| x.mode).collect();
                                let dm = sh.demand.clone();
                                write_fields(&mut w, &sh.schema, &mut s, (0..n).filter(|&i| dm.asks(i) && modes[i] != field_mode::FINAL));
                                sh.sent_frames += 1;
                                let _ = peer.send(&Frame::decode(w.bytes()).unwrap());
                                sh.stream = Some(s);
                            }
                        }
                    }
                }
                Body::Streams(s) => {
                    if let Some(t) = taken.iter_mut().find(|t| t.feed == f.feed) {
                        let now = peer.hub_now();
                        for r in &s.records {
                            let at = s.base_time + r.offset as i64;
                            t.records += 1;
                            t.delays.push(now - at);
                            if !args.quiet {
                                let kind = ["", "begin", "set", "end"][r.kind as usize % 4];
                                let fields: Vec<String> = r.fields.iter().map(|x| format!("{}={:?}", t.schema.fields.get(x.index as usize).map(|f| f.name.as_str()).unwrap_or("?"), x.values)).collect();
                                let reason = if r.kind == record_kind::END { format!(" reason {}", r.reason) } else { String::new() };
                                println!("{} {kind} {}{reason} after {:.2} ms: {}", t.channel, r.stream, (now - at) as f64 / 1000.0, fields.join(" "));
                            }
                        }
                    }
                }
                Body::Goodbye(r) => {
                    println!("the hub said goodbye: {}", r.text);
                    return;
                }
                _ => {}
            }
        }
        for sh in shared.iter_mut() {
            step(&peer, sh, args.every, start, &mut w);
        }
        if tick % 100 == 0 {
            let _ = peer.ping();
        }
        tick = tick.wrapping_add(1);
        if Instant::now() >= next_summary {
            next_summary += Duration::from_secs(1);
            for t in taken.iter_mut() {
                if t.delays.is_empty() {
                    continue;
                }
                t.delays.sort();
                let median = t.delays[t.delays.len() / 2] as f64 / 1000.0;
                let max = *t.delays.last().unwrap() as f64 / 1000.0;
                println!("{}: {} records, delay median {median:.2} ms, max {max:.2} ms", t.channel, t.records);
                t.delays.clear();
            }
        }
        std::thread::sleep(Duration::from_millis(10));
    }
    peer.close();
}

#[cfg(test)]
mod tests {
    use super::*;

    /// D23: what the script plays stays within the ranges its schema declares.
    #[test]
    fn the_scripted_strokes_stay_within_the_declared_ranges() {
        for name in ["pointer", "touch", "collision", "pitchedPointer", "pitchedTouch", "pitchedCollision"] {
            let schema = Schema::known(name).unwrap();
            let mut row = vec![0.0; schema.width];
            schema.write_defaults(&mut row);
            for stroke in 0..8 {
                for step in 0..=20 {
                    play(&schema, stroke, step as f64 * 0.08, &mut row);
                    for f in &schema.fields {
                        let Some((least, most)) = f.range else { continue };
                        for v in &row[f.offset..f.offset + f.width] {
                            assert!(*v >= least - 1e-6 && *v <= most + 1e-6, "{name}.{} is {v}, outside {least}..{most}", f.name);
                        }
                    }
                }
            }
        }
    }
}
