//! `hub/state` leaf by leaf against `Link/Specs/Fixtures/hubstate` (Channels.md §4). The Unity
//! client's scripted hub is held to the same file (`HubStateFixtureTests`), so a leaf renamed
//! here cannot pass unseen by the client's directory, which is tested against that hub.

use link_channels::{EndJson, HubChannelJson, NoteOutputJson, RouteJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::state::StateStore;
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use serde_json::Value as Json;
use std::collections::BTreeMap;
use std::path::Path;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(5);

fn text<'a>(v: &'a Json, key: &str) -> &'a str {
    v[key].as_str().unwrap_or_else(|| panic!("no text {key} in {v}"))
}

fn description(channel: &Json) -> ChannelDescription {
    let field = |f: &Json| {
        let kind = match f[1].as_str().unwrap() {
            "id" => field_type::ID,
            "float" => field_type::FLOAT,
            other => panic!("the rig has no field of type {other}"),
        };
        let mode = match f[2].as_str().unwrap() {
            "fixed" => field_mode::FIXED,
            "changing" => field_mode::CHANGING,
            other => panic!("the rig has no field of mode {other}"),
        };
        FieldDescription::new(f[0].as_str().unwrap(), kind, mode)
    };
    ChannelDescription {
        ranges: Vec::new(),
        access: match text(channel, "access") {
            "r" => access::READABLE,
            "rw" => access::READABLE | access::WRITABLE,
            other => panic!("the rig has no channel of access {other}"),
        },
        streams: 16,
        schema: text(channel, "schema").into(),
        fields: channel["fields"].as_array().unwrap().iter().map(field).collect(),
    }
}

/// The tree's leaves: every node with a value.
fn leaves(store: &StateStore) -> BTreeMap<String, Value> {
    store.nodes.iter().filter(|(_, n)| n.value != Value::Nothing).map(|(id, n)| (store.path(*id).unwrap(), n.value.clone())).collect()
}

/// What differs, one a line; empty when the tree is the one expected.
fn differences(expected: &BTreeMap<String, Json>, found: &BTreeMap<String, Value>) -> Vec<String> {
    let mut d = Vec::new();
    for (path, want) in expected {
        let Some(value) = found.get(path) else {
            d.push(format!("missing: {path}"));
            continue;
        };
        let same = match (want, value) {
            (Json::String(w), Value::Text(_)) if w == "<text>" => true,
            (Json::String(w), Value::Int(_)) if w == "<int>" => true,
            (Json::String(w), Value::Text(v)) => w == v,
            (Json::Bool(w), Value::Bool(v)) => w == v,
            (Json::Number(w), Value::Int(v)) => w.as_i64() == Some(*v),
            _ => false,
        };
        if !same {
            d.push(format!("{path}: {value:?}, expected {want}"));
        }
    }
    d.extend(found.keys().filter(|p| !expected.contains_key(*p)).map(|p| format!("not in the fixture: {p}")));
    d
}

#[test]
fn the_tree_of_the_rig_is_the_fixture() {
    let file = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures/hubstate/bars.json");
    let rig: Json = serde_json::from_str(&std::fs::read_to_string(file).unwrap()).unwrap();

    let backend = ScriptedBackend::new();
    backend.add_output(text(&rig["noteOutput"], "port"));
    let config = HubConfig { name: text(&rig, "hub").into(), hub_id: 0xABCD, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
    let hub = Hub::start(config, Arc::new(backend)).unwrap();

    let me = &rig["peer"];
    let owner = text(me, "name");
    let mut h = hello(role::CLIENT, owner, text(me, "application"));
    h.peer_kind = Some(peer_kind::ENGINE);
    let peer = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).unwrap();
    let about = me["about"].as_array().unwrap().iter().map(|p| (p[0].as_str().unwrap().to_string(), p[1].as_str().unwrap().to_string())).collect();
    peer.send_connection(Body::Describe(about)).unwrap();
    for c in rig["channels"].as_array().unwrap() {
        let name = format!("channel/{owner}/{}", text(c, "name"));
        peer.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name, channel: Some(description(c)) })).unwrap();
    }
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    let o = &rig["noteOutput"];
    hub.set_note_output(NoteOutputJson::new(text(o, "name"), "notes", text(o, "port"))).unwrap();
    let r = &rig["route"];
    let end = |channel: &str| EndJson { owner: owner.into(), channel: channel.into(), ..Default::default() };
    hub.set_route(RouteJson::new(text(r, "name"), end(text(r, "from")), end(text(r, "to")))).unwrap();

    let state = peer
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "hub/state").map(|e| e.id),
            _ => None,
        })
        .unwrap();
    peer.send_connection(Body::Subscribe(Subscribe { pattern: "hub/state".into(), paths: vec![] })).unwrap();

    let id = peer.welcome.peer_id.to_string();
    let mut expected = BTreeMap::new();
    for part in ["leaves", "hubOnly"] {
        for (path, value) in rig[part].as_object().unwrap() {
            expected.insert(path.replace("<peer>", &id), value.clone());
        }
    }
    let mut store = StateStore::new();
    let until = Instant::now() + T;
    while Instant::now() < until && !differences(&expected, &leaves(&store)).is_empty() {
        if let Some(f) = peer.recv(Duration::from_millis(50)) {
            match f.body {
                Body::Snapshot { revision, records } if f.feed == state => store.apply_snapshot(revision, &records),
                Body::Changes { revision, records } if f.feed == state => {
                    store.apply_changes(revision, &records);
                }
                _ => {}
            }
        }
    }
    for (path, want) in rig["actions"].as_object().unwrap() {
        let node = &store.nodes[&store.find(path).unwrap()];
        let want: Vec<&str> = want.as_array().unwrap().iter().map(|a| a.as_str().unwrap()).collect();
        assert_eq!(node.actions, want, "{path}");
    }
    assert_eq!(store.nodes.values().filter(|n| !n.actions.is_empty()).count(), rig["actions"].as_object().unwrap().len(), "no other node takes an action");
    let d = differences(&expected, &leaves(&store));
    assert!(d.is_empty(), "\n{}", d.join("\n"));
    hub.stop();
}
