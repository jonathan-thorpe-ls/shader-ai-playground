//! Mapping graphs (`Link/Specs/Graphs.md`): their JSON, the check that compiles a graph against
//! two schemas into a flat program, and the evaluation of that program for one stream.
//!
//! A compiled graph works on two rows of floats a stream: the **values** (the source's fields,
//! the Stream node's three, the constants and the value of every output port worked out) and
//! the **state** of its nodes that remember. Both are made once per stream; an evaluation
//! allocates nothing (plan rule 13).

use crate::catalogue::{Catalogue, NodeDef};
use crate::mapping::{keys_at, Curve, FieldSet, Interp, Key, Op as ModOp, Step};
use crate::schema::Schema;
use link_protocol::channel::field_type;
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value as J};
use std::collections::HashMap;

// ---------------------------------------------------------------------------------- the JSON

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
pub struct GraphJson {
    #[serde(default)]
    pub nodes: Vec<NodeJson>,
    #[serde(default)]
    pub wires: Vec<WireJson>,
    /// Members this reader does not know, kept to be written back.
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct NodeJson {
    pub id: String,
    #[serde(rename = "type")]
    pub ty: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub at: Option<[f32; 2]>,
    #[serde(default, skip_serializing_if = "Map::is_empty")]
    pub options: Map<String, J>,
    #[serde(default, skip_serializing_if = "Map::is_empty")]
    pub inputs: Map<String, J>,
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl NodeJson {
    pub fn new(id: &str, ty: &str, at: [f32; 2]) -> NodeJson {
        NodeJson { id: id.into(), ty: ty.into(), at: Some(at), options: Map::new(), inputs: Map::new(), extra: Map::new() }
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct WireJson {
    pub from: String,
    pub to: String,
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl WireJson {
    pub fn new(from: &str, to: &str) -> WireJson {
        WireJson { from: from.into(), to: to.into(), extra: Map::new() }
    }
}

pub const FILE_FORMAT: &str = "sonosthesia-link-graph";

/// A graph standing alone, as a `.linkgraph.json` file (Graphs.md §2).
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct GraphFile {
    pub format: String,
    pub version: u32,
    #[serde(default)]
    pub name: String,
    pub from: crate::schema::SchemaJson,
    pub to: crate::schema::SchemaJson,
    #[serde(flatten)]
    pub graph: GraphJson,
}

impl GraphFile {
    pub fn parse(text: &str) -> Result<GraphFile, String> {
        let mut f: GraphFile = serde_json::from_str(text).map_err(|e| e.to_string())?;
        // What a hub says of the graph it gives (Channels.md §4.1), and no part of the graph.
        f.graph.extra.remove("revision");
        if f.format != FILE_FORMAT {
            return Err(format!("not a graph: format '{}'", f.format));
        }
        for (end, s) in [("from", &f.from), ("to", &f.to)] {
            if let Some(why) = s.problem() {
                return Err(format!("its schema '{end}' cannot be read: {why}"));
            }
        }
        Ok(f)
    }
}

impl GraphJson {
    /// Whether a node of it is one of time by the catalogue (Graphs.md §6.3): a filter or an
    /// envelope, which a route must tick for.
    pub fn has_time_node(&self) -> bool {
        self.nodes.iter().any(|n| Catalogue::get().node(&n.ty).is_some_and(|d| d.time.as_bool() == Some(true)))
    }

    /// A new graph for a route (Graphs.md §4): a Source, a Stream and a Destination, and a wire
    /// from each source field to the destination field of the same name and type.
    pub fn new_for(from: &Schema, to: &Schema) -> GraphJson {
        let mut g = GraphJson::default();
        g.nodes.push(NodeJson::new("source", "source", [0.0, 0.0]));
        g.nodes.push(NodeJson::new("stream", "stream", [0.0, 40.0 + 24.0 * from.fields.len() as f32]));
        g.nodes.push(NodeJson::new("destination", "destination", [480.0, 0.0]));
        for f in &from.fields {
            if to.fields.iter().any(|t| t.name == f.name && t.ty == f.ty) {
                g.wires.push(WireJson::new(&format!("source.{}", f.name), &format!("destination.{}", f.name)));
            }
        }
        g
    }

    pub fn node(&self, id: &str) -> Option<&NodeJson> {
        self.nodes.iter().find(|n| n.id == id)
    }
}

/// The text of the warning `no-range` (Graphs.md §5): the option, the field and its schema when
/// the port is a field's (else `schema` says what has no range), what was taken, the remedies.
fn assumed_text(option: &str, field: Option<&str>, schema: &str) -> String {
    match field {
        Some(f) => format!("'{option}' is declared, and the field '{f}' of '{schema}' declares no range: taken as 0 to 1. Type the range, or declare one for the field"),
        None => format!("'{option}' is declared, and {schema} has no range: taken as 0 to 1. Type the range"),
    }
}

/// FNV-1a over a JSON value, the same whatever the order of an object's members and whether a
/// whole number was written `1` or `1.0`.
fn hash_json(j: &J, h: &mut u64) {
    fn bytes(b: &[u8], h: &mut u64) {
        for x in b {
            *h = (*h ^ *x as u64).wrapping_mul(0x100_0000_01b3);
        }
    }
    match j {
        J::Null => bytes(b"n", h),
        J::Bool(b) => bytes(if *b { b"t" } else { b"f" }, h),
        J::Number(n) => {
            bytes(b"#", h);
            // As the engines read it: a value the window sent back as an f32 is the same value.
            bytes(&(n.as_f64().unwrap_or(0.0) as f32).to_bits().to_le_bytes(), h);
        }
        J::String(s) => {
            bytes(b"s", h);
            bytes(&(s.len() as u32).to_le_bytes(), h);
            bytes(s.as_bytes(), h);
        }
        J::Array(a) => {
            bytes(b"[", h);
            a.iter().for_each(|x| hash_json(x, h));
            bytes(b"]", h);
        }
        J::Object(o) => {
            bytes(b"{", h);
            let mut keys: Vec<&String> = o.keys().collect();
            keys.sort();
            for k in keys {
                bytes(k.as_bytes(), h);
                bytes(b":", h);
                hash_json(&o[k], h);
            }
            bytes(b"}", h);
        }
    }
}

impl GraphJson {
    /// The number that stands for what the graph is (Channels.md §4.1), from 1 to 2^53 - 1: of
    /// its nodes, options, values and wires, and not of the places of its nodes.
    pub fn revision(&self) -> i64 {
        let mut j = serde_json::to_value(self).unwrap_or(J::Null);
        if let Some(nodes) = j.get_mut("nodes").and_then(|n| n.as_array_mut()) {
            for n in nodes {
                if let Some(o) = n.as_object_mut() {
                    o.remove("at");
                }
            }
        }
        let mut h: u64 = 0xcbf2_9ce4_8422_2325;
        hash_json(&j, &mut h);
        ((h >> 11) as i64).max(1)
    }
}

// ---------------------------------------------------------------------------------- errors

/// An error of a graph, on its node, or its node and port (Graphs.md §5).
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct GraphError {
    #[serde(skip_serializing_if = "Option::is_none")]
    pub node: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub port: Option<String>,
    pub code: &'static str,
    pub text: String,
}

impl GraphError {
    /// The error as one line: where it is, then what.
    pub fn line(&self) -> String {
        match (&self.node, &self.port) {
            (Some(n), Some(p)) => format!("{n}.{p}: {}", self.text),
            (Some(n), None) => format!("{n}: {}", self.text),
            _ => self.text.clone(),
        }
    }
}

// ---------------------------------------------------------------------------------- the program

/// An ease (Graphs.md §8.2).
#[derive(Copy, Clone, Debug, PartialEq)]
pub enum Ease {
    Linear,
    InQuad,
    OutQuad,
    InOutQuad,
    InCubic,
    OutCubic,
    InOutCubic,
}

impl Ease {
    pub fn from_name(s: &str) -> Option<Ease> {
        Some(match s {
            "linear" => Ease::Linear,
            "inQuad" => Ease::InQuad,
            "outQuad" => Ease::OutQuad,
            "inOutQuad" => Ease::InOutQuad,
            "inCubic" => Ease::InCubic,
            "outCubic" => Ease::OutCubic,
            "inOutCubic" => Ease::InOutCubic,
            _ => return None,
        })
    }

    pub fn at(self, u: f32) -> f32 {
        let u = u.clamp(0.0, 1.0);
        match self {
            Ease::Linear => u,
            Ease::InQuad => u * u,
            Ease::OutQuad => 1.0 - (1.0 - u) * (1.0 - u),
            Ease::InOutQuad => {
                if u < 0.5 {
                    2.0 * u * u
                } else {
                    let k = 2.0 - 2.0 * u;
                    1.0 - k * k / 2.0
                }
            }
            Ease::InCubic => u * u * u,
            Ease::OutCubic => 1.0 - (1.0 - u) * (1.0 - u) * (1.0 - u),
            Ease::InOutCubic => {
                if u < 0.5 {
                    4.0 * u * u * u
                } else {
                    let k = 2.0 - 2.0 * u;
                    1.0 - k * k * k / 2.0
                }
            }
        }
    }
}

/// Stage times below this are no time (Graphs.md §7.7).
const NO_TIME: f32 = 0.001;

fn stage(t: f32) -> f32 {
    if t < NO_TIME {
        0.0
    } else {
        t
    }
}

#[derive(Clone, Debug, PartialEq)]
pub struct Stages {
    pub attack: f32,
    pub attack_ease: Ease,
    pub decay: f32,
    pub decay_ease: Ease,
    pub sustain: f32,
    pub hold: f32,
    pub release: f32,
    pub release_ease: Ease,
}

impl Stages {
    /// Attack, decay and sustain at an age, with the attack and decay times scaled.
    fn ads(&self, age: f32, time: f32) -> f32 {
        let (a, d) = (stage(self.attack * time), stage(self.decay * time));
        if age < a {
            self.attack_ease.at(age / a)
        } else if age < a + d {
            1.0 + (self.sustain - 1.0) * self.decay_ease.at((age - a) / d)
        } else {
            self.sustain
        }
    }

    /// The whole shape of an Envelope at an age: the weight, and whether it is finished.
    fn pulse(&self, age: f32, time: f32) -> (f32, bool) {
        let (a, d, h, r) = (stage(self.attack * time), stage(self.decay * time), stage(self.hold * time), stage(self.release * time));
        if age < a + d {
            (self.ads(age, time), false)
        } else if age < a + d + h {
            (self.sustain, false)
        } else if age < a + d + h + r {
            (self.sustain * (1.0 - self.release_ease.at((age - a - d - h) / r)), false)
        } else {
            (0.0, true)
        }
    }
}

#[derive(Clone, Debug, PartialEq)]
pub enum EnvShape {
    Stages(Stages),
    Keys(Vec<Key>),
}

#[derive(Copy, Clone, Debug, PartialEq)]
enum Bin {
    Add,
    Sub,
    Mul,
    Div,
    Min,
    Max,
}

#[derive(Clone, Debug, PartialEq)]
enum Op {
    Bin { k: Bin, a: usize, b: usize, out: usize, w: usize },
    Negate { v: usize, out: usize, w: usize },
    Abs { v: usize, out: usize, w: usize },
    Power { v: usize, e: usize, out: usize },
    Clamp { v: usize, lo: usize, hi: usize, out: usize },
    Mix { a: usize, b: usize, t: usize, out: usize, w: usize },
    Select { v: usize, th: usize, a: usize, b: usize, out: usize, w: usize },
    Scale { v: usize, by: usize, out: usize, w: usize },
    Shape { v: usize, out: usize, i0: f32, i1: f32, o0: f32, o1: f32, clamp: bool, curve: Curve },
    Quantise { v: usize, out: usize, step: Step },
    Modulate { base: usize, m: usize, out: usize, op: ModOp, amount: f32 },
    Gradient { v: usize, out: usize, stops: Vec<[f32; 5]> },
    Gather { srcs: [usize; 4], n: usize, out: usize },
    Length { v: usize, out: usize, w: usize },
    Hsv { h: usize, s: usize, v: usize, a: usize, out: usize },
    Latch { v: usize, out: usize, w: usize, at_end: bool, st: usize },
    Change { v: usize, out: usize, w: usize, ratio: bool, st: usize },
    Smooth { v: usize, out: usize, w: usize, rise: f32, fall: f32, st: usize },
    OneEuro { v: usize, out: usize, w: usize, min_cutoff: f32, beta: f32, d_cutoff: f32, st: usize },
    Slew { v: usize, out: usize, rise: f32, fall: f32, st: usize },
    Speed { v: usize, out: usize, smooth: f32, st: usize },
    Envelope { amp: usize, time: usize, m: usize, out_v: usize, out_w: usize, shape: EnvShape, op: ModOp, amount: f32, holds: bool, st: usize },
    Tracked { amp: usize, time: usize, rt: usize, m: usize, out_v: usize, out_w: usize, stages: Stages, track: bool, op: ModOp, amount: f32, holds: bool, st: usize },
}

/// What an evaluation knows of its stream (Graphs.md §6.1). Times are seconds.
#[derive(Copy, Clone, Debug, Default)]
pub struct Ctx {
    pub age: f32,
    pub dt: f32,
    /// The source stream has ended.
    pub ended: bool,
    /// Seconds since the source's end; 0 while it lives.
    pub since_end: f32,
    /// The age at which the source ended.
    pub end_age: f32,
}

/// A destination field a graph writes, and where its value is in the values row.
#[derive(Clone, Debug, PartialEq)]
pub struct DestField {
    pub index: usize,
    pub mode: u8,
    /// Its first float in the destination row, and its width.
    pub offset: usize,
    pub width: usize,
    /// Its first float in the values row.
    pub value: usize,
}

/// Where a port's value is in the values row.
#[derive(Clone, Debug, PartialEq)]
pub struct PortSlot {
    /// `node.port`.
    pub name: String,
    pub offset: usize,
    pub width: usize,
    pub ty: String,
    pub range: Option<(f32, f32)>,
}

/// The state of a node in the state row, to be kept across a change of the graph.
#[derive(Clone, Debug, PartialEq)]
struct NodeState {
    id: String,
    key: String,
    offset: usize,
    len: usize,
}

/// A graph checked against two schemas (Graphs.md §5).
#[derive(Clone, Debug, Default, PartialEq)]
pub struct CompiledGraph {
    ops: Vec<Op>,
    /// The values row of a new stream: zeros, the constants in place.
    pub template: Vec<f32>,
    pub state_width: usize,
    /// The width of the source's row, which begins the values row.
    pub source_width: usize,
    /// Where the Stream node's gate, age and release are.
    stream_at: usize,
    pub dest: Vec<DestField>,
    pub errors: Vec<GraphError>,
    /// What was assumed (Graphs.md §5): it stops nothing.
    pub warnings: Vec<GraphError>,
    /// The source fields read on a path to a written destination field.
    pub reads: FieldSet,
    /// The destination fields written.
    pub writes: FieldSet,
    /// Whether a node worked out depends on time.
    pub time: bool,
    /// Whether a node worked out may hold its stream.
    pub holds: bool,
    /// Every output port worked out, the Source's and the Stream's.
    pub ports: Vec<PortSlot>,
    states: Vec<NodeState>,
    /// Node ids worked out, in order.
    pub order: Vec<String>,
}

// ---------------------------------------------------------------------------------- checking

struct NodeInfo<'a> {
    json: &'a NodeJson,
    def: Option<&'static NodeDef>,
    typed: Option<String>,
    /// (name, type, width)
    inputs: Vec<(String, String, usize)>,
    outputs: Vec<(String, String, usize, Option<(f32, f32)>)>,
    bad: bool,
}

fn num(j: &J) -> Option<f32> {
    j.as_f64().map(|v| v as f32)
}

fn type_name(t: u8) -> &'static str {
    field_type::name(t)
}

struct Checker<'a> {
    nodes: Vec<NodeInfo<'a>>,
    by_id: HashMap<&'a str, usize>,
    errors: Vec<GraphError>,
    /// For each node, for each input name: the wire (node, output index) feeding it.
    wired: Vec<HashMap<String, (usize, usize)>>,
}

impl<'a> Checker<'a> {
    fn err(&mut self, node: Option<&str>, port: Option<&str>, code: &'static str, text: String) {
        self.errors.push(GraphError { node: node.map(Into::into), port: port.map(Into::into), code, text });
    }

    fn option(&self, i: usize, name: &str) -> J {
        let n = &self.nodes[i];
        n.json.options.get(name).cloned().or_else(|| n.def.and_then(|d| d.option(name)).map(|o| o.default.clone())).unwrap_or(J::Null)
    }
}

enum OptErr {
    Invalid(String),
}

fn opt_num(j: &J, name: &str) -> Result<f32, OptErr> {
    num(j).ok_or_else(|| OptErr::Invalid(format!("'{name}' is not a number")))
}

fn opt_bool(j: &J, name: &str) -> Result<bool, OptErr> {
    j.as_bool().ok_or_else(|| OptErr::Invalid(format!("'{name}' is not true or false")))
}

fn opt_pair(j: &J) -> Option<(f32, f32)> {
    let a = j.as_array()?;
    if a.len() != 2 {
        return None;
    }
    Some((num(&a[0])?, num(&a[1])?))
}

/// What `declared` takes when no range is declared (Graphs.md §3.3).
pub const NONE_DECLARED: (f32, f32) = (0.0, 1.0);

fn opt_range(j: &J, name: &str, declared: Option<(f32, f32)>) -> Result<(f32, f32), OptErr> {
    if j.as_str() == Some("declared") {
        // With nothing declared: 0 to 1, with a warning when something is wired (Graphs.md §3.3).
        return Ok(declared.unwrap_or(NONE_DECLARED));
    }
    opt_pair(j).ok_or_else(|| OptErr::Invalid(format!("'{name}' is not two numbers")))
}

fn opt_choice<'j>(j: &'j J, name: &str, values: &[&str]) -> Result<&'j str, OptErr> {
    j.as_str().filter(|s| values.contains(s)).ok_or_else(|| OptErr::Invalid(format!("'{name}' is not one of {}", values.join(", "))))
}

