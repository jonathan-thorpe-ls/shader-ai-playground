//! Schemas (Channels.md §2): a channel's fields with their places in a row of floats, from a
//! declaration or from JSON, and the schemas the hub knows by name.

use link_protocol::channel::{field_mode as mode, field_type as ty, ChannelDescription, FieldDescription, FieldRange};
use serde::{Deserialize, Serialize};

#[derive(Clone, Debug, PartialEq)]
pub struct Field {
    pub name: String,
    pub ty: u8,
    pub mode: u8,
    /// The field's first float in a stream's row.
    pub offset: usize,
    pub width: usize,
    /// The range its values are expected in (Channels.md §2.1).
    pub range: Option<(f32, f32)>,
}

/// A schema: its name, and its fields in the order of their indices.
#[derive(Clone, Debug, PartialEq, Default)]
pub struct Schema {
    pub name: String,
    pub fields: Vec<Field>,
    /// Floats in a row.
    pub width: usize,
}

impl Schema {
    pub fn new(name: &str, fields: &[(&str, u8, u8)]) -> Schema {
        Schema::from_fields(name, fields.iter().map(|(n, t, m)| FieldDescription::new(n, *t, *m)))
    }

    pub fn from_fields(name: &str, fields: impl IntoIterator<Item = FieldDescription>) -> Schema {
        let mut out = Vec::new();
        let mut offset = 0;
        for f in fields {
            let width = f.width();
            out.push(Field { name: f.name, ty: f.ty, mode: f.mode, offset, width, range: None });
            offset += width;
        }
        Schema { name: name.into(), fields: out, width: offset }
    }

    pub fn from_description(d: &ChannelDescription) -> Schema {
        let mut s = Schema::from_fields(&d.schema, d.fields.iter().cloned());
        for (i, f) in s.fields.iter_mut().enumerate() {
            f.range = d.range_of(i);
        }
        s
    }

    /// The same schema with these ranges, by field name (Channels.md §2.1).
    pub fn with_ranges(mut self, ranges: &[(&str, f32, f32)]) -> Schema {
        for (name, lo, hi) in ranges {
            if let Some(f) = self.fields.iter_mut().find(|f| f.name == *name) {
                f.range = Some((*lo, *hi));
            }
        }
        self
    }

    pub fn to_description(&self, access: u8, streams: u16) -> ChannelDescription {
        ChannelDescription {
            access,
            streams,
            schema: self.name.clone(),
            fields: self.fields.iter().map(|f| FieldDescription::new(&f.name, f.ty, f.mode)).collect(),
            ranges: self.fields.iter().enumerate().filter_map(|(i, f)| f.range.map(|(least, most)| FieldRange { index: i as u8, least, most })).collect(),
        }
    }

    pub fn index(&self, name: &str) -> Option<usize> {
        self.fields.iter().position(|f| f.name == name)
    }

    pub fn field(&self, name: &str) -> Option<&Field> {
        self.fields.iter().find(|f| f.name == name)
    }

    /// Writes the default of each field into a row: zeros, and an identity quaternion.
    pub fn write_defaults(&self, row: &mut [f32]) {
        row.iter_mut().for_each(|v| *v = 0.0);
        for f in &self.fields {
            if f.ty == ty::QUATERNION && f.offset + 3 < row.len() {
                row[f.offset + 3] = 1.0;
            }
        }
    }

    pub fn to_json(&self) -> SchemaJson {
        SchemaJson {
            name: self.name.clone(),
            fields: self.fields.iter().map(|f| FieldJson { name: f.name.clone(), ty: ty::name(f.ty).into(), mode: mode::name(f.mode).into(), range: f.range.map(|(a, b)| [a, b]) }).collect(),
            unread: None,
        }
    }

