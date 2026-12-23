//! The files printed in `Docs/Link/Tutorials/ChannelsAndMappings.md` (Link Phase 5, D24): each hub
//! session, each route and each graph in it is read, and its graphs give no error and no warning,
//! so that the tutorial cannot rot unseen.

use link_channels::*;
use serde_json::{json, Value};

const TUTORIAL: &str = include_str!("../../../../Docs/Link/Tutorials/ChannelsAndMappings.md");

/// The text of each fenced block of one language.
fn blocks(language: &str) -> Vec<&'static str> {
    let fence = format!("```{language}\n");
    TUTORIAL.split(fence.as_str()).skip(1).map(|b| b.split("```").next().unwrap()).collect()
}

fn check(name: &str, g: &GraphJson, from: &Schema, to: &Schema) {
    let c = CompiledGraph::compile(g, from, to);
    let said: Vec<String> = c.errors.iter().chain(&c.warnings).map(|e| format!("{} {}", e.code, e.line())).collect();
    assert!(said.is_empty(), "{name}: {said:?}");
    assert_eq!(c.writes.iter().count(), 3, "{name}: x, size and tint are written");
}

/// Checks every route of a session, and gives how many there are.
fn check_session(j: Value) -> usize {
    let s = SessionJson::parse(&j.to_string()).unwrap();
    for r in &s.routes {
        let end = |e: &Value| Schema::from_json(&serde_json::from_value(e.clone()).unwrap()).filter(|s| !s.fields.is_empty());
        let (from, to) = (end(&json!(r.from.schema)), end(&json!(r.to.schema)));
        let (from, to) = (from.expect("the schema of 'from'"), to.expect("the schema of 'to'"));
        let (g, conversion) = r.graph_for(&from, &to);
        assert!(conversion.is_empty(), "{}: an earlier form", r.name);
        check(&r.name, &g, &from, &to);
    }
    s.routes.len()
}

#[test]
fn every_json_block_is_a_session_or_a_route_with_nothing_to_say() {
    let blocks = blocks("json");
    assert_eq!(blocks.len(), 2, "a session, and a route to add to it");
    for b in blocks {
        let j: Value = serde_json::from_str(b).unwrap_or_else(|e| panic!("{e} in\n{b}"));
        let session = match j.get("format") {
            Some(_) => j,
            None => json!({ "format": session::FORMAT, "version": 2, "name": "Tutorial", "routes": [j] }),
        };
        assert_eq!(check_session(session), 1);
    }
}

#[test]
fn the_graph_in_the_script_is_the_one_of_the_session() {
    let script = blocks("csharp").into_iter().find(|b| b.contains("class TutorialFromCode")).expect("the script");
    let text = script.split("Graph = @\"").nth(1).unwrap().split("}\";").next().unwrap().replace("\"\"", "\"") + "}";
    let g: GraphJson = serde_json::from_str(&text).unwrap_or_else(|e| panic!("{e} in\n{text}"));
    let session = SessionJson::parse(blocks("json")[0]).unwrap();
    let r = &session.routes[0];
    let (from, to) = (Schema::from_json(&r.from.schema).unwrap(), Schema::from_json(&r.to.schema).unwrap());
    check("the script", &g, &from, &to);
    let (of_session, _) = r.graph_for(&from, &to);
    let options = |g: &GraphJson| g.nodes.iter().map(|n| json!([n.id, n.ty, n.options])).collect::<Vec<_>>();
    assert_eq!(options(&g), options(&of_session));
}
