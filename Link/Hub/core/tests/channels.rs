//! Channel feeds through the hub (Protocol §16, Channels.md), with Rust peers: descriptions,
//! demands, streams, routes, loss, hub sessions and `hub/state`.

use link_channels::{EndJson, RouteJson, SessionJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn start(f: impl FnOnce(&mut HubConfig)) -> Hub {
    let mut c = HubConfig { name: "Test Hub".into(), hub_id: 0xABCD, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
    f(&mut c);
    Hub::start(c, Arc::new(ScriptedBackend::new())).unwrap()
}

fn connect(hub: &Hub, name: &str) -> Peer {
    let mut h = hello(role::CLIENT, name, "tests");
    h.peer_kind = Some(peer_kind::ENGINE);
    Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).unwrap()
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

/// Declares a channel and waits for its entry with Yours; returns its id.
fn declare(p: &Peer, owner: &str, channel: &str, d: ChannelDescription) -> u16 {
    let name = format!("channel/{owner}/{channel}");
    p.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: name.clone(), channel: Some(d) })).unwrap();
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0 && e.flags & feed_flags::REMOVED == 0).map(|e| e.id),
        _ => None,
    })
    .unwrap_or_else(|| panic!("{name} not declared"))
}

fn demand(p: &Peer, feed: u16) -> Demand {
    p.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == feed => Some(d.clone()),
        _ => None,
    })
    .expect("no demand")
}

fn streams(p: &Peer, feed: u16) -> Streams {
    p.wait_for(T, |f| match &f.body {
        Body::Streams(s) if f.feed == feed => Some(s.clone()),
        _ => None,
    })
    .expect("no streams")
}

fn rec(kind: u8, stream: u32, offset: u32, reason: u8, fields: &[(u8, &[f32])]) -> StreamRecord {
    StreamRecord { kind, stream, offset, reason, fields: fields.iter().map(|(i, v)| FieldValue { index: *i, values: v.to_vec() }).collect() }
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

fn level_from_pressure() -> serde_json::Value {
    serde_json::json!({ "assignments": [
        { "to": "level", "kind": "remap", "from": "pressure", "in": [0, 1], "out": [0, 10] },
        { "to": "key", "kind": "copy", "from": "source" },
        { "to": "fade", "kind": "copy", "from": "partSpeed" } ] })
}

fn field<'a>(r: &'a StreamRecord, index: u8) -> Option<&'a [f32]> {
    r.fields.iter().find(|f| f.index == index).map(|f| f.values.as_slice())
}

#[test]
fn a_peer_says_its_kind_and_describes_itself() {
    let hub = start(|_| {});
    let p = connect(&hub, "Left");
    p.send_connection(Body::Describe(vec![("engine".into(), "Unity".into()), ("mode".into(), "editor".into()), ("".into(), "skipped".into()), ("mode".into(), "play".into())])).unwrap();
    assert!(wait_until(|| hub.summary().peers.iter().any(|x| x.name == "Left" && x.about.len() == 2)));
    let s = hub.summary();
    let me = s.peers.iter().find(|x| x.name == "Left").unwrap();
    assert_eq!(me.kind, "engine");
    assert_eq!(me.about, vec![("engine".to_string(), "Unity".to_string()), ("mode".to_string(), "play".to_string())], "empty keys skipped, the last of a key wins");
}

