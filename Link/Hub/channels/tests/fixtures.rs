//! The engine on the fixtures of Channels.md §9 alone: each mapping fixture's records in give
//! its records out, and each hub session fixture binds as it says.

use link_channels::*;
use link_protocol::channel::{record_kind, StreamsReader};
use link_protocol::HEADER_SIZE;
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

fn kind_of(name: &str) -> u8 {
    match name {
        "begin" => record_kind::BEGIN,
        "set" => record_kind::SET,
        _ => record_kind::END,
    }
}

/// Records as (kind, stream, time, reason, [(field, values)]) sorted by field name.
type Rec = (u8, u32, i64, u8, Vec<(String, Vec<f32>)>);

fn expected(j: &J) -> Vec<Rec> {
    j.as_array()
        .unwrap()
        .iter()
        .map(|r| {
            let mut fields: Vec<(String, Vec<f32>)> =
                r["fields"].as_object().unwrap().iter().map(|(k, v)| (k.clone(), v.as_array().unwrap().iter().map(|x| x.as_f64().unwrap() as f32).collect())).collect();
            fields.sort_by(|a, b| a.0.cmp(&b.0));
            (kind_of(r["record"].as_str().unwrap()), r["stream"].as_u64().unwrap() as u32, r["time"].as_i64().unwrap(), r.get("reason").map(|x| x.as_u64().unwrap() as u8).unwrap_or(0), fields)
        })
        .collect()
}

fn decode(frame: &[u8], to: &Schema) -> Vec<Rec> {
    let (base, reader) = StreamsReader::new(&frame[HEADER_SIZE..]).unwrap();
    reader
        .map(|r| {
            let mut fields: Vec<(String, Vec<f32>)> = r.fields().map(|f| (to.fields[f.index as usize].name.clone(), (0..f.len()).map(|i| f.get(i)).collect())).collect();
            fields.sort_by(|a, b| a.0.cmp(&b.0));
            (r.kind, r.stream, base + r.offset as i64, r.reason, fields)
        })
        .collect()
}

fn same(a: &[Rec], b: &[Rec]) -> bool {
    a.len() == b.len()
        && a.iter().zip(b).all(|(x, y)| {
            x.0 == y.0 && x.1 == y.1 && x.2 == y.2 && x.3 == y.3 && x.4.len() == y.4.len() && x.4.iter().zip(&y.4).all(|(f, g)| f.0 == g.0 && f.1.len() == g.1.len() && f.1.iter().zip(&g.1).all(|(u, v)| (u - v).abs() <= 1e-5))
        })
}

#[test]
fn every_mapping_fixture_gives_its_records() {
    for (path, j) in fixtures("mapping") {
        let from = schema(&j["from"]);
        let to = schema(&j["to"]);
        let mut route = RouteJson::new("fixture", EndJson::default(), EndJson::default());
        route.mapping = serde_json::from_value(j["mapping"].clone()).unwrap();
        if let Some(r) = j.get("route") {
            if let Some(a) = r.get("admit").filter(|a| !a.is_null()) {
                route.admit = Some(serde_json::from_value(a.clone()).unwrap());
            }
            route.streams = r.get("streams").and_then(|s| s.as_u64()).unwrap_or(64) as usize;
            route.when_full = r.get("whenFull").and_then(|s| s.as_str()).unwrap_or("refuse").into();
        }
        let mut run = RouteRun::new(&route, from.clone(), to.clone());
        let mut defaults = vec![0.0; from.width];
        from.write_defaults(&mut defaults);
        let mut table = StreamTable::new(defaults, 4);
        let mut next = 1u32;
        let mut got = Vec::new();
        let mut out = OutFrame::new();
        for r in j["in"].as_array().unwrap() {
            let kind = kind_of(r["record"].as_str().unwrap());
            let stream = r["stream"].as_u64().unwrap() as u32;
            let time = r["time"].as_i64().unwrap();
            let slot = if kind == record_kind::BEGIN { Some(table.begin(stream, time)) } else { table.get(stream) };
            let Some(slot) = slot else { continue };
            let mut changed = FieldSet::default();
            for (name, values) in r["fields"].as_object().unwrap() {
                let f = from.field(name).unwrap();
                changed.insert(from.index(name).unwrap());
                for (k, v) in values.as_array().unwrap().iter().enumerate() {
                    table.slot_mut(slot).values[f.offset + k] = v.as_f64().unwrap() as f32;
                }
            }
            let row = table.slot(slot).values.clone();
            out.clear();
            match kind {
                record_kind::BEGIN => run.on_begin(stream, time, &row, &mut next, &mut out),
                record_kind::SET => run.on_set(stream, time, &row, &changed, &mut out),
                _ => {
                    run.on_end(stream, time, &row, r["reason"].as_u64().unwrap() as u8, &mut out);
                    table.end(stream);
                }
            }
            if let Some(b) = out.bytes() {
                got.extend(decode(b, &to));
            }
        }
        let want = expected(&j["out"]);
        assert!(same(&got, &want), "{}\n got  {got:?}\n want {want:?}", path.display());
        let errors: Vec<(String, &str)> = run.conversion_errors.iter().map(|e| (e.to.clone(), e.code)).collect();
        let want_errors: Vec<(String, &str)> = j["errors"].as_array().unwrap().iter().map(|e| (e["to"].as_str().unwrap().to_string(), e["code"].as_str().unwrap())).collect();
        assert_eq!(errors, want_errors, "{}", path.display());
        if let Some(c) = j.get("counts") {
            let counters = serde_json::to_value(run.counters).unwrap();
            for (k, v) in c.as_object().unwrap() {
                assert_eq!(&counters[k], v, "{} count {k}", path.display());
            }
        }
    }
}

