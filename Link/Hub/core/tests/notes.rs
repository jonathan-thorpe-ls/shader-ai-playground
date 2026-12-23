//! Notes from contacts (Channels.md §8): a peer shares a pitched contact channel, a route with
//! the default mapping writes a hub channel of the `note` schema, and a note output plays it on
//! a scripted port. Rule 8 at each end, missing ports and hub channels as errors.

use link_channels::{HubChannelJson, NoteOutputJson, Schema};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn start(backend: &ScriptedBackend) -> Hub {
    let c = HubConfig { name: "Test Hub".into(), hub_id: 0xABCD, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
    Hub::start(c, Arc::new(backend.clone())).unwrap()
}

fn connect(hub: &Hub, name: &str) -> Peer {
    let mut h = hello(role::CLIENT, name, "tests");
    h.peer_kind = Some(peer_kind::ENGINE);
    Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).unwrap()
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

fn hex(m: &[u8]) -> String {
    m.iter().map(|b| format!("{b:02X}")).collect::<Vec<_>>().join(" ")
}

fn strikes_schema() -> Schema {
    Schema::known("pitchedCollision").unwrap()
}

/// A peer that shares `strikes` of the pitched collision schema, a hub channel `notes`, a
/// note output on `Synth`, and the default route between them.
fn rig(backend: &ScriptedBackend) -> (Hub, Peer, u16) {
    backend.add_output("Synth");
    let hub = start(backend);
    let p = connect(&hub, "Bars");
    let feed = declare(&p, "Bars", "strikes", strikes_schema().to_description(access::READABLE, 16));
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Synth")).unwrap();
    let made = hub.make_note_route("strikes to notes", "Bars", "strikes", "notes").unwrap();
    assert_eq!(made.graph.as_ref().map(|g| g.nodes.len()), link_channels::templates::note_template(&strikes_schema()).map(|t| t.graph.nodes.len()), "the route is made from the template of its schema");
    assert!(!hub.route_graph("strikes to notes").unwrap().earlier);
    // The demand: what the template reads.
    p.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == feed && d.wanted => Some(()),
        _ => None,
    })
    .expect("no demand");
    (hub, p, feed)
}

fn strike(p: &Peer, feed: u16, stream: u32, pitch: f32, momentum: f32) {
    let s = strikes_schema();
    let i = |n: &str| s.index(n).unwrap() as u8;
    let fields = vec![
        FieldValue { index: i("pitch"), values: vec![pitch] },
        FieldValue { index: i("momentum"), values: vec![momentum] },
        FieldValue { index: i("incidence"), values: vec![1.0] },
    ];
    p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records: vec![StreamRecord { kind: record_kind::BEGIN, stream, offset: 0, reason: 0, fields }] })).unwrap();
}

fn part(p: &Peer, feed: u16, stream: u32) {
    let s = strikes_schema();
    let fields = vec![FieldValue { index: s.index("partSpeed").unwrap() as u8, values: vec![1.0] }];
    p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records: vec![StreamRecord { kind: record_kind::END, stream, offset: 0, reason: end_reason::RELEASED, fields }] })).unwrap();
}

fn note_ons(b: &ScriptedBackend, port: &str) -> Vec<String> {
    b.sent(port).iter().filter(|m| m[0] & 0xF0 == 0x90).map(|m| hex(m)).collect()
}

fn note_offs(b: &ScriptedBackend, port: &str) -> Vec<String> {
    b.sent(port).iter().filter(|m| m[0] & 0xF0 == 0x80).map(|m| hex(m)).collect()
}

#[test]
fn a_strike_plays_the_note_of_its_target_on_the_port() {
    let b = ScriptedBackend::new();
    let (hub, p, feed) = rig(&b);
    strike(&p, feed, 1, 64.0, 1.5);
    assert!(wait_until(|| !note_ons(&b, "Synth").is_empty()), "no note-on: {:?}", b.sent("Synth"));
    // MPE: the configuration first, on the master channel; the note on the first member.
    let sent = b.sent("Synth");
    assert_eq!(hex(&sent[0]), "B0 65 00");
    assert_eq!(note_ons(&b, "Synth"), ["91 40 7F"], "key 64, momentum 1.5 and incidence 1 at full velocity");
    part(&p, feed, 1);
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 1));
    assert_eq!(note_offs(&b, "Synth"), ["81 40 40"], "the release velocity from the part speed, 1 of 2");
    let s = hub.summary().channels;
    let o = &s.note_outputs[0];
    assert!(o.bound && o.port_open && o.errors.is_empty(), "{:?}", o.errors);
    assert_eq!(o.counters.notes, 1);
    assert_eq!(o.routes, ["strikes to notes"]);
    hub.stop();
}

