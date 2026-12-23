//! M11 (plan §6): what one evaluation of a graph costs, by the graph's size, in the hub's engine.
//! The same graphs are timed in Unity's engine by `LinkGraphCostTests` (the graph package's Edit
//! Mode tests, category `LinkPerformance`), which makes them by the same rule:
//!
//! - `math n`: a float `x` through a chain of `n` nodes, multiply by 1.001 and add 0.001 in turn,
//!   into `y`;
//! - `time n`: `x` through a chain of `n` *Smooth* nodes (rise 0.05, fall 0.1), into `y`;
//! - the five graphs of the Phase 4 scenes, read from `Link/Graphs`.
//!
//! A hundred streams, each evaluated once a step at 100 steps a second with its source's fields
//! changed, as a route ticks them. Ignored by default; run in release:
//! `cargo test -p link-channels --release --test m11_cost -- --ignored --nocapture`.

use link_channels::graph::Ctx;
use link_channels::*;
use std::hint::black_box;
use std::path::PathBuf;
use std::time::Instant;

const STREAMS: usize = 100;
const WARM: usize = 100;
const ROUNDS: usize = 2000;
pub const SIZES: [usize; 5] = [1, 4, 16, 64, 256];

fn schema(text: &str) -> Schema {
    Schema::from_json(&serde_json::from_str::<SchemaJson>(text).unwrap()).unwrap()
}

fn chain(kind: &str, n: usize) -> (GraphJson, Schema, Schema) {
    let from = schema(r#"{ "name": "chainIn", "fields": [ { "name": "x", "type": "float", "mode": "changing" } ] }"#);
    let to = schema(r#"{ "name": "chainOut", "fields": [ { "name": "y", "type": "float", "mode": "changing" } ] }"#);
    let mut g = GraphJson::default();
    g.nodes.push(NodeJson::new("source", "source", [0.0, 0.0]));
    g.nodes.push(NodeJson::new("stream", "stream", [0.0, 80.0]));
    g.nodes.push(NodeJson::new("destination", "destination", [280.0 * (n + 1) as f32, 0.0]));
    let mut last = "source.x".to_string();
    for k in 0..n {
        let id = format!("n{k}");
        let mut node;
        let input;
        if kind == "math" {
            let (ty, b) = if k % 2 == 0 { ("multiply", 1.001) } else { ("add", 0.001) };
            node = NodeJson::new(&id, ty, [280.0 * (k + 1) as f32, 0.0]);
            node.inputs.insert("b".into(), serde_json::json!(b));
            input = "a";
        } else {
            node = NodeJson::new(&id, "smooth", [280.0 * (k + 1) as f32, 0.0]);
            node.options.insert("rise".into(), serde_json::json!(0.05));
            node.options.insert("fall".into(), serde_json::json!(0.1));
            input = "value";
        }
        g.nodes.push(node);
        g.wires.push(WireJson::new(&last, &format!("{id}.{input}")));
        last = format!("{id}.value");
    }
    g.wires.push(WireJson::new(&last, "destination.y"));
    (g, from, to)
}

fn scene_graph(name: &str) -> (GraphJson, Schema, Schema) {
    let path = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../Graphs").join(format!("{name}.linkgraph.json"));
    let f = GraphFile::parse(&std::fs::read_to_string(&path).unwrap()).unwrap();
    (f.graph, Schema::from_json(&f.from).unwrap(), Schema::from_json(&f.to).unwrap())
}

/// Nanoseconds for one evaluation of one stream, over `ROUNDS` steps of `STREAMS` streams.
fn time(g: &GraphJson, from: &Schema, to: &Schema) -> (f64, usize) {
    let c = CompiledGraph::compile(g, from, to);
    assert!(c.errors.is_empty(), "{:?}", c.errors);
    let mut rows: Vec<Vec<f32>> = (0..STREAMS).map(|_| c.template.clone()).collect();
    let mut states: Vec<Vec<f32>> = (0..STREAMS).map(|_| vec![0.0; c.state_width]).collect();
    let mut step = |k: usize| {
        let x = Ctx { age: k as f32 * 0.01, dt: 0.01, ..Ctx::default() };
        for s in 0..STREAMS {
            let row = &mut rows[s];
            let v = ((k as f32) * 0.037 + (s as f32) * 0.11).fract();
            for q in 0..c.source_width {
                row[q] = v;
            }
            black_box(c.evaluate(row, &mut states[s], &x));
        }
    };
    for k in 0..WARM {
        step(k);
    }
    let start = Instant::now();
    for k in WARM..WARM + ROUNDS {
        step(k);
    }
    let ns = start.elapsed().as_nanos() as f64 / (ROUNDS * STREAMS) as f64;
    (ns, g.nodes.len())
}

#[test]
#[ignore]
fn m11_the_cost_of_an_evaluation_by_graph_size() {
    println!("M11 hub engine: {STREAMS} streams x {ROUNDS} steps; ns for one evaluation of one stream");
    println!("graph\tnodes\tns\tns a node");
    for kind in ["math", "time"] {
        for n in SIZES {
            let (g, from, to) = chain(kind, n);
            let (ns, nodes) = time(&g, &from, &to);
            println!("{kind} {n}\t{nodes}\t{ns:.1}\t{:.2}", ns / n as f64);
        }
    }
    for name in ["strike glow", "touch level", "pad glow", "pad centred", "pad echo"] {
        let (g, from, to) = scene_graph(name);
        let (ns, nodes) = time(&g, &from, &to);
        println!("{name}\t{nodes}\t{ns:.1}\t{:.2}", ns / nodes as f64);
    }
}
