//! A route's graph asked of the hub (Channels.md §4.1, protocol 0.4; spike S3 of the plan of
//! Phase 5): the call `graph` on the route's node of `hub/state`, what its result carries and
//! what an older client sees of it, the revision that stands for the graph, and the refusals; and
//! the call `set-graph`, by which a tool replaces it.

use link_channels::{EndJson, GraphFile, GraphJson, NodeJson, RouteJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::state::StateStore;
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::*;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(5);

struct Rig {
    hub: Hub,
    peer: Peer,
    state: u16,
    store: StateStore,
    number: u32,
}

impl Rig {
    fn new() -> Rig {
        Rig::of_kind(peer_kind::TOOL)
    }

    fn of_kind(kind: u8) -> Rig {
        let config = HubConfig { name: "Graphs".into(), hub_id: 7, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
        Rig::start(config, Arc::new(ScriptedBackend::new()), kind)
    }

    fn start(config: HubConfig, ports: Arc<ScriptedBackend>, kind: u8) -> Rig {
        let hub = Hub::start(config, ports).unwrap();
        let peer = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), Hello { peer_kind: Some(kind), ..hello(role::CLIENT, "Editor", "tests") }, T).unwrap();
        let state = peer
            .wait_for(T, |f| match &f.body {
                Body::FeedList(l) => l.entries.iter().find(|e| e.name == "hub/state").map(|e| e.id),
                _ => None,
            })
            .unwrap();
        peer.send_connection(Body::Subscribe(Subscribe { pattern: "hub/state".into(), paths: vec![] })).unwrap();
        Rig { hub, peer, state, store: StateStore::new(), number: 0 }
    }

    /// Reads frames until `done` holds of the state.
    fn until(&mut self, what: &str, done: impl Fn(&StateStore) -> bool) {
        let end = Instant::now() + T;
        while !done(&self.store) {
            assert!(Instant::now() < end, "{what} did not come");
            if let Some(f) = self.peer.recv(Duration::from_millis(50)) {
                self.apply(&f);
            }
        }
    }

    fn apply(&mut self, f: &Frame) {
        match &f.body {
            Body::Snapshot { revision, records } if f.feed == self.state => self.store.apply_snapshot(*revision, records),
            Body::Changes { revision, records } if f.feed == self.state => {
                self.store.apply_changes(*revision, records);
            }
            _ => {}
        }
    }

    fn revision(&self, route: &str) -> Option<i64> {
        match self.store.find(&format!("routes/{route}/revision")).map(|id| &self.store.nodes[&id].value) {
            Some(Value::Int(i)) => Some(*i),
            _ => None,
        }
    }

    fn command(&mut self, path: &str, op: CommandOp) -> CommandResult {
        self.number += 1;
        let (number, node) = (self.number, self.store.find(path).unwrap_or(999_999));
        self.peer.send_on(self.state, Body::Command(Command { number, node, op })).unwrap();
        let end = Instant::now() + T;
        while Instant::now() < end {
            if let Some(f) = self.peer.recv(Duration::from_millis(50)) {
                self.apply(&f);
                if let Body::CommandResult(r) = &f.body {
                    if r.number == number {
                        return r.clone();
                    }
                }
            }
        }
        panic!("no result of {path}");
    }

    fn call(&mut self, path: &str, action: &str) -> CommandResult {
        self.command(path, CommandOp::Call { action: action.into(), arguments: vec![] })
    }

    fn set_graph(&mut self, path: &str, text: &str, replaces: i64) -> CommandResult {
        self.command(path, CommandOp::Call { action: "set-graph".into(), arguments: vec![Value::Text(text.into()), Value::Int(replaces)] })
    }

    /// The graph file of the route `r`, its remap giving `out` to 1.
    fn file(&self, out: f64) -> GraphFile {
        let mut f = self.hub.graph_file("r").unwrap();
        f.graph.nodes.iter_mut().find(|n| n.id == "n").unwrap().options.insert("out".into(), serde_json::json!([out, 1]));
        f
    }
}

fn end(owner: &str, channel: &str, schema: &str) -> EndJson {
    EndJson { owner: owner.into(), channel: channel.into(), schema: serde_json::from_value(schema.into()).unwrap() }
}