#[test]
fn hub_state_tells_the_hub_its_peers_and_their_channels_and_takes_no_command() {
    let hub = start(|_| {});
    let left = connect(&hub, "Left");
    left.send_connection(Body::Describe(vec![("engine".into(), "Unity".into())])).unwrap();
    declare(&left, "Left", "pad", pad());
    let watcher = connect(&hub, "Watcher");
    let state = watcher
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "hub/state").map(|e| e.id),
            _ => None,
        })
        .unwrap();
    watcher.send_connection(Body::Subscribe(Subscribe { pattern: "hub/state".into(), paths: vec![] })).unwrap();
    let mut store = link_hub_core::state::StateStore::new();
    let id = left.welcome.peer_id;
    let want = [format!("peers/{id}/about/engine"), format!("peers/{id}/channels/pad/access"), "hub/version".to_string()];
    let until = Instant::now() + T;
    while Instant::now() < until && !want.iter().all(|w| store.find(w).is_some()) {
        if let Some(f) = watcher.recv(Duration::from_millis(100)) {
            match f.body {
                Body::Snapshot { revision, records } if f.feed == state => store.apply_snapshot(revision, &records),
                Body::Changes { revision, records } if f.feed == state => {
                    store.apply_changes(revision, &records);
                }
                _ => {}
            }
        }
    }
    let value = |p: &str| store.find(p).map(|i| store.nodes[&i].value.clone());
    assert_eq!(value(&format!("peers/{id}/about/engine")), Some(Value::Text("Unity".into())));
    assert_eq!(value(&format!("peers/{id}/kind")), Some(Value::Text("engine".into())));
    assert_eq!(value(&format!("peers/{id}/channels/pad/access")), Some(Value::Text("r".into())));
    assert_eq!(value(&format!("peers/{id}/channels/pad/wanted")), Some(Value::Bool(false)));
    assert_eq!(value("hub/version"), Some(Value::Text("0.4".into())));
    assert_eq!(value(&format!("peers/{id}/version")), Some(Value::Text("0.4".into())));
    // Read-only.
    let node = store.find("hub/name").unwrap();
    watcher.send_on(state, Body::Command(Command { number: 5, node, op: CommandOp::Set(Value::Text("x".into())) })).unwrap();
    let r = watcher
        .wait_for(T, |f| match &f.body {
            Body::CommandResult(r) if r.number == 5 => Some(r.clone()),
            _ => None,
        })
        .unwrap();
    assert_eq!((r.status, r.reason, r.text.as_str()), (command_status::REFUSED, command_reason::READ_ONLY, "hub/state is read-only"));
    // A peer that leaves takes its subtree with it.
    left.close();
    let until = Instant::now() + T;
    while Instant::now() < until && store.find(&format!("peers/{id}")).is_some() {
        if let Some(Frame { feed, body: Body::Changes { revision, records }, .. }) = watcher.recv(Duration::from_millis(100)) {
            if feed == state {
                store.apply_changes(revision, &records);
            }
        }
    }
    assert!(store.find(&format!("peers/{id}")).is_none());
}

#[test]
fn a_channel_is_declared_by_its_owner_only_and_starts_not_wanted() {
    let hub = start(|_| {});
    let p = connect(&hub, "Left");
    let id = declare(&p, "Left", "pad", pad());
    let d = demand(&p, id);
    assert!(!d.wanted, "not wanted until the hub says so");
    // Under another peer's name: refused with an entry of id 0 and the flag Removed.
    p.send_connection(Body::Declare(Declare { kind: 4, flags: 0, name: "channel/Right/pad".into(), channel: Some(pad()) })).unwrap();
    let e = p
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "channel/Right/pad").cloned(),
            _ => None,
        })
        .unwrap();
    assert_eq!((e.id, e.flags), (0, feed_flags::REMOVED));
    // A description that cannot be read: refused too.
    let mut bad = pad();
    bad.fields[1].ty = 9;
    p.send_connection(Body::Declare(Declare { kind: 4, flags: 0, name: "channel/Left/bad".into(), channel: Some(bad) })).unwrap();
    let e = p
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "channel/Left/bad").cloned(),
            _ => None,
        })
        .unwrap();
    assert_eq!(e.id, 0);
    // A subscribe binds no channel feed.
    let other = connect(&hub, "Other");
    other.send_connection(Body::Subscribe(Subscribe { pattern: "channel/**".into(), paths: vec![] })).unwrap();
    std::thread::sleep(Duration::from_millis(100));
    assert!(hub.summary().feeds.iter().find(|f| f.id == id).unwrap().subscribers.is_empty());
    // A second peer of the same name cannot share a channel of the same name.
    let twin = connect(&hub, "Left");
    twin.send_connection(Body::Declare(Declare { kind: 4, flags: 0, name: "channel/Left/pad".into(), channel: Some(pad()) })).unwrap();
    let e = twin
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) if l.mode == 1 => l.entries.iter().find(|e| e.name == "channel/Left/pad").cloned(),
            _ => None,
        })
        .unwrap();
    assert_eq!(e.id, id);
    assert_eq!(e.flags & feed_flags::YOURS, 0);
    // Withdrawn: gone.
    p.send_on(id, Body::Withdraw).unwrap();
    assert!(wait_until(|| hub.summary().channels.channels.is_empty()));
}

