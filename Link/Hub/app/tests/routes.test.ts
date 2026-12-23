// The Routes tab and its graph view (Phase 4, M5 and M6), rendered from summaries and graphs
// recorded from the real hub (core/tests/window_fixtures.rs: graph-1, graph-2, graph-routes),
// and the window's model of a graph and its shapes, checked against the catalogue and the
// engine's fixtures. What needs a page (drags, the menu, keys) is the capture harness's.

import type { VNode } from "preact";
import { render as renderNode } from "preact-render-to-string";
import { describe, expect, it } from "vitest";
import { addKey, ease, gradientAt, keysAt, moveKey, pulseAt, trackedRelease } from "../src/curve";
import {
  addNode,
  CATALOGUE,
  connect,
  copyOf,
  fits,
  frame,
  graphOf,
  History,
  menuOf,
  needsTicks,
  newGraph,
  nodeDef,
  nodeHeight,
  ofTime,
  paste,
  portPoint,
  portsOf,
  removeNodes,
  setInput,
  setOption,
  templateFits,
} from "../src/graph";
import { declaredText, routeWithGraph } from "../src/graphview";
import { html } from "../src/html";
import { canonical, channelOf, endChoices, EndPicker, newRoute, parseEnd, RoutesTab, suggestedEnds, uniqueName } from "../src/routes";
import type { GraphFile, GraphJson, HubSummary, RouteGraph } from "../src/types";
import one from "./fixtures/graph-1.json";
import two from "./fixtures/graph-2.json";
import recorded from "./fixtures/graph-routes.json";
import recordedTemplates from "./fixtures/graph-templates.json";

const s1 = one as unknown as HubSummary;
const s2 = two as unknown as HubSummary;
const graphs = recorded as unknown as Record<string, RouteGraph>;
const templates = recordedTemplates as unknown as GraphFile[];
const render = (v: VNode | VNode[]) => renderNode(v as VNode);
const text = (markup: string) => markup.replace(/<[^>]+>/g, " ").replace(/&nbsp;|\s+/g, " ");
const lights = graphs["pad to lights"];
const ends = { from: lights.from.fields, to: lights.to.fields };

describe("the catalogue in the window", () => {
  it("is the one the engine reads, every node with a category the menu has", () => {
    expect(CATALOGUE.nodes.length).toBe(36);
    for (const n of CATALOGUE.nodes) expect(CATALOGUE.categories).toContain(n.category);
    expect(CATALOGUE.types.map((t) => t.name)).toEqual(["float", "vector2", "vector3", "colour", "quaternion", "id"]);
  });

  it("gives a node's ports from its type option and the schemas", () => {
    const combine = portsOf({ id: "c", type: "combine", options: { type: "colour" } }, ends);
    expect(combine.inputs.map((p) => p.name)).toEqual(["r", "g", "b", "a"]);
    expect(combine.outputs[0].type).toBe("colour");
    expect(portsOf({ id: "c", type: "combine" }, ends).inputs.map((p) => p.name)).toEqual(["x", "y", "z"]);
    const source = portsOf({ id: "source", type: "source" }, ends);
    expect(source.outputs.map((p) => p.name)).toEqual(["source", "position", "pressure", "speed", "partSpeed"]);
    expect(source.outputs.find((p) => p.name === "pressure")?.range).toEqual([0, 1]);
    expect(portsOf({ id: "x", type: "wobble" }, ends)).toEqual({ inputs: [], outputs: [] });
  });

  it("places ports where the node draws them", () => {
    const n = lights.graph.nodes.find((x) => x.id === "curve")!;
    const [x, y] = n.at!;
    expect(portPoint(n, ends, "value", true)?.[0]).toBe(x);
    expect(portPoint(n, ends, "value", false)?.[0]).toBe(x + 210);
    expect(portPoint(n, ends, "value", true)![1]).toBeGreaterThan(y + 28);
    expect(portPoint(n, ends, "value", true)![1]).toBeLessThan(y + nodeHeight(n, ends));
    expect(portPoint(n, ends, "nothing", true)).toBeNull();
  });
});