#[test]
fn every_hub_session_fixture_binds_as_it_says() {
    for (path, j) in fixtures("hubsession") {
        let session: SessionJson = serde_json::from_value(j["session"].clone()).unwrap();
        let mut shared = Vec::new();
        let mut feed = 1u16;
        for p in j["peers"].as_array().unwrap() {
            for c in p["channels"].as_array().unwrap() {
                let access = c["access"].as_str().unwrap();
                shared.push(SharedChannel {
                    owner: p["name"].as_str().unwrap().into(),
                    channel: c["channel"].as_str().unwrap().into(),
                    readable: access.contains('r'),
                    writable: access.contains('w'),
                    schema: schema(&c["schema"]),
                    feed,
                });
                feed += 1;
            }
        }
        for (name, want) in j["expect"]["routes"].as_object().unwrap() {
            let r = session.route(name).unwrap_or_else(|| panic!("{}: no route {name}", path.display()));
            let b = bind(r, &shared);
            let codes: Vec<&str> = want["errors"].as_array().unwrap().iter().map(|e| e.as_str().unwrap()).collect();
            assert_eq!(b.bound(), want["bound"].as_bool().unwrap(), "{} {name}: {:?}", path.display(), b.errors);
            assert_eq!(b.codes(), codes, "{} {name}: {:?}", path.display(), b.errors);
            let warnings: Vec<&str> = want.get("warnings").and_then(|w| w.as_array()).map(|w| w.iter().map(|e| e.as_str().unwrap()).collect()).unwrap_or_default();
            assert_eq!(b.warnings.iter().map(|w| w.code).collect::<Vec<_>>(), warnings, "{} {name}: {:?}", path.display(), b.warnings);
        }
        for want in j["expect"].get("schemas").and_then(|s| s.as_array()).into_iter().flatten() {
            let s = schema(&want["text"]);
            assert_eq!(s.name, want["name"], "{want}");
            let have: Vec<J> = s
                .to_json()
                .fields
                .iter()
                .map(|f| match f.range {
                    Some(r) => serde_json::json!([f.name, f.ty, f.mode, [r[0] as i64, r[1] as i64]]),
                    None => serde_json::json!([f.name, f.ty, f.mode]),
                })
                .collect();
            assert_eq!(&J::Array(have), &want["fields"], "{want}");
        }
        for text in j["expect"].get("unread").and_then(|s| s.as_array()).into_iter().flatten() {
            let s: SchemaJson = serde_json::from_value(text.clone()).unwrap();
            assert!(s.problem().is_some(), "{text} must not be read");
            assert_eq!(&serde_json::to_value(&s).unwrap(), text, "kept as it was written");
        }
        // A session is written back with what it read, unknown members included.
        let again: SessionJson = serde_json::from_str(&session.to_text()).unwrap();
        assert_eq!(again, session);
    }
}

#[test]
fn curves_and_steps() {
    use link_channels::mapping::Curve;
    assert_eq!(Curve::Smooth.apply(0.5), 0.5);
    assert_eq!(Curve::Steps(4.0).apply(0.6), 0.5);
    assert_eq!(Curve::Steps(4.0).apply(1.0), 1.0);
    let p = Curve::Points(vec![(0.0, 0.0), (0.5, 1.0), (1.0, 0.0)]);
    assert_eq!(p.apply(0.25), 0.5);
    assert_eq!(p.apply(0.75), 0.5);
}

#[test]
fn a_rate_holds_sets_and_keeps_the_last_value() {
    let from = Schema::new("a", &[("x", 0, 1)]);
    let to = Schema::new("b", &[("x", 0, 1)]);
    let mut r = RouteJson::new("r", EndJson::default(), EndJson::default());
    r.rate = 10; // 100 ms
    let mut run = RouteRun::new(&r, from.clone(), to.clone());
    let mut out = OutFrame::new();
    let mut next = 1;
    let mut changed = FieldSet::default();
    changed.insert(0);
    run.on_begin(1, 0, &[1.0], &mut next, &mut out);
    out.clear();
    run.on_set(1, 1_000, &[2.0], &changed, &mut out);
    assert!(out.bytes().is_some(), "the first set goes at once");
    out.clear();
    run.on_set(1, 2_000, &[3.0], &changed, &mut out);
    run.on_set(1, 3_000, &[4.0], &changed, &mut out);
    assert!(out.bytes().is_none(), "held");
    assert_eq!(run.counters.held, 2);
    run.flush_due(50_000, &mut out);
    assert!(out.bytes().is_none(), "not yet");
    run.flush_due(101_000, &mut out);
    let recs = decode(out.bytes().unwrap(), &to);
    assert_eq!(recs.len(), 1);
    assert_eq!(recs[0].4[0].1, vec![4.0], "the last value arrives");
    // An end sends what waits first.
    out.clear();
    run.on_set(1, 120_000, &[5.0], &changed, &mut out);
    run.on_end(1, 130_000, &[5.0], 1, &mut out);
    let recs = decode(out.bytes().unwrap(), &to);
    assert_eq!(recs.iter().map(|r| r.0).collect::<Vec<_>>(), vec![record_kind::SET, record_kind::END]);
}