#[test]
fn watching_demands_every_field_and_shows_the_streams() {
    let hub = start(|_| {});
    let p = connect(&hub, "Left");
    p.synchronise(3);
    let id = declare(&p, "Left", "pad", pad());
    assert!(!demand(&p, id).wanted);
    // Not wanted: what is sent anyway is counted and dropped.
    send(&p, id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(2, &[0.5])])]);
    assert!(wait_until(|| hub.summary().channels.channels[0].counters.not_wanted == 1));
    hub.watch_channel(Some(id));
    let d = demand(&p, id);
    assert!(d.wanted);
    assert_eq!(d.rate, 100);
    assert!((0..4).all(|i| d.asks(i)));
    send(&p, id, vec![rec(record_kind::BEGIN, 7, 0, 0, &[(0, &[3.0]), (1, &[0.25, 0.5]), (2, &[0.5])])]);
    assert!(wait_until(|| hub.summary().channels.watched.map(|w| w.streams.len() == 1).unwrap_or(false)));
    let w = hub.summary().channels.watched.unwrap();
    assert_eq!(w.streams[0].stream, 7);
    assert_eq!(w.streams[0].values[1], ("position".to_string(), vec![0.25, 0.5]));
    // A lower rate is asked for.
    hub.set_channel_rate(id, 20);
    assert_eq!(demand(&p, id).rate, 20);
    hub.watch_channel(None);
    assert!(!demand(&p, id).wanted);
    assert!(wait_until(|| hub.summary().channels.channels[0].streams == 0), "nothing more comes: forgotten");
}

#[test]
fn a_route_maps_one_peers_channel_into_anothers_and_demands_what_it_reads() {
    let hub = start(|_| {});
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    left.synchronise(3);
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    assert!(!demand(&left, pad_id).wanted);
    let mut r = route("pad to lights", ("Left", "pad"), ("Right", "lights"), level_from_pressure());
    r.streams = 1;
    hub.set_route(r).unwrap();
    let d = demand(&left, pad_id);
    assert!(d.wanted);
    assert_eq!((d.asks(0), d.asks(1), d.asks(2), d.asks(3)), (true, false, true, true), "only what the mapping reads");
    let s = hub.summary();
    assert!(s.channels.routes[0].bound, "{:?}", s.channels.routes[0].errors);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(0, &[4.0]), (2, &[0.5])])]);
    let got = streams(&right, lights_id);
    let b = &got.records[0];
    assert_eq!(b.kind, record_kind::BEGIN);
    assert_eq!(field(b, 0), Some(&[4.0][..]));
    assert_eq!(field(b, 1), Some(&[5.0][..]));
    let out_stream = b.stream;
    // Refused: the route holds one stream.
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 2, 0, 0, &[(0, &[5.0])]), rec(record_kind::SET, 1, 1000, 0, &[(2, &[1.0])])]);
    let got = streams(&right, lights_id);
    assert_eq!(got.records.len(), 1);
    assert_eq!((got.records[0].kind, field(&got.records[0], 1)), (record_kind::SET, Some(&[10.0][..])));
    assert!(wait_until(|| hub.summary().channels.routes[0].counters.refused == 1));
    // Its owner leaves with a stream in flight: it ends, source lost.
    left.close();
    let got = streams(&right, lights_id);
    assert_eq!((got.records[0].kind, got.records[0].stream, got.records[0].reason), (record_kind::END, out_stream, end_reason::SOURCE_LOST));
    let s = hub.summary();
    assert!(!s.channels.routes[0].bound);
    assert_eq!(s.channels.routes[0].errors[0].code, "missing-client");
    // It comes back under the same name: the route binds again by itself (Protocol §16.5).
    let left = connect(&hub, "Left");
    let pad_id = declare(&left, "Left", "pad", pad());
    assert!(demand(&left, pad_id).wanted);
    assert!(hub.summary().channels.routes[0].bound);
}

