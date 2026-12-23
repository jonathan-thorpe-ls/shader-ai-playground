//! Records the summaries the window's tests and its capture harness play (plan §5.7, D27):
//! a hub with three peers, channels of each access, a route bound and one whose client is
//! missing, a watched channel with streams in flight, and the hub's own test-pattern channel.
//! Two summaries a few frames apart, so that a test can feed one after the other.
//!
//! Ignored; run it when the summary changes:
//! `cargo test -p link-hub-core --test window_fixtures -- --ignored`
//! It writes `Link/Hub/app/tests/fixtures/channels-1.json` and `channels-2.json`.

use link_channels::{EndJson, RouteJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::path::PathBuf;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn connect(hub: &Hub, name: &str, application: &str, kind: u8, about: &[(&str, &str)]) -> Peer {
    let mut h = hello(role::CLIENT, name, application);
    h.peer_kind = Some(kind);
    let p = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).unwrap();
    p.send_connection(Body::Describe(about.iter().map(|(k, v)| (k.to_string(), v.to_string())).collect())).unwrap();
    p
}

fn touch_like() -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access: access::READABLE,
        streams: 32,
        schema: "pad".into(),
        fields: vec![
            FieldDescription::new("source", ID, FIXED),
            FieldDescription::new("position", VECTOR2, CHANGING),
            FieldDescription::new("pressure", FLOAT, CHANGING),
            FieldDescription::new("speed", FLOAT, CHANGING),
            FieldDescription::new("partSpeed", FLOAT, FINAL),
        ],
    }
}

fn lights(access: u8) -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access,
        streams: 16,
        schema: "lights".into(),
        fields: vec![FieldDescription::new("key", ID, FIXED), FieldDescription::new("level", FLOAT, CHANGING), FieldDescription::new("tint", COLOUR, CHANGING), FieldDescription::new("fade", FLOAT, FINAL)],
    }
}

fn declare(p: &Peer, owner: &str, channel: &str, d: ChannelDescription) -> u16 {
    let name = format!("channel/{owner}/{channel}");
    p.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: name.clone(), channel: Some(d) })).unwrap();
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0 && e.flags & feed_flags::REMOVED == 0).map(|e| e.id),
        _ => None,
    })
    .unwrap_or_else(|| panic!("{name} not declared"))
}

fn rec(kind: u8, stream: u32, fields: &[(u8, &[f32])]) -> StreamRecord {
    StreamRecord { kind, stream, offset: 0, reason: 0, fields: fields.iter().map(|(i, v)| FieldValue { index: *i, values: v.to_vec() }).collect() }
}

fn send(p: &Peer, feed: u16, records: Vec<StreamRecord>) {
    p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records })).unwrap();
}

fn wait_until(mut f: impl FnMut() -> bool) -> bool {
    let until = Instant::now() + T;
    while Instant::now() < until {
        if f() {
            return true;
        }
        std::thread::sleep(Duration::from_millis(5));
    }
    false
}

fn route(name: &str, from: (&str, &str), to: (&str, &str), mapping: serde_json::Value) -> RouteJson {
    let mut r = RouteJson::new(name, EndJson { owner: from.0.into(), channel: from.1.into(), ..Default::default() }, EndJson { owner: to.0.into(), channel: to.1.into(), ..Default::default() });
    r.mapping = serde_json::from_value(mapping).unwrap();
    r
}

fn write(name: &str, hub: &Hub) {
    let dir = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../app/tests/fixtures");
    std::fs::create_dir_all(&dir).unwrap();
    let text = serde_json::to_string_pretty(&hub.summary()).unwrap();
    std::fs::write(dir.join(name), text + "\n").unwrap();
}

