//! The tree of a state feed, held by the hub (Docs/Link/Design.md §9, Protocol §11), and the
//! part of it each client subscribed to.

use link_protocol::pattern;
use link_protocol::{Record, Value};
use std::collections::{HashMap, HashSet};

#[derive(Clone, Debug)]
pub struct Node {
    pub parent: u32,
    pub name: String,
    pub value: Value,
    pub actions: Vec<String>,
    pub children: Vec<u32>,
}

/// What a client was sent of a tree: the nodes it holds.
#[derive(Default, Clone, Debug)]
pub struct Part {
    /// Path patterns; empty for the whole tree.
    pub paths: Vec<String>,
    pub sent: HashSet<u32>,
}

impl Part {
    pub fn new(paths: Vec<String>) -> Self {
        Part { paths, sent: HashSet::new() }
    }
}

#[derive(Default, Clone, Debug)]
pub struct StateStore {
    pub nodes: HashMap<u32, Node>,
    pub revision: u64,
    root_children: Vec<u32>,
}

impl StateStore {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn len(&self) -> usize {
        self.nodes.len()
    }

    pub fn is_empty(&self) -> bool {
        self.nodes.is_empty()
    }

    fn children_of_mut(&mut self, id: u32) -> Option<&mut Vec<u32>> {
        if id == 0 {
            Some(&mut self.root_children)
        } else {
            self.nodes.get_mut(&id).map(|n| &mut n.children)
        }
    }

    pub fn children_of(&self, id: u32) -> &[u32] {
        if id == 0 {
            &self.root_children
        } else {
            self.nodes.get(&id).map(|n| n.children.as_slice()).unwrap_or(&[])
        }
    }

    /// The path of a node: names from the root, joined by `/`.
    pub fn path(&self, id: u32) -> Option<String> {
        let mut names = Vec::new();
        let mut at = id;
        while at != 0 {
            let n = self.nodes.get(&at)?;
            names.push(n.name.as_str());
            at = n.parent;
        }
        names.reverse();
        Some(names.join("/"))
    }

    /// Finds a node by path.
    pub fn find(&self, path: &str) -> Option<u32> {
        let mut at = 0;
        for seg in path.split('/') {
            at = *self.children_of(at).iter().find(|c| self.nodes[c].name == seg)?;
        }
        Some(at)
    }

    /// Applies one record. False when it names a node that does not exist (it is skipped).
    pub fn apply(&mut self, record: &Record) -> bool {
        match record {
            Record::Declare { id, parent, name } => {
                if *id == 0 || (*parent != 0 && !self.nodes.contains_key(parent)) {
                    return false;
                }
                if self.nodes.contains_key(id) {
                    self.remove(*id);
                }
                self.nodes.insert(*id, Node { parent: *parent, name: name.clone(), value: Value::Nothing, actions: Vec::new(), children: Vec::new() });
                self.children_of_mut(*parent).unwrap().push(*id);
                true
            }
            Record::Set { id, value } => match self.nodes.get_mut(id) {
                Some(n) => {
                    n.value = value.clone();
                    true
                }
                None => false,
            },
            Record::Remove { id } => self.remove(*id),
            Record::Actions { id, actions } => match self.nodes.get_mut(id) {
                Some(n) => {
                    n.actions = actions.clone();
                    true
                }
                None => false,
            },
        }
    }

    fn remove(&mut self, id: u32) -> bool {
        let Some(node) = self.nodes.remove(&id) else { return false };
        if let Some(siblings) = self.children_of_mut(node.parent) {
            siblings.retain(|c| *c != id);
        }
        for c in node.children {
            self.remove_subtree(c);
        }
        true
    }

    fn remove_subtree(&mut self, id: u32) {
        if let Some(node) = self.nodes.remove(&id) {
            for c in node.children {
                self.remove_subtree(c);
            }
        }
    }

    /// Replaces the tree with a snapshot.
    pub fn apply_snapshot(&mut self, revision: u64, records: &[Record]) {
        self.nodes.clear();
        self.root_children.clear();
        for r in records {
            self.apply(r);
        }
        self.revision = revision;
    }

    /// Applies a step and returns how many records applied.
    pub fn apply_changes(&mut self, revision: u64, records: &[Record]) -> usize {
        let n = records.iter().filter(|r| self.apply(r)).count();
        self.revision = revision;
        n
    }