    /// A schema from its JSON form; None when a type or a mode is unknown.
    pub fn from_json(j: &SchemaJson) -> Option<Schema> {
        let mut fields = Vec::with_capacity(j.fields.len());
        for f in &j.fields {
            fields.push(FieldDescription::new(&f.name, ty::from_name(&f.ty)?, mode::from_name(&f.mode)?));
        }
        let mut s = Schema::from_fields(&j.name, fields);
        for (f, fj) in s.fields.iter_mut().zip(&j.fields) {
            f.range = fj.range.filter(|r| r[0] <= r[1]).map(|r| (r[0], r[1]));
        }
        Some(s)
    }

    /// A schema from its text (Channels.md §6.1): a name the hub knows or `empty`, then
    /// optionally `:` and added fields, each `name[:type][:mode]`, as a channel hub's row in
    /// Unity has them.
    pub fn from_text(text: &str) -> Result<Schema, String> {
        let (name, added) = match text.split_once(':') {
            Some((n, a)) => (n.trim(), a),
            None => (text.trim(), ""),
        };
        let mut s = if name == "empty" { Schema::new("empty", &[]) } else { Schema::known(name).ok_or_else(|| format!("'{name}' is no schema the hub knows"))? };
        for entry in added.split(|c: char| c == ',' || c == ';' || c.is_whitespace()).filter(|e| !e.is_empty()) {
            let mut parts = entry.split(':');
            let field = parts.next().unwrap_or("");
            if !field.chars().next().is_some_and(|c| c.is_alphabetic() || c == '_') || !field.chars().all(|c| c.is_alphanumeric() || c == '_') {
                return Err(format!("'{field}' is no name of a field (in '{entry}')"));
            }
            if s.field(field).is_some() {
                return Err(format!("the field '{field}' is given twice"));
            }
            let (mut t, mut m) = (None, None);
            for part in parts {
                if let (None, Some(x)) = (t, ty::from_name(part)) {
                    t = Some(x);
                } else if let (None, Some(x)) = (m, mode::from_name(part)) {
                    m = Some(x);
                } else {
                    return Err(format!("in '{entry}', '{part}' is not a type (float, vector2, vector3, quaternion, colour, id) or a mode (fixed, changing, final), or is given twice"));
                }
            }
            let d = FieldDescription::new(field, t.unwrap_or(ty::FLOAT), m.unwrap_or(mode::CHANGING));
            let width = d.width();
            s.fields.push(Field { name: d.name, ty: d.ty, mode: d.mode, offset: s.width, width, range: None });
            s.width += width;
            s.name = format!("{}+{field}", s.name);
        }
        Ok(s)
    }

    /// The schemas the hub knows by name (Channels.md §2), with their ranges (§2.1).
    pub fn known(name: &str) -> Option<Schema> {
        let s = Schema::known_fields(name)?;
        let plain = match name {
            "pitchedPointer" => "pointer",
            "pitchedCollision" => "collision",
            "pitchedTouch" => "touch",
            n => n,
        };
        let mut r: Vec<(&str, f32, f32)> = known_ranges(plain).to_vec();
        if plain != name {
            r.push(("pitch", 0.0, 127.0));
        }
        Some(s.with_ranges(&r))
    }