#[test]
fn a_peer_that_leaves_ends_its_notes() {
    let b = ScriptedBackend::new();
    let (hub, p, feed) = rig(&b);
    strike(&p, feed, 1, 60.0, 1.0);
    strike(&p, feed, 2, 67.0, 1.0);
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 2));
    drop(p);
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 2), "rule 8: {:?}", b.sent("Synth"));
    hub.stop();
}

#[test]
fn switching_the_output_off_removing_it_and_loading_a_session_end_its_notes() {
    let b = ScriptedBackend::new();
    let (hub, p, feed) = rig(&b);
    strike(&p, feed, 1, 60.0, 1.0);
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 1));
    let mut off = NoteOutputJson::new("keys", "notes", "Synth");
    off.on = false;
    hub.set_note_output(off).unwrap();
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 1), "off");
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Synth")).unwrap();
    strike(&p, feed, 2, 62.0, 1.0);
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 2));
    hub.remove_note_output("keys");
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 2), "removed");
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Synth")).unwrap();
    strike(&p, feed, 3, 64.0, 1.0);
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 3));
    hub.new_hub_session();
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 3), "a session loaded");
    hub.stop();
}

#[test]
fn panic_ends_every_note_and_the_test_note_plays_middle_c() {
    let b = ScriptedBackend::new();
    let (hub, p, feed) = rig(&b);
    strike(&p, feed, 1, 60.0, 1.0);
    strike(&p, feed, 2, 64.0, 1.0);
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 2));
    hub.note_panic(Some("keys"));
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 2));
    hub.note_test("keys").unwrap();
    assert!(wait_until(|| note_ons(&b, "Synth").len() == 3));
    assert!(note_ons(&b, "Synth")[2].ends_with("3C 66"), "key 60, velocity 0.8: {:?}", note_ons(&b, "Synth"));
    assert!(wait_until(|| note_offs(&b, "Synth").len() == 3), "the test note ends by itself");
    hub.stop();
}

#[test]
fn an_output_without_its_port_or_hub_channel_says_why_and_binds_when_they_come() {
    let b = ScriptedBackend::new();
    let hub = start(&b);
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Later")).unwrap();
    let codes = |hub: &Hub| -> Vec<&'static str> { hub.summary().channels.note_outputs[0].errors.iter().map(|e| e.code).collect() };
    assert_eq!(codes(&hub), ["missing-hub-channel", "missing-port"]);
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    assert_eq!(codes(&hub), ["missing-port"]);
    b.add_output("Later");
    assert!(wait_until(|| codes(&hub).is_empty()), "the port appeared: {:?}", codes(&hub));
    hub.stop();
}

#[test]
fn a_name_that_is_no_port_makes_one_where_the_system_can() {
    let b = ScriptedBackend::new();
    b.allow_virtual_ports();
    let hub = start(&b);
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Link Notes")).unwrap();
    assert!(b.is_open("Link Notes"));
    let s = hub.summary().channels;
    assert!(s.note_outputs[0].port_open, "{:?}", s.note_outputs[0].errors);
    hub.remove_note_output("keys");
    assert!(wait_until(|| !b.is_open("Link Notes")), "the port no output holds closes");
    hub.stop();
}

#[test]
fn a_session_with_notes_is_saved_and_loaded() {
    let b = ScriptedBackend::new();
    let (hub, _p, _feed) = rig(&b);
    let s = hub.hub_session();
    assert_eq!(s.hub_channels.len(), 1);
    assert_eq!(s.note_outputs.len(), 1);
    assert_eq!(s.routes[0].to.owner, "hub");
    let text = s.to_text();
    assert!(text.contains("\"noteOutputs\""));
    let back = link_channels::SessionJson::parse(&text).unwrap();
    assert_eq!(back, s);
    hub.stop();
}

