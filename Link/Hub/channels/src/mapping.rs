//! Mappings (Channels.md §5): assignments read from JSON, compiled against a source and a
//! destination schema, and worked out on rows of floats.

use crate::schema::{component_index, Schema};
use link_protocol::channel::field_mode;
use serde::{Deserialize, Serialize};
use serde_json::Value as J;

/// A set of field indices (a schema has at most 255 fields).
#[derive(Copy, Clone, Debug, Default, PartialEq, Eq)]
pub struct FieldSet(pub [u64; 4]);

impl FieldSet {
    pub fn insert(&mut self, i: usize) {
        if i < 256 {
            self.0[i / 64] |= 1 << (i % 64);
        }
    }
    pub fn contains(&self, i: usize) -> bool {
        i < 256 && self.0[i / 64] & (1 << (i % 64)) != 0
    }
    pub fn intersects(&self, o: &FieldSet) -> bool {
        (0..4).any(|k| self.0[k] & o.0[k] != 0)
    }
    pub fn union(&mut self, o: &FieldSet) {
        for k in 0..4 {
            self.0[k] |= o.0[k];
        }
    }
    pub fn is_empty(&self) -> bool {
        self.0 == [0; 4]
    }
    pub fn all(n: usize) -> FieldSet {
        let mut s = FieldSet::default();
        for i in 0..n {
            s.insert(i);
        }
        s
    }
    pub fn iter(&self) -> impl Iterator<Item = usize> + '_ {
        (0..256).filter(|i| self.contains(*i))
    }
}

/// The JSON form of a mapping. Assignments are kept as JSON, so that one of a kind this reader
/// does not know is written back as it was read.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
pub struct MappingJson {
    #[serde(default)]
    pub assignments: Vec<J>,
}

/// Why an assignment does not work (Channels.md §7).
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct AssignmentError {
    /// The assignment's `to`, as written.
    pub to: String,
    /// `unknown-kind`, `incompatible` or `invalid`.
    pub code: &'static str,
    pub text: String,
}

#[derive(Clone, Debug, PartialEq)]
pub enum Source {
    /// A field's float: its offset in the row.
    Float(usize),
    Age,
}

#[derive(Clone, Debug, PartialEq)]
pub enum Curve {
    Linear,
    Power(f32),
    Smooth,
    Steps(f32),
    Points(Vec<(f32, f32)>),
    /// Keys of a graph's curve (Graphs.md §8.1).
    Keys(Vec<Key>),
}

/// How a key of a curve joins the next (Graphs.md §8.1).
#[derive(Copy, Clone, Debug, PartialEq)]
pub enum Interp {
    Linear,
    Step,
    Smooth,
}

/// One key of a curve of keys (Graphs.md §8.1).
#[derive(Copy, Clone, Debug, PartialEq)]
pub struct Key {
    pub t: f32,
    pub v: f32,
    pub slope_in: f32,
    pub slope_out: f32,
    pub to: Interp,
}

/// `keys(t)` (Graphs.md §8.1); the keys are one or more, in rising `t`.
pub fn keys_at(k: &[Key], t: f32) -> f32 {
    let n = k.len();
    if n == 0 {
        return 0.0;
    }
    if t <= k[0].t {
        return k[0].v;
    }
    if t >= k[n - 1].t {
        return k[n - 1].v;
    }
    for i in 0..n - 1 {
        let (a, b) = (&k[i], &k[i + 1]);
        if t < b.t {
            let h = b.t - a.t;
            let u = (t - a.t) / h;
            return match a.to {
                Interp::Linear => a.v + u * (b.v - a.v),
                Interp::Step => a.v,
                Interp::Smooth => {
                    let (u2, u3) = (u * u, u * u * u);
                    (2.0 * u3 - 3.0 * u2 + 1.0) * a.v + (u3 - 2.0 * u2 + u) * h * a.slope_out + (-2.0 * u3 + 3.0 * u2) * b.v + (u3 - u2) * h * b.slope_in
                }
            };
        }
    }
    k[n - 1].v
}