/// A route between two absent clients, its schemas written by name, with `extra` remaps.
fn route(name: &str, extra: usize) -> RouteJson {
    let mut r = RouteJson::new(name, end("A", "pad", "empty: x:fixed, level"), end("B", "lamp", "empty: x:fixed, size"));
    let mut g: GraphJson = serde_json::from_str(
        r#"{ "nodes": [ { "id": "source", "type": "source", "at": [0, 0] }, { "id": "n", "type": "remap", "at": [200, 0], "options": { "out": [0.2, 1] } }, { "id": "destination", "type": "destination", "at": [400, 0] } ],
             "wires": [ { "from": "source.x", "to": "destination.x" }, { "from": "source.level", "to": "n.value" }, { "from": "n.value", "to": "destination.size" } ] }"#,
    )
    .unwrap();
    for i in 0..extra {
        g.nodes.push(NodeJson::new(&format!("spare node {i}"), "remap", [i as f32, 300.0]));
    }
    r.graph = Some(g);
    r
}

fn text(r: &CommandResult) -> &str {
    match &r.value {
        Some(Value::Text(t)) => t,
        v => panic!("no text: {v:?} ({})", r.text),
    }
}

#[test]
fn a_routes_graph_is_told_as_a_graph_file() {
    let mut rig = Rig::new();
    // A `/` in a name is a `-` in the tree (Channels.md §4).
    rig.hub.set_route(route("pad/lamp", 60)).unwrap();
    rig.until("the route", |s| s.find("routes/pad-lamp/revision").is_some());
    let r = rig.call("routes/pad-lamp", "graph");
    assert_eq!((r.status, r.reason, r.text.as_str()), (command_status::DONE, 0, ""));
    let t = text(&r).to_string();
    assert!(t.len() > 2_000, "some kilobytes: {}", t.len());
    let f = GraphFile::parse(&t).unwrap();
    assert_eq!((f.name.as_str(), f.version, f.from.name.as_str(), f.to.name.as_str()), ("pad/lamp", 1, "empty+x+level", "empty+x+size"));
    assert_eq!(f.graph.nodes, route("", 60).graph.unwrap().nodes, "nodes with their places");
    assert!(f.graph.extra.is_empty(), "the revision is no part of the graph");
    let j: serde_json::Value = serde_json::from_str(&t).unwrap();
    assert_eq!(j["revision"].as_i64(), rig.revision("pad-lamp"), "the revision the state tells");

    // What a client of 0.3 reads of the same frame: up to the text, and no further.
    let mut bytes = Vec::new();
    Frame::on_feed(rig.state, 0, Body::CommandResult(r.clone())).encode(&mut bytes);
    let mut old = Vec::new();
    Frame::on_feed(rig.state, 0, Body::CommandResult(CommandResult { value: None, ..r })).encode(&mut old);
    assert_eq!(&bytes[..old.len()], &old[..], "the frame of 0.3, then the value");
    rig.hub.stop();
}