fn opt_ease(j: &J, name: &str) -> Result<Ease, OptErr> {
    j.as_str().and_then(Ease::from_name).ok_or_else(|| OptErr::Invalid(format!("'{name}' is no ease")))
}

pub fn read_keys(j: &J) -> Option<Vec<Key>> {
    let a = j.as_array()?;
    if a.is_empty() || a.len() > 16 {
        return None;
    }
    let mut out = Vec::with_capacity(a.len());
    for k in a {
        let to = match k.get("to").and_then(|t| t.as_str()).unwrap_or("smooth") {
            "linear" => Interp::Linear,
            "step" => Interp::Step,
            "smooth" => Interp::Smooth,
            _ => return None,
        };
        let key = Key {
            t: num(k.get("t")?)?,
            v: num(k.get("v")?)?,
            slope_in: k.get("in").map(num).unwrap_or(Some(0.0))?,
            slope_out: k.get("out").map(num).unwrap_or(Some(0.0))?,
            to,
        };
        if out.last().map(|l: &Key| key.t < l.t).unwrap_or(false) {
            return None;
        }
        out.push(key);
    }
    Some(out)
}

fn opt_keys(j: &J, name: &str) -> Result<Vec<Key>, OptErr> {
    read_keys(j).ok_or_else(|| OptErr::Invalid(format!("'{name}' is not one to sixteen keys in rising time")))
}

