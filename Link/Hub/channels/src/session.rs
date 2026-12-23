//! Hub sessions (Channels.md §7): the file, and the binding of each route to the channels the
//! peers share now, with the errors of what cannot be bound.

use crate::graph::CompiledGraph;
use crate::mapping::{CompiledMapping, MappingJson};
use crate::notes::{HubChannelJson, NoteOutputJson};
use crate::route::RouteJson;
use crate::schema::Schema;
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value as J};

pub const FORMAT: &str = "sonosthesia-link-hub-session";

/// The error of a route whose graph holds and that has no tick (Graphs.md §6.4).
pub const HOLDS_WITHOUT_TICK: &str = "the graph holds its streams and the route has no tick";

fn one_hundred() -> u8 {
    100
}
fn yes() -> bool {
    true
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct ChannelSettingJson {
    pub owner: String,
    pub channel: String,
    #[serde(default = "yes")]
    pub on: bool,
    #[serde(default = "one_hundred")]
    pub rate: u8,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct SessionJson {
    #[serde(default)]
    pub format: String,
    #[serde(default)]
    pub version: u32,
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub channels: Vec<ChannelSettingJson>,
    #[serde(default, rename = "hubChannels")]
    pub hub_channels: Vec<HubChannelJson>,
    #[serde(default)]
    pub routes: Vec<RouteJson>,
    #[serde(default, rename = "noteOutputs")]
    pub note_outputs: Vec<NoteOutputJson>,
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl Default for SessionJson {
    fn default() -> Self {
        SessionJson { format: FORMAT.into(), version: 1, name: "Untitled".into(), channels: Vec::new(), hub_channels: Vec::new(), routes: Vec::new(), note_outputs: Vec::new(), extra: Map::new() }
    }
}

impl SessionJson {
    pub fn parse(text: &str) -> Result<SessionJson, String> {
        let s: SessionJson = serde_json::from_str(text).map_err(|e| e.to_string())?;
        if !s.format.is_empty() && s.format != FORMAT {
            return Err(format!("not a hub session: format '{}'", s.format));
        }
        Ok(s)
    }

    pub fn to_text(&self) -> String {
        serde_json::to_string_pretty(self).unwrap_or_default()
    }

    pub fn route(&self, name: &str) -> Option<&RouteJson> {
        self.routes.iter().find(|r| r.name == name)
    }

    /// The switch and rate of a channel by its owner's name and its own.
    pub fn channel_setting(&self, owner: &str, channel: &str) -> (bool, u8) {
        self.channels.iter().find(|c| c.owner == owner && c.channel == channel).map(|c| (c.on, c.rate)).unwrap_or((true, 100))
    }
}

/// A channel a peer shares now, as binding sees it.
#[derive(Clone, Debug)]
pub struct SharedChannel {
    pub owner: String,
    pub channel: String,
    pub readable: bool,
    pub writable: bool,
    pub schema: Schema,
    /// The hub's feed id, or any number a caller uses to find it again.
    pub feed: u16,
}

/// An error of a route (Channels.md §7).
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct RouteError {
    pub code: &'static str,
    pub text: String,
}

/// What a route binds to now.
#[derive(Clone, Debug, Default)]
pub struct Binding {
    /// Pairs of feeds (source, destination) the route works between.
    pub pairs: Vec<(u16, u16)>,
    pub errors: Vec<RouteError>,
    /// What its graph assumed (Graphs.md §5): it stops nothing.
    pub warnings: Vec<RouteError>,
}

impl Binding {
    pub fn bound(&self) -> bool {
        !self.pairs.is_empty()
    }

    pub fn codes(&self) -> Vec<&'static str> {
        let mut c: Vec<&'static str> = self.errors.iter().map(|e| e.code).collect();
        c.dedup();
        c
    }
}

fn push(errors: &mut Vec<RouteError>, code: &'static str, text: String) {
    if !errors.iter().any(|e| e.code == code && e.text == text) {
        errors.push(RouteError { code, text });
    }
}

/// The fields of the saved schema that the mapping reads or writes and that the live schema
/// lacks or holds with another type or mode.
fn changed_fields(saved: &Schema, live: &Schema, used: impl Iterator<Item = String>) -> Vec<String> {
    let mut out = Vec::new();
    for name in used {
        let (Some(s), l) = (saved.field(&name), live.field(&name)) else { continue };
        match l {
            None => out.push(format!("'{name}' is gone")),
            Some(l) if l.ty != s.ty || l.mode != s.mode => out.push(format!("'{name}' changed")),
            _ => {}
        }
    }
    out
}

fn used_names(r: &RouteJson, saved_from: &Schema, saved_to: &Schema) -> (Vec<String>, Vec<String>) {
    let mut reads = Vec::new();
    let mut writes = Vec::new();
    let m = CompiledMapping::compile(r.mapping.as_ref().unwrap_or(&MappingJson::default()), saved_from, saved_to);
    for i in m.reads.iter() {
        if let Some(f) = saved_from.fields.get(i) {
            reads.push(f.name.clone());
        }
    }
    for i in m.writes.iter() {
        if let Some(f) = saved_to.fields.get(i) {
            writes.push(f.name.clone());
        }
    }
    (reads, writes)
}

fn find<'a>(shared: &'a [SharedChannel], owner: &'a str, channel: &'a str) -> impl Iterator<Item = &'a SharedChannel> + 'a {
    shared.iter().filter(move |c| (owner == "*" || c.owner == owner) && c.channel == channel)
}

/// Binds a route to the channels shared now (Channels.md §6, §7). A route that is off binds
/// nothing and shows no error.
pub fn bind(r: &RouteJson, shared: &[SharedChannel]) -> Binding {
    let mut b = Binding::default();
    if !r.on {
        return b;
    }
    let peers_named = |owner: &str| shared.iter().any(|c| c.owner == owner);
    let any_peer = !shared.is_empty();
    let mut candidates: Vec<(&SharedChannel, &SharedChannel)> = Vec::new();
    // Each end on its own: its errors.
    for (end, is_from) in [(&r.from, true), (&r.to, false)] {
        if end.owner != "*" && end.owner != "hub" && !peers_named(&end.owner) {
            push(&mut b.errors, "missing-client", format!("no peer named '{}' is connected", end.owner));
            continue;
        }
        let found: Vec<&SharedChannel> = find(shared, &end.owner, &end.channel).collect();
        if found.is_empty() {
            let code = if end.owner == "hub" { "missing-hub-channel" } else { "missing-channel" };
            let text = if end.owner == "*" {
                if any_peer { format!("no peer shares a channel '{}'", end.channel) } else { format!("no peer is connected and none shares a channel '{}'", end.channel) }
            } else {
                format!("'{}' shares no channel '{}'", end.owner, end.channel)
            };
            push(&mut b.errors, code, text);
            continue;
        }
        let right = found.iter().any(|c| if is_from { c.readable } else { c.writable });
        if !right {
            push(&mut b.errors, "wrong-access", format!("'{}/{}' is not {}", end.owner, end.channel, if is_from { "readable" } else { "writable" }));
        }
    }
    if !b.errors.is_empty() {
        return b;
    }
    // A schema written as a text that cannot be read (Channels.md §6.1): told, and the live one
    // serves.
    for (end, which) in [(&r.from, "from"), (&r.to, "to")] {
        if let Some(why) = end.schema.problem() {
            push(&mut b.errors, "invalid", format!("the schema of '{which}' cannot be read: {why}"));
        }
    }
    for s in find(shared, &r.from.owner, &r.from.channel).filter(|c| c.readable) {
        for d in find(shared, &r.to.owner, &r.to.channel).filter(|c| c.writable) {
            // With '*' at both ends, each stream goes back to its own peer.
            if r.from.owner == "*" && r.to.owner == "*" && s.owner != d.owner {
                continue;
            }
            candidates.push((s, d));
        }
    }
    if candidates.is_empty() {
        push(&mut b.errors, "missing-channel", format!("no peer shares both '{}' and '{}'", r.from.channel, r.to.channel));
        return b;
    }
    // A route of the earlier form: the fields its mapping uses that changed since the route was
    // made, and assignments that do not fit the live schemas. A graph: its errors (Graphs.md §5).
    let saved_from = Schema::from_json(&r.from.schema).filter(|s| !s.fields.is_empty());
    let saved_to = Schema::from_json(&r.to.schema).filter(|s| !s.fields.is_empty());
    for (s, d) in &candidates {
        if r.earlier_form() {
            if let (Some(sf), Some(st)) = (&saved_from, &saved_to) {
                let (reads, writes) = used_names(r, sf, st);
                let mut changed = changed_fields(sf, &s.schema, reads.into_iter());
                changed.extend(changed_fields(st, &d.schema, writes.into_iter()));
                if !changed.is_empty() {
                    push(&mut b.errors, "incompatible", format!("{}/{} to {}/{}: {}", s.owner, s.channel, d.owner, d.channel, changed.join(", ")));
                }
            }
        }
        let (g, conversion) = r.graph_for(&s.schema, &d.schema);
        for e in &conversion {
            push(&mut b.errors, e.code, format!("'{}': {}", e.to, e.text));
        }
        let cg = CompiledGraph::compile(&g, &s.schema, &d.schema);
        for e in &cg.errors {
            push(&mut b.errors, e.code, e.line());
        }
        for w in &cg.warnings {
            push(&mut b.warnings, w.code, w.line());
        }
        if cg.holds && r.effective_tick() == 0 {
            push(&mut b.errors, "invalid", HOLDS_WITHOUT_TICK.into());
        }
        b.pairs.push((s.feed, d.feed));
    }
    b
}
