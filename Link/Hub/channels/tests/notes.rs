//! The note fixtures (Channels.md §8.3, §9) through the hub's encoder, and the default mappings
//! of §8.4 against the schemas they are for.

use link_channels::defaults::note_mapping;
use link_channels::{CompiledMapping, MidiOut, NoteEncoder, NoteFields, NoteOutputJson, NoteValues, Schema};
use serde_json::Value as J;
use std::path::PathBuf;

fn fixtures() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures/notes")
}

fn hex(m: &MidiOut) -> String {
    m.as_slice().iter().map(|b| format!("{b:02X}")).collect::<Vec<_>>().join(" ")
}

/// Plays a fixture's records through an encoder as the hub does: each into a row of the `note`
/// schema, the record's fields over the last values, and held note-offs sent when their time
/// has passed before the next record.
fn play(fixture: &J) -> Vec<(i64, String)> {
    let output: NoteOutputJson = serde_json::from_value(fixture["output"].clone()).unwrap();
    let schema = Schema::known("note").unwrap();
    let fields = NoteFields::of(&schema).unwrap();
    let mut enc = NoteEncoder::new(&output, 64);
    let mut rows: std::collections::BTreeMap<u32, Vec<f32>> = Default::default();
    let mut out: Vec<MidiOut> = Vec::new();
    for rec in fixture["in"].as_array().unwrap() {
        let stream = rec["stream"].as_u64().unwrap() as u32;
        let time = rec["time"].as_i64().unwrap();
        enc.flush_due(time, &mut out);
        let kind = rec["record"].as_str().unwrap();
        let row = rows.entry(stream).or_insert_with(|| {
            let mut r = vec![0.0; schema.width];
            schema.write_defaults(&mut r);
            r
        });
        let carried = rec["fields"].as_object().unwrap();
        for (name, v) in carried {
            let f = schema.field(name).unwrap();
            for (i, x) in v.as_array().unwrap().iter().enumerate() {
                row[f.offset + i] = x.as_f64().unwrap() as f32;
            }
        }
        let values = NoteValues::read(&fields, row, carried.contains_key("velocity"));
        match kind {
            "begin" => {
                enc.begin(stream, &values, time, &mut out);
            }
            "set" => enc.change(stream, &values, time, &mut out),
            _ => {
                let release = carried.get("releaseVelocity").map(|v| v[0].as_f64().unwrap() as f32);
                enc.end(stream, release, time, &mut out);
                rows.remove(&stream);
            }
        }
    }
    enc.flush_due(i64::MAX, &mut out);
    out.iter().map(|m| (m.time, hex(m))).collect()
}

#[test]
fn each_note_fixture_gives_its_bytes() {
    let mut n = 0;
    for entry in std::fs::read_dir(fixtures()).unwrap() {
        let path = entry.unwrap().path();
        if path.extension().and_then(|e| e.to_str()) != Some("json") {
            continue;
        }
        let fixture: J = serde_json::from_str(&std::fs::read_to_string(&path).unwrap()).unwrap();
        let want: Vec<(i64, String)> = fixture["out"].as_array().unwrap().iter().map(|o| (o["time"].as_i64().unwrap(), o["bytes"].as_str().unwrap().to_string())).collect();
        let got = play(&fixture);
        assert_eq!(got, want, "{}", path.display());
        n += 1;
    }
    assert!(n >= 3, "the note fixtures were not found");
}

#[test]
fn rule_8_ends_every_note_oldest_first() {
    let output = NoteOutputJson::new("keys", "notes", "x");
    let mut enc = NoteEncoder::new(&output, 64);
    let mut out = Vec::new();
    for (s, p) in [(1, 60.0), (2, 64.0), (3, 67.0)] {
        enc.begin(s, &NoteValues { pitch: p, velocity: Some(0.5), ..Default::default() }, 0, &mut out);
    }
    out.clear();
    enc.end_all(10, &mut out);
    let offs: Vec<String> = out.iter().map(hex).collect();
    assert_eq!(offs, ["81 3C 00", "82 40 00", "83 43 00"]);
    assert_eq!(enc.sounding(), 0);
}