#[test]
fn a_route_back_to_the_same_peer_and_a_gap_ends_what_is_in_flight() {
    let hub = start(|_| {});
    let p = connect(&hub, "Solo");
    p.synchronise(3);
    let pad_id = declare(&p, "Solo", "pad", pad());
    assert!(!demand(&p, pad_id).wanted);
    let guest = declare(&p, "Solo", "guest", lights(access::BOTH));
    hub.set_route(route("loop", ("Solo", "pad"), ("Solo", "guest"), level_from_pressure())).unwrap();
    assert!(demand(&p, pad_id).wanted);
    send(&p, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(0, &[2.0]), (2, &[0.1])])]);
    let got = streams(&p, guest);
    assert_eq!(got.records[0].kind, record_kind::BEGIN);
    let out = got.records[0].stream;
    // A frame lost on the way: the sequence jumps.
    p.send(&Frame::on_feed(pad_id, 9, Body::Streams(Streams { base_time: p.hub_now(), records: vec![rec(record_kind::SET, 1, 0, 0, &[(2, &[0.2])])] }))).unwrap();
    let got = streams(&p, guest);
    assert_eq!((got.records[0].kind, got.records[0].stream, got.records[0].reason), (record_kind::END, out, end_reason::SOURCE_LOST));
    assert!(wait_until(|| hub.summary().channels.channels.iter().any(|c| c.id == pad_id && c.counters.gaps == 1 && c.counters.unknown == 1)));
}

#[test]
fn a_switched_off_channel_is_not_wanted_and_ends_what_it_carried() {
    let hub = start(|_| {});
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    left.synchronise(3);
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    assert!(!demand(&left, pad_id).wanted);
    hub.set_route(route("r", ("Left", "pad"), ("Right", "lights"), level_from_pressure())).unwrap();
    assert!(demand(&left, pad_id).wanted);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(2, &[0.5])])]);
    let out = streams(&right, lights_id).records[0].stream;
    hub.switch_feed(pad_id, false);
    assert!(!demand(&left, pad_id).wanted);
    let got = streams(&right, lights_id);
    assert_eq!((got.records[0].kind, got.records[0].stream, got.records[0].reason), (record_kind::END, out, end_reason::SOURCE_LOST));
    hub.switch_feed(pad_id, true);
    assert!(demand(&left, pad_id).wanted);
}

#[test]
fn a_mapping_changed_while_streams_pass_applies_to_the_next_sets() {
    let hub = start(|_| {});
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    left.synchronise(3);
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    assert!(!demand(&left, pad_id).wanted);
    hub.set_route(route("r", ("Left", "pad"), ("Right", "lights"), level_from_pressure())).unwrap();
    assert!(demand(&left, pad_id).wanted);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(0, &[4.0]), (2, &[0.5])])]);
    let out = streams(&right, lights_id).records[0].stream;
    let mut changed = level_from_pressure();
    changed["assignments"][0]["out"] = serde_json::json!([0, 100]);
    hub.set_route(route("r", ("Left", "pad"), ("Right", "lights"), changed)).unwrap();
    send(&left, pad_id, vec![rec(record_kind::SET, 1, 0, 0, &[(2, &[0.5])])]);
    let got = streams(&right, lights_id);
    assert_eq!((got.records[0].kind, got.records[0].stream), (record_kind::SET, out), "the same stream goes on");
    assert_eq!(field(&got.records[0], 1), Some(&[50.0][..]));
    // Its ends change: its streams end with reset.
    hub.set_route(route("r", ("Left", "pad"), ("Right", "other"), level_from_pressure())).unwrap();
    let got = streams(&right, lights_id);
    assert_eq!((got.records[0].kind, got.records[0].reason), (record_kind::END, end_reason::RESET));
    assert_eq!(hub.summary().channels.routes[0].errors[0].code, "missing-channel");
    // Removed: nothing reads the pad, which is no longer wanted.
    assert!(!demand(&left, pad_id).wanted);
    assert!(hub.remove_route("r"));
}

