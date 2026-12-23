//! Routes through the hub (plan M7, §5.8; Channels.md §6, §7), with Rust peers: the demand as
//! routes and a watch change, a destination that leaves, a source faster than a route's rate,
//! a route renamed while streams pass, and the schemas a route keeps.

use link_channels::{EndJson, RouteJson, SessionJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn start() -> Hub {
    let c = HubConfig { name: "Routes".into(), hub_id: 0xABCE, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
    Hub::start(c, Arc::new(ScriptedBackend::new())).unwrap()
}

fn connect(hub: &Hub, name: &str) -> Peer {
    let p = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role::CLIENT, name, "tests"), T).unwrap();
    p.synchronise(3);
    p
}

fn pad() -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access: access::READABLE,
        streams: 16,
        schema: "pad".into(),
        fields: vec![FieldDescription::new("source", ID, FIXED), FieldDescription::new("position", VECTOR2, CHANGING), FieldDescription::new("pressure", FLOAT, CHANGING), FieldDescription::new("partSpeed", FLOAT, FINAL)],
    }
}

fn lights() -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access: access::WRITABLE,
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

/// The next demand on `feed` that satisfies `ok`.
fn demand_until(p: &Peer, feed: u16, ok: impl Fn(&Demand) -> bool) -> Demand {
    p.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == feed && ok(d) => Some(d.clone()),
        _ => None,
    })
    .expect("no such demand")
}

fn asks(d: &Demand, n: usize) -> Vec<bool> {
    (0..n).map(|i| d.wanted && d.asks(i)).collect()
}

fn rec(kind: u8, stream: u32, reason: u8, fields: &[(u8, &[f32])]) -> StreamRecord {
    StreamRecord { kind, stream, offset: 0, reason, fields: fields.iter().map(|(i, v)| FieldValue { index: *i, values: v.to_vec() }).collect() }
}

fn send(p: &Peer, feed: u16, records: Vec<StreamRecord>) {
    p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records })).unwrap();
}

/// Every records frame on `feed` until `until` returns true or the time is out.
fn collect(p: &Peer, feed: u16, within: Duration, until: impl Fn(&[StreamRecord]) -> bool) -> Vec<StreamRecord> {
    let end = Instant::now() + within;
    let mut all = Vec::new();
    while Instant::now() < end && !until(&all) {
        if let Some(Frame { body: Body::Streams(s), feed: f, .. }) = p.recv(Duration::from_millis(20)) {
            if f == feed {
                all.extend(s.records);
            }
        }
    }
    all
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

fn field(r: &StreamRecord, index: u8) -> Option<&[f32]> {
    r.fields.iter().find(|f| f.index == index).map(|f| f.values.as_slice())
}

#[test]
fn the_demand_is_the_union_of_the_routes_widened_by_a_watch_and_untold_with_the_last_route() {
    let hub = start();
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    let pad_id = declare(&left, "Left", "pad", pad());
    declare(&right, "Right", "lights", lights());
    demand_until(&left, pad_id, |d| !d.wanted);
    hub.set_route(route("pressure", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "level", "kind": "copy", "from": "pressure" } ] }))).unwrap();
    let d = demand_until(&left, pad_id, |d| d.wanted);
    assert_eq!(asks(&d, 4), [false, false, true, false], "one route: the one field it reads");
    hub.set_route(route("fade", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "fade", "kind": "copy", "from": "partSpeed" } ] }))).unwrap();
    let d = demand_until(&left, pad_id, |d| d.asks(3));
    assert_eq!(asks(&d, 4), [false, false, true, true], "two routes: the union");
    hub.watch_channel(Some(pad_id));
    let d = demand_until(&left, pad_id, |d| d.asks(0) && d.asks(1));
    assert_eq!(asks(&d, 4), [true, true, true, true], "watched: every field");
    hub.watch_channel(None);
    let d = demand_until(&left, pad_id, |d| !d.asks(0));
    assert_eq!(asks(&d, 4), [false, false, true, true], "no longer watched: the routes' union again");
    hub.set_channel_rate(pad_id, 30);
    let d = demand_until(&left, pad_id, |d| d.rate == 30);
    assert_eq!(asks(&d, 4), [false, false, true, true], "a rate changes the rate only");
    assert!(hub.remove_route("pressure"));
    let d = demand_until(&left, pad_id, |d| !d.asks(2));
    assert_eq!(asks(&d, 4), [false, false, false, true], "narrowed when a route goes");
    assert!(hub.remove_route("fade"));
    assert!(!demand_until(&left, pad_id, |d| !d.wanted).wanted, "untold with the last route");
}

