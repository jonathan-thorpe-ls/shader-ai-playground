//! Templates (Graphs.md §10, plan D19): graph files in `Link/Graphs/Templates` that a route
//! can start from. The six default mappings of contacts to notes (Channels.md §8.4) are six of
//! them; they are compiled into this crate so that a hub has them wherever it runs, and
//! `make_note_route` applies one. `link-graph templates <folder>` writes them again from
//! [`crate::defaults::note_mapping`].

use crate::convert::convert;
use crate::defaults::note_mapping;
use crate::graph::{GraphFile, GraphJson, FILE_FORMAT};
use crate::schema::Schema;

/// The templates of notes, by the name of the contact schema each is made for: (schema, name of
/// the template, text of its file).
pub const NOTE_TEMPLATES: [(&str, &str, &str); 6] = [
    ("pointer", "pointer to note", include_str!("../../../Graphs/Templates/pointer to note.linkgraph.json")),
    ("collision", "collision to note", include_str!("../../../Graphs/Templates/collision to note.linkgraph.json")),
    ("touch", "touch to note", include_str!("../../../Graphs/Templates/touch to note.linkgraph.json")),
    ("pitchedPointer", "pitched pointer to note", include_str!("../../../Graphs/Templates/pitched pointer to note.linkgraph.json")),
    ("pitchedCollision", "pitched collision to note", include_str!("../../../Graphs/Templates/pitched collision to note.linkgraph.json")),
    ("pitchedTouch", "pitched touch to note", include_str!("../../../Graphs/Templates/pitched touch to note.linkgraph.json")),
];

/// The file name of a graph called `name`.
pub fn file_name(name: &str) -> String {
    format!("{name}.linkgraph.json")
}

/// The name of a route's graph file (Graphs.md §2): what a file's name cannot hold is written `-`.
pub fn route_file_name(route: &str) -> String {
    file_name(&route.replace(['/', '\\', ':'], "-"))
}

/// The template of notes made for this contact schema, by its name; None for any other schema.
pub fn note_template(from: &Schema) -> Option<GraphFile> {
    NOTE_TEMPLATES.iter().find(|(s, _, _)| *s == from.name).map(|(_, _, text)| GraphFile::parse(text).expect("a template of notes compiled in"))
}

/// Every template compiled in, as files.
pub fn built_in() -> Vec<GraphFile> {
    NOTE_TEMPLATES.iter().map(|(_, _, text)| GraphFile::parse(text).expect("a template of notes compiled in")).collect()
}

/// A graph file of `g`, made for these schemas.
pub fn file_of(name: &str, g: GraphJson, from: &Schema, to: &Schema) -> GraphFile {
    GraphFile { format: FILE_FORMAT.into(), version: 1, name: name.into(), from: from.to_json(), to: to.to_json(), graph: g }
}

/// The templates of notes as the default mappings give them, turned into graphs: what
/// `link-graph templates` writes.
pub fn note_templates_from_defaults() -> Vec<GraphFile> {
    let note = Schema::known("note").expect("the note schema");
    NOTE_TEMPLATES
        .iter()
        .map(|(schema, name, _)| {
            let from = Schema::known(schema).expect("a contact schema");
            let m = note_mapping(&from).expect("a default mapping");
            let (g, errors) = convert(&m, &from, &note);
            assert!(errors.is_empty(), "{name}: {errors:?}");
            file_of(name, g, &from, &note)
        })
        .collect()
}

/// Whether a graph fits a route between these schemas by its fields: every field it wires or
/// sets, at the Source or the Destination, exists there. [`file_fits`] adds their types.
pub fn fits(g: &GraphJson, from: &Schema, to: &Schema) -> bool {
    let kinds: Vec<(&str, bool)> = g.nodes.iter().filter_map(|n| match n.ty.as_str() {
        "source" => Some((n.id.as_str(), true)),
        "destination" => Some((n.id.as_str(), false)),
        _ => None,
    }).collect();
    let end = |port: &str, source: bool| -> bool {
        let Some((node, field)) = port.split_once('.') else { return true };
        match kinds.iter().find(|(id, _)| *id == node) {
            Some((_, s)) if *s == source => (if source { from } else { to }).field(field).is_some(),
            _ => true,
        }
    };
    g.wires.iter().all(|w| end(&w.from, true) && end(&w.to, false))
        && g.nodes.iter().filter(|n| n.ty == "destination").all(|n| n.inputs.keys().all(|k| to.field(k).is_some()))
}

/// Whether a template fits a route between `from` and `to` (Graphs.md §10): every field it
/// wires or sets exists there, and every field of the schemas it was made for that is there has
/// the same type.
pub fn file_fits(f: &GraphFile, from: &Schema, to: &Schema) -> bool {
    let (Some(made_from), Some(made_to)) = (Schema::from_json(&f.from), Schema::from_json(&f.to)) else { return fits(&f.graph, from, to) };
    let same = |a: &Schema, b: &Schema| a.fields.iter().all(|x| b.field(&x.name).map_or(true, |y| y.ty == x.ty));
    fits(&f.graph, from, to) && same(&made_from, from) && same(&made_to, to)
}

impl GraphFile {
    /// The file's text, as it is written to disk.
    pub fn to_text(&self) -> String {
        serde_json::to_string_pretty(self).expect("a graph file serializes") + "\n"
    }
}
