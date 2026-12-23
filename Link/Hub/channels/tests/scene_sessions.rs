//! The hub sessions of the Unity scenes of Phase 3 (plan M9), in `Link/Sessions`, read as the hub reads
//! them: every route of each binds with no error when its clients share what it names, and its
//! mapping has no error; with one client of `4 Two Clients` gone, its routes say which; and the
//! mapping of `3 Loopback Mapping` gives what its scene shows, worked out by hand; the routes of
//! `5 Touch To MPE` and `6 Strikes To Notes` carry the default mappings of Channels.md §8.4 into
//! a hub channel that a note output plays.
//!
//! The sessions of the scenes of Link Phase 4 (plan §5.12) hold graphs: each route's graph is the
//! file of `Link/Graphs` the scene's map works, and binds with no error.
//!
//! The files are written there by `LinkPhase3Builder` and `LinkPhase4Builder` in the Unity
//! project; build them again after changing a builder.

use link_channels::*;
use link_protocol::channel::{record_kind, StreamsReader};
use link_protocol::HEADER_SIZE;
use std::path::{Path, PathBuf};

fn scenes() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Sessions")
}

fn session(name: &str) -> SessionJson {
    let path = scenes().join(format!("{name}.hubsession.json"));
    let text = std::fs::read_to_string(&path).unwrap_or_else(|e| panic!("{}: {e}: build it with Sonosthesia/Link/Phase 3 (or 4)/Create All", path.display()));
    SessionJson::parse(&text).unwrap_or_else(|e| panic!("{}: {e}", path.display()))
}

/// The channels the clients of a session share when every one of them is there: each route's
/// source readable and destination writable, with the schemas the session saved.
fn shared(s: &SessionJson, without: Option<&str>) -> Vec<SharedChannel> {
    let mut v: Vec<SharedChannel> = Vec::new();
    let mut feed = 1u16;
    for r in &s.routes {
        for (end, readable) in [(&r.from, true), (&r.to, false)] {
            if Some(end.owner.as_str()) == without {
                continue;
            }
            if let Some(c) = v.iter_mut().find(|c| c.owner == end.owner && c.channel == end.channel) {
                c.readable |= readable;
                c.writable |= !readable;
                continue;
            }
            v.push(SharedChannel {
                owner: end.owner.clone(),
                channel: end.channel.clone(),
                readable,
                writable: !readable,
                schema: Schema::from_json(&end.schema).unwrap_or_else(|| panic!("{}: the schema of {}/{}", r.name, end.owner, end.channel)),
                feed,
            });
            feed += 1;
        }
    }
    v
}

const SESSIONS: [&str; 6] = ["2 Shared Channels", "3 Loopback Mapping", "4 Two Clients", "5 Touch To MPE", "6 Strikes To Notes", "7 Channel Latency"];

#[test]
fn every_scene_session_binds_with_its_clients_there() {
    for name in SESSIONS {
        let s = session(name);
        assert!(!s.routes.is_empty(), "{name}: no route");
        let channels = shared(&s, None);
        for r in &s.routes {
            let b = bind(r, &channels);
            assert!(b.bound() && b.errors.is_empty(), "{name} / {}: {:?}", r.name, b.errors);
            let run = RouteRun::new(r, Schema::from_json(&r.from.schema).unwrap(), Schema::from_json(&r.to.schema).unwrap());
            assert!(run.conversion_errors.is_empty(), "{name} / {}: {:?}", r.name, run.conversion_errors);
        }
        let again = SessionJson::parse(&s.to_text()).unwrap();
        assert_eq!(again, s, "{name}: written back as read");
    }
}

#[test]
fn two_clients_with_one_gone_shows_the_other_missing() {
    let s = session("4 Two Clients");
    let channels = shared(&s, Some("Right"));
    assert_eq!(s.routes.len(), 2);
    for r in &s.routes {
        let b = bind(r, &channels);
        assert!(!b.bound(), "{}", r.name);
        assert_eq!(b.codes(), vec!["missing-client"], "{}: {:?}", r.name, b.errors);
    }
}

fn decode(frame: &[u8], to: &Schema) -> Vec<(u8, Vec<(String, Vec<f32>)>)> {
    let (_, reader) = StreamsReader::new(&frame[HEADER_SIZE..]).unwrap();
    reader.map(|r| (r.kind, r.fields().map(|f| (to.fields[f.index as usize].name.clone(), (0..f.len()).map(|i| f.get(i)).collect())).collect())).collect()
}