#[test]
#[ignore]
fn record_the_windows_summaries() {
    let config = HubConfig {
        name: "Studio Hub".into(),
        hub_id: 0x5EED,
        port: 0,
        discovery: false,
        local_only: true,
        open_inputs: vec![],
        open_outputs: vec![],
        test_pattern: true,
        session_dir: None,
        ..Default::default()
    };
    let hub = Hub::start(config, Arc::new(ScriptedBackend::new())).unwrap();
    hub.set_hub_session_name("Window");

    let left = connect(&hub, "Left", "Pad Scene", peer_kind::ENGINE, &[
        ("engine", "Unity"), ("engine.version", "6000.7.0f1"), ("mode", "play mode"), ("platform", "OSXEditor"), ("product", "Pad Scene"), ("scene", "2 Shared Channels"),
    ]);
    let right = connect(&hub, "Right", "link-probe 0.2", peer_kind::TOOL, &[("product", "link-probe"), ("product.version", "0.2")]);
    let live = connect(&hub, "Live", "Ableton Live 11.3", peer_kind::WORKSTATION, &[("product", "Ableton Live"), ("product.version", "11.3.43"), ("platform", "macOS")]);
    left.synchronise(3);
    let pad = declare(&left, "Left", "pad", touch_like());
    let back = declare(&left, "Left", "echo", lights(access::READABLE | access::WRITABLE));
    let _lights = declare(&right, "Right", "lights", lights(access::WRITABLE));
    let _macros = declare(&live, "Live", "macros", lights(access::READABLE));

    hub.set_route(route("pad to lights", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [
        { "to": "level", "kind": "curve", "from": "pressure", "in": [0, 1], "out": [0, 10], "curve": { "type": "power", "exponent": 2 } },
        { "to": "key", "kind": "copy", "from": "source" },
        { "to": "tint", "kind": "constant", "value": [1, 0.5, 0.2, 1] },
        { "to": "fade", "kind": "copy", "from": "partSpeed" } ] })))
    .unwrap();
    hub.set_route(route("pad to the studio", ("Left", "pad"), ("Studio", "lights"), serde_json::json!({ "assignments": [] }))).unwrap();
    hub.watch_channel(Some(pad));

    // Two strokes in flight on the watched pad, and one echo.
    send(&left, pad, vec![
        rec(record_kind::BEGIN, 1, &[(0, &[1.0]), (1, &[0.25, 0.5]), (2, &[0.8]), (3, &[0.1])]),
        rec(record_kind::BEGIN, 2, &[(0, &[2.0]), (1, &[0.7, 0.2]), (2, &[0.3]), (3, &[0.4])]),
    ]);
    send(&left, back, vec![rec(record_kind::BEGIN, 5, &[(0, &[9.0]), (1, &[0.5])])]);
    assert!(wait_until(|| hub.summary().channels.watched.map(|w| w.streams.len() == 2).unwrap_or(false)));
    std::thread::sleep(Duration::from_millis(300));
    write("channels-1.json", &hub);

    send(&left, pad, vec![
        rec(record_kind::SET, 1, &[(1, &[0.3, 0.55]), (2, &[0.6]), (3, &[0.2])]),
        rec(record_kind::SET, 2, &[(1, &[0.65, 0.25]), (2, &[0.5]), (3, &[0.3])]),
    ]);
    std::thread::sleep(Duration::from_millis(150));
    write("channels-2.json", &hub);
    hub.stop();
}