impl Curve {
    pub fn apply(&self, t: f32) -> f32 {
        match self {
            Curve::Linear => t,
            Curve::Power(e) => t.max(0.0).powf(*e),
            Curve::Smooth => t * t * (3.0 - 2.0 * t),
            Curve::Steps(n) => {
                if t >= 1.0 {
                    1.0
                } else {
                    (t * n).floor() / n
                }
            }
            Curve::Points(p) => {
                if t <= p[0].0 {
                    return p[0].1;
                }
                for w in p.windows(2) {
                    let ((x0, y0), (x1, y1)) = (w[0], w[1]);
                    if t <= x1 {
                        return if x1 > x0 { y0 + (t - x0) / (x1 - x0) * (y1 - y0) } else { y1 };
                    }
                }
                p[p.len() - 1].1
            }
            Curve::Keys(k) => keys_at(k, t),
        }
    }
}

#[derive(Clone, Debug, PartialEq)]
pub struct Shape {
    pub from: Source,
    pub from_index: Option<usize>,
    pub in_: (f32, f32),
    pub out: (f32, f32),
    pub clamp: bool,
    pub curve: Curve,
}

impl Shape {
    fn eval(&self, row: &[f32], age: f32) -> f32 {
        let v = match self.from {
            Source::Float(o) => row[o],
            Source::Age => age,
        };
        let span = self.in_.1 - self.in_.0;
        let mut t = if span == 0.0 { 0.0 } else { (v - self.in_.0) / span };
        if self.clamp {
            t = t.clamp(0.0, 1.0);
        }
        let t = self.curve.apply(t);
        self.out.0 + t * (self.out.1 - self.out.0)
    }
}

#[derive(Copy, Clone, Debug, PartialEq)]
pub enum Op {
    Multiply,
    Add,
    Max,
    Min,
}

#[derive(Clone, Debug, PartialEq)]
pub enum Kind {
    Constant(Vec<f32>),
    /// Copy floats from these offsets of the source row.
    Copy(Vec<usize>),
    Shape(Shape),
    Modulation { base: Shape, modulators: Vec<(Shape, f32, Op)>, clamp: bool },
}

#[derive(Clone, Debug, PartialEq)]
pub enum Step {
    None,
    Size(f32),
    Scale { root: f32, degrees: Vec<f32> },
}

impl Op {
    /// A modulator applied to a result (Channels.md §5, Graphs.md §7.3).
    pub fn apply(self, r: f32, amount: f32, m: f32) -> f32 {
        match self {
            Op::Multiply => r * (1.0 - amount + amount * m),
            Op::Add => r + amount * m,
            Op::Max => r.max(amount * m),
            Op::Min => r.min(amount * m),
        }
    }

    pub fn from_name(s: &str) -> Option<Op> {
        Some(match s {
            "multiply" => Op::Multiply,
            "add" => Op::Add,
            "max" => Op::Max,
            "min" => Op::Min,
            _ => return None,
        })
    }

    pub fn name(self) -> &'static str {
        match self {
            Op::Multiply => "multiply",
            Op::Add => "add",
            Op::Max => "max",
            Op::Min => "min",
        }
    }
}

impl Step {
    pub fn apply(&self, v: f32) -> f32 {
        match self {
            Step::None => v,
            Step::Size(s) => {
                if *s > 0.0 {
                    (v / s).round() * s
                } else {
                    v
                }
            }
            Step::Scale { root, degrees } => {
                if degrees.is_empty() {
                    return v;
                }
                let rel = v - root;
                let octave = (rel / 12.0).floor();
                let mut best = f32::MAX;
                let mut best_d = f32::MAX;
                for o in [octave - 1.0, octave, octave + 1.0] {
                    for d in degrees {
                        let c = root + o * 12.0 + d;
                        let dist = (c - v).abs();
                        if dist < best_d - 1e-6 || ((dist - best_d).abs() <= 1e-6 && c < best) {
                            best = c;
                            best_d = dist;
                        }
                    }
                }
                best
            }
        }
    }
}

/// One assignment, compiled against two schemas.
#[derive(Clone, Debug, PartialEq)]
pub struct Compiled {
    /// The destination field's index.
    pub to: usize,
    /// The floats of the destination row it writes.
    pub offset: usize,
    pub width: usize,
    pub kind: Kind,
    pub step: Step,
    pub at_begin_only: bool,
    pub mode: u8,
    /// The source fields it reads.
    pub reads: FieldSet,
    pub reads_age: bool,
}