fn value<'a>(fields: &'a [(String, Vec<f32>)], name: &str) -> Option<&'a [f32]> {
    fields.iter().find(|f| f.0 == name).map(|f| f.1.as_slice())
}

fn near(a: &[f32], b: &[f32]) -> bool {
    a.len() == b.len() && a.iter().zip(b).all(|(x, y)| (x - y).abs() < 1e-4)
}

/// A strike at 3 m/s with an impulse of 0.5, then two sets as the ball rests: at its begin, where
/// is its point, size = 0.08 + 3/6 × 0.72 = 0.44, level = 0.15 + √0.25 × 0.85 = 0.575, tint =
/// (0.625, 0.55, 0.625, 1); 0.75 s on, the age gives m = 1 − 0.5 × 0.75 = 0.625 and size 0.275;
/// 3 s on, m = 0.25 and size 0.11. Nothing else is sent at a set: the rest read fixed fields.
#[test]
fn the_loopback_mapping_gives_what_its_scene_shows() {
    let s = session("3 Loopback Mapping");
    let r = s.route("strike to glow").expect("the route");
    let from = Schema::from_json(&r.from.schema).unwrap();
    let to = Schema::from_json(&r.to.schema).unwrap();
    assert_eq!((from.name.as_str(), to.name.as_str()), ("collision", "glow"));
    let mut run = RouteRun::new(r, from.clone(), to.clone());
    let mut defaults = vec![0.0; from.width];
    from.write_defaults(&mut defaults);
    let mut table = StreamTable::new(defaults, 4);
    let mut next = 1u32;
    let mut out = OutFrame::new();
    let put = |table: &mut StreamTable, slot: usize, name: &str, v: &[f32]| {
        let f = from.field(name).unwrap();
        table.slot_mut(slot).values[f.offset..f.offset + v.len()].copy_from_slice(v);
    };

    let slot = table.begin(7, 0);
    put(&mut table, slot, "point", &[0.5, 0.0, -0.25]);
    put(&mut table, slot, "approachSpeed", &[3.0]);
    put(&mut table, slot, "impulse", &[0.5]);
    put(&mut table, slot, "contacts", &[1.0]);
    let row = table.slot(slot).values.clone();
    run.on_begin(7, 0, &row, &mut next, &mut out);
    let begin = decode(out.bytes().expect("a begin"), &to);
    assert_eq!(begin.len(), 1);
    assert_eq!(begin[0].0, record_kind::BEGIN);
    let f = &begin[0].1;
    assert!(near(value(f, "where").unwrap(), &[0.5, 0.0, -0.25]), "{f:?}");
    assert!(near(value(f, "size").unwrap(), &[0.44]), "{f:?}");
    assert!(near(value(f, "level").unwrap(), &[0.575]), "{f:?}");
    assert!(near(value(f, "tint").unwrap(), &[0.625, 0.55, 0.625, 1.0]), "{f:?}");

    let mut contacts = FieldSet::default();
    contacts.insert(from.index("contacts").unwrap());
    for (time, size) in [(750_000i64, 0.275f32), (3_000_000, 0.11)] {
        put(&mut table, slot, "contacts", &[2.0]);
        let row = table.slot(slot).values.clone();
        out.clear();
        run.on_set(7, time, &row, &contacts, &mut out);
        let set = decode(out.bytes().expect("a set"), &to);
        assert_eq!(set.len(), 1);
        assert_eq!(set[0].1.len(), 1, "only the size: {:?}", set[0].1);
        assert!(near(value(&set[0].1, "size").unwrap(), &[size]), "at {time}: {:?}", set[0].1);
    }
}

/// Scene 3 with a client that shares its strikes and not its glows (link-probe in its place):
/// the route says which channel is missing, and whose.
#[test]
fn the_loopback_without_its_glows_names_the_missing_channel() {
    let s = session("3 Loopback Mapping");
    let r = s.route("strike to glow").unwrap();
    let channels: Vec<SharedChannel> = shared(&s, None).into_iter().filter(|c| c.channel == "strike").collect();
    let b = bind(r, &channels);
    assert!(!b.bound());
    assert_eq!(b.codes(), vec!["missing-channel"]);
    assert_eq!(b.errors[0].text, "'Loopback Mapping' shares no channel 'glow'");
}

