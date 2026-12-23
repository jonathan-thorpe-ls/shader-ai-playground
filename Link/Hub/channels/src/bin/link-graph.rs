//! `link-graph`: mapping graphs from the command line (Docs/Link/Done/Phase4-MappingGraphs.md §5.8).
//!
//! - `check <file>…`: a graph file (`.linkgraph.json`), a graph fixture or a hub session, each
//!   graph checked against its schemas and the catalogue; prints its errors, exits 1 if any.
//!   Warnings (Graphs.md §5) are printed and leave the exit code at 0.
//! - `new --from <schema> --to <schema> --name <name>`: writes the new graph of Graphs.md §4 for
//!   two schemas written as text (`"empty: x:fixed, level"`, `pointer`; Channels.md §6.1), as a
//!   graph file. With `--owner <client>[,<client>]` and `--channels <from>,<to>` it writes a
//!   route instead. `-o <file>` writes to a file; a route given a `.hubsession.json` is put in
//!   that session, which is made when it is not there.
//! - `run <fixture>`: prints the records a fixture gives, as the fixture writes them, then its
//!   errors, the values at its ports and the route's counts.
//! - `convert <session> [-o <file>]`: writes a hub session of Phase 3 in the later form, each
//!   mapping turned into its graph (Graphs.md §9).
//! - `templates <folder>`: writes the six templates of notes into the folder from the default
//!   mappings (`Link/Graphs/Templates`; the hub compiles in what is there).

use link_channels::fixture;
use link_channels::{CompiledGraph, EndJson, GraphFile, GraphJson, RouteJson, Schema, SessionJson};
use serde_json::Value as J;
use std::process::ExitCode;

const USAGE: &str = "usage: link-graph check <file>...
       link-graph new --from <schema> --to <schema> --name <name> [--owner <client>[,<client>] --channels <from>,<to>] [-o <file>]
       link-graph run <fixture>
       link-graph convert <session> [-o <file>]
       link-graph templates <folder>

A schema is a name the hub knows, or `empty` with its fields: \"empty: x:fixed, level, tint:colour\"";

fn read(path: &str) -> Result<J, String> {
    let text = std::fs::read_to_string(path).map_err(|e| format!("{path}: {e}"))?;
    serde_json::from_str(&text).map_err(|e| format!("{path}: {e}"))
}

fn schema(j: &J) -> Option<Schema> {
    Schema::from_json(&serde_json::from_value(j.clone()).ok()?).filter(|s| !s.fields.is_empty())
}

/// A graph with a label and its two schemas.
type Labelled = (String, GraphJson, Schema, Schema);