/// The Notes tab's summaries (plan M11): a scene that shares pitched strikes, the hub channel
/// `notes`, an MPE output on a port that is there with two notes sounding, and a plain output
/// whose port is missing. Writes `notes-1.json` and `notes-2.json`.
#[test]
#[ignore]
fn record_the_notes_summaries() {
    use link_channels::{HubChannelJson, NoteOutputJson, Schema};
    let config = HubConfig { name: "Studio Hub".into(), hub_id: 0x5EED, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], session_dir: None, ..Default::default() };
    let backend = ScriptedBackend::new();
    backend.add_output("IAC Driver Bus 1");
    let hub = Hub::start(config, Arc::new(backend.clone())).unwrap();
    hub.set_hub_session_name("Strikes To Notes");
    let bars = connect(&hub, "Strikes To Notes", "Strikes Scene", peer_kind::ENGINE, &[("engine", "Unity"), ("mode", "play mode"), ("scene", "6 Strikes To Notes")]);
    let schema = Schema::known("pitchedCollision").unwrap();
    let strikes = declare(&bars, "Strikes To Notes", "strikes", schema.to_description(access::READABLE, 16));
    let _touch = declare(&bars, "Strikes To Notes", "keys", Schema::known("pitchedTouch").unwrap().to_description(access::READABLE, 16));
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    hub.set_note_output(NoteOutputJson::new("bars", "notes", "IAC Driver Bus 1")).unwrap();
    let mut plain = NoteOutputJson::new("a synth", "notes", "Prophet");
    plain.mode = "plain".into();
    plain.midi_channel = 2;
    hub.set_note_output(plain).unwrap();
    hub.make_note_route("strikes to notes", "Strikes To Notes", "strikes", "notes").unwrap();
    bars.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == strikes && d.wanted => Some(()),
        _ => None,
    })
    .unwrap();
    let i = |n: &str| schema.index(n).unwrap() as u8;
    send(&bars, strikes, vec![
        rec(record_kind::BEGIN, 1, &[(i("pitch"), &[60.0]), (i("momentum"), &[1.2]), (i("incidence"), &[0.9]), (i("force"), &[6.0])]),
        rec(record_kind::BEGIN, 2, &[(i("pitch"), &[67.0]), (i("momentum"), &[0.4]), (i("incidence"), &[1.0]), (i("force"), &[2.0])]),
    ]);
    assert!(wait_until(|| hub.summary().channels.note_outputs.iter().any(|o| o.notes.len() == 2)));
    std::thread::sleep(Duration::from_millis(200));
    write("notes-1.json", &hub);
    send(&bars, strikes, vec![
        rec(record_kind::SET, 1, &[(i("force"), &[12.0]), (i("twist"), &[30.0])]),
        rec(record_kind::SET, 2, &[(i("force"), &[1.0])]),
    ]);
    std::thread::sleep(Duration::from_millis(150));
    write("notes-2.json", &hub);
    hub.stop();
}