    fn known_fields(name: &str) -> Option<Schema> {
        // A pitched schema: the plain one with `pitch`, fixed, last (Channels.md §2).
        if let Some(base) = name.strip_prefix("pitched") {
            let mut chars = base.chars();
            let plain: String = chars.next().map(|c| c.to_ascii_lowercase().to_string() + chars.as_str()).unwrap_or_default();
            if !matches!(plain.as_str(), "pointer" | "collision" | "touch") {
                return None;
            }
            let s = Schema::known_fields(&plain)?;
            let mut fields: Vec<FieldDescription> = s.fields.iter().map(|f| FieldDescription::new(&f.name, f.ty, f.mode)).collect();
            fields.push(FieldDescription::new("pitch", ty::FLOAT, mode::FIXED));
            return Some(Schema::from_fields(name, fields));
        }
        use mode::{CHANGING as C, FINAL as N, FIXED as F};
        use ty::{FLOAT as FL, ID, QUATERNION as Q, VECTOR2 as V2, VECTOR3 as V3};
        Some(match name {
            "pointer" => Schema::new(
                name,
                &[("source", ID, F), ("pointer", ID, F), ("startPosition", V2, F), ("startWorld", V3, F), ("position", V2, C), ("world", V3, C), ("speed", FL, C), ("pressure", FL, C)],
            ),
            "collision" => Schema::new(
                name,
                &[
                    ("source", ID, F),
                    ("actor", ID, F),
                    ("point", V3, F),
                    ("normal", V3, F),
                    ("impulse", FL, F),
                    ("speed", FL, F),
                    ("relativeVelocity", V3, C),
                    ("force", FL, C),
                    ("incidence", FL, F),
                    ("approachSpeed", FL, F),
                    ("grazeSpeed", FL, F),
                    ("tangent", V3, F),
                    ("mass", FL, F),
                    ("momentum", FL, F),
                    ("sourceSharpness", FL, F),
                    ("sourceHardness", FL, F),
                    ("actorSharpness", FL, F),
                    ("actorHardness", FL, F),
                    ("contacts", FL, C),
                    ("slideSpeed", FL, C),
                    ("slide", FL, C),
                    ("twistRate", FL, C),
                    ("twist", FL, C),
                    ("partSpeed", FL, N),
                ],
            ),
            "touch" => Schema::new(
                name,
                &[
                    ("source", ID, F),
                    ("actor", ID, F),
                    ("startPosition", V3, F),
                    ("position", V3, C),
                    ("velocity", V3, C),
                    ("speed", FL, C),
                    ("distance", FL, C),
                    ("twist", FL, C),
                    ("pinch", FL, C),
                    ("curl", FL, C),
                    ("grip", FL, C),
                    ("incidence", FL, F),
                    ("approachSpeed", FL, F),
                    ("grazeSpeed", FL, F),
                    ("mass", FL, F),
                    ("momentum", FL, F),
                    ("sourceSharpness", FL, F),
                    ("sourceHardness", FL, F),
                    ("actorSharpness", FL, F),
                    ("actorHardness", FL, F),
                    ("depth", FL, C),
                    ("normal", V3, C),
                    ("slideSpeed", FL, C),
                    ("slide", FL, C),
                    ("rotation", Q, C),
                    ("twistRate", FL, C),
                    ("partSpeed", FL, N),
                ],
            ),
            "note" => Schema::new(
                name,
                &[("pitch", FL, C), ("velocity", FL, F), ("bend", FL, C), ("pressure", FL, C), ("slide", FL, C), ("channel", ID, F), ("releaseVelocity", FL, N)],
            ),
            _ => return None,
        })
    }
}

/// A component's place within a field from its letter (Channels.md §2): x y z w, r g b a.
pub fn component_index(letter: &str) -> Option<usize> {
    Some(match letter {
        "x" | "r" => 0,
        "y" | "g" => 1,
        "z" | "b" => 2,
        "w" | "a" => 3,
        _ => return None,
    })
}

/// A schema as a file has it (Channels.md §6), read from an object or from a text (§6.1) and
/// written as an object. A text that cannot be read is kept and written back.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(from = "SchemaForm", into = "SchemaForm")]
pub struct SchemaJson {
    pub name: String,
    pub fields: Vec<FieldJson>,
    unread: Option<(String, String)>,
}

impl SchemaJson {
    pub fn new(name: &str, fields: Vec<FieldJson>) -> SchemaJson {
        SchemaJson { name: name.into(), fields, unread: None }
    }

    /// Why its text could not be read, if it is one that could not.
    pub fn problem(&self) -> Option<&str> {
        self.unread.as_ref().map(|(_, why)| why.as_str())
    }
}

