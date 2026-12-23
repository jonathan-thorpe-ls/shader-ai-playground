//! `link-graph`: mapping graphs from the command line (Docs/Link/Done/Phase4-MappingGraphs.md §5.8).
//!
//! - `check <file>…`: a graph file (`.linkgraph.json`), a graph fixture or a hub session, each
//!   graph checked against its schemas and the catalogue; prints its errors, exits 1 if any.
//! - `run <fixture>`: prints the records a fixture gives, as the fixture writes them, then its
//!   errors, the values at its ports and the route's counts.
//! - `convert <session> [-o <file>]`: writes a hub session of Phase 3 in the later form, each
//!   mapping turned into its graph (Graphs.md §9).
//! - `templates <folder>`: writes the six templates of notes into the folder from the default
//!   mappings (`Link/Graphs/Templates`; the hub compiles in what is there).

use link_channels::fixture;
use link_channels::{CompiledGraph, GraphFile, GraphJson, Schema, SessionJson};
use serde_json::Value as J;
use std::process::ExitCode;

const USAGE: &str = "usage: link-graph check <file>... | run <fixture> | convert <session> [-o <file>] | templates <folder>";

fn read(path: &str) -> Result<J, String> {
    let text = std::fs::read_to_string(path).map_err(|e| format!("{path}: {e}"))?;
    serde_json::from_str(&text).map_err(|e| format!("{path}: {e}"))
}

fn schema(j: &J) -> Option<Schema> {
    Schema::from_json(&serde_json::from_value(j.clone()).ok()?).filter(|s| !s.fields.is_empty())
}

/// The graphs of a file, each with a label and its two schemas.
fn graphs(path: &str, j: &J) -> Result<Vec<(String, GraphJson, Schema, Schema)>, String> {
    if j.get("format").and_then(|f| f.as_str()) == Some(link_channels::graph::FILE_FORMAT) {
        let f = GraphFile::parse(&j.to_string()).map_err(|e| format!("{path}: {e}"))?;
        let (from, to) = (Schema::from_json(&f.from).ok_or("its from schema cannot be read")?, Schema::from_json(&f.to).ok_or("its to schema cannot be read")?);
        return Ok(vec![(f.name.clone(), f.graph, from, to)]);
    }
    if j.get("format").and_then(|f| f.as_str()) == Some(link_channels::session::FORMAT) {
        let s = SessionJson::parse(&j.to_string()).map_err(|e| format!("{path}: {e}"))?;
        let mut out = Vec::new();
        for r in &s.routes {
            let (Some(from), Some(to)) = (Schema::from_json(&r.from.schema).filter(|s| !s.fields.is_empty()), Schema::from_json(&r.to.schema).filter(|s| !s.fields.is_empty())) else {
                println!("{path}: route '{}': its schemas are not saved, not checked", r.name);
                continue;
            };
            let (g, conversion) = r.graph_for(&from, &to);
            for e in conversion {
                println!("{path}: route '{}': {} '{}': {}", r.name, e.code, e.to, e.text);
            }
            out.push((format!("route '{}'", r.name), g, from, to));
        }
        return Ok(out);
    }
    if let (Some(from), Some(to), Some(g)) = (schema(&j["from"]), schema(&j["to"]), j.get("graph")) {
        let g: GraphJson = serde_json::from_value(g.clone()).map_err(|e| format!("{path}: {e}"))?;
        return Ok(vec![("fixture".into(), g, from, to)]);
    }
    Err(format!("{path}: not a graph file, a graph fixture or a hub session"))
}

fn check(paths: &[String]) -> Result<bool, String> {
    let mut clean = true;
    for path in paths {
        let j = read(path)?;
        for (label, g, from, to) in graphs(path, &j)? {
            let c = CompiledGraph::compile(&g, &from, &to);
            if c.errors.is_empty() {
                println!("{path}: {label}: {} nodes worked out, {} fields written{}{}", c.order.len(), c.writes.iter().count(), if c.time { ", of time" } else { "" }, if c.holds { ", holds" } else { "" });
            }
            for e in &c.errors {
                clean = false;
                println!("{path}: {label}: {} {}", e.code, e.line());
            }
        }
    }
    Ok(clean)
}

fn run(path: &str) -> Result<(), String> {
    let j = read(path)?;
    let r = fixture::run(&j).map_err(|e| format!("{path}: {e}"))?;
    for rec in &r.records {
        println!("{}", fixture::record_json(rec));
    }
    for e in &r.errors {
        println!("error {} {}", e.code, e.line());
    }
    for (time, stream, port, value) in &r.ports {
        println!("port {port} of stream {stream} at {time}: {value:?}");
    }
    println!("counts {}", serde_json::to_string(&r.counters).unwrap_or_default());
    Ok(())
}

fn convert(path: &str, out: Option<&str>) -> Result<(), String> {
    let text = std::fs::read_to_string(path).map_err(|e| format!("{path}: {e}"))?;
    let mut s = SessionJson::parse(&text).map_err(|e| format!("{path}: {e}"))?;
    let mut kept = Vec::new();
    for r in s.routes.iter_mut() {
        let later = r.in_later_form();
        if later.earlier_form() && r.earlier_form() {
            kept.push(r.name.clone());
        }
        *r = later;
    }
    s.version = 2;
    let text = s.to_text();
    match out {
        Some(o) => std::fs::write(o, text + "\n").map_err(|e| format!("{o}: {e}"))?,
        None => println!("{text}"),
    }
    for name in kept {
        eprintln!("route '{name}' kept in the earlier form: its schemas are not saved, or an assignment cannot be turned");
    }
    Ok(())
}

fn templates(dir: &str) -> Result<(), String> {
    std::fs::create_dir_all(dir).map_err(|e| format!("{dir}: {e}"))?;
    for f in link_channels::templates::note_templates_from_defaults() {
        let path = std::path::Path::new(dir).join(link_channels::templates::file_name(&f.name));
        std::fs::write(&path, f.to_text()).map_err(|e| format!("{}: {e}", path.display()))?;
        println!("{}", path.display());
    }
    Ok(())
}

fn main() -> ExitCode {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let result = match args.first().map(String::as_str) {
        Some("check") if args.len() > 1 => check(&args[1..]).map(|clean| if clean { ExitCode::SUCCESS } else { ExitCode::from(1) }),
        Some("run") if args.len() == 2 => run(&args[1]).map(|_| ExitCode::SUCCESS),
        Some("convert") if args.len() == 2 => convert(&args[1], None).map(|_| ExitCode::SUCCESS),
        Some("convert") if args.len() == 4 && args[2] == "-o" => convert(&args[1], Some(&args[3])).map(|_| ExitCode::SUCCESS),
        Some("templates") if args.len() == 2 => templates(&args[1]).map(|_| ExitCode::SUCCESS),
        _ => Err(USAGE.into()),
    };
    match result {
        Ok(c) => c,
        Err(e) => {
            eprintln!("{e}");
            ExitCode::from(2)
        }
    }
}