#[test]
fn a_session_is_saved_and_loaded_and_binds_a_client_that_connects_later() {
    let dir = std::env::temp_dir().join(format!("link-hub-session-test-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&dir);
    std::fs::create_dir_all(&dir).unwrap();
    let file = dir.join("two.hubsession.json");
    {
        let hub = start(|c| c.session_dir = Some(dir.clone()));
        let left = connect(&hub, "Left");
        let right = connect(&hub, "Right");
        let pad_id = declare(&left, "Left", "pad", pad());
        declare(&right, "Right", "lights", lights(access::WRITABLE));
        let mut r = route("pad to lights", ("Left", "pad"), ("Right", "lights"), level_from_pressure());
        r.from.schema = link_channels::Schema::from_description(&pad()).to_json();
        r.to.schema = link_channels::Schema::from_description(&lights(access::WRITABLE)).to_json();
        hub.set_route(r).unwrap();
        hub.set_channel_rate(pad_id, 30);
        let saved = hub.save_hub_session(Some(&file)).unwrap();
        assert_eq!(saved, file);
        assert_eq!(hub.summary().channels.session.unwrap().name, "two");
        // The present session is kept beside the settings.
        assert!(wait_until(|| std::fs::read_to_string(dir.join("hub-session.json")).map(|t| t.contains("pad to lights")).unwrap_or(false)));
        hub.stop();
    }
    let text = std::fs::read_to_string(&file).unwrap();
    let s = SessionJson::parse(&text).unwrap();
    assert_eq!(s.routes.len(), 1);
    assert_eq!(s.channels[0].rate, 30);
    // A new hub with no session, then the file loaded with only Right connected.
    let hub = start(|_| {});
    let right = connect(&hub, "Right");
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    hub.open_hub_session(&file).unwrap();
    let r = &hub.summary().channels.routes[0];
    assert!(!r.bound);
    assert_eq!(r.errors[0].code, "missing-client");
    assert!(r.errors[0].text.contains("Left"));
    // Left connects: bound, and asked for the session's rate.
    let left = connect(&hub, "Left");
    left.synchronise(3);
    let pad_id = declare(&left, "Left", "pad", pad());
    let d = demand(&left, pad_id);
    assert!(d.wanted);
    assert_eq!(d.rate, 30);
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(2, &[0.5])])]);
    assert_eq!(streams(&right, lights_id).records[0].kind, record_kind::BEGIN);
    // The session was saved in the later form (Graphs.md §9): a channel whose field changed
    // gives an error on the wire from that field (Graphs.md §5).
    assert_eq!(s.version, 2);
    assert!(s.routes[0].graph.is_some() && s.routes[0].mapping.is_none());
    left.send_on(pad_id, Body::Withdraw).unwrap();
    let mut changed = pad();
    changed.fields[2].ty = field_type::VECTOR2;
    declare(&left, "Left", "pad", changed);
    let r = &hub.summary().channels.routes[0];
    assert!(r.errors.iter().any(|e| e.code == "type-mismatch" && e.text.contains("'source.pressure'")), "{:?}", r.errors);
    // Loading another session ends what this one carried.
    hub.new_hub_session();
    assert!(hub.summary().channels.routes.is_empty());
    let _ = std::fs::remove_dir_all(&dir);
}

#[test]
fn the_test_pattern_plays_strokes_on_a_touch_channel_of_the_hubs_own() {
    let hub = start(|c| c.test_pattern = true);
    let right = connect(&hub, "Right");
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    let s = hub.summary();
    let c = s.channels.channels.iter().find(|c| c.owner == 0).expect("the test pattern's channel");
    assert_eq!((c.owner_name.as_str(), c.channel.as_str(), c.schema.as_str()), ("hub", "testPattern", "touch"));
    let mapping = serde_json::json!({ "assignments": [ { "to": "level", "kind": "remap", "from": "position.x", "in": [-0.5, 0.5], "out": [0, 1] } ] });
    hub.set_route(route("pattern", ("hub", "testPattern"), ("Right", "lights"), mapping)).unwrap();
    let begin = right
        .wait_for(Duration::from_secs(4), |f| match &f.body {
            Body::Streams(s) if f.feed == lights_id => s.records.iter().find(|r| r.kind == record_kind::BEGIN).cloned(),
            _ => None,
        })
        .expect("a stroke begins");
    let end = right
        .wait_for(Duration::from_secs(4), |f| match &f.body {
            Body::Streams(s) if f.feed == lights_id => s.records.iter().find(|r| r.kind == record_kind::END).cloned(),
            _ => None,
        })
        .expect("and ends");
    assert_eq!((begin.stream, end.reason), (end.stream, end_reason::RELEASED));
    hub.set_test_pattern(false);
    assert!(wait_until(|| hub.summary().channels.channels.iter().all(|c| c.owner != 0)));
}

