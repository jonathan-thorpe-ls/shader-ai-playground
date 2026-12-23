//! Mappings of the earlier form turned into graphs (Graphs.md §9), value for value: each
//! assignment, compiled against two schemas as Phase 3 compiled it, becomes nodes and wires.
//! An assignment that cannot be compiled is an error of the route with Phase 3's code, and its
//! field is not written.

use crate::graph::{GraphJson, NodeJson, WireJson};
use crate::mapping::{AssignmentError, Compiled, CompiledMapping, Curve, Interp, Kind, MappingJson, Shape, Source, Step};
use crate::schema::Schema;
use link_protocol::channel::field_type;
use serde_json::{json, Map, Value as J};
use std::collections::HashMap;

/// What drives one float of a destination field.
#[derive(Clone, Debug)]
enum Comp {
    None,
    Const(f32),
    /// A float output port, and whether it is latched at the begin.
    Port(String, bool),
}

#[derive(Clone, Debug)]
enum Driver {
    /// A port of the field's own type, wired as it is.
    Whole(String, bool),
    Comps(Vec<Comp>),
}

struct Builder<'a> {
    from: &'a Schema,

    nodes: Vec<NodeJson>,
    wires: Vec<WireJson>,
    next: usize,
    splits: HashMap<usize, String>,
    floats: HashMap<usize, String>,
}

fn letters(ty: u8) -> [&'static str; 4] {
    if ty == field_type::COLOUR {
        ["r", "g", "b", "a"]
    } else {
        ["x", "y", "z", "w"]
    }
}

fn type_word(ty: u8) -> &'static str {
    field_type::name(ty)
}

impl<'a> Builder<'a> {
    fn node(&mut self, ty: &str, options: J, inputs: J) -> String {
        self.next += 1;
        let id = format!("n{}", self.next);
        let mut n = NodeJson::new(&id, ty, [0.0, 0.0]);
        if let J::Object(m) = options {
            n.options = m;
        }
        if let J::Object(m) = inputs {
            n.inputs = m;
        }
        self.nodes.push(n);
        id
    }

    fn wire(&mut self, from: &str, to: &str) {
        self.wires.push(WireJson::new(from, to));
    }

    /// A float port giving the source's float at this offset of its row.
    fn source_float(&mut self, offset: usize) -> String {
        let (fi, f) = self.from.fields.iter().enumerate().find(|(_, f)| offset >= f.offset && offset < f.offset + f.width).expect("an offset of the source");
        let k = offset - f.offset;
        if f.width == 1 {
            if f.ty == field_type::ID {
                if let Some(p) = self.floats.get(&fi) {
                    return p.clone();
                }
                let id = self.node("toFloat", J::Null, J::Null);
                self.wire(&format!("source.{}", f.name), &format!("{id}.value"));
                let p = format!("{id}.value");
                self.floats.insert(fi, p.clone());
                return p;
            }
            return format!("source.{}", f.name);
        }
        let split = match self.splits.get(&fi) {
            Some(s) => s.clone(),
            None => {
                let id = self.node("split", json!({ "type": type_word(f.ty) }), J::Null);
                self.wire(&format!("source.{}", f.name), &format!("{id}.value"));
                self.splits.insert(fi, id.clone());
                id
            }
        };
        format!("{split}.{}", letters(f.ty)[k])
    }

    fn shape(&mut self, s: &Shape) -> String {
        let input = match s.from {
            Source::Age => "stream.age".to_string(),
            Source::Float(o) => self.source_float(o),
        };
        let mut options = json!({ "in": [s.in_.0, s.in_.1], "out": [s.out.0, s.out.1], "clamp": s.clamp });
        let ty = match &s.curve {
            Curve::Linear => "remap",
            Curve::Power(e) => {
                options["shape"] = json!("power");
                options["exponent"] = json!(e);
                "curve"
            }
            Curve::Smooth => {
                options["shape"] = json!("smoothstep");
                "curve"
            }
            Curve::Steps(n) => {
                options["shape"] = json!("steps");
                options["count"] = json!(n);
                "curve"
            }
            Curve::Points(p) => {
                options["shape"] = json!("keys");
                options["keys"] = J::Array(p.iter().map(|(x, y)| json!({ "t": x, "v": y, "to": "linear" })).collect());
                "curve"
            }
            Curve::Keys(k) => {
                options["shape"] = json!("keys");
                options["keys"] = J::Array(
                    k.iter()
                        .map(|k| json!({ "t": k.t, "v": k.v, "in": k.slope_in, "out": k.slope_out, "to": match k.to { Interp::Linear => "linear", Interp::Step => "step", Interp::Smooth => "smooth" } }))
                        .collect(),
                );
                "curve"
            }
        };
        let id = self.node(ty, options, J::Null);
        self.wire(&input, &format!("{id}.value"));
        format!("{id}.value")
    }