#[derive(Serialize, Deserialize)]
#[serde(untagged)]
enum SchemaForm {
    Text(String),
    Fields {
        #[serde(default)]
        name: String,
        #[serde(default)]
        fields: Vec<FieldJson>,
    },
}

impl From<SchemaForm> for SchemaJson {
    fn from(f: SchemaForm) -> SchemaJson {
        match f {
            SchemaForm::Fields { name, fields } => SchemaJson { name, fields, unread: None },
            SchemaForm::Text(text) => match Schema::from_text(&text) {
                Ok(s) => s.to_json(),
                Err(why) => SchemaJson { name: String::new(), fields: Vec::new(), unread: Some((text, why)) },
            },
        }
    }
}

impl From<SchemaJson> for SchemaForm {
    fn from(s: SchemaJson) -> SchemaForm {
        match s.unread {
            Some((text, _)) => SchemaForm::Text(text),
            None => SchemaForm::Fields { name: s.name, fields: s.fields },
        }
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct FieldJson {
    pub name: String,
    #[serde(rename = "type")]
    pub ty: String,
    pub mode: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub range: Option<[f32; 2]>,
}

/// The ranges of the schemas the hub knows (Channels.md §2.1), by field name.
fn known_ranges(name: &str) -> &'static [(&'static str, f32, f32)] {
    match name {
        "pointer" => &[("startPosition", 0.0, 1.0), ("position", 0.0, 1.0), ("speed", 0.0, 4.0), ("pressure", 0.0, 1.0)],
        "collision" => &[
            ("normal", -1.0, 1.0),
            ("tangent", -1.0, 1.0),
            ("impulse", 0.0, 2.0),
            ("speed", 0.0, 6.0),
            ("approachSpeed", 0.0, 6.0),
            ("grazeSpeed", 0.0, 6.0),
            ("relativeVelocity", -6.0, 6.0),
            ("force", 0.0, 20.0),
            ("incidence", 0.0, 1.0),
            ("mass", 0.0, 2.0),
            ("momentum", 0.0, 1.5),
            ("sourceSharpness", 0.0, 1.0),
            ("sourceHardness", 0.0, 1.0),
            ("actorSharpness", 0.0, 1.0),
            ("actorHardness", 0.0, 1.0),
            ("contacts", 0.0, 8.0),
            ("slideSpeed", 0.0, 1.0),
            ("slide", 0.0, 1.0),
            ("twistRate", -360.0, 360.0),
            ("twist", -90.0, 90.0),
            ("partSpeed", 0.0, 2.0),
        ],
        "touch" => &[
            ("startPosition", -0.5, 0.5),
            ("position", -0.5, 0.5),
            ("velocity", -2.0, 2.0),
            ("speed", 0.0, 2.0),
            ("distance", 0.0, 1.0),
            ("twist", -90.0, 90.0),
            ("pinch", 0.0, 1.0),
            ("curl", 0.0, 1.0),
            ("grip", 0.0, 1.0),
            ("incidence", 0.0, 1.0),
            ("approachSpeed", 0.0, 2.0),
            ("grazeSpeed", 0.0, 2.0),
            ("mass", 0.0, 2.0),
            ("momentum", 0.0, 1.5),
            ("sourceSharpness", 0.0, 1.0),
            ("sourceHardness", 0.0, 1.0),
            ("actorSharpness", 0.0, 1.0),
            ("actorHardness", 0.0, 1.0),
            ("depth", 0.0, 0.05),
            ("normal", -1.0, 1.0),
            ("slideSpeed", 0.0, 1.0),
            ("slide", 0.0, 1.0),
            ("twistRate", -360.0, 360.0),
            ("partSpeed", 0.0, 2.0),
        ],
        "note" => &[("pitch", 0.0, 127.0), ("velocity", 0.0, 1.0), ("bend", -48.0, 48.0), ("pressure", 0.0, 1.0), ("slide", 0.0, 1.0), ("releaseVelocity", 0.0, 1.0)],
        _ => &[],
    }
}