    /// True when the node's path matches one of the patterns (or there are none).
    pub fn matched(&self, id: u32, paths: &[String]) -> bool {
        if paths.is_empty() {
            return self.nodes.contains_key(&id);
        }
        match self.path(id) {
            Some(p) => paths.iter().any(|pat| pattern::matches(pat, &p)),
            None => false,
        }
    }

    /// True when a client with this part may address the node: it was sent, or it matches.
    pub fn in_part(&self, id: u32, part: &Part) -> bool {
        part.sent.contains(&id) || self.matched(id, &part.paths)
    }

    fn records_of(&self, id: u32, out: &mut Vec<Record>) {
        let n = &self.nodes[&id];
        out.push(Record::Declare { id, parent: n.parent, name: n.name.clone() });
        if n.value != Value::Nothing {
            out.push(Record::Set { id, value: n.value.clone() });
        }
        if !n.actions.is_empty() {
            out.push(Record::Actions { id, actions: n.actions.clone() });
        }
    }

    /// The records of a snapshot of the client's part, parents before children. Resets what
    /// the part was sent.
    pub fn snapshot_for(&self, part: &mut Part) -> Vec<Record> {
        part.sent.clear();
        let mut out = Vec::new();
        let roots = self.root_children.clone();
        for c in roots {
            self.collect(c, part, &mut out);
        }
        out
    }

    /// Adds the node and what is under it to `out` if any of it is in the part. Returns true
    /// when it added something.
    fn collect(&self, id: u32, part: &mut Part, out: &mut Vec<Record>) -> bool {
        let mark = out.len();
        let me = self.matched(id, &part.paths);
        if me {
            self.records_of(id, out);
        } else {
            // Prune: no node under it can match.
            if !part.paths.is_empty() {
                if let Some(p) = self.path(id) {
                    if !part.paths.iter().any(|pat| pattern::matches_prefix(pat, &p)) {
                        return false;
                    }
                }
            }
            self.records_of(id, out);
        }
        let children_start = out.len();
        let mut any = false;
        for c in self.children_of(id).to_vec() {
            any |= self.collect(c, part, out);
        }
        if me || any {
            part.sent.insert(id);
            true
        } else {
            out.truncate(mark);
            let _ = children_start;
            false
        }
    }

    /// Declares the ancestors of a node the part has not been sent, outermost first.
    fn declare_missing_ancestors(&self, id: u32, part: &mut Part, out: &mut Vec<Record>) {
        let mut chain = Vec::new();
        let mut at = self.nodes.get(&id).map(|n| n.parent).unwrap_or(0);
        while at != 0 && !part.sent.contains(&at) {
            chain.push(at);
            at = self.nodes[&at].parent;
        }
        for a in chain.into_iter().rev() {
            self.records_of(a, out);
            part.sent.insert(a);
        }
    }

    /// The records of a step that the client's part needs, given that the step was already
    /// applied to this tree. A removed node is known by the part only.
    pub fn changes_for(&self, records: &[Record], part: &mut Part) -> Vec<Record> {
        let mut out = Vec::new();
        // The nodes this step removes by name: each is told at its own Remove, so forgetting
        // what an earlier Remove left out of the tree must not take them (64 tracks removed in
        // one step were told as one, Link M9).
        let removing: HashSet<u32> = records.iter().filter_map(|r| if let Record::Remove { id } = r { Some(*id) } else { None }).collect();
        for r in records {
            match r {
                Record::Declare { id, .. } => {
                    if part.sent.contains(id) {
                        // Declared again: it was removed first.
                        self.forget(*id, part, &removing);
                    }
                    if self.nodes.contains_key(id) && self.matched(*id, &part.paths) {
                        self.declare_missing_ancestors(*id, part, &mut out);
                        out.push(r.clone());
                        part.sent.insert(*id);
                    }
                }
                Record::Set { id, .. } | Record::Actions { id, .. } => {
                    if part.sent.contains(id) {
                        out.push(r.clone());
                    } else if self.nodes.contains_key(id) && self.matched(*id, &part.paths) {
                        self.declare_missing_ancestors(*id, part, &mut out);
                        self.records_of(*id, &mut out);
                        part.sent.insert(*id);
                    }
                }
                Record::Remove { id } => {
                    if part.sent.contains(id) {
                        out.push(r.clone());
                        self.forget(*id, part, &removing);
                    }
                }
            }
        }
        out
    }