fn opt_stops(j: &J) -> Result<Vec<[f32; 5]>, OptErr> {
    let bad = || OptErr::Invalid("'stops' is not two to eight stops, each [t, r, g, b, a], t rising".into());
    let a = j.as_array().ok_or_else(bad)?;
    if a.len() < 2 || a.len() > 8 {
        return Err(bad());
    }
    let mut out: Vec<[f32; 5]> = Vec::with_capacity(a.len());
    for s in a {
        let v = s.as_array().ok_or_else(bad)?;
        if v.len() != 5 {
            return Err(bad());
        }
        let mut st = [0.0; 5];
        for (k, x) in v.iter().enumerate() {
            st[k] = num(x).ok_or_else(bad)?;
        }
        if out.last().map(|l| st[0] < l[0]).unwrap_or(false) {
            return Err(bad());
        }
        out.push(st);
    }
    Ok(out)
}

/// A value for `width` components from JSON: one number for all, or one a component.
fn values_of(j: &J, width: usize) -> Option<Vec<f32>> {
    if let Some(x) = num(j) {
        return Some(vec![x; width]);
    }
    let a = j.as_array()?;
    if a.len() == 1 {
        return Some(vec![num(&a[0])?; width]);
    }
    if a.len() != width {
        return None;
    }
    a.iter().map(num).collect()
}

fn type_default(c: &Catalogue, ty: &str) -> Vec<f32> {
    c.type_def(ty).map(|t| t.default.clone()).unwrap_or_else(|| vec![0.0])
}

fn split_port(s: &str) -> Option<(&str, &str)> {
    s.split_once('.')
}