#[test]
fn the_revision_stands_for_what_the_graph_is() {
    let mut rig = Rig::new();
    let first = route("r", 0);
    rig.hub.set_route(first.clone()).unwrap();
    rig.until("the route", |s| s.find("routes/r/revision").is_some());
    let a = rig.revision("r").unwrap();
    assert!(a > 0 && a < 1 << 53);
    // An option changed: another. Set back: the same.
    let mut second = first.clone();
    second.graph.as_mut().unwrap().nodes[1].options.insert("out".into(), serde_json::json!([0.3, 1]));
    rig.hub.set_route(second).unwrap();
    rig.until("another revision", |s| s.find("routes/r/revision").map(|id| s.nodes[&id].value != Value::Int(a)).unwrap_or(false));
    rig.hub.set_route(first.clone()).unwrap();
    rig.until("the first revision again", |s| s.find("routes/r/revision").map(|id| s.nodes[&id].value == Value::Int(a)).unwrap_or(false));
    rig.hub.stop();

    // A node moved, a number written another way, options in another order: the same graph.
    let g = first.graph.unwrap();
    let mut moved = g.clone();
    moved.nodes[1].at = Some([9.0, 9.0]);
    moved.nodes[2].at = None;
    assert_eq!(moved.revision(), a);
    let one = |t: &str| serde_json::from_str::<GraphJson>(t).unwrap().revision();
    assert_eq!(
        one(r#"{ "nodes": [ { "id": "n", "type": "remap", "options": { "in": [0, 1], "out": [0.2, 1] } } ] }"#),
        one(r#"{ "nodes": [ { "type": "remap", "id": "n", "options": { "out": [0.2, 1.0], "in": [0.0, 1] } } ] }"#)
    );
    assert_ne!(one(r#"{ "nodes": [ { "id": "a", "type": "add" } ] }"#), one(r#"{ "nodes": [ { "id": "a", "type": "min" } ] }"#));
}

#[test]
fn what_cannot_be_told_is_refused_with_its_reason() {
    let mut rig = Rig::new();
    rig.hub.set_route(route("long", 1200)).unwrap();
    rig.hub.set_route(RouteJson::new("unknown", EndJson { owner: "A".into(), channel: "pad".into(), ..Default::default() }, EndJson { owner: "B".into(), channel: "lamp".into(), ..Default::default() })).unwrap();
    rig.until("the routes", |s| s.find("routes/long/revision").is_some() && s.find("routes/unknown/revision").is_some());
    let r = rig.call("routes/long", "graph");
    assert_eq!((r.status, r.reason, r.value), (command_status::REFUSED, command_reason::OTHER, None), "{}", r.text);
    assert!(r.text.contains("too long"), "{}", r.text);
    let r = rig.call("routes/unknown", "graph");
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::OTHER));
    assert!(r.text.contains("not known yet"), "{}", r.text);
    // Another action, another node, a set, a node that is not there.
    assert_eq!(rig.call("routes/long", "remove").reason, command_reason::NO_SUCH_ACTION);
    assert_eq!(rig.call("hub/name", "graph").reason, command_reason::NO_SUCH_ACTION);
    assert_eq!(rig.command("routes/long", CommandOp::Set(Value::Int(1))).reason, command_reason::READ_ONLY);
    assert_eq!(rig.call("routes/gone", "graph").reason, command_reason::NO_SUCH_NODE);
    rig.hub.stop();
}

#[test]
fn a_tool_replaces_a_routes_graph_when_the_hub_accepts_it() {
    let mut rig = Rig::new();
    rig.hub.set_route(route("r", 0)).unwrap();
    rig.until("the route", |s| s.find("routes/r/revision").is_some());
    let accepts = |s: &StateStore| s.find("hub/accepts-graphs").map(|id| s.nodes[&id].value.clone());
    assert_eq!(accepts(&rig.store), Some(Value::Bool(false)), "off until the hub's user puts it on");
    let first = rig.revision("r").unwrap();
    let text = rig.file(0.5).to_text();

    let r = rig.set_graph("routes/r", &text, first);
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::COMMANDS_OFF), "{}", r.text);
    assert_eq!(rig.file(0.5).graph.revision(), GraphFile::parse(&text).unwrap().graph.revision());
    assert_eq!(rig.hub.graph_file("r").unwrap().graph.revision(), first, "nothing changed");

    rig.hub.set_accept_graphs(true);
    rig.until("the switch told", |s| accepts(s) == Some(Value::Bool(true)));
    assert!(rig.hub.summary().accept_graphs);
    // Its settings, and the name and ends the file gives, change nothing of the route.
    let mut f = rig.file(0.5);
    f.name = "another".into();
    let r = rig.set_graph("routes/r", &f.to_text(), first);
    let second = f.graph.revision();
    assert_eq!((r.status, r.reason, r.value), (command_status::DONE, 0, Some(Value::Int(second))), "{}", r.text);
    assert_ne!(second, first);
    rig.until("its revision", |s| s.find("routes/r/revision").map(|id| s.nodes[&id].value == Value::Int(second)).unwrap_or(false));
    let now = rig.hub.graph_file("r").unwrap();
    assert_eq!((now.name.as_str(), &now.graph), ("r", &f.graph), "nodes with their places");
    let told = rig.hub.route_graph("r").unwrap();
    assert_eq!((told.sent, told.sent_by.as_str()), (1, "Editor"), "what the window tells its user");

    // The graph changed since: what was sent for the earlier one is refused.
    let r = rig.set_graph("routes/r", &rig.file(0.7).to_text(), first);
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::OTHER));
    assert!(r.text.contains("changed in the hub meanwhile"), "{}", r.text);

    // A graph with an error stops nothing that works: it is not taken.
    let mut bad = rig.file(0.7);
    bad.graph.wires[0].to = "destination.gone".into();
    let r = rig.set_graph("routes/r", &bad.to_text(), second);
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::OTHER));
    assert!(r.text.contains("gone"), "it says which: {}", r.text);

    for args in [vec![], vec![Value::Text("{ not json".into()), Value::Int(second)], vec![Value::Text(text.clone())], vec![Value::Int(second), Value::Text(text.clone())]] {
        let r = rig.command("routes/r", CommandOp::Call { action: "set-graph".into(), arguments: args });
        assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::BAD_VALUE), "{}", r.text);
    }
    assert_eq!(rig.set_graph("hub/name", &text, 0).reason, command_reason::NO_SUCH_ACTION);
    assert_eq!(rig.hub.graph_file("r").unwrap().graph.revision(), second, "none of them changed it");
    rig.hub.stop();
}