    /// Forgets a node and every node the part holds under it (the tree may no longer have them).
    fn forget(&self, id: u32, part: &mut Part, removing: &HashSet<u32>) {
        part.sent.remove(&id);
        // Anything sent whose ancestor chain in this tree passes through `id`, or that is no
        // longer in the tree at all, goes too.
        let stale: Vec<u32> = part
            .sent
            .iter()
            .copied()
            .filter(|n| !removing.contains(n))
            .filter(|n| {
                let mut at = *n;
                loop {
                    match self.nodes.get(&at) {
                        None => return true,
                        Some(node) if node.parent == id => return true,
                        Some(node) if node.parent == 0 => return false,
                        Some(node) => at = node.parent,
                    }
                }
            })
            .collect();
        for n in stale {
            part.sent.remove(&n);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn decl(id: u32, parent: u32, name: &str) -> Record {
        Record::Declare { id, parent, name: name.into() }
    }

    fn sample() -> StateStore {
        let mut s = StateStore::new();
        s.apply_snapshot(
            1,
            &[
                decl(1, 0, "tempo"),
                Record::Set { id: 1, value: Value::Float(120.0) },
                decl(2, 0, "tracks"),
                decl(3, 2, "0"),
                decl(4, 3, "name"),
                Record::Set { id: 4, value: Value::Text("Drums".into()) },
                decl(5, 3, "mute"),
                decl(6, 2, "1"),
                decl(7, 6, "name"),
            ],
        );
        s
    }

    #[test]
    fn paths_and_finding() {
        let s = sample();
        assert_eq!(s.path(4).unwrap(), "tracks/0/name");
        assert_eq!(s.find("tracks/1/name"), Some(7));
    }

    #[test]
    fn a_part_gets_matching_nodes_and_their_ancestors_only() {
        let s = sample();
        let mut part = Part::new(vec!["tracks/*/name".into()]);
        let recs = s.snapshot_for(&mut part);
        let ids: Vec<u32> = recs.iter().filter_map(|r| matches!(r, Record::Declare { .. }).then(|| r.id())).collect();
        assert_eq!(ids, vec![2, 3, 4, 6, 7]);
        assert!(!part.sent.contains(&1) && !part.sent.contains(&5));
        let mut all = Part::new(vec![]);
        assert_eq!(s.snapshot_for(&mut all).iter().filter(|r| matches!(r, Record::Declare { .. })).count(), 7);
    }

    #[test]
    fn changes_are_filtered_and_bring_missing_ancestors() {
        let mut s = sample();
        let mut part = Part::new(vec!["tracks/*/clips/*/playing".into()]);
        assert!(s.snapshot_for(&mut part).is_empty());
        let step = vec![decl(10, 3, "clips"), decl(11, 10, "0"), decl(12, 11, "playing"), Record::Set { id: 12, value: Value::Bool(true) }, Record::Set { id: 1, value: Value::Float(90.0) }];
        s.apply_changes(2, &step);
        let out = s.changes_for(&step, &mut part);
        let ids: Vec<u32> = out.iter().map(|r| r.id()).collect();
        assert_eq!(ids, vec![2, 3, 10, 11, 12, 12]);
        let step2 = vec![Record::Remove { id: 10 }];
        s.apply_changes(3, &step2);
        let out = s.changes_for(&step2, &mut part);
        assert_eq!(out, step2);
        assert!(!part.sent.contains(&12));
        assert!(part.sent.contains(&3));
    }

    // Link M9: a track inserted at the start removes every track and declares them again, in
    // one step. Each removal is told, so the client has the tracks once.
    #[test]
    fn siblings_removed_in_one_step_are_each_told() {
        let mut s = sample();
        let mut part = Part::new(vec![]);
        s.snapshot_for(&mut part);
        let step = vec![Record::Remove { id: 3 }, Record::Remove { id: 6 }, decl(20, 2, "0"), decl(21, 2, "1"), decl(22, 2, "2")];
        s.apply_changes(2, &step);
        let out = s.changes_for(&step, &mut part);
        assert_eq!(out, step);
        let mut client = sample();
        client.apply_changes(2, &out);
        assert_eq!(client.children_of(2), &[20, 21, 22]);
        assert!(!part.sent.contains(&4) && !part.sent.contains(&7), "the removed tracks' children are forgotten");
    }
}
