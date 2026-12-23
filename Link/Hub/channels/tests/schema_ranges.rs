//! The hub's table of ranges is `Link/Specs/SchemaRanges.json` (Channels.md §2.1), which Unity's
//! `LinkSchemaRanges` is held to as well.

use link_channels::Schema;
use serde_json::Value;
use std::collections::BTreeMap;

fn table() -> Value {
    serde_json::from_str(include_str!("../../../Specs/SchemaRanges.json")).unwrap()
}

fn pair(v: &Value) -> (f32, f32) {
    (v[0].as_f64().unwrap() as f32, v[1].as_f64().unwrap() as f32)
}

/// The ranges a known schema has, by field.
fn ranges(name: &str) -> BTreeMap<String, (f32, f32)> {
    let schema = Schema::known(name).unwrap_or_else(|| panic!("no schema {name}"));
    schema.fields.iter().filter_map(|f| f.range.map(|r| (f.name.clone(), r))).collect()
}

#[test]
fn the_ranges_of_the_known_schemas_are_the_specifications() {
    let table = table();
    for (name, fields) in table["schemas"].as_object().unwrap() {
        let mut want: BTreeMap<String, (f32, f32)> = fields.as_object().unwrap().iter().map(|(f, r)| (f.clone(), pair(r))).collect();
        assert_eq!(ranges(name), want, "{name}");
        if name != "note" {
            let pitched = format!("pitched{}{}", name[..1].to_uppercase(), &name[1..]);
            want.insert("pitch".into(), pair(&table["pitch"]));
            assert_eq!(ranges(&pitched), want, "{pitched}");
        }
    }
}
