//! The default mappings from a contact channel to a channel of the `note` schema (Channels.md
//! §8.4): a start that the window gives a new route, to be edited.

use crate::mapping::MappingJson;
use crate::schema::Schema;
use serde_json::{json, Value as J};

/// C major, two octaves from C3: where a plain contact's position falls.
fn scale() -> J {
    json!({ "scale": { "root": 60, "degrees": [0, 2, 4, 5, 7, 9, 11] } })
}

fn remap(to: &str, from: &str, input: [f32; 2], output: [f32; 2]) -> J {
    json!({ "to": to, "kind": "remap", "from": from, "in": input, "out": output })
}

fn position_pitch(from: &str, input: [f32; 2]) -> J {
    json!({ "to": "pitch", "kind": "remap", "from": from, "in": input, "out": [48, 72], "step": scale() })
}

fn velocity(from: &str, input: [f32; 2], low: f32) -> J {
    json!({ "to": "velocity", "kind": "modulation",
        "base": { "from": from, "in": input, "out": [low, 1], "curve": { "type": "power", "exponent": 0.5 } },
        "modulators": [ { "from": "incidence", "in": [0, 1], "out": [0.5, 1], "amount": 1, "op": "multiply" } ] })
}

/// The distance from where the stream began, as a sum: the position, plus the start mapped the
/// other way. Not clamped, so that a stroke past the middle bends on.
fn bend(position: &str, start: &str, input: [f32; 2], out: [f32; 2]) -> J {
    json!({ "to": "bend", "kind": "modulation", "clamp": false,
        "base": { "from": position, "in": input, "out": out },
        "modulators": [ { "from": start, "in": input, "out": [out[1], out[0]], "amount": 1, "op": "add" } ] })
}

/// The schema a pitched schema is made from, or the name itself.
fn plain(name: &str) -> &str {
    match name {
        "pitchedPointer" => "pointer",
        "pitchedCollision" => "collision",
        "pitchedTouch" => "touch",
        n => n,
    }
}

/// The default mapping from a channel of this schema into one of the `note` schema; None when
/// the schema is not a contact (`pointer`, `collision`, `touch` or a pitched one).
pub fn note_mapping(from: &Schema) -> Option<MappingJson> {
    let pitched = from.field("pitch").is_some();
    let mut a: Vec<J> = Vec::new();
    match plain(&from.name) {
        "touch" => {
            a.push(if pitched { json!({ "to": "pitch", "kind": "copy", "from": "pitch" }) } else { position_pitch("startPosition.x", [-0.5, 0.5]) });
            a.push(velocity("approachSpeed", [0.0, 2.0], 0.2));
            a.push(remap("pressure", "depth", [0.0, 0.05], [0.0, 1.0]));
            a.push(remap("slide", "position.z", [-0.5, 0.5], [0.0, 1.0]));
            a.push(bend("position.x", "startPosition.x", [-0.5, 0.5], [-12.0, 12.0]));
            a.push(remap("releaseVelocity", "partSpeed", [0.0, 2.0], [0.0, 1.0]));
        }
        "collision" => {
            a.push(if pitched { json!({ "to": "pitch", "kind": "copy", "from": "pitch" }) } else { position_pitch("point.x", [-1.5, 1.5]) });
            a.push(velocity("momentum", [0.0, 1.5], 0.15));
            a.push(remap("pressure", "force", [0.0, 20.0], [0.0, 1.0]));
            a.push(remap("slide", "slideSpeed", [0.0, 1.0], [0.0, 1.0]));
            a.push(remap("bend", "twist", [-90.0, 90.0], [-2.0, 2.0]));
            a.push(remap("releaseVelocity", "partSpeed", [0.0, 2.0], [0.0, 1.0]));
        }
        "pointer" => {
            a.push(if pitched { json!({ "to": "pitch", "kind": "copy", "from": "pitch" }) } else { position_pitch("startPosition.x", [0.0, 1.0]) });
            a.push(json!({ "to": "velocity", "kind": "constant", "value": 0.8 }));
            a.push(remap("slide", "position.y", [0.0, 1.0], [0.0, 1.0]));
            a.push(bend("position.x", "startPosition.x", [0.0, 1.0], [-12.0, 12.0]));
            a.push(json!({ "to": "releaseVelocity", "kind": "constant", "value": 0.5 }));
        }
        _ => return None,
    }
    Some(MappingJson { assignments: a })
}