    fn step(&mut self, port: String, step: &Step) -> String {
        let options = match step {
            Step::None => return port,
            Step::Size(s) => json!({ "mode": "size", "size": s }),
            Step::Scale { root, degrees } => json!({ "mode": "scale", "root": root, "degrees": degrees }),
        };
        let id = self.node("quantise", options, J::Null);
        self.wire(&port, &format!("{id}.value"));
        format!("{id}.value")
    }

    /// The float an assignment of a shape or a modulation gives, step and clamp included.
    fn float_of(&mut self, a: &Compiled) -> Option<String> {
        Some(match &a.kind {
            Kind::Shape(s) => {
                let p = self.shape(s);
                self.step(p, &a.step)
            }
            Kind::Modulation { base, modulators, clamp } => {
                let mut p = self.shape(base);
                for (m, amount, op) in modulators {
                    let mp = self.shape(m);
                    let id = self.node("modulate", json!({ "op": op.name(), "amount": amount }), J::Null);
                    self.wire(&p, &format!("{id}.base"));
                    self.wire(&mp, &format!("{id}.modulator"));
                    p = format!("{id}.value");
                }
                p = self.step(p, &a.step);
                if *clamp {
                    let (lo, hi) = if base.out.0 <= base.out.1 { base.out } else { (base.out.1, base.out.0) };
                    let id = self.node("clamp", J::Null, json!({ "min": lo, "max": hi }));
                    self.wire(&p, &format!("{id}.value"));
                    p = format!("{id}.value");
                }
                p
            }
            _ => return None,
        })
    }
}

/// Turns a mapping of the earlier form into a graph against two schemas (Graphs.md §9).
pub fn convert(m: &MappingJson, from: &Schema, to: &Schema) -> (GraphJson, Vec<AssignmentError>) {
    let cm = CompiledMapping::compile(m, from, to);
    let mut b = Builder { from, nodes: Vec::new(), wires: Vec::new(), next: 0, splits: HashMap::new(), floats: HashMap::new() };
    let mut drivers: Vec<Option<Driver>> = vec![None; to.fields.len()];
    for a in &cm.assignments {
        let tf = &to.fields[a.to];
        let comp = if a.width == tf.width { None } else { Some(a.offset - tf.offset) };
        let latch = a.at_begin_only;
        // The new drive of each float the assignment writes.
        let mut whole: Option<String> = None;
        let mut comps: Vec<Comp> = vec![Comp::None; a.width];
        match &a.kind {
            Kind::Constant(v) => {
                for (i, c) in comps.iter_mut().enumerate() {
                    *c = Comp::Const(a.step.apply(v[i.min(v.len() - 1)]));
                }
            }
            Kind::Copy(offsets) => {
                let first = offsets[0];
                let sf = from.fields.iter().find(|f| first >= f.offset && first < f.offset + f.width).unwrap();
                let contiguous = offsets.len() == tf.width && offsets.iter().enumerate().all(|(i, o)| *o == sf.offset + i) && sf.width == tf.width;
                if comp.is_none() && contiguous && sf.ty == tf.ty && a.step == Step::None {
                    whole = Some(format!("source.{}", sf.name));
                } else {
                    for (i, c) in comps.iter_mut().enumerate() {
                        let p = b.source_float(offsets[i.min(offsets.len() - 1)]);
                        let p = b.step(p, &a.step);
                        *c = Comp::Port(p, latch);
                    }
                }
            }
            _ => {
                let p = b.float_of(a).expect("a shape or a modulation");
                comps.iter_mut().for_each(|c| *c = Comp::Port(p.clone(), latch));
            }
        }
        let slot = &mut drivers[a.to];
        match (comp, whole) {
            (None, Some(p)) => *slot = Some(Driver::Whole(p, latch)),
            (None, None) => *slot = Some(Driver::Comps(comps)),
            (Some(k), _) => {
                let mut cur = match slot.take() {
                    Some(Driver::Comps(c)) => c,
                    Some(Driver::Whole(p, l)) => {
                        // A whole field driven, then one of its components: split what drove it.
                        let id = b.node("split", json!({ "type": type_word(tf.ty) }), J::Null);
                        b.wire(&p, &format!("{id}.value"));
                        (0..tf.width).map(|q| Comp::Port(format!("{id}.{}", letters(tf.ty)[q]), l)).collect()
                    }
                    None => vec![Comp::None; tf.width],
                };
                cur[k] = comps.into_iter().next().unwrap_or(Comp::None);
                *slot = Some(Driver::Comps(cur));
            }
        }
    }
    let mut dest_inputs = Map::new();
    let to_fields = to.fields.clone();
    for (fi, d) in drivers.into_iter().enumerate() {
        let Some(d) = d else { continue };
        let tf = &to_fields[fi];
        let target = format!("destination.{}", tf.name);
        match d {
            Driver::Whole(p, latch) => {
                let p = if latch {
                    let id = b.node("latch", json!({ "type": type_word(tf.ty) }), J::Null);
                    b.wire(&p, &format!("{id}.value"));
                    format!("{id}.value")
                } else {
                    p
                };
                b.wire(&p, &target);
            }
            Driver::Comps(c) => {
                let latched = |b: &mut Builder, p: String, l: bool| -> String {
                    if !l {
                        return p;
                    }
                    let id = b.node("latch", J::Null, J::Null);
                    b.wire(&p, &format!("{id}.value"));
                    format!("{id}.value")
                };
                if c.iter().all(|x| matches!(x, Comp::Const(_) | Comp::None)) {
                    let defaults = default_of(tf.ty);
                    let vals: Vec<J> = c.iter().enumerate().map(|(q, x)| json!(if let Comp::Const(v) = x { *v } else { defaults[q] })).collect();
                    dest_inputs.insert(tf.name.clone(), if vals.len() == 1 { vals[0].clone() } else { J::Array(vals) });
                } else if tf.width == 1 {
                    let Comp::Port(p, l) = c[0].clone() else { unreachable!() };
                    let mut p = latched(&mut b, p, l);
                    if tf.ty == field_type::ID {
                        let id = b.node("toId", J::Null, J::Null);
                        b.wire(&p, &format!("{id}.value"));
                        p = format!("{id}.value");
                    }
                    b.wire(&p, &target);
                } else {
                    let defaults = default_of(tf.ty);
                    let mut inputs = Map::new();
                    let mut ports: Vec<(usize, String)> = Vec::new();
                    for (q, x) in c.iter().enumerate() {
                        match x {
                            Comp::Port(p, l) => ports.push((q, latched(&mut b, p.clone(), *l))),
                            Comp::Const(v) => {
                                inputs.insert(letters(tf.ty)[q].into(), json!(v));
                            }
                            Comp::None => {
                                inputs.insert(letters(tf.ty)[q].into(), json!(defaults[q]));
                            }
                        }
                    }
                    let id = b.node("combine", json!({ "type": type_word(tf.ty) }), J::Object(inputs));
                    for (q, p) in ports {
                        b.wire(&p, &format!("{id}.{}", letters(tf.ty)[q]));
                    }
                    b.wire(&format!("{id}.value"), &target);
                }
            }
        }
    }
    let mut nodes = vec![NodeJson::new("source", "source", [0.0, 0.0]), NodeJson::new("stream", "stream", [0.0, 0.0])];
    nodes.extend(b.nodes);
    let mut dest = NodeJson::new("destination", "destination", [0.0, 0.0]);
    dest.inputs = dest_inputs;
    nodes.push(dest);
    let mut g = GraphJson { nodes, wires: b.wires, extra: Map::new() };
    lay_out(&mut g, from, to);
    (g, cm.errors)
}