/// Phase 4 (Graphs.md §6.3, §6.4; plan §5.8): a route whose graph is of time and holds is
/// ticked by the hub; its destination stream lives on in its tail after the source ends and
/// ends when the release is over. Its graph is asked for by revision, and the probe shows the
/// values at its ports.
#[test]
fn a_graph_of_time_is_ticked_holds_its_stream_and_is_probed() {
    let hub = start(|_| {});
    let left = connect(&hub, "Left");
    let right = connect(&hub, "Right");
    left.synchronise(3);
    let pad_id = declare(&left, "Left", "pad", pad());
    let lights_id = declare(&right, "Right", "lights", lights(access::WRITABLE));
    assert!(!demand(&left, pad_id).wanted);
    let mut r = RouteJson::new("glow", EndJson { owner: "Left".into(), channel: "pad".into(), ..Default::default() }, EndJson { owner: "Right".into(), channel: "lights".into(), ..Default::default() });
    r.tick = 100;
    r.graph = Some(
        serde_json::from_value(serde_json::json!({ "nodes": [
            { "id": "source", "type": "source" }, { "id": "destination", "type": "destination" },
            { "id": "env", "type": "envelope", "options": { "attack": 0.05, "decay": 0, "sustain": 1, "hold": 0, "release": 0.1, "releaseEase": "linear" } } ],
          "wires": [ { "from": "source.pressure", "to": "env.amplitude" }, { "from": "env.value", "to": "destination.level" } ] }))
        .unwrap(),
    );
    hub.set_route(r).unwrap();
    let d = demand(&left, pad_id);
    assert_eq!((d.asks(0), d.asks(1), d.asks(2), d.asks(3)), (false, false, true, false), "only what the graph reads");
    let s = hub.summary();
    let summary = &s.channels.routes[0];
    assert!(summary.bound, "{:?}", summary.errors);
    assert_eq!(summary.form, "graph");
    assert!(summary.route.graph.is_none(), "the summary carries no graph");
    let g = hub.route_graph("glow").unwrap();
    assert_eq!(g.revision, summary.revision);
    assert!(g.live && g.time && g.holds && g.errors.is_empty(), "{:?}", g.errors);
    assert_eq!(g.writes, vec!["level".to_string()]);
    assert!(g.ports.iter().any(|p| p.port == "env.weight" && p.range == Some([0.0, 1.0])));
    hub.watch_graph(Some("glow".into()), None);
    // A stroke of 30 ms: the attack rises by ticks, the release falls after the end.
    let start_at = Instant::now();
    send(&left, pad_id, vec![rec(record_kind::BEGIN, 1, 0, 0, &[(2, &[1.0])])]);
    let mut levels: Vec<(u8, f32)> = Vec::new();
    let mut probed = None;
    let mut ended = false;
    let mut sent_end = false;
    while start_at.elapsed() < Duration::from_secs(2) && !ended {
        if !sent_end && start_at.elapsed() >= Duration::from_millis(30) {
            send(&left, pad_id, vec![rec(record_kind::END, 1, 0, end_reason::RELEASED, &[])]);
            sent_end = true;
        }
        if probed.is_none() {
            probed = hub.summary().channels.graph_probe.filter(|p| p.stream.is_some());
        }
        if let Some(f) = right.wait_for(Duration::from_millis(20), |f| match &f.body {
            Body::Streams(s) if f.feed == lights_id => Some(s.clone()),
            _ => None,
        }) {
            for r in f.records {
                ended |= r.kind == record_kind::END;
                levels.push((r.kind, field(&r, 1).map(|v| v[0]).unwrap_or(f32::NAN)));
            }
        }
    }
    assert!(ended, "the destination stream ends after its release: {levels:?}");
    let sets: Vec<f32> = levels.iter().filter(|(k, _)| *k == record_kind::SET).map(|(_, v)| *v).collect();
    assert_eq!(levels[0], (record_kind::BEGIN, 0.0), "the attack starts at 0");
    assert!(sets.len() >= 4, "ticks send the envelope as it moves: {levels:?}");
    let peak = sets.iter().cloned().fold(0.0f32, f32::max);
    assert!(peak > 0.3 && peak <= 1.0, "{levels:?}");
    assert!(sets.last().unwrap() < &peak, "the release falls: {levels:?}");
    let p = probed.expect("the probe shows the stream");
    assert_eq!(p.route, "glow");
    assert!(p.values.iter().any(|(port, v)| port == "env.weight" && v.len() == 1), "{:?}", p.values);
    let s = hub.summary();
    assert_eq!((s.channels.routes[0].counters.begun, s.channels.routes[0].counters.ended, s.channels.routes[0].counters.tail_cut), (1, 1, 0));
    assert_eq!(s.channels.routes[0].streams, 0);
    // A change of the graph gives a new revision; the probe follows the route.
    let before = s.channels.routes[0].revision;
    let mut r = hub.hub_session().routes[0].clone();
    r.tail = 5.0;
    hub.set_route(r).unwrap();
    assert!(hub.summary().channels.routes[0].revision > before);
    hub.watch_graph(None, None);
    assert!(hub.summary().channels.graph_probe.is_none());
}