/// A scene never changes the hub, whatever the switch says.
#[test]
fn only_a_tool_may_send_a_graph() {
    for kind in [peer_kind::OTHER, peer_kind::ENGINE, peer_kind::WORKSTATION] {
        let mut rig = Rig::of_kind(kind);
        rig.hub.set_accept_graphs(true);
        rig.hub.set_route(route("r", 0)).unwrap();
        rig.until("the route", |s| s.find("routes/r/revision").is_some());
        let first = rig.revision("r").unwrap();
        let r = rig.set_graph("routes/r", &rig.file(0.5).to_text(), first);
        assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::OTHER));
        assert!(r.text.contains("only a tool"), "{}", r.text);
        assert_eq!(rig.call("routes/r", "graph").status, command_status::DONE, "which it may still read");
        rig.hub.stop();
    }
}

#[test]
fn a_graph_sent_sets_a_route_ticking_and_ends_the_earlier_form() {
    let mut rig = Rig::new();
    rig.hub.set_accept_graphs(true);
    // Of the earlier form: a mapping, no graph.
    let mut r = route("r", 0);
    r.graph = None;
    rig.hub.set_route(r).unwrap();
    // One that does not tick.
    let mut still = route("still", 0);
    still.tick = 0;
    rig.hub.set_route(still).unwrap();
    rig.until("the routes", |s| s.find("routes/r/revision").is_some() && s.find("routes/still/revision").is_some());
    let find = |rig: &Rig, name: &str| rig.hub.summary().channels.routes.iter().find(|r| r.route.name == name).unwrap().clone();

    let revision = rig.revision("r").unwrap();
    let sent = rig.hub.graph_file("still").unwrap();
    assert_eq!(rig.set_graph("routes/r", &sent.to_text(), revision).status, command_status::DONE);
    let now = find(&rig, "r");
    assert_eq!(now.form, "graph");

    let revision = rig.revision("still").unwrap();
    let mut f = sent.clone();
    f.graph.nodes[1].options.insert("out".into(), serde_json::json!([0.5, 1]));
    assert_eq!(rig.set_graph("routes/still", &f.to_text(), revision).status, command_status::DONE);
    assert_eq!(find(&rig, "still").route.tick, 0, "no node of time: as it was");
    let mut smooth = NodeJson::new("s", "smooth", [200.0, 100.0]);
    smooth.options.insert("time".into(), serde_json::json!(0.1));
    f.graph.nodes.push(smooth);
    let revision = rig.hub.graph_file("still").unwrap().graph.revision();
    let done = rig.set_graph("routes/still", &f.to_text(), revision);
    assert_eq!(done.status, command_status::DONE, "{}", done.text);
    assert_eq!(find(&rig, "still").route.tick, 100, "its first node of time");
    rig.hub.stop();
}

/// The graph file of a route's name (Graphs.md §2): offered while it says another graph and is
/// newer than the route's, and never taken by the hub itself.
#[test]
fn a_newer_file_of_a_routes_name_is_offered() {
    use std::time::SystemTime;
    let rig = Rig::new();
    let dir = std::env::temp_dir().join(format!("link-offers-{}", std::process::id()));
    std::fs::create_dir_all(&dir).unwrap();
    let offers = || rig.hub.graph_offers(&dir);
    let path = dir.join("pad-lamp.linkgraph.json");
    let write = |out: f64, at: SystemTime| {
        let mut f = rig.hub.graph_file("pad/lamp").unwrap();
        f.graph.nodes[1].options.insert("out".into(), serde_json::json!([out, 1]));
        std::fs::write(&path, f.to_text()).unwrap();
        std::fs::File::options().write(true).open(&path).unwrap().set_modified(at).unwrap();
    };
    let (hour, now) = (Duration::from_secs(3600), SystemTime::now());

    rig.hub.set_route(route("pad/lamp", 0)).unwrap();
    assert!(offers().is_empty(), "no file");
    write(0.2, now + hour);
    assert!(offers().is_empty(), "the same graph");
    write(0.5, now - hour);
    let o = offers();
    assert_eq!((o.len(), o[0].route.as_str(), o[0].file.as_str(), o[0].problem.is_none()), (1, "pad/lamp", "pad-lamp.linkgraph.json", true), "a route just made is offered an older file");
    assert_ne!(rig.hub.graph_file("pad/lamp").unwrap().graph, Hub::read_offer(&dir, "pad/lamp").unwrap().graph, "and has not taken it");

    // Its graph changed here since: the older file is not offered, a newer one is. A node moved
    // or a setting is no change of the graph.
    let mut r = route("pad/lamp", 0);
    r.graph.as_mut().unwrap().nodes[1].at = Some([1.0, 2.0]);
    r.rate = 20;
    rig.hub.set_route(r.clone()).unwrap();
    assert_eq!(offers().len(), 1);
    r.graph.as_mut().unwrap().nodes[1].options.insert("out".into(), serde_json::json!([0.4, 1]));
    rig.hub.set_route(r.clone()).unwrap();
    assert!(offers().is_empty(), "older than the change");
    write(0.5, now + hour);
    assert_eq!(offers().len(), 1);
    r.graph = Some(Hub::read_offer(&dir, "pad/lamp").unwrap().graph);
    rig.hub.set_route(r).unwrap();
    assert!(offers().is_empty(), "taken");

    std::fs::write(&path, "{ not json").unwrap();
    std::fs::File::options().write(true).open(&path).unwrap().set_modified(now + hour).unwrap();
    assert!(offers()[0].problem.is_some(), "one that cannot be read says so");

    // Loaded with a session: held against the time the session was saved.
    let session = dir.join("s.hubsession.json");
    rig.hub.save_hub_session(Some(&session)).unwrap();
    write(0.7, now - hour);
    rig.hub.open_hub_session(&session).unwrap();
    assert!(offers().is_empty(), "older than the session");
    write(0.7, now + hour);
    assert_eq!(offers().len(), 1);
    rig.hub.stop();
    std::fs::remove_dir_all(&dir).ok();
}