impl Compiled {
    /// Works the assignment out into the destination row.
    pub fn eval(&self, src: &[f32], age: f32, dst: &mut [f32]) {
        let out = &mut dst[self.offset..self.offset + self.width];
        match &self.kind {
            Kind::Constant(v) => {
                for (i, o) in out.iter_mut().enumerate() {
                    *o = self.step.apply(v[i.min(v.len() - 1)]);
                }
            }
            Kind::Copy(offsets) => {
                for (i, o) in out.iter_mut().enumerate() {
                    *o = self.step.apply(src[offsets[i.min(offsets.len() - 1)]]);
                }
            }
            Kind::Shape(s) => {
                let v = self.step.apply(s.eval(src, age));
                out.iter_mut().for_each(|o| *o = v);
            }
            Kind::Modulation { base, modulators, clamp } => {
                let mut r = base.eval(src, age);
                for (m, amount, op) in modulators {
                    let v = m.eval(src, age);
                    r = match op {
                        Op::Multiply => r * (1.0 - amount + amount * v),
                        Op::Add => r + amount * v,
                        Op::Max => r.max(amount * v),
                        Op::Min => r.min(amount * v),
                    };
                }
                r = self.step.apply(r);
                if *clamp {
                    let (lo, hi) = if base.out.0 <= base.out.1 { (base.out.0, base.out.1) } else { (base.out.1, base.out.0) };
                    r = r.clamp(lo, hi);
                }
                out.iter_mut().for_each(|o| *o = r);
            }
        }
    }
}

/// A mapping compiled against a source and a destination schema.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct CompiledMapping {
    pub assignments: Vec<Compiled>,
    pub errors: Vec<AssignmentError>,
    /// The source fields any assignment reads: what the route demands.
    pub reads: FieldSet,
    /// Destination fields written, by mode.
    pub writes: FieldSet,
}

fn num(j: &J) -> Option<f32> {
    j.as_f64().map(|v| v as f32)
}

fn pair(j: &J) -> Option<(f32, f32)> {
    let a = j.as_array()?;
    if a.len() != 2 {
        return None;
    }
    Some((num(&a[0])?, num(&a[1])?))
}

enum Problem {
    Unknown(String),
    Incompatible(String),
    Invalid(String),
}

/// A source name: a field, a component of one, or `age`. Gives the offset of the float read
/// and the field's index.
fn source(s: &str, from: &Schema) -> Result<(Source, Option<usize>), Problem> {
    if s == "age" && from.index("age").is_none() {
        return Ok((Source::Age, None));
    }
    let (name, comp) = match s.split_once('.') {
        Some((n, c)) => (n, Some(c)),
        None => (s, None),
    };
    let i = from.index(name).ok_or_else(|| Problem::Incompatible(format!("the source has no field '{name}'")))?;
    let f = &from.fields[i];
    let c = match comp {
        None => 0,
        Some(c) => component_index(c).filter(|k| *k < f.width).ok_or_else(|| Problem::Incompatible(format!("'{name}' has no component '{c}'")))?,
    };
    Ok((Source::Float(f.offset + c), Some(i)))
}

fn curve(j: Option<&J>) -> Result<Curve, Problem> {
    let Some(j) = j else { return Ok(Curve::Linear) };
    let t = j.get("type").and_then(|t| t.as_str()).unwrap_or("linear");
    Ok(match t {
        "linear" => Curve::Linear,
        "power" => {
            let e = j.get("exponent").and_then(num).ok_or_else(|| Problem::Invalid("a power curve needs an exponent".into()))?;
            if e <= 0.0 {
                return Err(Problem::Invalid("a power curve's exponent must be above 0".into()));
            }
            Curve::Power(e)
        }
        "smoothstep" => Curve::Smooth,
        "steps" => {
            let n = j.get("count").and_then(num).unwrap_or(4.0).max(1.0).floor();
            Curve::Steps(n)
        }
        "points" => {
            let pts: Option<Vec<(f32, f32)>> = j.get("points").and_then(|p| p.as_array()).map(|a| a.iter().filter_map(pair).collect());
            let pts = pts.ok_or_else(|| Problem::Invalid("a points curve needs points".into()))?;
            if pts.len() < 2 || pts.len() > 8 || pts.windows(2).any(|w| w[1].0 < w[0].0) {
                return Err(Problem::Invalid("a points curve needs two to eight points, x rising".into()));
            }
            Curve::Points(pts)
        }
        other => return Err(Problem::Unknown(format!("curve '{other}'"))),
    })
}