/// The templates a route can start from (Graphs.md §10): the six of notes compiled in, and the
/// files of a folder, a file replacing a template of its name; one that cannot be read is left
/// out.
#[test]
fn templates_come_from_the_hub_and_from_a_folder() {
    use link_channels::templates::{built_in, file_name};
    let dir = std::env::temp_dir().join(format!("link-templates-{}", std::process::id()));
    std::fs::create_dir_all(&dir).unwrap();
    assert_eq!(Hub::graph_templates(None).len(), 6);
    let mut mine = built_in().into_iter().find(|f| f.name == "touch to note").unwrap();
    mine.graph.nodes.retain(|n| n.ty != "remap");
    std::fs::write(dir.join(file_name("touch to note")), mine.to_text()).unwrap();
    let mut other = mine.clone();
    other.name = String::new();
    std::fs::write(dir.join(file_name("strokes")), other.to_text()).unwrap();
    std::fs::write(dir.join(file_name("broken")), "{ not json").unwrap();
    std::fs::write(dir.join("notes.txt"), "not a graph").unwrap();
    let all = Hub::graph_templates(Some(&dir));
    let names: Vec<&str> = all.iter().map(|f| f.name.as_str()).collect();
    assert_eq!(names, ["collision to note", "pitched collision to note", "pitched pointer to note", "pitched touch to note", "pointer to note", "strokes", "touch to note"]);
    assert_eq!(all.iter().find(|f| f.name == "touch to note").unwrap().graph, mine.graph, "the folder's file replaces the one compiled in");
    std::fs::remove_dir_all(&dir).ok();
}

/// Every route of every scene session of Phase 3 (`Link/Sessions`, still of the earlier form)
/// has a graph the window can draw (Graphs.md §9), before any client connects: the hub turns
/// it from the schemas the session kept, with no error, and does not let it be edited where a
/// schema was not kept.
#[test]
fn every_scene_session_route_has_a_graph_to_draw() {
    let dir = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Sessions");
    let mut seen = 0;
    for entry in std::fs::read_dir(&dir).unwrap() {
        let path = entry.unwrap().path();
        if !path.to_string_lossy().ends_with(".hubsession.json") {
            continue;
        }
        let hub = start(|_| {});
        hub.open_hub_session(&path).unwrap();
        for r in hub.hub_session().routes {
            let g = hub.route_graph(&r.name).unwrap_or_else(|| panic!("{}: '{}' has no graph", path.display(), r.name));
            assert!(g.graph.nodes.iter().any(|n| n.ty == "destination"), "{}: '{}'", path.display(), r.name);
            if g.known {
                assert!(g.errors.is_empty(), "{}: '{}': {:?}", path.display(), r.name, g.errors);
                assert!(!g.writes.is_empty() || r.mapping.as_ref().map_or(true, |m| m.assignments.is_empty()), "{}: '{}' writes nothing", path.display(), r.name);
            }
            seen += 1;
        }
        hub.stop();
    }
    assert!(seen >= 7, "{seen} routes");
}