/// The graph view's summaries (Phase 4, M5): the pad declares ranges; "pad to lights" is a
/// graph (a curve of keys, an envelope through a gradient, a smoother that reaches nothing),
/// probed on two strokes; "pad to the studio" is of the earlier form, its client missing.
/// Writes `graph-1.json` and `graph-2.json`, `graph-routes.json` (what `route_graph` answers
/// for each route, by name) and `graph-templates.json` (what `graph_templates` answers).
#[test]
#[ignore]
fn record_the_graph_summaries() {
    let config = HubConfig { name: "Studio Hub".into(), hub_id: 0x5EED, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], session_dir: None, ..Default::default() };
    let hub = Hub::start(config, Arc::new(ScriptedBackend::new())).unwrap();
    hub.set_hub_session_name("Graphs");
    let left = connect(&hub, "Left", "Pad Scene", peer_kind::ENGINE, &[("engine", "Unity"), ("scene", "3 Loopback Mapping")]);
    let right = connect(&hub, "Right", "link-probe 0.3", peer_kind::TOOL, &[("product", "link-probe")]);
    left.synchronise(3);
    let mut d = touch_like();
    d.ranges = vec![FieldRange { index: 1, least: -0.5, most: 0.5 }, FieldRange { index: 2, least: 0.0, most: 1.0 }, FieldRange { index: 3, least: 0.0, most: 2.0 }];
    let pad = declare(&left, "Left", "pad", d);
    let _lights = declare(&right, "Right", "lights", lights(access::WRITABLE));
    let mut r = RouteJson::new("pad to lights", EndJson { owner: "Left".into(), channel: "pad".into(), ..Default::default() }, EndJson { owner: "Right".into(), channel: "lights".into(), ..Default::default() });
    r.graph = Some(
        serde_json::from_value(serde_json::json!({
            "nodes": [
                { "id": "source", "type": "source", "at": [0, 0] },
                { "id": "stream", "type": "stream", "at": [0, 220] },
                { "id": "curve", "type": "curve", "at": [300, 0], "options": { "in": "declared", "out": [0, 10], "keys": [
                    { "t": 0, "v": 0, "out": 0.5 }, { "t": 0.6, "v": 0.8, "in": 1, "out": 1 }, { "t": 1, "v": 1, "in": 0 } ] } },
                { "id": "env", "type": "envelope", "at": [300, 200], "options": { "attack": 0.05, "decay": 0.2, "sustain": 0.6, "hold": 0.1, "release": 0.5 } },
                { "id": "glow", "type": "gradient", "at": [560, 200], "options": { "stops": [[0, 0.1, 0.1, 0.3, 1], [0.5, 1, 0.4, 0.1, 1], [1, 1, 1, 0.8, 1]] } },
                { "id": "calm", "type": "smooth", "at": [560, 330], "options": { "rise": 0.1, "fall": 0.4 } },
                { "id": "destination", "type": "destination", "at": [820, 0] } ],
            "wires": [
                { "from": "source.pressure", "to": "curve.value" },
                { "from": "curve.value", "to": "destination.level" },
                { "from": "source.pressure", "to": "env.amplitude" },
                { "from": "env.weight", "to": "glow.value" },
                { "from": "glow.value", "to": "destination.tint" },
                { "from": "source.source", "to": "destination.key" },
                { "from": "source.partSpeed", "to": "destination.fade" },
                { "from": "source.speed", "to": "calm.value" } ] }))
        .unwrap(),
    );
    hub.set_route(r).unwrap();
    hub.set_route(route("pad to the studio", ("Left", "pad"), ("Studio", "lights"), serde_json::json!({ "assignments": [
        { "to": "level", "kind": "remap", "from": "speed", "in": [0, 2], "out": [0, 1] } ] })))
    .unwrap();
    hub.watch_channel(Some(pad));
    hub.watch_graph(Some("pad to lights".into()), None);
    send(&left, pad, vec![
        rec(record_kind::BEGIN, 1, &[(0, &[1.0]), (1, &[0.25, 0.5]), (2, &[0.8]), (3, &[0.1])]),
        rec(record_kind::BEGIN, 2, &[(0, &[2.0]), (1, &[0.1, -0.2]), (2, &[0.3]), (3, &[0.4])]),
    ]);
    assert!(wait_until(|| hub.summary().channels.graph_probe.map(|p| p.stream.is_some()).unwrap_or(false)));
    std::thread::sleep(Duration::from_millis(120));
    write("graph-1.json", &hub);
    send(&left, pad, vec![rec(record_kind::SET, 2, &[(1, &[0.15, -0.1]), (2, &[0.55]), (3, &[0.6])])]);
    std::thread::sleep(Duration::from_millis(150));
    write("graph-2.json", &hub);
    let graphs: serde_json::Map<String, serde_json::Value> = ["pad to lights", "pad to the studio"].iter().map(|n| (n.to_string(), serde_json::to_value(hub.route_graph(n).unwrap()).unwrap())).collect();
    let dir = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../app/tests/fixtures");
    std::fs::write(dir.join("graph-routes.json"), serde_json::to_string_pretty(&graphs).unwrap() + "\n").unwrap();
    // What `graph_templates` answers: the six of notes, and one file made from "pad to lights",
    // the only one that fits a route from the pad to lights.
    let mut glow = hub.graph_file("pad to lights").unwrap();
    glow.name = "pad glow".into();
    let mut templates = Hub::graph_templates(None);
    templates.push(glow);
    std::fs::write(dir.join("graph-templates.json"), serde_json::to_string_pretty(&templates).unwrap() + "\n").unwrap();
    hub.stop();
}
