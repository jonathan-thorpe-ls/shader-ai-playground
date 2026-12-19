//! The session fixtures of `Link/Specs/Fixtures/session` (LiveSession.md §8): each tree is checked
//! for form; the mock given each session publishes that tree, node by node in its order (plan
//! §5.10, M11); and the capture of that tree gives the session back.

use link_mock::{Mirror, Mock, Script, Session};
use link_protocol::{Record, Value};
use serde_json::{json, Value as Json};
use std::collections::{BTreeMap, HashSet};
use std::path::PathBuf;

const NAMES: [&str; 3] = ["empty", "small", "group"];
const ROOT_ORDER: [&str; 7] = ["song", "tracks", "scenes", "returns", "master", "names", "source"];

fn folder() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures/session")
}

fn read(name: &str, kind: &str) -> Json {
    let path = folder().join(format!("{name}.{kind}.json"));
    let text = std::fs::read_to_string(&path).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
    serde_json::from_str(&text).unwrap_or_else(|e| panic!("{}: {e}", path.display()))
}

/// A node of a tree fixture: its type, its value as JSON, its actions.
#[derive(Debug, Clone)]
struct Node {
    typ: String,
    value: Json,
    actions: Vec<String>,
}

/// Reads a tree fixture and checks its form (LiveSession.md §3 and §8); returns the nodes in order.
fn tree(name: &str) -> Vec<(String, Node)> {
    let doc = read(name, "tree");
    let nodes = doc["nodes"].as_array().unwrap_or_else(|| panic!("{name}: no nodes"));
    let mut seen = HashSet::new();
    let mut out = Vec::new();
    let mut roots = Vec::new();
    for n in nodes {
        let a = n.as_array().unwrap_or_else(|| panic!("{name}: a node is not an array: {n}"));
        assert!(a.len() == 3 || a.len() == 4, "{name}: {n} has {} fields", a.len());
        let path = a[0].as_str().unwrap_or_else(|| panic!("{name}: {n}: no path")).to_string();
        let typ = a[1].as_str().unwrap_or_else(|| panic!("{name}: {n}: no type")).to_string();
        let value = a[2].clone();
        let actions: Vec<String> = a.get(3).map(|x| x.as_array().unwrap().iter().map(|s| s.as_str().unwrap().to_string()).collect()).unwrap_or_default();
        assert!(seen.insert(path.clone()), "{name}: {path} twice");
        match path.rsplit_once('/') {
            Some((parent, _)) => assert!(seen.contains(parent), "{name}: {path} before its parent"),
            None => roots.push(path.clone()),
        }
        let ok = match typ.as_str() {
            "nothing" => value.is_null(),
            "bool" => value.is_boolean(),
            "int" => value.is_i64(),
            "float" => value.is_number(),
            "text" => value.is_string(),
            "colour" => value.as_array().is_some_and(|c| c.len() == 4 && c.iter().all(|x| x.as_u64().is_some_and(|v| v <= 255))),
            "floats" => value.as_array().is_some_and(|f| f.iter().all(|x| x.is_number())),
            other => panic!("{name}: {path} has the type {other}"),
        };
        assert!(ok, "{name}: {path}: {value} is not a {typ}");
        out.push((path, Node { typ, value, actions }));
    }
    assert_eq!(roots, ROOT_ORDER, "{name}: the root's children");
    out
}

fn typ_of(v: &Value) -> &'static str {
    match v {
        Value::Nothing => "nothing",
        Value::Bool(_) => "bool",
        Value::Int(_) => "int",
        Value::Float(_) => "float",
        Value::Text(_) => "text",
        Value::Colour(_) => "colour",
        Value::Floats(_) => "floats",
    }
}