#[test]
fn more_notes_than_members_share_a_channel_and_are_counted() {
    let mut output = NoteOutputJson::new("keys", "notes", "x");
    output.members = 2;
    let mut enc = NoteEncoder::new(&output, 64);
    let mut out = Vec::new();
    for s in 1..=3 {
        enc.begin(s, &NoteValues { pitch: 60.0 + s as f32, ..Default::default() }, 0, &mut out);
    }
    assert_eq!(enc.counters.shared, 1);
    let channels: Vec<u8> = enc.notes().iter().map(|n| n.channel).collect();
    assert_eq!(channels, [2, 3, 2]);
}

#[test]
fn a_full_output_refuses_and_counts() {
    let output = NoteOutputJson::new("keys", "notes", "x");
    let mut enc = NoteEncoder::new(&output, 2);
    let mut out = Vec::new();
    assert!(enc.begin(1, &NoteValues { pitch: 60.0, ..Default::default() }, 0, &mut out));
    assert!(enc.begin(2, &NoteValues { pitch: 61.0, ..Default::default() }, 0, &mut out));
    assert!(!enc.begin(3, &NoteValues { pitch: 62.0, ..Default::default() }, 0, &mut out));
    assert_eq!(enc.counters.refused, 1);
}

#[test]
fn the_pitched_schemas_are_the_plain_ones_with_a_fixed_pitch_last() {
    for (pitched, plain) in [("pitchedPointer", "pointer"), ("pitchedCollision", "collision"), ("pitchedTouch", "touch")] {
        let p = Schema::known(pitched).unwrap();
        let s = Schema::known(plain).unwrap();
        assert_eq!(p.fields.len(), s.fields.len() + 1);
        let last = p.fields.last().unwrap();
        assert_eq!((last.name.as_str(), last.width), ("pitch", 1));
        assert_eq!(p.name, pitched);
    }
    assert!(Schema::known("pitchedNote").is_none());
}

#[test]
fn every_default_mapping_fits_its_schemas() {
    let note = Schema::known("note").unwrap();
    for name in ["pointer", "collision", "touch", "pitchedPointer", "pitchedCollision", "pitchedTouch"] {
        let from = Schema::known(name).unwrap();
        let m = note_mapping(&from).unwrap();
        let c = CompiledMapping::compile(&m, &from, &note);
        assert!(c.errors.is_empty(), "{name}: {:?}", c.errors);
    }
    assert!(note_mapping(&Schema::known("note").unwrap()).is_none());
}

#[test]
fn a_strike_through_the_default_mapping_gives_the_note_of_its_target() {
    use link_channels::{FieldSet, OutFrame, RouteJson, RouteRun};
    use link_channels::route::EndJson;
    let from = Schema::known("pitchedCollision").unwrap();
    let note = Schema::known("note").unwrap();
    let mut r = RouteJson::new("strikes", EndJson { owner: "A".into(), channel: "strikes".into(), schema: Default::default() }, EndJson { owner: "hub".into(), channel: "notes".into(), schema: Default::default() });
    r.mapping = Some(note_mapping(&from).unwrap());
    let mut run = RouteRun::new(&r, from.clone(), note.clone());
    let mut row = vec![0.0; from.width];
    from.write_defaults(&mut row);
    let set = |row: &mut Vec<f32>, name: &str, v: f32| row[from.field(name).unwrap().offset] = v;
    set(&mut row, "pitch", 64.0);
    set(&mut row, "momentum", 1.5);
    set(&mut row, "incidence", 1.0);
    let mut out = OutFrame::new();
    let mut next = 1;
    run.on_begin(1, 0, &row, &mut next, &mut out);
    let _ = FieldSet::default();
    let bytes = out.bytes().unwrap().to_vec();
    let (_, reader) = link_protocol::channel::StreamsReader::new(&bytes[link_protocol::HEADER_SIZE..]).unwrap();
    let rec = reader.into_iter().next().unwrap();
    let mut got = std::collections::BTreeMap::new();
    for f in rec.fields() {
        let mut v = vec![0.0; f.len()];
        f.copy_to(&mut v);
        got.insert(note.fields[f.index as usize].name.clone(), v[0]);
    }
    assert_eq!(got["pitch"], 64.0);
    assert!((got["velocity"] - 1.0).abs() < 1e-5, "{got:?}");
}