impl CompiledGraph {
    /// Checks a graph against the schemas of the two channels it works between (Graphs.md §5).
    pub fn compile(g: &GraphJson, from: &Schema, to: &Schema) -> CompiledGraph {
        let c = Catalogue::get();
        let mut k = Checker { nodes: Vec::new(), by_id: HashMap::new(), errors: Vec::new(), wired: Vec::new() };

        // Nodes, their definitions and their ports.
        let mut sources = Vec::new();
        let mut dests = Vec::new();
        for n in &g.nodes {
            let def = c.node(&n.ty);
            let mut info = NodeInfo { json: n, def, typed: None, inputs: Vec::new(), outputs: Vec::new(), bad: false };
            let idx = k.nodes.len();
            if n.id.is_empty() || n.id.contains('.') || k.by_id.contains_key(n.id.as_str()) {
                info.bad = true;
                k.nodes.push(info);
                k.err(Some(&n.id), None, "invalid", "a node's id must be unique and hold no '.'".into());
                continue;
            }
            k.by_id.insert(&n.id, idx);
            let Some(d) = def else {
                info.bad = true;
                k.nodes.push(info);
                k.err(Some(&n.id), None, "unknown-node", format!("no node type '{}'", n.ty));
                continue;
            };
            if let Some(t) = &d.typed {
                let chosen = n.options.get("type").map(|x| x.as_str().unwrap_or("").to_string()).unwrap_or_else(|| t.default.clone());
                if !t.types.contains(&chosen) {
                    info.bad = true;
                    k.err(Some(&n.id), None, "invalid", format!("'type' is not one of {}", t.types.join(", ")));
                }
                info.typed = Some(chosen);
            }
            let typed = info.typed.clone();
            match d.schema.as_deref() {
                Some("from") => {
                    sources.push(idx);
                    info.outputs = from.fields.iter().map(|f| (f.name.clone(), type_name(f.ty).to_string(), f.width, f.range)).collect();
                }
                Some("to") => {
                    dests.push(idx);
                    info.inputs = to.fields.iter().map(|f| (f.name.clone(), type_name(f.ty).to_string(), f.width)).collect();
                }
                _ => {
                    for p in d.inputs.iter().filter(|p| p.exists_for(typed.as_deref())) {
                        let t = p.resolved_type(typed.as_deref()).to_string();
                        let w = c.width(&t);
                        info.inputs.push((p.name.clone(), t, w));
                    }
                    for p in d.outputs.iter().filter(|p| p.exists_for(typed.as_deref())) {
                        let t = p.resolved_type(typed.as_deref()).to_string();
                        let w = c.width(&t);
                        info.outputs.push((p.name.clone(), t, w, None));
                    }
                }
            }
            k.nodes.push(info);
        }
        for &i in sources.iter().skip(1) {
            k.nodes[i].bad = true;
            let id = k.nodes[i].json.id.clone();
            k.err(Some(&id), None, "invalid", "a graph has one Source".into());
        }
        for &i in dests.iter().skip(1) {
            k.nodes[i].bad = true;
            let id = k.nodes[i].json.id.clone();
            k.err(Some(&id), None, "invalid", "a graph has one Destination".into());
        }
        if sources.is_empty() {
            k.err(None, None, "invalid", "the graph has no Source".into());
        }
        if dests.is_empty() {
            k.err(None, None, "invalid", "the graph has no Destination".into());
        }
        let dest_node = dests.first().copied().filter(|&i| !k.nodes[i].bad);

        // Wires.
        k.wired = vec![HashMap::new(); k.nodes.len()];
        for wj in &g.wires {
            let (Some((fnode, fport)), Some((tnode, tport))) = (split_port(&wj.from), split_port(&wj.to)) else {
                k.err(None, None, "invalid", format!("a wire from '{}' to '{}' does not name two ports", wj.from, wj.to));
                continue;
            };
            let (Some(&fi), Some(&ti)) = (k.by_id.get(fnode), k.by_id.get(tnode)) else {
                k.err(None, None, "invalid", format!("a wire from '{}' to '{}' names no node", wj.from, wj.to));
                continue;
            };
            if k.nodes[fi].def.is_none() || k.nodes[ti].def.is_none() {
                continue;
            }
            let out = k.nodes[fi].outputs.iter().position(|o| o.0 == fport);
            let inp = k.nodes[ti].inputs.iter().position(|o| o.0 == tport);
            let Some(oi) = out else {
                k.err(Some(fnode), Some(fport), "missing-port", format!("'{fnode}' has no output '{fport}'"));
                continue;
            };
            let Some(ii) = inp else {
                k.err(Some(tnode), Some(tport), "missing-port", format!("'{tnode}' has no input '{tport}'"));
                continue;
            };
            let (ot, it) = (k.nodes[fi].outputs[oi].1.clone(), k.nodes[ti].inputs[ii].1.clone());
            if ot != it {
                k.err(Some(tnode), Some(tport), "type-mismatch", format!("a wire from {ot} '{}' to {it}", wj.from));
                continue;
            }
            if k.wired[ti].contains_key(tport) {
                k.err(Some(tnode), Some(tport), "invalid", format!("a second wire into '{}'", wj.to));
                continue;
            }
            k.wired[ti].insert(tport.to_string(), (fi, oi));
        }

        // Loops: the nodes of each are in error.
        let n = k.nodes.len();
        let mut state = vec![0u8; n]; // 0 new, 1 on the path, 2 done
        let mut in_cycle = vec![false; n];
        fn visit(i: usize, wired: &[HashMap<String, (usize, usize)>], state: &mut [u8], stack: &mut Vec<usize>, in_cycle: &mut [bool]) {
            state[i] = 1;
            stack.push(i);
            let mut feeders: Vec<usize> = wired[i].values().map(|&(f, _)| f).collect();
            feeders.sort();
            feeders.dedup();
            for f in feeders {
                if state[f] == 1 {
                    if let Some(p) = stack.iter().position(|&x| x == f) {
                        for &x in &stack[p..] {
                            in_cycle[x] = true;
                        }
                    }
                } else if state[f] == 0 {
                    visit(f, wired, state, stack, in_cycle);
                }
            }
            stack.pop();
            state[i] = 2;
        }
        for i in 0..n {
            if state[i] == 0 {
                let mut stack = Vec::new();
                visit(i, &k.wired, &mut state, &mut stack, &mut in_cycle);
            }
        }
        for i in 0..n {
            if in_cycle[i] {
                k.nodes[i].bad = true;
                let id = k.nodes[i].json.id.clone();
                k.err(Some(&id), None, "cycle", "the node is on a loop of wires".into());
            }
        }

        // The nodes from which the Destination is reached.
        let mut reaches = vec![false; n];
        if let Some(d) = dest_node {
            let mut work = vec![d];
            reaches[d] = true;
            while let Some(i) = work.pop() {
                for &(f, _) in k.wired[i].values() {
                    if !reaches[f] {
                        reaches[f] = true;
                        work.push(f);
                    }
                }
            }
        }

        // An order where each node follows those that feed it (Kahn), cycles left out.
        let mut indegree = vec![0usize; n];
        let mut users: Vec<Vec<usize>> = vec![Vec::new(); n];
        for i in 0..n {
            if in_cycle[i] {
                continue;
            }
            let mut feeders: Vec<usize> = k.wired[i].values().map(|&(f, _)| f).filter(|&f| !in_cycle[f]).collect();
            feeders.sort();
            feeders.dedup();
            indegree[i] = feeders.len();
            for f in feeders {
                users[f].push(i);
            }
        }
        let mut ready: Vec<usize> = (0..n).filter(|&i| !in_cycle[i] && indegree[i] == 0).collect();
        ready.reverse();
        let mut order = Vec::with_capacity(n);
        while let Some(i) = ready.pop() {
            order.push(i);
            let mut next: Vec<usize> = Vec::new();
            for &u in &users[i] {
                indegree[u] -= 1;
                if indegree[u] == 0 {
                    next.push(u);
                }
            }
            next.sort();
            next.reverse();
            ready.extend(next);
        }

        // The values row: the source's fields, the Stream's three, then constants and outputs.
        let mut out = CompiledGraph { source_width: from.width, stream_at: from.width, ..Default::default() };
        let mut width = from.width + 3;
        let mut consts: Vec<(usize, Vec<f32>)> = Vec::new();
        // (node, output index) -> (offset, range)
        let mut at: HashMap<(usize, usize), (usize, Option<(f32, f32)>)> = HashMap::new();
        let alloc = |w: usize, width: &mut usize| {
            let o = *width;
            *width += w;
            o
        };
        let mut state_width = 0usize;

        for &i in &order {
            let ni = &k.nodes[i];
            let Some(def) = ni.def else { continue };
            // A node fed by a node in error is in error too, without an error of its own.
            let fed_bad = k.wired[i].values().any(|&(f, _)| k.nodes[f].bad);
            if ni.bad || fed_bad || !reaches[i] {
                if fed_bad {
                    k.nodes[i].bad = true;
                }
                continue;
            }
            let id = ni.json.id.clone();
            let ty = def.ty.as_str();
            if ty == "destination" {
                continue;
            }
            if ty == "source" {
                for (oi, f) in from.fields.iter().enumerate() {
                    at.insert((i, oi), (f.offset, f.range));
                }
                continue;
            }
            if ty == "stream" {
                for oi in 0..3 {
                    at.insert((i, oi), (out.stream_at + oi, if oi == 0 { Some((0.0, 1.0)) } else { None }));
                }
                continue;
            }
            // Inputs: the offset of what is wired, or a constant.
            let mut ins: HashMap<String, (usize, Option<(f32, f32)>)> = HashMap::new();
            let mut problem: Option<OptErr> = None;
            for (name, t, w) in ni.inputs.clone() {
                if let Some(&(f, o)) = k.wired[i].get(&name) {
                    ins.insert(name, *at.get(&(f, o)).expect("fed before"));
                } else {
                    let v = ni.json.inputs.get(&name).map(|j| values_of(j, w));
                    let v = match v {
                        Some(Some(v)) => v,
                        Some(None) => {
                            problem = Some(OptErr::Invalid(format!("the value of '{name}' is not {w} number(s)")));
                            vec![0.0; w]
                        }
                        None => def.input(&name).and_then(|p| p.default.as_ref()).and_then(|d| values_of(d, w)).unwrap_or_else(|| type_default(c, &t)),
                    };
                    let o = alloc(w, &mut width);
                    consts.push((o, v));
                    ins.insert(name, (o, None));
                }
            }
            let inp = |n: &str| ins.get(n).map(|x| x.0).unwrap_or(0);
            let range_in = |n: &str| ins.get(n).and_then(|x| x.1);
            let w = ni.typed.as_deref().map(|t| c.width(t)).unwrap_or(1);
            let opt = |name: &str| k.option(i, name);
            // The first Destination port the node's output is wired to: for `out: declared`.
            let dest_range = || -> Option<(f32, f32)> {
                let d = dest_node?;
                for wj in &g.wires {
                    let (Some((fnode, _)), Some((tnode, tport))) = (split_port(&wj.from), split_port(&wj.to)) else { continue };
                    if fnode == id && k.by_id.get(tnode) == Some(&d) {
                        return to.field(tport).and_then(|f| f.range);
                    }
                }
                None
            };
            // What a `declared` option of the node had to assume (Graphs.md §3.3, §5).
            let mut assumed: Vec<String> = Vec::new();
            if matches!(ty, "remap" | "curve") {
                let is_declared = |name: &str| opt(name).as_str() == Some("declared");
                if let Some(&(f, o)) = k.wired[i].get("value").filter(|_| is_declared("in") && range_in("value").is_none()) {
                    let feeds = &k.nodes[f];
                    assumed.push(if feeds.json.ty == "source" { assumed_text("in", from.fields.get(o).map(|x| x.name.as_str()), &from.name) } else { assumed_text("in", None, &format!("what feeds it, '{}',", feeds.json.id)) });
                }
                if is_declared("out") && dest_range().is_none() {
                    let port = g.wires.iter().filter_map(|w| Some((split_port(&w.from)?.0, split_port(&w.to)?))).find(|(a, (n, _))| *a == id && dest_node.is_some() && k.by_id.get(*n) == dest_node.as_ref()).map(|(_, (_, p))| p);
                    assumed.push(match port {
                        Some(p) => assumed_text("out", Some(p), &to.name),
                        None => assumed_text("out", None, "what it feeds"),
                    });
                }
            }
            let mut outs: Vec<usize> = Vec::new();
            let mut out_ranges: Vec<Option<(f32, f32)>> = Vec::new();
            let new_out = |w: usize, width: &mut usize, r: Option<(f32, f32)>, outs: &mut Vec<usize>, out_ranges: &mut Vec<Option<(f32, f32)>>| {
                let o = alloc(w, width);
                outs.push(o);
                out_ranges.push(r);
                o
            };
            let mut new_state = |len: usize| {
                let s = state_width;
                state_width += len;
                s
            };
            let built: Result<Option<Op>, OptErr> = (|| {
                Ok(match ty {
                    "constant" => {
                        let v = match opt("value") {
                            J::String(s) if s == "type" => type_default(c, ni.typed.as_deref().unwrap_or("float")),
                            j => values_of(&j, w).ok_or_else(|| OptErr::Invalid(format!("'value' is not {w} number(s)")))?,
                        };
                        let o = alloc(w, &mut width);
                        consts.push((o, v));
                        outs.push(o);
                        out_ranges.push(None);
                        None
                    }
                    "add" | "subtract" | "multiply" | "divide" | "min" | "max" => {
                        let kk = match ty {
                            "add" => Bin::Add,
                            "subtract" => Bin::Sub,
                            "multiply" => Bin::Mul,
                            "divide" => Bin::Div,
                            "min" => Bin::Min,
                            _ => Bin::Max,
                        };
                        let o = new_out(w, &mut width, None, &mut outs, &mut out_ranges);
                        Some(Op::Bin { k: kk, a: inp("a"), b: inp("b"), out: o, w })
                    }
                    "negate" => Some(Op::Negate { v: inp("value"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "abs" => Some(Op::Abs { v: inp("value"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "power" => Some(Op::Power { v: inp("value"), e: inp("exponent"), out: new_out(1, &mut width, None, &mut outs, &mut out_ranges) }),
                    "clamp" => Some(Op::Clamp { v: inp("value"), lo: inp("min"), hi: inp("max"), out: new_out(1, &mut width, range_in("value"), &mut outs, &mut out_ranges) }),
                    "mix" => Some(Op::Mix { a: inp("a"), b: inp("b"), t: inp("t"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "select" => Some(Op::Select { v: inp("value"), th: inp("threshold"), a: inp("a"), b: inp("b"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "scale" => Some(Op::Scale { v: inp("value"), by: inp("by"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "remap" | "curve" => {
                        let (i0, i1) = opt_range(&opt("in"), "in", range_in("value"))?;
                        let (o0, o1) = opt_range(&opt("out"), "out", dest_range())?;
                        let clamp = opt_bool(&opt("clamp"), "clamp")?;
                        let curve = if ty == "remap" {
                            Curve::Linear
                        } else {
                            match opt_choice(&opt("shape"), "shape", &["keys", "linear", "power", "smoothstep", "steps"])? {
                                "linear" => Curve::Linear,
                                "power" => {
                                    let e = opt_num(&opt("exponent"), "exponent")?;
                                    if e <= 0.0 {
                                        return Err(OptErr::Invalid("'exponent' must be above 0".into()));
                                    }
                                    Curve::Power(e)
                                }
                                "smoothstep" => Curve::Smooth,
                                "steps" => Curve::Steps(opt_num(&opt("count"), "count")?.floor().max(1.0)),
                                _ => Curve::Keys(opt_keys(&opt("keys"), "keys")?),
                            }
                        };
                        let r = Some((o0.min(o1), o0.max(o1)));
                        Some(Op::Shape { v: inp("value"), out: new_out(1, &mut width, r, &mut outs, &mut out_ranges), i0, i1, o0, o1, clamp, curve })
                    }
                    "quantise" => {
                        let step = match opt_choice(&opt("mode"), "mode", &["size", "scale"])? {
                            "size" => Step::Size(opt_num(&opt("size"), "size")?),
                            _ => {
                                let degrees = opt("degrees").as_array().map(|a| a.iter().filter_map(num).collect::<Vec<f32>>()).ok_or_else(|| OptErr::Invalid("'degrees' is not numbers".into()))?;
                                Step::Scale { root: opt_num(&opt("root"), "root")?, degrees }
                            }
                        };
                        Some(Op::Quantise { v: inp("value"), out: new_out(1, &mut width, range_in("value"), &mut outs, &mut out_ranges), step })
                    }
                    "modulate" => {
                        let op = ModOp::from_name(opt_choice(&opt("op"), "op", &["multiply", "add", "max", "min"])?).unwrap();
                        let amount = opt_num(&opt("amount"), "amount")?;
                        Some(Op::Modulate { base: inp("base"), m: inp("modulator"), out: new_out(1, &mut width, range_in("base"), &mut outs, &mut out_ranges), op, amount })
                    }
                    "gradient" => {
                        let stops = opt_stops(&opt("stops"))?;
                        Some(Op::Gradient { v: inp("value"), out: new_out(4, &mut width, Some((0.0, 1.0)), &mut outs, &mut out_ranges), stops })
                    }
                    "split" | "toFloat" | "toId" => {
                        // The components are the input's floats: no work, no place of their own.
                        let (base, r) = (inp("value"), range_in("value"));
                        for (oi, _) in ni.outputs.iter().enumerate() {
                            outs.push(base + oi);
                            out_ranges.push(r);
                        }
                        None
                    }
                    "combine" => {
                        let mut srcs = [0usize; 4];
                        for (q, (name, _, _)) in ni.inputs.iter().enumerate().take(4) {
                            srcs[q] = inp(name);
                        }
                        Some(Op::Gather { srcs, n: ni.inputs.len().min(4), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges) })
                    }
                    "length" => Some(Op::Length { v: inp("value"), out: new_out(1, &mut width, None, &mut outs, &mut out_ranges), w }),
                    "hsv" => Some(Op::Hsv { h: inp("h"), s: inp("s"), v: inp("v"), a: inp("a"), out: new_out(4, &mut width, Some((0.0, 1.0)), &mut outs, &mut out_ranges) }),
                    "latch" => {
                        let at_end = opt_choice(&opt("at"), "at", &["begin", "end"])? == "end";
                        Some(Op::Latch { v: inp("value"), out: new_out(w, &mut width, range_in("value"), &mut outs, &mut out_ranges), w, at_end, st: new_state(1 + w) })
                    }
                    "change" => {
                        let ratio = opt_choice(&opt("mode"), "mode", &["difference", "ratio"])? == "ratio";
                        Some(Op::Change { v: inp("value"), out: new_out(w, &mut width, None, &mut outs, &mut out_ranges), w, ratio, st: new_state(1 + w) })
                    }
                    "smooth" => {
                        let (rise, fall) = (opt_num(&opt("rise"), "rise")?, opt_num(&opt("fall"), "fall")?);
                        Some(Op::Smooth { v: inp("value"), out: new_out(w, &mut width, range_in("value"), &mut outs, &mut out_ranges), w, rise, fall, st: new_state(1 + w) })
                    }
                    "oneEuro" => {
                        let (min_cutoff, beta, d_cutoff) = (opt_num(&opt("minCutoff"), "minCutoff")?, opt_num(&opt("beta"), "beta")?, opt_num(&opt("dCutoff"), "dCutoff")?);
                        Some(Op::OneEuro { v: inp("value"), out: new_out(w, &mut width, range_in("value"), &mut outs, &mut out_ranges), w, min_cutoff, beta, d_cutoff, st: new_state(1 + 2 * w) })
                    }
                    "slew" => {
                        let (rise, fall) = (opt_num(&opt("rise"), "rise")?, opt_num(&opt("fall"), "fall")?);
                        Some(Op::Slew { v: inp("value"), out: new_out(1, &mut width, range_in("value"), &mut outs, &mut out_ranges), rise, fall, st: new_state(2) })
                    }
                    "speed" => {
                        let smooth = opt_num(&opt("smooth"), "smooth")?;
                        Some(Op::Speed { v: inp("value"), out: new_out(1, &mut width, None, &mut outs, &mut out_ranges), smooth, st: new_state(3) })
                    }
                    "envelope" | "trackedEnvelope" => {
                        let op = ModOp::from_name(opt_choice(&opt("op"), "op", &["multiply", "add", "max", "min"])?).unwrap();
                        let amount = opt_num(&opt("amount"), "amount")?;
                        let holds = opt_bool(&opt("holds"), "holds")?;
                        let tracked = ty == "trackedEnvelope";
                        let stages = |ok_hold: bool| -> Result<Stages, OptErr> {
                            Ok(Stages {
                                attack: opt_num(&opt("attack"), "attack")?,
                                attack_ease: opt_ease(&opt("attackEase"), "attackEase")?,
                                decay: opt_num(&opt("decay"), "decay")?,
                                decay_ease: opt_ease(&opt("decayEase"), "decayEase")?,
                                sustain: opt_num(&opt("sustain"), "sustain")?,
                                hold: if ok_hold { opt_num(&opt("hold"), "hold")? } else { 0.0 },
                                release: opt_num(&opt("release"), "release")?,
                                release_ease: opt_ease(&opt("releaseEase"), "releaseEase")?,
                            })
                        };
                        let rv = range_in("amplitude").map(|(a, b)| (a.min(0.0), b.max(0.0)));
                        let out_v = new_out(1, &mut width, rv, &mut outs, &mut out_ranges);
                        let out_w = new_out(1, &mut width, Some((0.0, 1.0)), &mut outs, &mut out_ranges);
                        if tracked {
                            Some(Op::Tracked {
                                amp: inp("amplitude"),
                                time: inp("time"),
                                rt: inp("releaseTime"),
                                m: inp("modulation"),
                                out_v,
                                out_w,
                                stages: stages(false)?,
                                track: opt_bool(&opt("track"), "track")?,
                                op,
                                amount,
                                holds,
                                st: new_state(6),
                            })
                        } else {
                            let shape = match opt_choice(&opt("mode"), "mode", &["stages", "keys"])? {
                                "keys" => EnvShape::Keys(opt_keys(&opt("keys"), "keys")?),
                                _ => EnvShape::Stages(stages(true)?),
                            };
                            Some(Op::Envelope { amp: inp("amplitude"), time: inp("time"), m: inp("modulation"), out_v, out_w, shape, op, amount, holds, st: new_state(3) })
                        }
                    }
                    other => return Err(OptErr::Invalid(format!("the engine does not work out '{other}'"))),
                })
            })();
            let built = match (problem, built) {
                (Some(p), _) | (None, Err(p)) => Err(p),
                (None, Ok(b)) => Ok(b),
            };
            match built {
                Ok(op) => {
                    let state_before = out.states.iter().map(|s| s.offset + s.len).max().unwrap_or(0);
                    if let Some(op) = op {
                        let st_len = state_width - state_before;
                        if st_len > 0 {
                            out.states.push(NodeState { id: id.clone(), key: format!("{}:{}", ty, ni.typed.clone().unwrap_or_default()), offset: state_before, len: st_len });
                        }
                        out.ops.push(op);
                    }
                    for (oi, o) in outs.iter().enumerate() {
                        at.insert((i, oi), (*o, out_ranges[oi]));
                    }
                    out.warnings.extend(assumed.into_iter().map(|text| GraphError { node: Some(id.clone()), port: None, code: "no-range", text }));
                    out.order.push(id);
                }
                Err(e) => {
                    // Nothing of the node is kept; its state and places are simply unused.
                    k.nodes[i].bad = true;
                    let OptErr::Invalid(t) = e;
                    k.err(Some(&id), None, "invalid", t);
                }
            }
        }

        // The Source's and the Stream's ports, then every output worked out, for the probe.
        for f in &from.fields {
            if let Some(&si) = sources.first() {
                out.ports.push(PortSlot { name: format!("{}.{}", k.nodes[si].json.id, f.name), offset: f.offset, width: f.width, ty: type_name(f.ty).into(), range: f.range });
            }
        }
        for i in 0..n {
            let ni = &k.nodes[i];
            if ni.def.map(|d| d.ty == "source").unwrap_or(true) {
                continue;
            }
            for (oi, (name, t, w, _)) in ni.outputs.iter().enumerate() {
                if let Some(&(o, r)) = at.get(&(i, oi)) {
                    out.ports.push(PortSlot { name: format!("{}.{name}", ni.json.id), offset: o, width: *w, ty: t.clone(), range: r });
                }
            }
        }

        // The Destination's fields.
        if let Some(d) = dest_node {
            let dj = k.nodes[d].json;
            for (fi, f) in to.fields.iter().enumerate() {
                let value = if let Some(&(src, o)) = k.wired[d].get(&f.name) {
                    if k.nodes[src].bad {
                        None
                    } else {
                        at.get(&(src, o)).map(|x| x.0)
                    }
                } else if let Some(j) = dj.inputs.get(&f.name) {
                    match values_of(j, f.width) {
                        Some(v) => {
                            let o = alloc(f.width, &mut width);
                            consts.push((o, v));
                            Some(o)
                        }
                        None => {
                            k.err(Some(&dj.id), Some(&f.name), "invalid", format!("the value of '{}' is not {} number(s)", f.name, f.width));
                            None
                        }
                    }
                } else {
                    None
                };
                if let Some(value) = value {
                    out.dest.push(DestField { index: fi, mode: f.mode, offset: f.offset, width: f.width, value });
                    out.writes.insert(fi);
                }
            }
        }

        // What is read, and whether the graph is one of time and one that holds.
        let worked: Vec<usize> = (0..n).filter(|&i| reaches[i] && !k.nodes[i].bad).collect();
        for &i in &worked {
            for &(f, o) in k.wired[i].values() {
                let Some(def) = k.nodes[f].def else { continue };
                if def.ty == "source" && !k.nodes[f].bad {
                    out.reads.insert(o);
                }
                if def.ty == "stream" && o > 0 {
                    out.time = true;
                }
            }
            if let Some(def) = k.nodes[i].def {
                if def.time.as_bool() == Some(true) {
                    out.time = true;
                }
                if def.holds && k.option(i, "holds").as_bool().unwrap_or(true) {
                    out.holds = true;
                }
            }
        }

        out.template = vec![0.0; width];
        for (o, v) in consts {
            out.template[o..o + v.len()].copy_from_slice(&v);
        }
        // A quaternion field of the source starts at its identity.
        for f in &from.fields {
            if f.ty == field_type::QUATERNION {
                out.template[f.offset + 3] = 1.0;
            }
        }
        out.state_width = state_width;
        out.errors = k.errors;
        out
    }

    /// The place of a port in the values row (`node.port`).
    pub fn port(&self, name: &str) -> Option<&PortSlot> {
        self.ports.iter().find(|p| p.name == name)
    }

    /// Copies the state of the nodes this graph shares with an earlier one (same id, type and
    /// type option) from that graph's state row (Graphs.md §6.5); the others start anew.
    pub fn carry_state(&self, old: &CompiledGraph, old_state: &[f32], new_state: &mut [f32]) {
        new_state.iter_mut().for_each(|x| *x = 0.0);
        for s in &self.states {
            if let Some(o) = old.states.iter().find(|o| o.id == s.id && o.key == s.key && o.len == s.len) {
                new_state[s.offset..s.offset + s.len].copy_from_slice(&old_state[o.offset..o.offset + o.len]);
            }
        }
    }

    /// One evaluation of one stream (Graphs.md §6). The caller has written the source's fields
    /// at the start of `row`. Returns whether a node holds the stream (§6.4).
    pub fn evaluate(&self, row: &mut [f32], state: &mut [f32], x: &Ctx) -> bool {
        let s = self.stream_at;
        row[s] = if x.ended { 0.0 } else { 1.0 };
        row[s + 1] = x.age;
        row[s + 2] = x.since_end;
        let mut holding = false;
        for op in &self.ops {
            match op {
                Op::Bin { k, a, b, out, w } => {
                    for q in 0..*w {
                        let (u, v) = (row[a + q], row[b + q]);
                        row[out + q] = match k {
                            Bin::Add => u + v,
                            Bin::Sub => u - v,
                            Bin::Mul => u * v,
                            Bin::Div => {
                                if v == 0.0 {
                                    0.0
                                } else {
                                    u / v
                                }
                            }
                            Bin::Min => u.min(v),
                            Bin::Max => u.max(v),
                        };
                    }
                }
                Op::Negate { v, out, w } => (0..*w).for_each(|q| row[out + q] = -row[v + q]),
                Op::Abs { v, out, w } => (0..*w).for_each(|q| row[out + q] = row[v + q].abs()),
                Op::Power { v, e, out } => {
                    let (b, e) = (row[*v], row[*e]);
                    row[*out] = if b > 0.0 {
                        b.powf(e)
                    } else if b == 0.0 && e == 0.0 {
                        1.0
                    } else {
                        0.0
                    };
                }
                Op::Clamp { v, lo, hi, out } => row[*out] = row[*v].max(row[*lo]).min(row[*hi]),
                Op::Mix { a, b, t, out, w } => {
                    let t = row[*t];
                    (0..*w).for_each(|q| row[out + q] = row[a + q] + (row[b + q] - row[a + q]) * t);
                }
                Op::Select { v, th, a, b, out, w } => {
                    let pick = if row[*v] >= row[*th] { *a } else { *b };
                    (0..*w).for_each(|q| row[out + q] = row[pick + q]);
                }
                Op::Scale { v, by, out, w } => {
                    let k = row[*by];
                    (0..*w).for_each(|q| row[out + q] = row[v + q] * k);
                }
                Op::Shape { v, out, i0, i1, o0, o1, clamp, curve } => {
                    let span = i1 - i0;
                    let mut t = if span == 0.0 { 0.0 } else { (row[*v] - i0) / span };
                    if *clamp {
                        t = t.clamp(0.0, 1.0);
                    }
                    row[*out] = o0 + curve.apply(t) * (o1 - o0);
                }
                Op::Quantise { v, out, step } => row[*out] = step.apply(row[*v]),
                Op::Modulate { base, m, out, op, amount } => row[*out] = op.apply(row[*base], *amount, row[*m]),
                Op::Gradient { v, out, stops } => {
                    let t = row[*v];
                    let n = stops.len();
                    let c: [f32; 4] = if t <= stops[0][0] {
                        [stops[0][1], stops[0][2], stops[0][3], stops[0][4]]
                    } else if t >= stops[n - 1][0] {
                        [stops[n - 1][1], stops[n - 1][2], stops[n - 1][3], stops[n - 1][4]]
                    } else {
                        let mut r = [0.0; 4];
                        for i in 0..n - 1 {
                            let (a, b) = (&stops[i], &stops[i + 1]);
                            if t < b[0] {
                                let u = if b[0] > a[0] { (t - a[0]) / (b[0] - a[0]) } else { 1.0 };
                                for q in 0..4 {
                                    r[q] = a[q + 1] + (b[q + 1] - a[q + 1]) * u;
                                }
                                break;
                            }
                        }
                        r
                    };
                    row[*out..*out + 4].copy_from_slice(&c);
                }
                Op::Gather { srcs, n, out } => {
                    for q in 0..*n {
                        row[out + q] = row[srcs[q]];
                    }
                }
                Op::Length { v, out, w } => row[*out] = (0..*w).map(|q| row[v + q] * row[v + q]).sum::<f32>().sqrt(),
                Op::Hsv { h, s, v, a, out } => {
                    let h = row[*h] - row[*h].floor();
                    let (s, v, a) = (row[*s].clamp(0.0, 1.0), row[*v].clamp(0.0, 1.0), row[*a]);
                    let h6 = h * 6.0;
                    let f = h6 - h6.floor();
                    let i = (h6.floor() as i32).rem_euclid(6);
                    let (p, q, u) = (v * (1.0 - s), v * (1.0 - f * s), v * (1.0 - (1.0 - f) * s));
                    let (r, g, b) = match i {
                        0 => (v, u, p),
                        1 => (q, v, p),
                        2 => (p, v, u),
                        3 => (p, q, v),
                        4 => (u, p, v),
                        _ => (v, p, q),
                    };
                    row[*out..*out + 4].copy_from_slice(&[r, g, b, a]);
                }
                Op::Latch { v, out, w, at_end, st } => {
                    // At the begin: taken at the first evaluation. At the end: passed through
                    // while the source lives, taken at the first evaluation after its end.
                    if *at_end && !x.ended {
                        (0..*w).for_each(|q| row[out + q] = row[v + q]);
                        continue;
                    }
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        (0..*w).for_each(|q| state[st + 1 + q] = row[v + q]);
                    }
                    (0..*w).for_each(|q| row[out + q] = state[st + 1 + q]);
                }
                Op::Change { v, out, w, ratio, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        for q in 0..*w {
                            state[st + 1 + q] = row[v + q];
                        }
                    }
                    for q in 0..*w {
                        let (now, first) = (row[v + q], state[st + 1 + q]);
                        row[out + q] = if *ratio {
                            if first == 0.0 {
                                0.0
                            } else {
                                now / first
                            }
                        } else {
                            now - first
                        };
                    }
                }
                Op::Smooth { v, out, w, rise, fall, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        for q in 0..*w {
                            state[st + 1 + q] = row[v + q];
                        }
                    } else if x.dt > 0.0 {
                        for q in 0..*w {
                            let (target, y) = (row[v + q], state[st + 1 + q]);
                            let tau = if target > y { *rise } else { *fall };
                            let k = if tau <= 0.0 { 1.0 } else { 1.0 - (-x.dt / tau).exp() };
                            state[st + 1 + q] = y + (target - y) * k;
                        }
                    }
                    for q in 0..*w {
                        row[out + q] = state[st + 1 + q];
                    }
                }
                Op::OneEuro { v, out, w, min_cutoff, beta, d_cutoff, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        for q in 0..*w {
                            state[st + 1 + q] = row[v + q];
                            state[st + 1 + w + q] = 0.0;
                        }
                    } else if x.dt > 0.0 {
                        let alpha = |c: f32| 1.0 / (1.0 + 1.0 / (2.0 * std::f32::consts::PI * c * x.dt));
                        for q in 0..*w {
                            let (val, y, d) = (row[v + q], state[st + 1 + q], state[st + 1 + w + q]);
                            let d = d + alpha(*d_cutoff) * ((val - y) / x.dt - d);
                            let c = min_cutoff + beta * d.abs();
                            state[st + 1 + w + q] = d;
                            state[st + 1 + q] = y + alpha(c) * (val - y);
                        }
                    }
                    for q in 0..*w {
                        row[out + q] = state[st + 1 + q];
                    }
                }
                Op::Slew { v, out, rise, fall, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        state[st + 1] = row[*v];
                    } else if x.dt > 0.0 {
                        let d = row[*v] - state[st + 1];
                        let up = if *rise > 0.0 { rise * x.dt } else { f32::INFINITY };
                        let down = if *fall > 0.0 { fall * x.dt } else { f32::INFINITY };
                        state[st + 1] += d.clamp(-down, up);
                    }
                    row[*out] = state[st + 1];
                }
                Op::Speed { v, out, smooth, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        state[st + 1] = 0.0;
                        state[st + 2] = row[*v];
                    } else if x.dt > 0.0 {
                        let s = (row[*v] - state[st + 2]) / x.dt;
                        state[st + 2] = row[*v];
                        let k = if *smooth <= 0.0 { 1.0 } else { 1.0 - (-x.dt / smooth).exp() };
                        state[st + 1] += (s - state[st + 1]) * k;
                    }
                    row[*out] = state[st + 1];
                }
                Op::Envelope { amp, time, m, out_v, out_w, shape, op, amount, holds, st } => {
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        state[st + 1] = row[*amp];
                        state[st + 2] = if row[*time] > 0.0 { row[*time] } else { 1.0 };
                    }
                    let (a, t) = (state[st + 1], state[st + 2]);
                    let (wgt, done) = match shape {
                        EnvShape::Stages(s) => s.pulse(x.age, t),
                        EnvShape::Keys(k) => {
                            let u = x.age / t;
                            let last = k[k.len() - 1].t;
                            (keys_at(k, u), u >= last)
                        }
                    };
                    row[*out_w] = wgt;
                    row[*out_v] = op.apply(wgt * a, *amount, row[*m]);
                    if *holds && !done {
                        holding = true;
                    }
                }
                Op::Tracked { amp, time, rt, m, out_v, out_w, stages, track, op, amount, holds, st } => {
                    // State: begun, amplitude, time, released, level reached, release time.
                    if state[*st] == 0.0 {
                        state[*st] = 1.0;
                        state[st + 1] = row[*amp];
                        state[st + 2] = row[*time];
                    }
                    if *track && !x.ended {
                        state[st + 1] = row[*amp];
                    }
                    if x.ended && state[st + 3] == 0.0 {
                        state[st + 3] = 1.0;
                        if *track {
                            state[st + 1] = row[*amp];
                        }
                        state[st + 4] = stages.ads(x.end_age, state[st + 2]);
                        state[st + 5] = stage(stages.release * row[*rt]);
                    }
                    let (wgt, done) = if !x.ended {
                        (stages.ads(x.age, state[st + 2]), false)
                    } else {
                        let (l, r) = (state[st + 4], state[st + 5]);
                        if x.since_end >= r {
                            (0.0, true)
                        } else {
                            (l * (1.0 - stages.release_ease.at(x.since_end / r)), false)
                        }
                    };
                    row[*out_w] = wgt;
                    row[*out_v] = op.apply(wgt * state[st + 1], *amount, row[*m]);
                    if *holds && !done {
                        holding = true;
                    }
                }
            }
        }
        holding
    }
}