describe("edits of a draft", () => {
  const g: GraphJson = structuredClone(lights.graph);

  it("makes a new graph as the hub does (Graphs.md §4)", () => {
    const n = newGraph({ from: lights.from.fields, to: lights.to.fields });
    expect(n.nodes.map((x) => x.type)).toEqual(["source", "stream", "destination"]);
    expect(n.wires).toEqual([]); // pad and lights share no field of one name and type
    const same = newGraph({ from: lights.to.fields, to: lights.to.fields });
    expect(same.wires.map((w) => w.to)).toEqual(["destination.key", "destination.level", "destination.tint", "destination.fade"]);
  });

  it("replaces a wire into an input that has one", () => {
    const next = connect(g, "source.speed", "destination.level");
    expect(next.wires.filter((w) => w.to === "destination.level")).toEqual([{ from: "source.speed", to: "destination.level" }]);
    expect(next.wires.length).toBe(g.wires.length);
  });

  it("removes a node with its wires, and adds one under a fresh id", () => {
    const next = removeNodes(g, ["env"]);
    expect(next.nodes.some((n) => n.id === "env")).toBe(false);
    expect(next.wires.some((w) => w.from.startsWith("env.") || w.to.startsWith("env."))).toBe(false);
    const a = addNode(g, "curve", [10.4, 20.6]);
    expect(a.id).toBe("curve2");
    expect(a.graph.nodes.at(-1)).toEqual({ id: "curve2", type: "curve", at: [10, 21] });
  });

  it("pastes a copy with new ids and its inner wires, and no second Source", () => {
    const clip = copyOf(g, ["source", "curve", "env"]);
    expect(clip.wires.map((w) => w.to)).toEqual(["curve.value", "env.amplitude"]);
    const p = paste(g, clip, 30, 30);
    expect(p.ids).toEqual(["curve2", "env2"]);
    expect(p.graph.nodes.filter((n) => n.type === "source").length).toBe(1);
    expect(p.graph.wires.length).toBe(g.wires.length);
  });

  it("sets and clears options and values", () => {
    let next = setOption(g, "calm", "rise", 0.3);
    expect(next.nodes.find((n) => n.id === "calm")?.options?.rise).toBe(0.3);
    next = setOption(next, "calm", "rise", undefined);
    expect(next.nodes.find((n) => n.id === "calm")?.options).toEqual({ fall: 0.4 });
    next = setInput(next, "destination", "level", 0.5);
    expect(next.nodes.find((n) => n.id === "destination")?.inputs).toEqual({ level: 0.5 });
  });

  it("offers in the menu only the nodes that take a dropped wire", () => {
    const colourIn = menuOf("", { type: "colour", input: true }, g).flatMap((x) => x.nodes.map((d) => d.type));
    expect(colourIn).toContain("split");
    expect(colourIn).toContain("latch");
    expect(colourIn).not.toContain("remap");
    expect(colourIn).not.toContain("destination");
    expect(fits(nodeDef("latch")!, "colour", true)).toEqual({ port: "value", typed: "colour" });
    expect(fits(nodeDef("remap")!, "float", true)).toEqual({ port: "value" });
    expect(menuOf("env", null, g).flatMap((x) => x.nodes.map((d) => d.title))).toEqual(["Envelope", "Tracked Envelope"]);
    expect(menuOf("", null, g).some((x) => x.nodes.some((d) => d.type === "source"))).toBe(false);
  });

  it("tells a graph that needs ticks from one that reads the stream's age", () => {
    const aged = connect(removeNodes(g, ["env", "calm"]), "stream.age", "curve.value");
    expect(ofTime(aged)).toBe(true);
    expect(needsTicks(aged)).toBe(false);
    expect(needsTicks(addNode(aged, "envelope", [0, 0]).graph)).toBe(true);
  });

  it("tells a graph of time", () => {
    expect(ofTime(g)).toBe(true);
    expect(ofTime(removeNodes(g, ["env", "calm"]))).toBe(false);
    expect(ofTime(connect(removeNodes(g, ["env", "calm"]), "stream.age", "curve.value"))).toBe(true);
  });

  it("undoes and redoes", () => {
    const h = new History<number>();
    h.push(1);
    h.push(2);
    expect(h.undo(3)).toBe(2);
    expect(h.undo(2)).toBe(1);
    expect(h.undo(1)).toBeNull();
    expect(h.redo(1)).toBe(2);
    h.push(2);
    expect(h.canRedo).toBe(false);
  });

  it("frames the whole graph", () => {
    const f = frame(g, ends, 900, 600);
    expect(f.zoom).toBeGreaterThan(0.25);
    expect(f.zoom).toBeLessThanOrEqual(1.25);
  });

  it("sends a route with its graph and no mapping", () => {
    const r = routeWithGraph({ ...s2.channels!.routes[0].route, mapping: { assignments: [] } }, g);
    expect(r.graph).toBe(g);
    expect("mapping" in r).toBe(false);
  });
});