fn shape(j: &J, from: &Schema, with_curve: bool) -> Result<Shape, Problem> {
    let f = j.get("from").and_then(|f| f.as_str()).ok_or_else(|| Problem::Invalid("no 'from'".into()))?;
    let (src, idx) = source(f, from)?;
    let in_ = j.get("in").and_then(pair).ok_or_else(|| Problem::Invalid("'in' must be two numbers".into()))?;
    let out = j.get("out").and_then(pair).ok_or_else(|| Problem::Invalid("'out' must be two numbers".into()))?;
    let clamp = j.get("clamp").and_then(|c| c.as_bool()).unwrap_or(true);
    let curve = if with_curve || j.get("curve").is_some() { curve(j.get("curve"))? } else { Curve::Linear };
    Ok(Shape { from: src, from_index: idx, in_, out, clamp, curve })
}

fn step(j: Option<&J>) -> Result<Step, Problem> {
    let Some(j) = j else { return Ok(Step::None) };
    if j.is_null() {
        return Ok(Step::None);
    }
    if let Some(s) = j.get("size").and_then(num) {
        return Ok(Step::Size(s));
    }
    if let Some(sc) = j.get("scale") {
        let root = sc.get("root").and_then(num).unwrap_or(0.0);
        let degrees = sc.get("degrees").and_then(|d| d.as_array()).map(|a| a.iter().filter_map(num).collect()).unwrap_or_default();
        return Ok(Step::Scale { root, degrees });
    }
    Err(Problem::Invalid("a step is a size or a scale".into()))
}

fn compile_one(j: &J, from: &Schema, to: &Schema) -> Result<Compiled, Problem> {
    let to_name = j.get("to").and_then(|t| t.as_str()).ok_or_else(|| Problem::Invalid("no 'to'".into()))?;
    let (fname, comp) = match to_name.split_once('.') {
        Some((n, c)) => (n, Some(c)),
        None => (to_name, None),
    };
    let ti = to.index(fname).ok_or_else(|| Problem::Incompatible(format!("the destination has no field '{fname}'")))?;
    let tf = &to.fields[ti];
    let (offset, width) = match comp {
        None => (tf.offset, tf.width),
        Some(c) => {
            let k = component_index(c).filter(|k| *k < tf.width).ok_or_else(|| Problem::Incompatible(format!("'{fname}' has no component '{c}'")))?;
            (tf.offset + k, 1)
        }
    };
    let kind_name = j.get("kind").and_then(|k| k.as_str()).unwrap_or("");
    let mut reads = FieldSet::default();
    let mut reads_age = false;
    let mut note = |s: &Shape| {
        if let Some(i) = s.from_index {
            reads.insert(i);
        }
        if s.from == Source::Age {
            reads_age = true;
        }
    };
    let kind = match kind_name {
        "constant" => {
            let v = j.get("value").ok_or_else(|| Problem::Invalid("a constant needs a value".into()))?;
            let vals: Vec<f32> = match v.as_array() {
                Some(a) => a.iter().filter_map(num).collect(),
                None => vec![num(v).ok_or_else(|| Problem::Invalid("a constant's value is a number or numbers".into()))?],
            };
            if vals.is_empty() {
                return Err(Problem::Invalid("a constant needs a value".into()));
            }
            Kind::Constant(vals)
        }
        "copy" => {
            let f = j.get("from").and_then(|f| f.as_str()).ok_or_else(|| Problem::Invalid("no 'from'".into()))?;
            if f == "age" && from.index("age").is_none() {
                return Err(Problem::Invalid("copy from age: use a remap".into()));
            }
            let (name, c) = match f.split_once('.') {
                Some((n, c)) => (n, Some(c)),
                None => (f, None),
            };
            let si = from.index(name).ok_or_else(|| Problem::Incompatible(format!("the source has no field '{name}'")))?;
            let sf = &from.fields[si];
            reads.insert(si);
            let offsets: Vec<usize> = match c {
                Some(c) => vec![sf.offset + component_index(c).filter(|k| *k < sf.width).ok_or_else(|| Problem::Incompatible(format!("'{name}' has no component '{c}'")))?],
                None => {
                    if sf.width != width && sf.width != 1 {
                        return Err(Problem::Incompatible(format!("'{name}' has {} floats and '{to_name}' {}", sf.width, width)));
                    }
                    (0..sf.width).map(|k| sf.offset + k).collect()
                }
            };
            Kind::Copy(offsets)
        }
        "remap" | "curve" => {
            let s = shape(j, from, kind_name == "curve")?;
            note(&s);
            Kind::Shape(s)
        }
        "modulation" => {
            let base = shape(j.get("base").ok_or_else(|| Problem::Invalid("a modulation needs a base".into()))?, from, false)?;
            note(&base);
            let mut modulators = Vec::new();
            for m in j.get("modulators").and_then(|m| m.as_array()).map(|a| a.as_slice()).unwrap_or(&[]).iter().take(3) {
                let s = shape(m, from, false)?;
                note(&s);
                let amount = m.get("amount").and_then(num).unwrap_or(1.0);
                let op = match m.get("op").and_then(|o| o.as_str()).unwrap_or("multiply") {
                    "multiply" => Op::Multiply,
                    "add" => Op::Add,
                    "max" => Op::Max,
                    "min" => Op::Min,
                    other => return Err(Problem::Unknown(format!("op '{other}'"))),
                };
                modulators.push((s, amount, op));
            }
            let clamp = j.get("clamp").and_then(|c| c.as_bool()).unwrap_or(true);
            Kind::Modulation { base, modulators, clamp }
        }
        other => return Err(Problem::Unknown(format!("kind '{other}'"))),
    };
    let step = step(j.get("step"))?;
    let at_begin_only = j.get("when").and_then(|w| w.as_str()) == Some("begin");
    Ok(Compiled { to: ti, offset, width, kind, step, at_begin_only, mode: tf.mode, reads, reads_age })
}

