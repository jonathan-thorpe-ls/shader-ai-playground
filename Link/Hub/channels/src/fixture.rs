//! A graph or mapping fixture (Graphs.md §10) run through a route: what it gives, to be compared
//! with what it says, by the tests and by `link-graph run`.

use crate::graph::GraphError;
use crate::mapping::FieldSet;
use crate::route::{EndJson, OutFrame, RouteCounters, RouteJson, RouteRun};
use crate::schema::Schema;
use crate::table::StreamTable;
use link_protocol::channel::{record_kind, StreamsReader};
use link_protocol::HEADER_SIZE;
use serde_json::{json, Value as J};

/// A record: kind, stream, time, reason, and its fields by name, sorted.
pub type Rec = (u8, u32, i64, u8, Vec<(String, Vec<f32>)>);

/// A value seen at a port: time, source stream, port, values.
pub type PortSeen = (i64, u32, String, Option<Vec<f32>>);

pub struct FixtureRun {
    pub records: Vec<Rec>,
    pub errors: Vec<GraphError>,
    pub warnings: Vec<GraphError>,
    pub ports: Vec<PortSeen>,
    pub counters: RouteCounters,
}

pub fn kind_of(name: &str) -> u8 {
    match name {
        "begin" => record_kind::BEGIN,
        "set" => record_kind::SET,
        _ => record_kind::END,
    }
}

pub fn kind_name(k: u8) -> &'static str {
    match k {
        record_kind::BEGIN => "begin",
        record_kind::SET => "set",
        _ => "end",
    }
}

fn schema(j: &J) -> Result<Schema, String> {
    let s = serde_json::from_value(j.clone()).map_err(|e| e.to_string())?;
    Schema::from_json(&s).ok_or_else(|| "a schema that cannot be read".to_string())
}

fn decode(frame: &[u8], to: &Schema) -> Vec<Rec> {
    let Ok((base, reader)) = StreamsReader::new(&frame[HEADER_SIZE..]) else { return Vec::new() };
    reader
        .map(|r| {
            let mut fields: Vec<(String, Vec<f32>)> = r.fields().map(|f| (to.fields[f.index as usize].name.clone(), (0..f.len()).map(|i| f.get(i)).collect())).collect();
            fields.sort_by(|a, b| a.0.cmp(&b.0));
            (r.kind, r.stream, base + r.offset as i64, r.reason, fields)
        })
        .collect()
}

/// The route a fixture describes: its `graph`, or its `mapping` of the earlier form, and the
/// members of its `route`.
pub fn route_of(j: &J) -> Result<RouteJson, String> {
    let mut route = RouteJson::new("fixture", EndJson::default(), EndJson::default());
    if let Some(g) = j.get("graph") {
        route.graph = Some(serde_json::from_value(g.clone()).map_err(|e| e.to_string())?);
    } else {
        route.mapping = Some(serde_json::from_value(j.get("mapping").cloned().unwrap_or(json!({}))).map_err(|e| e.to_string())?);
    }
    if let Some(r) = j.get("route") {
        if let Some(a) = r.get("admit").filter(|a| !a.is_null()) {
            route.admit = Some(serde_json::from_value(a.clone()).map_err(|e| e.to_string())?);
        }
        route.streams = r.get("streams").and_then(|s| s.as_u64()).unwrap_or(64) as usize;
        route.when_full = r.get("whenFull").and_then(|s| s.as_str()).unwrap_or("refuse").into();
        if let Some(t) = r.get("tick").and_then(|s| s.as_u64()) {
            route.tick = t as u32;
        }
        if let Some(t) = r.get("tail").and_then(|s| s.as_f64()) {
            route.tail = t as f32;
        }
    }
    Ok(route)
}

/// Runs a fixture's records in, ticks included, and gathers what comes out.
pub fn run(j: &J) -> Result<FixtureRun, String> {
    let from = schema(&j["from"])?;
    let to = schema(&j["to"])?;
    let route = route_of(j)?;
    let mut run = RouteRun::new(&route, from.clone(), to.clone());
    let mut defaults = vec![0.0; from.width];
    from.write_defaults(&mut defaults);
    let mut table = StreamTable::new(defaults, 4);
    let mut next = 1u32;
    let mut records = Vec::new();
    let mut seen = Vec::new();
    let mut out = OutFrame::new();
    let ports = j.get("ports").and_then(|p| p.as_array()).cloned().unwrap_or_default();
    for r in j["in"].as_array().ok_or("no records in")? {
        let time = r["time"].as_i64().ok_or("a record with no time")?;
        out.clear();
        if r["record"] == "tick" {
            run.on_tick(time, &mut out);
        } else {
            let kind = kind_of(r["record"].as_str().unwrap_or(""));
            let stream = r["stream"].as_u64().ok_or("a record with no stream")? as u32;
            let slot = if kind == record_kind::BEGIN { Some(table.begin(stream, time)) } else { table.get(stream) };
            let Some(slot) = slot else { continue };
            let mut changed = FieldSet::default();
            if let Some(fields) = r.get("fields").and_then(|f| f.as_object()) {
                for (name, values) in fields {
                    let f = from.field(name).ok_or_else(|| format!("no source field '{name}'"))?;
                    changed.insert(from.index(name).unwrap());
                    for (k, v) in values.as_array().into_iter().flatten().enumerate().take(f.width) {
                        table.slot_mut(slot).values[f.offset + k] = v.as_f64().unwrap_or(0.0) as f32;
                    }
                }
            }
            let row = table.slot(slot).values.clone();
            match kind {
                record_kind::BEGIN => run.on_begin(stream, time, &row, &mut next, &mut out),
                record_kind::SET => run.on_set(stream, time, &row, &changed, &mut out),
                _ => {
                    run.on_end(stream, time, &row, r["reason"].as_u64().unwrap_or(0) as u8, &mut out);
                    table.end(stream);
                }
            }
        }
        if let Some(b) = out.bytes() {
            records.extend(decode(b, &to));
        }
        for p in ports.iter().filter(|p| p["time"].as_i64() == Some(time)) {
            let port = p["port"].as_str().unwrap_or("").to_string();
            let stream = p["stream"].as_u64().unwrap_or(0) as u32;
            let value = run.graph.port(&port).and_then(|slot| run.values_of(stream).map(|v| v[slot.offset..slot.offset + slot.width].to_vec()));
            seen.push((time, stream, port, value));
        }
    }
    Ok(FixtureRun { records, errors: run.errors(), warnings: run.graph.warnings.clone(), ports: seen, counters: run.counters })
}

/// A record as the fixtures write it.
pub fn record_json(r: &Rec) -> J {
    let mut fields = serde_json::Map::new();
    for (k, v) in &r.4 {
        fields.insert(k.clone(), json!(v));
    }
    let mut j = json!({ "record": kind_name(r.0), "stream": r.1, "time": r.2, "fields": fields });
    if r.0 == record_kind::END {
        j["reason"] = json!(r.3);
    }
    j
}