/// The mock's tree as paths in the order declared, from its snapshot.
fn mock_tree(mock: &Mock) -> Vec<(String, Value, Vec<String>)> {
    let (_, records) = mock.snapshot();
    let mut paths: BTreeMap<u32, String> = BTreeMap::new();
    let mut index: BTreeMap<u32, usize> = BTreeMap::new();
    let mut out: Vec<(String, Value, Vec<String>)> = Vec::new();
    for r in records {
        match r {
            Record::Declare { id, parent, name } => {
                let p = if parent == 0 { name } else { format!("{}/{}", paths[&parent], name) };
                paths.insert(id, p.clone());
                index.insert(id, out.len());
                out.push((p, Value::Nothing, Vec::new()));
            }
            Record::Set { id, value } => out[index[&id]].1 = value,
            Record::Actions { id, actions } => out[index[&id]].2 = actions,
            Record::Remove { .. } => panic!("a remove in a snapshot"),
        }
    }
    out
}

/// A value as the fixtures write it.
fn json_of(v: &Value) -> Json {
    match v {
        Value::Nothing => Json::Null,
        Value::Bool(b) => json!(b),
        Value::Int(i) => json!(i),
        Value::Float(f) => json!(f),
        Value::Text(t) => json!(t),
        Value::Colour(c) => json!(c),
        Value::Floats(f) => json!(f),
    }
}

/// Equal as the fixtures compare: numbers within 1e-6 (LiveSession §8).
fn same(a: &Json, b: &Json) -> bool {
    match (a, b) {
        (Json::Number(x), Json::Number(y)) => (x.as_f64().unwrap() - y.as_f64().unwrap()).abs() <= 1e-6,
        (Json::Array(x), Json::Array(y)) => x.len() == y.len() && x.iter().zip(y).all(|(p, q)| same(p, q)),
        _ => a == b,
    }
}

fn fixture_mock(name: &str) -> Mock {
    let text = std::fs::read_to_string(folder().join(format!("{name}.session.json"))).unwrap();
    Mock::new(Session::parse(&text).unwrap_or_else(|e| panic!("{name}: {e}")), Script::default())
}

/// A path with its indexes written `<n>`, so that a difference is listed once for all tracks.
fn pattern(path: &str) -> String {
    path.split('/').map(|s| if s.parse::<u32>().is_ok() { "<n>" } else { s }).collect::<Vec<_>>().join("/")
}

#[test]
fn session_fixtures_are_well_formed() {
    for name in NAMES {
        let t = tree(name);
        let s = read(name, "session");
        for key in ROOT_ORDER.iter().filter(|k| **k != "names") {
            assert!(!s[*key].is_null(), "{name}: the session has no {key}");
        }
        // The counts of the session and of the tree agree.
        let count = |prefix: &str| t.iter().filter(|(p, _)| p.starts_with(prefix) && p[prefix.len()..].parse::<u32>().is_ok()).count();
        assert_eq!(count("tracks/"), s["tracks"].as_array().unwrap().len(), "{name}: tracks");
        assert_eq!(count("scenes/"), s["scenes"].as_array().unwrap().len(), "{name}: scenes");
        assert_eq!(count("returns/"), s["returns"].as_array().unwrap().len(), "{name}: returns");
        assert_eq!(count("song/locators/"), s["song"]["locators"].as_array().unwrap().len(), "{name}: locators");
        // Every slot has playing, triggered and start_beat; launch only where there is a clip.
        for (path, node) in &t {
            if pattern(path) == "tracks/<n>/clips/<n>" {
                for child in ["has_clip", "playing", "triggered", "start_beat"] {
                    assert!(t.iter().any(|(p, _)| *p == format!("{path}/{child}")), "{name}: {path} has no {child}");
                }
                let has_clip = t.iter().find(|(p, _)| *p == format!("{path}/has_clip")).unwrap().1.value.as_bool().unwrap();
                assert_eq!(node.actions.contains(&"launch".to_string()), has_clip, "{name}: {path}: launch and has_clip");
            }
        }
    }
}

