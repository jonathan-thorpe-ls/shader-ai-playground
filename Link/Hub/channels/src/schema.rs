//! Schemas (Channels.md §2): a channel's fields with their places in a row of floats, from a
//! declaration or from JSON, and the schemas the hub knows by name.

use link_protocol::channel::{field_mode as mode, field_type as ty, ChannelDescription, FieldDescription};
use serde::{Deserialize, Serialize};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Field {
    pub name: String,
    pub ty: u8,
    pub mode: u8,
    /// The field's first float in a stream's row.
    pub offset: usize,
    pub width: usize,
}

/// A schema: its name, and its fields in the order of their indices.
#[derive(Clone, Debug, PartialEq, Eq, Default)]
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
            out.push(Field { name: f.name, ty: f.ty, mode: f.mode, offset, width });
            offset += width;
        }
        Schema { name: name.into(), fields: out, width: offset }
    }

    pub fn from_description(d: &ChannelDescription) -> Schema {
        Schema::from_fields(&d.schema, d.fields.iter().cloned())
    }

    pub fn to_description(&self, access: u8, streams: u16) -> ChannelDescription {
        ChannelDescription {
            access,
            streams,
            schema: self.name.clone(),
            fields: self.fields.iter().map(|f| FieldDescription::new(&f.name, f.ty, f.mode)).collect(),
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
            fields: self.fields.iter().map(|f| FieldJson { name: f.name.clone(), ty: ty::name(f.ty).into(), mode: mode::name(f.mode).into() }).collect(),
        }
    }

    /// A schema from its JSON form; None when a type or a mode is unknown.
    pub fn from_json(j: &SchemaJson) -> Option<Schema> {
        let mut fields = Vec::with_capacity(j.fields.len());
        for f in &j.fields {
            fields.push(FieldDescription::new(&f.name, ty::from_name(&f.ty)?, mode::from_name(&f.mode)?));
        }
        Some(Schema::from_fields(&j.name, fields))
    }

    /// The schemas the hub knows by name (Channels.md §2).
    pub fn known(name: &str) -> Option<Schema> {
        // A pitched schema: the plain one with `pitch`, fixed, last (Channels.md §2).
        if let Some(base) = name.strip_prefix("pitched") {
            let mut chars = base.chars();
            let plain: String = chars.next().map(|c| c.to_ascii_lowercase().to_string() + chars.as_str()).unwrap_or_default();
            if !matches!(plain.as_str(), "pointer" | "collision" | "touch") {
                return None;
            }
            let s = Schema::known(&plain)?;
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

#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize, Default)]
pub struct SchemaJson {
    pub name: String,
    #[serde(default)]
    pub fields: Vec<FieldJson>,
}

#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
pub struct FieldJson {
    pub name: String,
    #[serde(rename = "type")]
    pub ty: String,
    pub mode: String,
}