#[test]
fn a_destination_that_leaves_unbinds_its_route_and_its_source_is_no_longer_wanted() {
    let hub = start();
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights());
    hub.set_route(route("r", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "level", "kind": "copy", "from": "pressure" } ] }))).unwrap();
    demand_until(&left, pad_id, |d| d.wanted);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, &[(2, &[0.5])])]);
    assert!(!collect(&right, lights_id, T, |r| !r.is_empty()).is_empty());
    assert!(wait_until(|| hub.summary().channels.routes[0].streams == 1));
    right.close();
    demand_until(&left, pad_id, |d| !d.wanted);
    let s = hub.summary();
    let r = &s.channels.routes[0];
    assert!(!r.bound);
    assert_eq!(r.errors[0].code, "missing-client");
    assert_eq!((r.streams, r.counters.ended), (0, 1), "its stream ended with it, and was counted");
    // A set of a stream that was in flight, sent before the source heard: counted, not lost
    // silently (rule 7).
    send(&left, pad_id, vec![rec(record_kind::SET, 1, 0, &[(2, &[0.6])])]);
    assert!(wait_until(|| hub.summary().channels.channels.iter().any(|c| c.id == pad_id && c.counters.not_wanted >= 1)));
}

#[test]
fn a_source_faster_than_a_routes_rate_is_held_to_it_and_its_last_value_arrives() {
    let hub = start();
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights());
    let mut r = route("slow", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "level", "kind": "copy", "from": "pressure" } ] }));
    r.rate = 10; // a frame of sets every 100 ms at most
    hub.set_route(r).unwrap();
    demand_until(&left, pad_id, |d| d.wanted);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, &[(2, &[0.0])])]);
    // 300 sets in 0.3 s, a thousand a second, ten times the hub's own cap on a source.
    let start = Instant::now();
    for i in 1..=300u32 {
        while start.elapsed() < Duration::from_micros(i as u64 * 1000) {
            std::hint::spin_loop();
        }
        send(&left, pad_id, vec![rec(record_kind::SET, 1, 0, &[(2, &[i as f32])])]);
    }
    let got = collect(&right, lights_id, T, |r| r.iter().any(|x| x.kind == record_kind::SET && field(x, 1) == Some(&[300.0][..])));
    let sets: Vec<f32> = got.iter().filter(|x| x.kind == record_kind::SET).filter_map(|x| field(x, 1).map(|v| v[0])).collect();
    assert_eq!(sets.last(), Some(&300.0), "the last value arrives (rule 9): {sets:?}");
    assert!(sets.len() <= 6, "at most one frame of sets a 100 ms over 0.3 s, and the last: {sets:?}");
    let s = hub.summary();
    let c = &s.channels.routes[0].counters;
    assert!(c.held >= 250, "the sets held back are counted (rule 7): {c:?}");
    assert_eq!(s.channels.channels.iter().find(|c| c.id == pad_id).unwrap().counters.sets, 300, "every set read");
    // Its end goes at once, after nothing more of it waits.
    send(&left, pad_id, vec![rec(record_kind::END, 1, end_reason::RELEASED, &[])]);
    let got = collect(&right, lights_id, T, |r| r.iter().any(|x| x.kind == record_kind::END));
    assert_eq!(got.last().map(|x| x.kind), Some(record_kind::END));
}

#[test]
fn a_route_renamed_while_streams_pass_keeps_them() {
    let hub = start();
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights());
    hub.set_route(route("first", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "level", "kind": "copy", "from": "pressure" } ] }))).unwrap();
    demand_until(&left, pad_id, |d| d.wanted);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, &[(2, &[0.5])])]);
    let out = collect(&right, lights_id, T, |r| !r.is_empty())[0].stream;
    hub.rename_route("first", "second").unwrap();
    assert!(hub.rename_route("nothing", "x").is_err());
    send(&left, pad_id, vec![rec(record_kind::SET, 1, 0, &[(2, &[0.7])])]);
    let got = collect(&right, lights_id, T, |r| !r.is_empty());
    assert_eq!((got[0].kind, got[0].stream, field(&got[0], 1)), (record_kind::SET, out, Some(&[0.7f32][..])));
    let s = hub.summary();
    assert_eq!(s.channels.routes[0].route.name, "second");
    assert_eq!(hub.hub_session().routes[0].name, "second");
}