impl CompiledMapping {
    /// Compiles a mapping: each assignment that fits, the default copies of the fields it does
    /// not assign, and an error for each assignment that does not fit.
    pub fn compile(m: &MappingJson, from: &Schema, to: &Schema) -> CompiledMapping {
        let mut out = CompiledMapping::default();
        let mut assigned = FieldSet::default();
        for j in &m.assignments {
            let to_name = j.get("to").and_then(|t| t.as_str()).unwrap_or("").to_string();
            // A field named by an assignment, even one that fails, is not copied by default.
            if let Some(i) = to.index(to_name.split('.').next().unwrap_or("")) {
                assigned.insert(i);
            }
            match compile_one(j, from, to) {
                Ok(c) => {
                    out.reads.union(&c.reads);
                    out.writes.insert(c.to);
                    out.assignments.push(c);
                }
                Err(Problem::Unknown(t)) => out.errors.push(AssignmentError { to: to_name, code: "unknown-kind", text: format!("unknown {t}") }),
                Err(Problem::Incompatible(t)) => out.errors.push(AssignmentError { to: to_name, code: "incompatible", text: t }),
                Err(Problem::Invalid(t)) => out.errors.push(AssignmentError { to: to_name, code: "invalid", text: t }),
            }
        }
        for (ti, tf) in to.fields.iter().enumerate() {
            if assigned.contains(ti) {
                continue;
            }
            if let Some((si, sf)) = from.fields.iter().enumerate().find(|(_, f)| f.name == tf.name && f.ty == tf.ty) {
                let mut reads = FieldSet::default();
                reads.insert(si);
                out.reads.insert(si);
                out.writes.insert(ti);
                out.assignments.push(Compiled {
                    to: ti,
                    offset: tf.offset,
                    width: tf.width,
                    kind: Kind::Copy((0..sf.width).map(|k| sf.offset + k).collect()),
                    step: Step::None,
                    at_begin_only: false,
                    mode: tf.mode,
                    reads,
                    reads_age: false,
                });
            }
        }
        out
    }

    /// True when an assignment of this mode is worked out at a begin.
    pub fn at_begin(mode: u8) -> bool {
        mode != field_mode::FINAL
    }
}