fn default_of(ty: u8) -> [f32; 4] {
    if ty == field_type::QUATERNION || ty == field_type::COLOUR {
        [0.0, 0.0, 0.0, 1.0]
    } else {
        [0.0; 4]
    }
}

/// Places nodes by depth: a column for each step from the Source, rows in the order of the
/// nodes (Graphs.md §2: a reader that cannot place nodes lays them out by depth).
pub fn lay_out(g: &mut GraphJson, from: &Schema, to: &Schema) {
    let index: HashMap<String, usize> = g.nodes.iter().enumerate().map(|(i, n)| (n.id.clone(), i)).collect();
    let mut depth = vec![0usize; g.nodes.len()];
    for _ in 0..g.nodes.len() {
        let mut changed = false;
        for w in &g.wires {
            let (Some(f), Some(t)) = (w.from.split_once('.').and_then(|(n, _)| index.get(n)), w.to.split_once('.').and_then(|(n, _)| index.get(n))) else { continue };
            if depth[*t] < depth[*f] + 1 {
                depth[*t] = depth[*f] + 1;
                changed = true;
            }
        }
        if !changed {
            break;
        }
    }
    let last = depth.iter().copied().max().unwrap_or(0) + 1;
    let mut rows: HashMap<usize, f32> = HashMap::new();
    for (i, n) in g.nodes.iter_mut().enumerate() {
        let col = match n.ty.as_str() {
            "source" | "stream" => 0,
            "destination" => last,
            _ => depth[i].max(1),
        };
        let y = rows.entry(col).or_insert(0.0);
        n.at = Some([col as f32 * 260.0, *y]);
        *y += drawn_height(n, from, to) + 30.0;
    }
}

/// About the height the window draws a node at (`nodeHeight` in `app/src/graph.ts`): a header,
/// a row an option (two for keys), a row a port. Options shown only for some values are counted
/// too, which leaves room rather than overlap.
fn drawn_height(n: &NodeJson, from: &Schema, to: &Schema) -> f32 {
    let (options, ports) = match n.ty.as_str() {
        "source" => (0.0, from.fields.len()),
        "destination" => (0.0, to.fields.len()),
        ty => match crate::catalogue::Catalogue::get().node(ty) {
            Some(d) => (
                d.options.iter().map(|o| if o.kind == "keys" { 48.0 } else { 24.0 }).sum::<f32>() + if d.typed.is_some() { 24.0 } else { 0.0 },
                d.inputs.len().max(d.outputs.len()),
            ),
            None => (72.0, 3),
        },
    };
    28.0 + options + 22.0 * ports.max(1) as f32 + 8.0
}