describe("templates (Graphs.md §10)", () => {
  const known = (name: string) => templates.find((t) => t.name === name)!;
  const fields = (t: GraphFile) => ({ from: t.from.fields, to: t.to.fields });

  it("are the hub's six of notes and the files it found", () => {
    expect(templates.map((t) => t.name)).toEqual(["collision to note", "pitched collision to note", "pitched pointer to note", "pitched touch to note", "pointer to note", "touch to note", "pad glow"]);
    for (const t of templates) expect(templateFits(t, fields(t))).toBe(true);
  });

  it("fit a route when the fields they use are there with their types", () => {
    expect(templates.filter((t) => templateFits(t, ends)).map((t) => t.name)).toEqual(["pad glow"]);
    expect(templateFits(known("touch to note"), { from: known("pitched touch to note").from.fields, to: known("touch to note").to.fields })).toBe(true);
    expect(templateFits(known("pitched touch to note"), { from: known("touch to note").from.fields, to: known("touch to note").to.fields })).toBe(false);
    const retyped = ends.from.map((f) => (f.name === "pressure" ? { ...f, type: "vector2" } : f));
    expect(templateFits(known("pad glow"), { from: retyped, to: ends.to })).toBe(false);
    expect(templateFits(known("pad glow"), { from: [], to: ends.to })).toBe(false);
  });

  it("give their graph without what the file says of itself", () => {
    const g = graphOf(known("pad glow"));
    expect(Object.keys(g).sort()).toEqual(["nodes", "wires"]);
    expect(canonical(g)).toBe(canonical(lights.graph));
    expect(newRoute("t", parseEnd("Left/pad")!, parseEnd("Right/lights")!, s2, known("pad glow")).graph?.nodes.length).toBe(7);
  });

  it("are offered in the graph view and when a route is made, those that fit", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} initialSelected="pad to lights" graphs=${graphs} templates=${templates} />`);
    const select = out.slice(out.indexOf('class="templates"'), out.indexOf("</select>", out.indexOf('class="templates"')));
    expect(select).toContain('value="pad glow"');
    expect(select).not.toContain("to note");
    expect(out).toContain('class="import"');
    expect(out).toContain('class="export"');
    expect(out).toContain('class="new-template"');
  });
});

describe("the shapes drawn, against Graphs.md", () => {
  it("draws keys as the engine works them (§8.1)", () => {
    const hermite = [{ t: 0, v: 0, in: 0, out: 2 }, { t: 1, v: 1 }];
    expect(keysAt(hermite, 0.5)).toBeCloseTo(0.75, 6);
    const steps = [{ t: 0, v: 0, to: "linear" }, { t: 0.5, v: 1, to: "step" }, { t: 1, v: 0 }];
    expect(keysAt(steps, 0.25)).toBeCloseTo(0.5);
    expect(keysAt(steps, 0.75)).toBe(1);
    expect(keysAt(steps, 2)).toBe(0);
    const added = addKey(hermite, 0.5);
    expect(added.map((k) => k.t)).toEqual([0, 0.5, 1]);
    expect(keysAt(added, 0.25)).toBeCloseTo(keysAt(hermite, 0.25), 2);
    expect(moveKey(added, 1, 2, 0.3)[1]).toMatchObject({ t: 1, v: 0.3 });
  });

  it("draws eases and envelopes as the engine works them (§7.7, §8.2)", () => {
    expect(ease("inOutCubic", 0.25)).toBeCloseTo(0.0625);
    expect(ease("outQuad", 0.5)).toBeCloseTo(0.75);
    // fixture graph/envelope: weight 0.75 at 0.15 s, halfway through the decay
    const s = { attack: 0.1, attackEase: "linear", decay: 0.1, decayEase: "linear", sustain: 0.5, hold: 0.1, release: 0.2, releaseEase: "linear" };
    expect(pulseAt(s, 0.15)).toBeCloseTo(0.75);
    expect(pulseAt(s, 0.4)).toBeCloseTo(0.25);
    expect(pulseAt(s, 0.6)).toBe(0);
    expect(trackedRelease({ ...s, release: 0.4, releaseEase: "outQuad" }, 1, 0.2)).toBeCloseTo(0.5 * 0.25);
  });

  it("says what a declared range took when none is declared (Graphs.md §3.3)", () => {
    expect(declaredText([-1, 2.5])).toMatch(/^-1.* … 2\.5/);
    expect(declaredText(undefined, true)).toBe("none, taken as 0 … 1");
    expect(declaredText(undefined, false)).toBe("nothing wired, 0 … 1");
  });

  it("draws a gradient as the engine works it (§7.3)", () => {
    const stops = [[0, 1, 0, 0, 1], [0.5, 0, 1, 0, 1], [1, 0, 0, 1, 0]];
    expect(gradientAt(stops, 0.25)).toEqual([0.5, 0.5, 0, 1]);
    expect(gradientAt(stops, 2)).toEqual([0, 0, 1, 0]);
  });
});

describe("the Routes tab", () => {
  it("shows each route with its state and its streams in a tail", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} />`);
    const t = text(out);
    expect(out).toContain('data-route="pad to lights"');
    expect(t).toMatch(/pad to the studio .*waiting for Studio/);
    expect(out).not.toContain("session-waits");
    expect(out).not.toContain("route-editor");
  });

  it("says once which clients a session waits for when every route does, and asks before it discards one not saved", () => {
    const s = structuredClone(s2);
    s.channels!.routes = s.channels!.routes.filter((r) => r.route.name === "pad to the studio");
    const out = render(html`<${RoutesTab} s=${s} backend=${null} />`);
    expect(text(out)).toContain("waits for 'Studio', not connected. Start it, or go on with an empty session: New");
    expect(out).not.toContain("problem\">waiting");
  });

  it("shows a route's warnings, which are no errors, in its row and on their node", () => {
    const s = structuredClone(s2);
    const r = s.channels!.routes.find((x) => x.route.name === "pad to lights")!;
    r.warnings = [{ code: "no-range", text: "'in' is declared" }];
    const row = render(html`<${RoutesTab} s=${s} backend=${null} />`).split("<tr").find((x) => x.includes('data-route="pad to lights"'))!;
    expect(row).toContain('class="warning"');
    expect(text(row)).toContain("bound, 1 warning");
  });

  it("opens a route as its graph: nodes, wires, live values from the probe, the route's settings", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} initialSelected="pad to lights" graphs=${graphs} />`);
    expect(out).toContain('data-graph="pad to lights"');
    expect((out.match(/data-node="/g) ?? []).length).toBe(7);
    expect((out.match(/data-wire="/g) ?? []).length).toBe(8);
    for (const id of ["source", "stream", "curve", "env", "glow", "calm", "destination"]) expect(out).toContain(`data-node="${id}"`);
    expect(out).toMatch(/class="gnode\s+idle"[^>]*data-node="calm"/); // reaches nothing: not worked out
    const t = text(out);
    const v = s2.channels!.graphProbe!.values.find(([p]) => p === "curve.value")![1][0];
    expect(t).toContain(v.toFixed(2));
    expect(out).toContain('class="swatch"'); // the gradient's colour
    expect(t).toMatch(/stream 2, 0\.\d\d s/);
    expect(t).toContain("pressure");
    expect(t).toMatch(/changing 0\.00…1\.00/); // a declared range on a Source port
    expect(out).toContain('class="route-tick"');
    expect(out).toContain('class="route-tail"');
    expect(t).toContain("of time, holds");
  });

  it("shows a route of the earlier form whose destination was never seen, and does not edit it", () => {
    const out = render(html`<${RoutesTab} s=${s1} backend=${null} initialSelected="pad to the studio" graphs=${graphs} />`);
    const t = text(out);
    expect(t).toContain("Its client is not connected");
    expect(t).toContain("is edited once both are known");
    expect(out).toMatch(/<button class="add-node" disabled/);
  });

  it("offers the channels shared as the ends of a new route, already filled in", () => {
    const shared = (access: "r" | "w") => s2.channels!.channels.filter((c) => c.access.includes(access)).map((c) => `${c.ownerName}/${c.channel}`).sort();
    expect(endChoices(s2, "r").map((c) => c.value).sort()).toEqual(shared("r"));
    expect(endChoices(s2, "w").map((c) => c.value).sort()).toEqual(shared("w"));
    const channel = (owner: number, ownerName: string, name: string, access: string) => ({ ...s2.channels!.channels[0], owner, ownerName, channel: name, access });
    const s = structuredClone(s2);
    s.channels!.routes = [];
    s.channels!.channels = [channel(0, "hub", "notes", "rw"), channel(3, "Other", "lights", "w"), channel(2, "Stage", "pulses", "r"), channel(2, "Stage", "lamps", "w")];
    expect(suggestedEnds(s, null)).toEqual({ from: "Stage/pulses", to: "Stage/lamps" });
    expect(suggestedEnds(s, "hub/notes")).toEqual({ from: "hub/notes", to: "Other/lights" }); // never the channel read
    s.channels!.routes = [{ ...s2.channels!.routes[0], route: { ...s2.channels!.routes[0].route, from: parseEnd("Stage/pulses")! } }];
    expect(suggestedEnds(s, null).from).toBe("hub/notes"); // a channel no route reads comes first
    const out = render(html`<${RoutesTab} s=${{ ...s, channels: { ...s.channels!, routes: [] } }} backend=${null} />`);
    expect(out).toMatch(/<select class="new-from">.*<option selected value="Stage\/pulses">/);
    expect(out).toMatch(/<select class="new-to">.*<option selected value="Stage\/lamps">/);
  });

  it("offers the file of a route's name beside it, and says when it cannot be read", () => {
    const offer = { route: "pad to lights", file: "pad to lights.linkgraph.json", written: 1 };
    const rows = (offers: object[]) => render(html`<${RoutesTab} s=${s2} backend=${null} offers=${offers} />`).split("<tr").filter((x) => x.includes("data-route="));
    const [with1, without] = rows([offer]);
    expect(with1).toContain("Import pad to lights.linkgraph.json</button>");
    expect(without).not.toContain("offer");
    expect(rows([])[0]).not.toContain("offer");
    const broken = rows([{ ...offer, problem: "line 1" }])[0];
    expect(broken).toContain("cannot be read");
    expect(broken).not.toContain("Import");
  });

  it("says that nothing is shared, keeps an end whose client left, and takes a typed one", () => {
    const s = structuredClone(s2);
    s.channels!.channels = [];
    expect(suggestedEnds(s, null)).toEqual({ from: "", to: "" });
    const none = render(html`<${RoutesTab} s=${s} backend=${null} />`);
    expect(none).toContain("no readable channel is shared");
    expect(none).toContain("no writable channel is shared");
    const pick = (value: string, initialTyped = false) => render(html`<${EndPicker} cls="new-from" value=${value} choices=${[]} none="none" onPick=${() => {}} initialTyped=${initialTyped} />`);
    expect(pick("Gone/pad")).toContain("Gone/pad (not shared now)");
    expect(pick("Gone/pad")).toContain("another, typed…");
    expect(pick("Gone/pad", true)).toMatch(/<input class="new-from"[^>]*value="Gone\/pad"/);
  });

  it("reads an end, finds a free name and makes a new route with its graph", () => {
    expect(parseEnd("Left/pad")).toEqual({ owner: "Left", channel: "pad", schema: { name: "", fields: [] } });
    expect(parseEnd("pad")).toBeNull();
    expect(uniqueName(s2, "pad to lights")).toBe("pad to lights 2");
    expect(canonical({ b: 1, a: { d: 2, c: 3 } })).toBe(canonical({ a: { c: 3, d: 2 }, b: 1 }));
    expect(channelOf(s2, { owner: "*", channel: "pad", schema: { name: "", fields: [] } })?.ownerName).toBe("Left");
    const r = newRoute("t", parseEnd("Left/pad")!, parseEnd("Left/pad")!, s2);
    expect(r.graph?.wires.length).toBe(5);
    expect(r.tick).toBe(100);
    expect("mapping" in r).toBe(false);
  });
});
