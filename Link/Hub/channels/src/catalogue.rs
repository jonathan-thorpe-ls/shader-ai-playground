//! The catalogue of node types (`Link/Specs/GraphNodes.json`, Graphs.md §4), read once from the
//! file, which is compiled into the engine. A test fails when what the engine implements differs
//! from it (plan rule 7).

use serde::Deserialize;
use serde_json::Value as J;
use std::collections::HashMap;
use std::sync::OnceLock;

/// The catalogue as the specification holds it.
pub const TEXT: &str = include_str!("../../../Specs/GraphNodes.json");

#[derive(Clone, Debug, Deserialize)]
pub struct TypeDef {
    pub name: String,
    pub width: usize,
    pub colour: String,
    pub default: Vec<f32>,
}

#[derive(Clone, Debug, Deserialize)]
pub struct Typed {
    pub types: Vec<String>,
    pub default: String,
}

#[derive(Clone, Debug, Deserialize)]
pub struct PortDef {
    pub name: String,
    #[serde(rename = "type")]
    pub ty: String,
    #[serde(default)]
    pub default: Option<J>,
    #[serde(default)]
    pub range: Option<J>,
    #[serde(default)]
    pub types: Option<Vec<String>>,
}

impl PortDef {
    /// Whether the port exists on a node of this type option.
    pub fn exists_for(&self, typed: Option<&str>) -> bool {
        match (&self.types, typed) {
            (Some(list), Some(t)) => list.iter().any(|x| x == t),
            (Some(_), None) => false,
            (None, _) => true,
        }
    }

    /// The port's type on a node of this type option.
    pub fn resolved_type<'a>(&'a self, typed: Option<&'a str>) -> &'a str {
        if self.ty == "T" {
            typed.unwrap_or("float")
        } else {
            &self.ty
        }
    }
}

#[derive(Clone, Debug, Deserialize)]
pub struct OptionDef {
    pub name: String,
    pub kind: String,
    #[serde(default)]
    pub default: J,
    #[serde(default)]
    pub values: Option<Vec<String>>,
    #[serde(default)]
    pub declared: bool,
}

#[derive(Clone, Debug, Deserialize)]
pub struct NodeDef {
    #[serde(rename = "type")]
    pub ty: String,
    pub role: String,
    pub category: String,
    pub title: String,
    #[serde(default)]
    pub typed: Option<Typed>,
    #[serde(default)]
    pub schema: Option<String>,
    pub inputs: Vec<PortDef>,
    pub outputs: Vec<PortDef>,
    pub options: Vec<OptionDef>,
    /// `true`, `false`, or the outputs whose being wired makes the node one of time.
    pub time: J,
    pub holds: bool,
}

impl NodeDef {
    pub fn input(&self, name: &str) -> Option<&PortDef> {
        self.inputs.iter().find(|p| p.name == name)
    }
    pub fn output(&self, name: &str) -> Option<&PortDef> {
        self.outputs.iter().find(|p| p.name == name)
    }
    pub fn option(&self, name: &str) -> Option<&OptionDef> {
        self.options.iter().find(|o| o.name == name)
    }
}

#[derive(Debug, Deserialize)]
struct File {
    format: String,
    version: u32,
    types: Vec<TypeDef>,
    eases: Vec<String>,
    categories: Vec<String>,
    nodes: Vec<NodeDef>,
}

#[derive(Debug)]
pub struct Catalogue {
    pub version: u32,
    pub types: Vec<TypeDef>,
    pub eases: Vec<String>,
    pub categories: Vec<String>,
    pub nodes: Vec<NodeDef>,
    by_type: HashMap<String, usize>,
}

impl Catalogue {
    pub fn parse(text: &str) -> Result<Catalogue, String> {
        let f: File = serde_json::from_str(text).map_err(|e| e.to_string())?;
        if f.format != "sonosthesia-link-graph-nodes" {
            return Err(format!("not a catalogue: '{}'", f.format));
        }
        let by_type = f.nodes.iter().enumerate().map(|(i, n)| (n.ty.clone(), i)).collect();
        Ok(Catalogue { version: f.version, types: f.types, eases: f.eases, categories: f.categories, nodes: f.nodes, by_type })
    }

    /// The catalogue of the specification.
    pub fn get() -> &'static Catalogue {
        static C: OnceLock<Catalogue> = OnceLock::new();
        C.get_or_init(|| Catalogue::parse(TEXT).expect("Link/Specs/GraphNodes.json"))
    }

    pub fn node(&self, ty: &str) -> Option<&NodeDef> {
        self.by_type.get(ty).map(|&i| &self.nodes[i])
    }

    pub fn type_def(&self, name: &str) -> Option<&TypeDef> {
        self.types.iter().find(|t| t.name == name)
    }

    pub fn width(&self, name: &str) -> usize {
        self.type_def(name).map(|t| t.width).unwrap_or(0)
    }
}