/// The graphs of a file. `clean` is made false by what is wrong before a graph can be checked.
fn graphs(path: &str, j: &J, clean: &mut bool) -> Result<Vec<Labelled>, String> {
    if j.get("format").and_then(|f| f.as_str()) == Some(link_channels::graph::FILE_FORMAT) {
        let f = GraphFile::parse(&j.to_string()).map_err(|e| format!("{path}: {e}"))?;
        let (from, to) = (Schema::from_json(&f.from).ok_or("its from schema cannot be read")?, Schema::from_json(&f.to).ok_or("its to schema cannot be read")?);
        return Ok(vec![(f.name.clone(), f.graph, from, to)]);
    }
    if j.get("format").and_then(|f| f.as_str()) == Some(link_channels::session::FORMAT) {
        let s = SessionJson::parse(&j.to_string()).map_err(|e| format!("{path}: {e}"))?;
        let mut out = Vec::new();
        for r in &s.routes {
            let mut read = true;
            for (end, which) in [(&r.from, "from"), (&r.to, "to")] {
                if let Some(why) = end.schema.problem() {
                    println!("{path}: route '{}': invalid the schema of '{which}' cannot be read: {why}", r.name);
                    (*clean, read) = (false, false);
                }
            }
            if !read {
                continue;
            }
            let (Some(from), Some(to)) = (Schema::from_json(&r.from.schema).filter(|s| !s.fields.is_empty()), Schema::from_json(&r.to.schema).filter(|s| !s.fields.is_empty())) else {
                println!("{path}: route '{}': its schemas are not saved, not checked (write them by name: \"schema\": \"empty: x:fixed, level\")", r.name);
                continue;
            };
            let (g, conversion) = r.graph_for(&from, &to);
            for e in conversion {
                *clean = false;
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
        for (label, g, from, to) in graphs(path, &j, &mut clean)? {
            let c = CompiledGraph::compile(&g, &from, &to);
            if c.errors.is_empty() {
                println!("{path}: {label}: {} nodes worked out, {} fields written{}{}", c.order.len(), c.writes.iter().count(), if c.time { ", of time" } else { "" }, if c.holds { ", holds" } else { "" });
            }
            for e in &c.errors {
                clean = false;
                println!("{path}: {label}: {} {}", e.code, e.line());
            }
            for w in &c.warnings {
                println!("{path}: {label}: warning {} {}", w.code, w.line());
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
    for w in &r.warnings {
        println!("warning {} {}", w.code, w.line());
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

/// Two names between a comma; one name serves both when `one` allows it.
fn pair(text: &str, what: &str, one: bool) -> Result<(String, String), String> {
    let parts: Vec<&str> = text.split(',').map(str::trim).collect();
    match parts[..] {
        [a, b] if !a.is_empty() && !b.is_empty() => Ok((a.into(), b.into())),
        [a] if one && !a.is_empty() => Ok((a.into(), a.into())),
        _ => Err(format!("{what} takes two names: '{text}'")),
    }
}

fn new_graph(args: &[String]) -> Result<(), String> {
    let mut given: std::collections::BTreeMap<&str, &str> = Default::default();
    let mut i = 0;
    while i < args.len() {
        let key = args[i].as_str();
        if !["--from", "--to", "--name", "--owner", "--channels", "-o"].contains(&key) {
            return Err(format!("unknown option '{key}'\n{USAGE}"));
        }
        given.insert(key, args.get(i + 1).ok_or(format!("{key} needs a value"))?);
        i += 2;
    }
    let need = |key: &str| given.get(key).copied().ok_or(format!("{key} is missing\n{USAGE}"));
    let read = |key: &str| Schema::from_text(need(key)?).map_err(|e| format!("{key}: {e}"));
    let (from, to, name) = (read("--from")?, read("--to")?, need("--name")?);
    if name.trim().is_empty() {
        return Err("--name is empty".into());
    }
    let graph = GraphJson::new_for(&from, &to);
    let out = given.get("-o").copied();
    let text = if given.contains_key("--owner") || given.contains_key("--channels") {
        let ((from_owner, to_owner), (from_channel, to_channel)) = (pair(need("--owner")?, "--owner", true)?, pair(need("--channels")?, "--channels", false)?);
        let end = |owner: String, channel: String, s: &Schema| EndJson { owner, channel, schema: s.to_json() };
        let mut route = RouteJson::new(name, end(from_owner, from_channel, &from), end(to_owner, to_channel, &to));
        route.graph = Some(graph);
        match out.filter(|o| o.ends_with(".hubsession.json")) {
            Some(o) => {
                let path = std::path::Path::new(o);
                let mut s = if path.exists() {
                    SessionJson::parse(&std::fs::read_to_string(path).map_err(|e| format!("{o}: {e}"))?).map_err(|e| format!("{o}: {e}"))?
                } else {
                    let file = path.file_name().map(|f| f.to_string_lossy().to_string()).unwrap_or_default();
                    SessionJson { version: 2, name: file.trim_end_matches(".hubsession.json").into(), ..Default::default() }
                };
                if s.route(name).is_some() {
                    return Err(format!("{o} already has a route '{name}': nothing was written"));
                }
                s.routes.push(route);
                s.to_text() + "\n"
            }
            None => serde_json::to_string_pretty(&route).map_err(|e| e.to_string())? + "\n",
        }
    } else {
        if out.is_some_and(|o| o.ends_with(".hubsession.json")) {
            return Err("a hub session holds routes: give --owner and --channels".into());
        }
        link_channels::templates::file_of(name, graph, &from, &to).to_text()
    };
    match out {
        Some(o) => {
            std::fs::write(o, text).map_err(|e| format!("{o}: {e}"))?;
            println!("{o}");
        }
        None => print!("{text}"),
    }
    Ok(())
}

fn main() -> ExitCode {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let result = match args.first().map(String::as_str) {
        Some("check") if args.len() > 1 => check(&args[1..]).map(|clean| if clean { ExitCode::SUCCESS } else { ExitCode::from(1) }),
        Some("new") if args.len() > 1 => new_graph(&args[1..]).map(|_| ExitCode::SUCCESS),
        Some("--help") | Some("-h") => {
            println!("{USAGE}");
            Ok(ExitCode::SUCCESS)
        }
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