#[test]
fn the_mock_publishes_the_tree_of_each_session_fixture() {
    for name in NAMES {
        let fixture = tree(name);
        let ours = mock_tree(&fixture_mock(name));
        for (i, (path, node)) in fixture.iter().enumerate() {
            let Some((p, v, actions)) = ours.get(i) else { panic!("{name}: the mock ends before {path}") };
            assert_eq!(p, path, "{name}: node {i}");
            assert_eq!(typ_of(v), node.typ, "{name}: the type of {path}");
            assert!(same(&json_of(v), &node.value), "{name}: {path} is {} in the mock, {} in the fixture", json_of(v), node.value);
            assert_eq!(actions, &node.actions, "{name}: the actions of {path}");
        }
        assert_eq!(ours.len(), fixture.len(), "{name}: the mock has more nodes than the fixture: {:?}", ours.get(fixture.len()).map(|n| &n.0));
    }
}

#[test]
fn a_capture_of_the_tree_gives_back_the_session_fixture() {
    for name in NAMES {
        let mock = fixture_mock(name);
        let mut mirror = Mirror::default();
        mirror.apply(&mock.snapshot().1);
        let file = read(name, "session");
        let position = file["song"]["position"].as_f64().unwrap();
        let captured = serde_json::to_value(mirror.session(position).unwrap_or_else(|e| panic!("{name}: {e}"))).unwrap();
        let mut expected = file.clone();
        // The capture is the mock's: its form says so.
        expected["source"]["form"] = json!("mock");
        // A clip's notes are in the tree only while it plays or is triggered, sorted (§3.3).
        for track in expected["tracks"].as_array_mut().unwrap() {
            let (playing, fired) = (track["playing_slot"].as_i64().unwrap_or(-1), track["fired_slot"].as_i64().unwrap_or(-1));
            for (j, clip) in track["clips"].as_array_mut().unwrap().iter_mut().enumerate() {
                let Some(clip) = clip.as_object_mut() else { continue };
                let Some(notes) = clip.get("notes").cloned() else { continue };
                if j as i64 != playing && j as i64 != fired {
                    clip.remove("notes");
                } else {
                    let mut n: Vec<Vec<f64>> = serde_json::from_value(notes).unwrap();
                    n.sort_by(|a, b| a[1].total_cmp(&b[1]).then(a[0].total_cmp(&b[0])));
                    clip.insert("notes".into(), json!(n));
                }
            }
        }
        let paths = differences(&captured, &expected, String::new());
        assert!(paths.is_empty(), "{name}: the capture differs at {paths:?}");
        // And the mock of the capture publishes the same tree but for the form.
        let again = Mock::new(serde_json::from_value(captured).unwrap(), Script::default());
        let (a, b) = (mock_tree(&again), mock_tree(&mock));
        assert_eq!(a.len(), b.len());
        for (x, y) in a.iter().zip(&b) {
            if x.0 != "source/form" {
                assert!(x.0 == y.0 && same(&json_of(&x.1), &json_of(&y.1)) && x.2 == y.2, "{name}: {x:?} against {y:?}");
            }
        }
    }
}

/// The paths at which two documents differ, numbers within 1e-6; a missing key is a null.
fn differences(a: &Json, b: &Json, at: String) -> Vec<String> {
    match (a, b) {
        (Json::Object(x), Json::Object(y)) => {
            let keys: std::collections::BTreeSet<&String> = x.keys().chain(y.keys()).collect();
            keys.into_iter().flat_map(|k| differences(x.get(k).unwrap_or(&Json::Null), y.get(k).unwrap_or(&Json::Null), format!("{at}/{k}"))).collect()
        }
        (Json::Array(x), Json::Array(y)) if x.len() == y.len() => x.iter().zip(y).enumerate().flat_map(|(i, (p, q))| differences(p, q, format!("{at}/{i}"))).collect(),
        _ if same(a, b) => Vec::new(),
        _ => vec![format!("{at}: {a} against {b}")],
    }
}