#[test]
fn hub_state_tells_each_output_and_the_keys_it_sounds() {
    let b = ScriptedBackend::new();
    let (hub, p, feed) = rig(&b);
    let watcher = connect(&hub, "Watcher");
    let state = watcher
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "hub/state").map(|e| e.id),
            _ => None,
        })
        .unwrap();
    watcher.send_connection(Body::Subscribe(Subscribe { pattern: "hub/state".into(), paths: vec![] })).unwrap();
    let mut store = link_hub_core::state::StateStore::new();
    let mut read_until = |store: &mut link_hub_core::state::StateStore, done: &dyn Fn(&link_hub_core::state::StateStore) -> bool| {
        let until = Instant::now() + T;
        while Instant::now() < until && !done(store) {
            if let Some(f) = watcher.recv(Duration::from_millis(50)) {
                match f.body {
                    Body::Snapshot { revision, records } if f.feed == state => store.apply_snapshot(revision, &records),
                    Body::Changes { revision, records } if f.feed == state => {
                        store.apply_changes(revision, &records);
                    }
                    _ => {}
                }
            }
        }
    };
    let value = |store: &link_hub_core::state::StateStore, p: &str| store.find(p).map(|i| store.nodes[&i].value.clone());
    read_until(&mut store, &|s| value(s, "notes/keys/bound").is_some());
    assert_eq!(value(&store, "notes/keys/port"), Some(Value::Text("Synth".into())));
    assert_eq!(value(&store, "notes/keys/mode"), Some(Value::Text("mpe".into())));
    assert_eq!(value(&store, "notes/keys/bound"), Some(Value::Bool(true)));
    assert_eq!(value(&store, "notes/keys/keys"), Some(Value::Text("".into())));
    strike(&p, feed, 1, 67.0, 1.0);
    strike(&p, feed, 2, 60.0, 1.0);
    read_until(&mut store, &|s| value(s, "notes/keys/keys") == Some(Value::Text("60 67".into())));
    assert_eq!(value(&store, "notes/keys/keys"), Some(Value::Text("60 67".into())), "in order");
    read_until(&mut store, &|s| value(s, "notes/keys/sounding") == Some(Value::Int(2)));
    assert_eq!(value(&store, "notes/keys/sounding"), Some(Value::Int(2)));
    // The hub's own figure for a contact to its bytes: two note-ons measured.
    read_until(&mut store, &|s| value(s, "notes/keys/delay/count") == Some(Value::Int(2)));
    assert_eq!(value(&store, "notes/keys/delay/count"), Some(Value::Int(2)));
    assert!(matches!(value(&store, "notes/keys/delay/median"), Some(Value::Int(d)) if (0..1_000_000).contains(&d)));
    part(&p, feed, 2);
    read_until(&mut store, &|s| value(s, "notes/keys/keys") == Some(Value::Text("67".into())));
    assert_eq!(value(&store, "notes/keys/keys"), Some(Value::Text("67".into())));
    hub.stop();
}

fn scene_session(name: &str) -> std::path::PathBuf {
    std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join(format!("../../Sessions/{name}.hubsession.json"))
}

/// `--hub-session` takes a session's name: it is found in `Link/Sessions`, with or without its
/// ending, and a path is taken as it is.
#[test]
fn a_session_is_found_by_its_name_in_the_sessions_folder() {
    use link_hub_core::settings::HubSettings;
    let file = scene_session("6 Strikes To Notes").canonicalize().unwrap();
    assert_eq!(HubSettings::sessions_dir().unwrap().canonicalize().unwrap(), file.parent().unwrap());
    assert_eq!(HubSettings::resolve_session("6 Strikes To Notes").canonicalize().unwrap(), file);
    assert_eq!(HubSettings::resolve_session("6 Strikes To Notes.hubsession.json").canonicalize().unwrap(), file);
    assert_eq!(HubSettings::resolve_session(file.to_str().unwrap()), file);
    assert_eq!(HubSettings::resolve_session("no such session"), std::path::PathBuf::from("no such session"));
}