/// Measures, in release (`--ignored --nocapture`): the hub delay of a MIDI message, a note a
/// millisecond for three seconds, while a tool does nothing, asks for a graph of 63 nodes a
/// hundred times a second, or sends one as often. The three are taken twice, in turn.
#[test]
#[ignore]
fn m10_notes_while_a_graph_is_asked_for() {
    const NOTES: usize = 3000;
    let run = |what: &str| {
        let ports = Arc::new(ScriptedBackend::new());
        ports.add_input("Keys");
        let config = HubConfig { name: "M10".into(), port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), accept_graphs: true, ..Default::default() };
        let mut rig = Rig::start(config, ports.clone(), peer_kind::TOOL);
        rig.hub.set_route(route("r", 60)).unwrap();
        rig.until("the route", |s| s.find("routes/r/revision").is_some());
        let reader = Peer::connect(&format!("127.0.0.1:{}", rig.hub.address().port()), hello(role::CLIENT, "reader", "tests"), T).unwrap();
        reader.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/Keys".into(), paths: vec![] })).unwrap();
        std::thread::sleep(Duration::from_millis(300));
        let notes = std::thread::spawn(move || {
            let mut got = 0;
            while got < NOTES {
                match reader.recv(T) {
                    Some(Frame { body: Body::Events(_), .. }) => got += 1,
                    Some(_) => {}
                    None => break,
                }
            }
            (got, reader)
        });
        let player = {
            let ports = ports.clone();
            std::thread::spawn(move || {
                let start = Instant::now();
                for i in 0..NOTES {
                    while start.elapsed() < Duration::from_micros(i as u64 * 1000) {
                        std::hint::spin_loop();
                    }
                    ports.play("Keys", &[0x90, (i % 128) as u8, 1]);
                }
            })
        };
        let mut calls = 0;
        let mut revision = rig.revision("r").unwrap();
        let start = Instant::now();
        while !player.is_finished() {
            if what != "nothing" && start.elapsed() >= Duration::from_millis(10 * calls) {
                let r = if what == "asked" { rig.call("routes/r", "graph") } else { rig.set_graph("routes/r", &rig.file(0.1 + (calls % 9) as f64 / 10.0).to_text(), revision) };
                assert_eq!(r.status, command_status::DONE, "{}", r.text);
                if let Some(Value::Int(now)) = r.value {
                    revision = now;
                }
                calls += 1;
            }
            std::thread::sleep(Duration::from_micros(200));
        }
        let (got, _reader) = notes.join().unwrap();
        assert_eq!(got, NOTES);
        let d = rig.hub.summary().peers.iter().find(|p| p.name == "reader").unwrap().hub_delay;
        rig.hub.stop();
        (d, calls)
    };
    let _ = run("nothing");
    for what in ["nothing", "asked", "sent", "nothing", "asked", "sent"] {
        let (d, calls) = run(what);
        println!("M10 a graph {what:<8} {calls:>4} times in 3 s: hub delay of a note: median {} us, p99 {} us, worst {} us over {}", d.median, d.p99, d.worst, d.count);
    }
}
