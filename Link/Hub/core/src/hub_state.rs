//! The tree of `hub/state` (Protocol §16.6, Channels.md §4): the hub writes it from a map of
//! paths to values, and this works out the records that bring the tree it published last to
//! the new one: nodes declared, values set, nodes removed.

use link_protocol::{Record, Value};
use std::collections::BTreeMap;

/// One segment of a path, as a name: a `/` in it becomes `-`.
pub fn segment(s: &str) -> String {
    if s.is_empty() {
        return "-".into();
    }
    s.replace('/', "-")
}

/// The actions a node of the tree takes: a route gives its graph, and takes one (Channels.md §4.1).
fn actions_of(path: &str) -> &'static [&'static str] {
    match path.strip_prefix("routes/") {
        Some(name) if !name.contains('/') => &["graph", "set-graph"],
        _ => &[],
    }
}

#[derive(Default)]
pub struct TreeWriter {
    /// Every node published: its id and its value (Nothing for a node with children).
    nodes: BTreeMap<String, (u32, Value)>,
    next_id: u32,
}

impl TreeWriter {
    pub fn new() -> TreeWriter {
        TreeWriter { nodes: BTreeMap::new(), next_id: 1 }
    }

    /// The records from the tree published last to `leaves` (path → value). Parents come
    /// before their children; a removed node takes its children with it.
    pub fn diff(&mut self, leaves: &BTreeMap<String, Value>) -> Vec<Record> {
        // Every node of the new tree: the leaves and their ancestors.
        let mut want: BTreeMap<String, Value> = BTreeMap::new();
        for (path, value) in leaves {
            let mut at = 0;
            while let Some(i) = path[at..].find('/') {
                let parent = &path[..at + i];
                want.entry(parent.to_string()).or_insert(Value::Nothing);
                at += i + 1;
            }
            want.insert(path.clone(), value.clone());
        }
        let mut out = Vec::new();
        // Removed: the highest node whose parent stays (its children go with it).
        let gone: Vec<String> = self.nodes.keys().filter(|p| !want.contains_key(*p)).cloned().collect();
        for p in &gone {
            let parent_gone = p.rfind('/').map(|i| gone.contains(&p[..i].to_string())).unwrap_or(false);
            if !parent_gone {
                out.push(Record::Remove { id: self.nodes[p].0 });
            }
        }
        for p in &gone {
            self.nodes.remove(p);
        }
        // Declared and set, in path order (a parent sorts before its children).
        let mut ordered: Vec<(&String, &Value)> = want.iter().collect();
        ordered.sort_by(|a, b| a.0.split('/').cmp(b.0.split('/')));
        for (path, value) in ordered {
            match self.nodes.get_mut(path) {
                Some((id, v)) => {
                    if v != value {
                        *v = value.clone();
                        out.push(Record::Set { id: *id, value: value.clone() });
                    }
                }
                None => {
                    let (parent, name) = match path.rfind('/') {
                        Some(i) => (self.nodes.get(&path[..i]).map(|n| n.0).unwrap_or(0), &path[i + 1..]),
                        None => (0, path.as_str()),
                    };
                    let id = self.next_id;
                    self.next_id += 1;
                    out.push(Record::Declare { id, parent, name: name.into() });
                    let actions = actions_of(path);
                    if !actions.is_empty() {
                        out.push(Record::Actions { id, actions: actions.iter().map(|a| a.to_string()).collect() });
                    }
                    if *value != Value::Nothing {
                        out.push(Record::Set { id, value: value.clone() });
                    }
                    self.nodes.insert(path.clone(), (id, value.clone()));
                }
            }
        }
        out
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::state::StateStore;

    fn leaves(pairs: &[(&str, Value)]) -> BTreeMap<String, Value> {
        pairs.iter().map(|(p, v)| (p.to_string(), v.clone())).collect()
    }

    #[test]
    fn a_tree_is_declared_changed_and_pruned() {
        let mut w = TreeWriter::new();
        let mut store = StateStore::new();
        let a = leaves(&[("hub/name", Value::Text("H".into())), ("peers/1/name", Value::Text("Left".into())), ("peers/1/about/engine", Value::Text("Unity".into()))]);
        let r = w.diff(&a);
        store.apply_changes(1, &r);
        assert_eq!(store.find("peers/1/about/engine").map(|id| store.nodes[&id].value.clone()), Some(Value::Text("Unity".into())));
        assert!(w.diff(&a).is_empty(), "nothing changed, nothing sent");
        let b = leaves(&[("hub/name", Value::Text("H2".into()))]);
        let r = w.diff(&b);
        assert_eq!(r.iter().filter(|x| matches!(x, Record::Remove { .. })).count(), 1, "peers goes with its children: {r:?}");
        store.apply_changes(2, &r);
        assert!(store.find("peers").is_none());
        assert_eq!(store.find("hub/name").map(|id| store.nodes[&id].value.clone()), Some(Value::Text("H2".into())));
    }
}
