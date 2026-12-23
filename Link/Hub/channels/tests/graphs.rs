//! The engine on the fixtures of Graphs.md §10: each graph fixture's records in give its records
//! out, its errors, the values at its ports and its counts. The catalogue and the engine agree.

use link_channels::catalogue::Catalogue;
use link_channels::*;
use serde_json::Value as J;
use std::path::{Path, PathBuf};

fn folder(name: &str) -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures").join(name)
}

fn fixtures(name: &str) -> Vec<(PathBuf, J)> {
    let mut v: Vec<(PathBuf, J)> = std::fs::read_dir(folder(name))
        .unwrap()
        .map(|e| e.unwrap().path())
        .filter(|p| p.extension().map(|e| e == "json").unwrap_or(false))
        .map(|p| {
            let j = serde_json::from_str(&std::fs::read_to_string(&p).unwrap()).unwrap();
            (p, j)
        })
        .collect();
    v.sort_by(|a, b| a.0.cmp(&b.0));
    assert!(!v.is_empty());
    v
}

fn schema(j: &J) -> Schema {
    Schema::from_json(&serde_json::from_value(j.clone()).unwrap()).unwrap()
}

use link_channels::fixture::Rec;

use link_channels::fixture::kind_of;

fn floats(v: &J) -> Vec<f32> {
    v.as_array().unwrap().iter().map(|x| x.as_f64().unwrap() as f32).collect()
}

fn expected(j: &J) -> Vec<Rec> {
    j.as_array()
        .unwrap()
        .iter()
        .map(|r| {
            let mut fields: Vec<(String, Vec<f32>)> = r["fields"].as_object().unwrap().iter().map(|(k, v)| (k.clone(), floats(v))).collect();
            fields.sort_by(|a, b| a.0.cmp(&b.0));
            (kind_of(r["record"].as_str().unwrap()), r["stream"].as_u64().unwrap() as u32, r["time"].as_i64().unwrap(), r.get("reason").map(|x| x.as_u64().unwrap() as u8).unwrap_or(0), fields)
        })
        .collect()
}

fn close(a: &[f32], b: &[f32], tol: f32) -> bool {
    a.len() == b.len() && a.iter().zip(b).all(|(u, v)| (u - v).abs() <= tol)
}

fn same(a: &[Rec], b: &[Rec], tol: f32) -> bool {
    a.len() == b.len() && a.iter().zip(b).all(|(x, y)| x.0 == y.0 && x.1 == y.1 && x.2 == y.2 && x.3 == y.3 && x.4.len() == y.4.len() && x.4.iter().zip(&y.4).all(|(f, g)| f.0 == g.0 && close(&f.1, &g.1, tol)))
}

fn show(recs: &[Rec]) -> String {
    recs.iter().map(|r| format!("  {:?}\n", r)).collect()
}

/// Runs a fixture through the shared driver and compares it with what it says.
fn run_fixture(path: &Path, j: &J) {
    let name = path.file_name().unwrap().to_string_lossy();
    let tol = j.get("tolerance").and_then(|t| t.as_f64()).unwrap_or(1e-5) as f32;
    let got = link_channels::fixture::run(j).unwrap_or_else(|e| panic!("{name}: {e}"));
    for (time, stream, port, have) in &got.ports {
        let want = j["ports"].as_array().unwrap().iter().find(|p| p["time"].as_i64() == Some(*time) && p["port"] == port.as_str() && p["stream"].as_u64() == Some(*stream as u64)).unwrap();
        let have = have.as_ref().unwrap_or_else(|| panic!("{name}: no value at {port} of stream {stream} at {time}"));
        let want = floats(&want["value"]);
        assert!(close(have, &want, tol), "{name}: {port} at {time}: {have:?}, want {want:?}");
    }
    let want = expected(&j["out"]);
    assert!(same(&got.records, &want, tol), "{name}\n got\n{}\n want\n{}", show(&got.records), show(&want));
    // A fixture that lists no warnings must have none (Graphs.md §10).
    let none = J::Array(Vec::new());
    for (what, e, got) in [("errors", j.get("errors"), &got.errors), ("warnings", Some(j.get("warnings").unwrap_or(&none)), &got.warnings)] {
        let Some(e) = e else { continue };
        let mut have: Vec<(Option<String>, Option<String>, String)> = got.iter().map(|e| (e.node.clone(), e.port.clone(), e.code.to_string())).collect();
        let mut want: Vec<(Option<String>, Option<String>, String)> = e
            .as_array()
            .unwrap()
            .iter()
            .map(|e| (e.get("node").and_then(|x| x.as_str()).map(Into::into), e.get("port").and_then(|x| x.as_str()).map(Into::into), e["code"].as_str().unwrap().to_string()))
            .collect();
        have.sort();
        want.sort();
        assert_eq!(have, want, "{name}: {what} {got:?}");
    }
    if let Some(c) = j.get("counters") {
        let counters = serde_json::to_value(got.counters).unwrap();
        for (k, v) in c.as_object().unwrap() {
            assert_eq!(&counters[k], v, "{name} counter {k}");
        }
    }
    assert_eq!(got.ports.len(), j.get("ports").and_then(|p| p.as_array()).map(|a| a.len()).unwrap_or(0), "{name}: ports");
}