/// The six templates of notes (plan D19) are the default mappings turned into graphs: the files
/// in `Link/Graphs/Templates` are what `link-graph templates` writes, each checks clean against
/// its schemas, fits its own schema and the pitched form of a plain one, and a route made from
/// one gives what the default mapping gave.
#[test]
fn the_templates_of_notes_are_the_default_mappings() {
    use link_channels::templates::{built_in, file_fits, note_template, note_templates_from_defaults};
    use link_channels::CompiledGraph;
    let note = Schema::known("note").unwrap();
    let files = built_in();
    assert_eq!(files.len(), 6);
    for (file, made) in files.iter().zip(note_templates_from_defaults()) {
        // The places of nodes may be moved by hand; the rest is the default mapping's.
        let strip = |g: &link_channels::GraphJson| {
            let mut g = g.clone();
            for n in &mut g.nodes {
                n.at = None;
            }
            g
        };
        assert_eq!(strip(&file.graph), strip(&made.graph), "{}: run `link-graph templates Graphs/Templates` from Link", file.name);
        let from = Schema::from_json(&file.from).unwrap();
        let c = CompiledGraph::compile(&file.graph, &from, &note);
        assert!(c.errors.is_empty(), "{}: {:?}", file.name, c.errors);
        assert!(file_fits(file, &from, &note), "{}", file.name);
        assert_eq!(note_template(&from).unwrap().name, file.name);
    }
    let touch = note_template(&Schema::known("touch").unwrap()).unwrap();
    assert!(file_fits(&touch, &Schema::known("pitchedTouch").unwrap(), &note), "a plain template fits the pitched schema");
    let pitched = note_template(&Schema::known("pitchedTouch").unwrap()).unwrap();
    assert!(!file_fits(&pitched, &Schema::known("touch").unwrap(), &note), "a pitched template needs its pitch");
    assert!(!file_fits(&touch, &Schema::known("collision").unwrap(), &note));
    assert!(note_template(&note).is_none());
}

#[test]
fn a_strike_through_the_template_gives_what_the_default_mapping_gave() {
    use link_channels::route::EndJson;
    use link_channels::{OutFrame, RouteJson, RouteRun};
    let note = Schema::known("note").unwrap();
    for name in ["pointer", "collision", "touch", "pitchedPointer", "pitchedCollision", "pitchedTouch"] {
        let from = Schema::known(name).unwrap();
        let end = |c: &str| EndJson { owner: "A".into(), channel: c.into(), schema: Default::default() };
        let mut by_mapping = RouteJson::new("m", end("a"), end("b"));
        by_mapping.mapping = Some(note_mapping(&from).unwrap());
        by_mapping.graph = None;
        let mut by_template = RouteJson::new("t", end("a"), end("b"));
        by_template.graph = Some(link_channels::templates::note_template(&from).unwrap().graph);
        let mut row = vec![0.0; from.width];
        from.write_defaults(&mut row);
        for (i, v) in row.iter_mut().enumerate() {
            *v += 0.137 * (i as f32 + 1.0) % 1.0;
        }
        let records = |r: &RouteJson| {
            let mut run = RouteRun::new(r, from.clone(), note.clone());
            let mut out = OutFrame::new();
            let mut next = 1;
            run.on_begin(1, 0, &row, &mut next, &mut out);
            out.bytes().unwrap().to_vec()
        };
        assert_eq!(records(&by_mapping), records(&by_template), "{name}");
    }
}