/// Two JSON values alike, numbers within a millionth: `defaults.rs` writes its numbers as f32
/// made f64, the builder as written.
fn alike(a: &serde_json::Value, b: &serde_json::Value) -> bool {
    use serde_json::Value as J;
    match (a, b) {
        (J::Number(x), J::Number(y)) => (x.as_f64().unwrap() - y.as_f64().unwrap()).abs() < 1e-6,
        (J::Array(x), J::Array(y)) => x.len() == y.len() && x.iter().zip(y).all(|(p, q)| alike(p, q)),
        (J::Object(x), J::Object(y)) => x.len() == y.len() && x.iter().all(|(k, v)| y.get(k).is_some_and(|w| alike(v, w))),
        _ => a == b,
    }
}

#[test]
fn the_note_scenes_carry_the_default_mappings_into_a_played_hub_channel() {
    for (name, routes, output, mode) in [
        ("5 Touch To MPE", vec!["keys to notes", "pads to notes"], "touch mpe", "mpe"),
        ("6 Strikes To Notes", vec!["strikes to notes"], "bars", "plain"),
        ("7 Channel Latency", vec!["pad back", "strikes to notes"], "latency notes", "plain"),
    ] {
        let s = session(name);
        assert_eq!(s.hub_channels.len(), 1, "{name}");
        let notes = &s.hub_channels[0];
        assert_eq!((notes.channel.as_str(), notes.schema().unwrap().name.as_str()), ("notes", "note"), "{name}");
        assert_eq!(s.note_outputs.len(), 1, "{name}");
        let o = &s.note_outputs[0];
        assert_eq!((o.name.as_str(), o.channel.as_str(), o.port.as_str(), o.mode.as_str()), (output, "notes", "Link Notes", mode), "{name}");
        assert_eq!(s.routes.iter().map(|r| r.name.as_str()).collect::<Vec<_>>(), routes, "{name}");
        // Scene 7's route back to its own pad is not a route to notes.
        for r in s.routes.iter().filter(|r| r.to.owner == "hub" || !name.starts_with('7')) {
            assert_eq!((r.to.owner.as_str(), r.to.channel.as_str()), ("hub", "notes"), "{name} / {}", r.name);
            let from = Schema::from_json(&r.from.schema).unwrap();
            assert!(from.name.starts_with("pitched"), "{name} / {}: {}", r.name, from.name);
            let want = defaults::note_mapping(&from).unwrap();
            let have = serde_json::to_value(&r.mapping.as_ref().unwrap().assignments).unwrap();
            let want = serde_json::to_value(&want.assignments).unwrap();
            assert!(alike(&have, &want), "{name} / {}: the builder's mapping is not the default\n{have}\n{want}", r.name);
        }
    }
}

/// The sessions of the scenes of Phase 4, each route with the file of `Link/Graphs` it holds.
const PHASE4: [(&str, &[(&str, &str)]); 4] = [
    ("1 Strike Envelopes", &[("strike glow", "strike glow")]),
    ("2 Tracked Touch", &[("touch level", "touch level")]),
    ("3 Curves And Ranges", &[("pad glow", "pad glow"), ("centred glow", "pad glow")]),
    ("4 One Graph Two Places", &[("pad echo", "pad echo")]),
];

#[test]
fn every_phase4_session_holds_the_graph_file_its_scene_works_and_binds() {
    let graphs = scenes().join("../Graphs");
    for (name, routes) in PHASE4 {
        let s = session(name);
        assert_eq!(s.version, 2, "{name}: a session of graphs");
        let channels = shared(&s, None);
        for (route, file) in routes {
            let r = s.routes.iter().find(|r| r.name == *route).unwrap_or_else(|| panic!("{name}: no route '{route}'"));
            let path = graphs.join(format!("{file}.linkgraph.json"));
            let text = std::fs::read_to_string(&path).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
            let f = GraphFile::parse(&text).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
            let held = serde_json::to_value(r.graph.as_ref().unwrap_or_else(|| panic!("{name} / {route}: no graph"))).unwrap();
            assert!(alike(&held, &serde_json::to_value(&f.graph).unwrap()), "{name} / {route}: the graph of '{file}'");
            assert!(r.tick > 0, "{name} / {route}: a graph of time is ticked");
            let b = bind(r, &channels);
            assert!(b.bound() && b.errors.is_empty(), "{name} / {route}: {:?}", b.errors);
        }
        let again = SessionJson::parse(&s.to_text()).unwrap();
        assert_eq!(again, s, "{name}: written back as read");
    }
}