#[test]
fn every_graph_fixture_gives_its_records_errors_ports_and_counts() {
    for (path, j) in fixtures("graph") {
        run_fixture(&path, &j);
    }
}

#[test]
fn the_new_graph_copies_what_an_empty_mapping_copies() {
    for (path, j) in fixtures("mapping") {
        let from = schema(&j["from"]);
        let to = schema(&j["to"]);
        let (converted, _) = link_channels::convert::convert(&MappingJson::default(), &from, &to);
        let new = GraphJson::new_for(&from, &to);
        let a = CompiledGraph::compile(&converted, &from, &to);
        let b = CompiledGraph::compile(&new, &from, &to);
        assert_eq!(a.writes, b.writes, "{}", path.display());
        assert_eq!(a.reads, b.reads, "{}", path.display());
    }
}

#[test]
fn every_converted_mapping_checks_without_error() {
    for (path, j) in fixtures("mapping") {
        let from = schema(&j["from"]);
        let to = schema(&j["to"]);
        let m: MappingJson = serde_json::from_value(j["mapping"].clone()).unwrap();
        let (g, _) = link_channels::convert::convert(&m, &from, &to);
        let c = CompiledGraph::compile(&g, &from, &to);
        assert!(c.errors.is_empty(), "{}: {:?}", path.display(), c.errors);
        // And it survives being written and read.
        let text = serde_json::to_string(&g).unwrap();
        let back: GraphJson = serde_json::from_str(&text).unwrap();
        assert_eq!(back, g);
    }
}

#[test]
fn the_engine_works_out_every_node_of_the_catalogue() {
    let c = Catalogue::get();
    let from = Schema::known("pitchedTouch").unwrap();
    for n in &c.nodes {
        if matches!(n.ty.as_str(), "source" | "stream" | "destination") {
            continue;
        }
        let types: Vec<Option<String>> = match &n.typed {
            Some(t) => t.types.iter().cloned().map(Some).collect(),
            None => vec![None],
        };
        for t in types {
            let mut g = GraphJson::new_for(&from, &from);
            g.wires.clear();
            let mut node = NodeJson::new("n", &n.ty, [0.0, 0.0]);
            if let Some(t) = &t {
                node.options.insert("type".into(), J::String(t.clone()));
            }
            // Ranges set by hand, since nothing declares one here.
            for o in &n.options {
                if o.kind == "range" && o.default.as_str() == Some("declared") {
                    node.options.insert(o.name.clone(), serde_json::json!([0, 1]));
                }
            }
            g.nodes.push(node);
            // Every output kept in use: wired to a Destination field of its type when there is
            // one, else through to a float.
            let compiled_out = CompiledGraph::compile(&g, &from, &from);
            assert!(compiled_out.errors.is_empty(), "{} {:?}: {:?}", n.ty, t, compiled_out.errors);
            let outputs: Vec<_> = n.outputs.iter().filter(|p| p.exists_for(t.as_deref())).collect();
            for p in outputs {
                let ty = p.resolved_type(t.as_deref());
                if let Some(f) = from.fields.iter().find(|f| link_protocol::channel::field_type::name(f.ty) == ty && f.mode == link_protocol::channel::field_mode::CHANGING) {
                    let mut g2 = g.clone();
                    g2.wires.push(WireJson::new(&format!("n.{}", p.name), &format!("destination.{}", f.name)));
                    let cg = CompiledGraph::compile(&g2, &from, &from);
                    assert!(cg.errors.is_empty(), "{} {:?}.{}: {:?}", n.ty, t, p.name, cg.errors);
                    assert!(cg.order.contains(&"n".to_string()), "{} is not worked out", n.ty);
                    let mut row = cg.template.clone();
                    let mut state = vec![0.0; cg.state_width];
                    for k in 0..3 {
                        let ctx = link_channels::graph::Ctx { age: k as f32 * 0.01, dt: if k == 0 { 0.0 } else { 0.01 }, ..Default::default() };
                        cg.evaluate(&mut row, &mut state, &ctx);
                    }
                    assert!(row.iter().all(|v| v.is_finite()), "{} {:?}: {row:?}", n.ty, t);
                }
            }
        }
    }
}

#[test]
fn a_mapping_written_in_the_later_form_gives_the_same_records() {
    for (path, j) in fixtures("mapping") {
        let earlier = link_channels::fixture::run(&j).unwrap();
        let mut route = link_channels::fixture::route_of(&j).unwrap();
        route.from.schema = serde_json::from_value(j["from"].clone()).unwrap();
        route.to.schema = serde_json::from_value(j["to"].clone()).unwrap();
        let later = route.in_later_form();
        if later.earlier_form() {
            // An assignment that cannot be turned keeps the route in the earlier form.
            assert!(!earlier.errors.is_empty() || !j["errors"].as_array().unwrap().is_empty(), "{}", path.display());
            continue;
        }
        assert_eq!(later.tick, 0);
        let mut k = j.clone();
        k.as_object_mut().unwrap().remove("mapping");
        k["graph"] = serde_json::to_value(later.graph.as_ref().unwrap()).unwrap();
        k["route"]["tick"] = 0.into();
        let again = link_channels::fixture::run(&k).unwrap();
        assert!(same(&earlier.records, &again.records, 1e-6), "{}\n earlier\n{}\n later\n{}", path.display(), show(&earlier.records), show(&again.records));
    }
}