/// The session beside `6 Strikes To Notes`, opened as the window opens it, with a client that
/// shares what the scene shares: a strike on the bar of E5 plays E5 on channel 1 of the port the
/// session names, which the hub makes. `5 Touch To MPE` binds both its routes the same way.
#[test]
fn the_note_scenes_sessions_play_the_targets_they_strike() {
    let b = ScriptedBackend::new();
    b.allow_virtual_ports();
    let hub = start(&b);
    hub.open_hub_session(&scene_session("6 Strikes To Notes")).unwrap();
    let p = connect(&hub, "Strikes To Notes");
    let feed = declare(&p, "Strikes To Notes", "strikes", strikes_schema().to_description(access::READABLE, 32));
    p.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == feed && d.wanted => Some(()),
        _ => None,
    })
    .expect("no demand");
    assert!(wait_until(|| hub.summary().channels.note_outputs.first().is_some_and(|o| o.port_open)), "the port 'Link Notes' made");
    strike(&p, feed, 1, 76.0, 1.5);
    assert!(wait_until(|| !note_ons(&b, "Link Notes").is_empty()), "{:?}", b.sent("Link Notes"));
    assert_eq!(note_ons(&b, "Link Notes"), ["90 4C 7F"], "plain MIDI, channel 1, E5 at full velocity");
    part(&p, feed, 1);
    // The least length of the session (0.08 s) holds the note-off back.
    assert!(wait_until(|| note_offs(&b, "Link Notes").len() == 1));
    hub.stop();

    let b = ScriptedBackend::new();
    b.allow_virtual_ports();
    let hub = start(&b);
    hub.open_hub_session(&scene_session("5 Touch To MPE")).unwrap();
    let p = connect(&hub, "Touch To MPE");
    declare(&p, "Touch To MPE", "keys", Schema::known("pitchedTouch").unwrap().to_description(access::READABLE, 32));
    declare(&p, "Touch To MPE", "pads", Schema::known("pitchedPointer").unwrap().to_description(access::READABLE, 32));
    assert!(wait_until(|| {
        let s = hub.summary().channels;
        s.routes.len() == 2 && s.routes.iter().all(|r| r.bound && r.errors.is_empty()) && s.note_outputs.iter().all(|o| o.port_open && o.errors.is_empty())
    }), "{:?}", hub.summary().channels.routes.iter().map(|r| (&r.route.name, &r.errors)).collect::<Vec<_>>());
    hub.stop();
}

fn hub_route(name: &str, from: &str, to: &str) -> link_channels::RouteJson {
    use link_channels::{EndJson, RouteJson};
    RouteJson::new(name, EndJson { owner: "hub".into(), channel: from.into(), ..Default::default() }, EndJson { owner: "hub".into(), channel: to.into(), ..Default::default() })
}

/// Channels.md §6: a route between hub channels that would close a cycle of them is refused
/// when it is made; one that a session file holds is unbound with the error `cycle`.
#[test]
fn a_route_that_closes_a_cycle_of_hub_channels_is_refused() {
    let b = ScriptedBackend::new();
    let hub = start(&b);
    for c in ["a", "b", "c"] {
        hub.set_hub_channel(HubChannelJson::new(c, "note")).unwrap();
    }
    hub.set_route(hub_route("a to b", "a", "b")).unwrap();
    hub.set_route(hub_route("b to c", "b", "c")).unwrap();
    let e = hub.set_route(hub_route("c to a", "c", "a")).unwrap_err();
    assert!(e.starts_with("cycle") && e.contains("c → a → b → c"), "{e}");
    let e = hub.set_route(hub_route("a to a", "a", "a")).unwrap_err();
    assert!(e.starts_with("cycle"), "{e}");
    // Off, it closes nothing; turned on, it is refused again.
    let mut off = hub_route("c to a", "c", "a");
    off.on = false;
    hub.set_route(off).unwrap();
    assert!(hub.set_route(hub_route("c to a", "c", "a")).is_err());
    // Changing a route of the cycle's own name is no cycle with itself.
    hub.set_route(hub_route("b to c", "b", "c")).unwrap();

    // A session file that holds a cycle: the route that closes it is unbound, the others work.
    let mut s = hub.hub_session();
    s.routes.retain(|r| r.on);
    s.routes.push(hub_route("c to a", "c", "a"));
    let path = std::env::temp_dir().join(format!("link-cycle-{}.json", std::process::id()));
    std::fs::write(&path, s.to_text()).unwrap();
    hub.open_hub_session(&path).unwrap();
    let _ = std::fs::remove_file(&path);
    let routes = hub.summary().channels.routes;
    let of = |n: &str| routes.iter().find(|r| r.route.name == n).unwrap();
    assert!(of("a to b").bound && of("b to c").bound);
    let c = of("c to a");
    assert!(!c.bound);
    assert_eq!(c.errors.iter().map(|e| e.code).collect::<Vec<_>>(), vec!["cycle"]);
    hub.stop();
}