#[test]
fn a_route_made_by_command_takes_the_schemas_it_bound_to_and_a_saved_one_keeps_its_own() {
    let hub = start();
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    let pad_id = declare(&left, "Left", "pad", pad());
    declare(&right, "Right", "lights", lights());
    hub.set_route(route("made", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [ { "to": "level", "kind": "copy", "from": "pressure" } ] }))).unwrap();
    demand_until(&left, pad_id, |d| d.wanted);
    let s = hub.hub_session();
    let r = &s.routes[0];
    assert_eq!(r.from.schema.name, "pad");
    assert_eq!(r.from.schema.fields.iter().map(|f| f.name.as_str()).collect::<Vec<_>>(), ["source", "position", "pressure", "partSpeed"]);
    assert_eq!((r.to.schema.name.as_str(), r.to.schema.fields[2].ty.as_str(), r.to.schema.fields[3].mode.as_str()), ("lights", "colour", "final"));
    // Its client leaves: the route keeps them, to be read and edited while it is away.
    left.close();
    assert!(wait_until(|| !hub.summary().channels.routes[0].bound));
    assert_eq!(hub.summary().channels.routes[0].route.from.schema.fields.len(), 4);
    // A client that comes back with the channel changed ('pressure' gone): the route binds,
    // tells the field against the schema it kept, and keeps that schema.
    let left = connect(&hub, "Left");
    let mut changed = pad();
    changed.fields.retain(|f| f.name != "pressure");
    declare(&left, "Left", "pad", changed);
    assert!(wait_until(|| hub.summary().channels.routes[0].errors.iter().any(|e| e.code == "incompatible")));
    let s = hub.summary();
    let r = &s.channels.routes[0];
    assert!(r.bound, "the assignments that fit still work");
    assert!(r.errors.iter().any(|e| e.code == "incompatible" && e.text.contains("pressure")), "{:?}", r.errors);
    assert_eq!(r.route.from.schema.fields.len(), 4, "the schema it was made for is kept");
    // A route whose destination is missing shows the schema of the source that is there.
    hub.set_route(route("half", ("Left", "pad"), ("Nobody", "lights"), serde_json::json!({ "assignments": [] }))).unwrap();
    let s = hub.summary();
    let half = s.channels.routes.iter().find(|r| r.route.name == "half").unwrap();
    assert!(!half.bound);
    assert_eq!((half.route.from.schema.fields.len(), half.route.to.schema.fields.len()), (3, 0));
    // Written to a session file and read again, the schemas are there.
    let text = hub.hub_session().to_text();
    let again: SessionJson = serde_json::from_str(&text).unwrap();
    assert_eq!(again.routes[0].from.schema.fields.len(), 4);
}

#[test]
fn the_present_session_is_read_again_at_the_next_start_and_saves_cleanly() {
    let dir = std::env::temp_dir().join(format!("link-hub-present-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&dir);
    std::fs::create_dir_all(&dir).unwrap();
    let first = dir.join("evening.hubsession.json");
    let second = dir.join("later.hubsession.json");
    let config = |dir: &std::path::Path| HubConfig { name: "Routes".into(), port: 0, discovery: false, local_only: true, session_dir: Some(dir.to_path_buf()), ..Default::default() };
    {
        let hub = Hub::start(config(&dir), Arc::new(ScriptedBackend::new())).unwrap();
        hub.set_route(route("kept", ("Left", "pad"), ("Right", "lights"), serde_json::json!({ "assignments": [] }))).unwrap();
        hub.save_hub_session(Some(&first)).unwrap();
        assert!(wait_until(|| std::fs::read_to_string(dir.join("hub-session.json")).map(|t| t.contains("kept")).unwrap_or(false)));
        hub.stop();
    }
    let hub = Hub::start(config(&dir), Arc::new(ScriptedBackend::new())).unwrap();
    let s = hub.summary();
    assert_eq!(s.channels.routes.len(), 1, "the route is there again");
    let session = s.channels.session.unwrap();
    assert_eq!((session.name.as_str(), session.file.as_deref()), ("evening", Some(first.display().to_string().as_str())));
    hub.save_hub_session(Some(&second)).unwrap();
    let text = std::fs::read_to_string(&second).unwrap();
    assert!(!text.contains("\"file\""), "a saved session carries no note of the hub's: {text}");
    hub.stop();
    let _ = std::fs::remove_dir_all(&dir);
}
