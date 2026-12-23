// Mapping graphs in the window (Phase 4, plan §5.9): the catalogue the hub's engine reads
// (Link/Specs/GraphNodes.json), the ports of a node against two schemas, the places of nodes
// and ports on the canvas, and the edits of a draft, each a pure function so that the tests can
// check them. The hub checks a graph and works it; the window draws it and edits it.

import catalogueJson from "../../../Specs/GraphNodes.json";
import type { FieldSummary, GraphFile, GraphJson, NodeJson, WireJson } from "./types";

export interface PortDef {
  name: string;
  type: string;
  default?: unknown;
  range?: [number, number] | string;
  types?: string[];
}

export interface OptionDef {
  name: string;
  kind: "number" | "bool" | "choice" | "ease" | "range" | "numbers" | "values" | "keys" | "stops";
  default: unknown;
  values?: string[];
  declared?: boolean;
  when?: Record<string, string>;
}

export interface NodeDef {
  type: string;
  role: "input" | "output" | "process";
  category: string;
  title: string;
  typed?: { types: string[]; default: string };
  schema?: "from" | "to";
  inputs: PortDef[];
  outputs: PortDef[];
  options: OptionDef[];
  time: boolean | string[];
  holds: boolean;
}

export interface TypeDef {
  name: string;
  width: number;
  colour: string;
  default: number[];
}

export interface Catalogue {
  types: TypeDef[];
  eases: string[];
  categories: string[];
  nodes: NodeDef[];
}

export const CATALOGUE = catalogueJson as unknown as Catalogue;

export function nodeDef(type: string): NodeDef | undefined {
  return CATALOGUE.nodes.find((n) => n.type === type);
}

export function typeDef(type: string): TypeDef | undefined {
  return CATALOGUE.types.find((t) => t.name === type);
}

export function colourOf(type: string): string {
  return typeDef(type)?.colour ?? "#888";
}

export function widthOf(type: string): number {
  return typeDef(type)?.width ?? 1;
}

/** The two schemas a graph is drawn against: the fields of its route's ends. */
export interface Ends {
  from: FieldSummary[];
  to: FieldSummary[];
}

/** The graph of a file, without what the file says of itself. */
export function graphOf(f: GraphFile): GraphJson {
  const { format: _format, version: _version, name: _name, from: _from, to: _to, ...graph } = f;
  return structuredClone(graph) as GraphJson;
}

/**
 * Whether a template fits a route between these ends (Graphs.md §10; `templates::file_fits` in
 * link-channels): every field it wires or sets at its Source or Destination exists there, and
 * the fields of the schemas it was made for that exist there have the same type.
 */
export function templateFits(f: GraphFile, ends: Ends): boolean {
  if (ends.from.length === 0 || ends.to.length === 0) return false;
  const role = new Map(f.nodes.filter((n) => n.type === "source" || n.type === "destination").map((n) => [n.id, n.type]));
  const has = (fields: FieldSummary[], name: string) => fields.some((x) => x.name === name);
  const end = (port: string, type: string) => {
    const [node, field] = splitPort(port) ?? ["", ""];
    if (role.get(node) !== type) return true;
    return has(type === "source" ? ends.from : ends.to, field);
  };
  const wired = f.wires.every((w) => end(w.from, "source") && end(w.to, "destination"));
  const set = f.nodes.filter((n) => n.type === "destination").every((n) => Object.keys(n.inputs ?? {}).every((k) => has(ends.to, k)));
  const same = (made: FieldSummary[], here: FieldSummary[]) => made.every((m) => here.every((h) => h.name !== m.name || h.type === m.type));
  return wired && set && same(f.from.fields, ends.from) && same(f.to.fields, ends.to);
}

/** A port as drawn: its name, type, the default of its value, its range where it has one. */
export interface Port {
  name: string;
  type: string;
  default?: unknown;
  range?: [number, number] | string;
  /** For Source and Destination ports: the field's mode. */
  mode?: string;
}

/** The type option of a typed node, or its default. */
export function typedOf(n: NodeJson, d: NodeDef | undefined): string | undefined {
  if (!d?.typed) return undefined;
  const t = n.options?.type;
  return typeof t === "string" && d.typed.types.includes(t) ? t : d.typed.default;
}

function fieldPort(f: FieldSummary): Port {
  return { name: f.name, type: f.type, mode: f.mode, range: f.range };
}

/** The input and output ports of a node, as the catalogue and the two schemas give them. */
export function portsOf(n: NodeJson, ends: Ends): { inputs: Port[]; outputs: Port[] } {
  const d = nodeDef(n.type);
  if (!d) return { inputs: [], outputs: [] };
  if (d.schema === "from") return { inputs: [], outputs: ends.from.map(fieldPort) };
  if (d.schema === "to") return { inputs: ends.to.map(fieldPort), outputs: [] };
  const t = typedOf(n, d);
  const resolve = (p: PortDef): Port => ({ name: p.name, type: p.type === "T" ? (t ?? "float") : p.type, default: p.default, range: p.range });
  const exists = (p: PortDef) => !p.types || (t !== undefined && p.types.includes(t));
  return { inputs: d.inputs.filter(exists).map(resolve), outputs: d.outputs.filter(exists).map(resolve) };
}

/** Whether an option shows, as its `when` says of the node's other options. */
export function optionShows(o: OptionDef, n: NodeJson): boolean {
  if (!o.when) return true;
  return Object.entries(o.when).every(([k, v]) => optionValue(n, k) === v);
}

/** An option's value: the node's, or the catalogue's default. */
export function optionValue(n: NodeJson, name: string): unknown {
  if (n.options && name in n.options) return n.options[name];
  return nodeDef(n.type)?.options.find((o) => o.name === name)?.default;
}

// ------------------------------------------------------------------------------- the canvas

export const NODE_WIDTH = 210;
export const HEADER = 28;
export const PORT_ROW = 22;
export const OPTION_ROW = 24;
/** Options drawn larger than a row: a curve's keys, a gradient's stops. */
export const TALL_OPTION = 48;

export function optionHeight(o: OptionDef): number {
  return o.kind === "keys" ? TALL_OPTION : OPTION_ROW;
}

/** The options a node shows in its body, in order. */
export function shownOptions(n: NodeJson): OptionDef[] {
  return (nodeDef(n.type)?.options ?? []).filter((o) => optionShows(o, n));
}

export function optionsHeight(n: NodeJson): number {
  const typed = nodeDef(n.type)?.typed ? OPTION_ROW : 0;
  return typed + shownOptions(n).reduce((h, o) => h + optionHeight(o), 0);
}

export function nodeHeight(n: NodeJson, ends: Ends): number {
  const p = portsOf(n, ends);
  return HEADER + optionsHeight(n) + Math.max(1, p.inputs.length, p.outputs.length) * PORT_ROW + 8;
}

export function placeOf(n: NodeJson): [number, number] {
  return n.at ?? [0, 0];
}

/** Where a port's dot is on the canvas. */
export function portPoint(n: NodeJson, ends: Ends, port: string, input: boolean): [number, number] | null {
  const p = portsOf(n, ends);
  const list = input ? p.inputs : p.outputs;
  const i = list.findIndex((x) => x.name === port);
  if (i < 0) return null;
  const [x, y] = placeOf(n);
  return [input ? x : x + NODE_WIDTH, y + HEADER + optionsHeight(n) + i * PORT_ROW + PORT_ROW / 2];
}

/** A wire's curve from an output's dot to an input's, as Graph Toolkit draws it. */
export function wirePath(a: [number, number], b: [number, number]): string {
  const dx = Math.max(40, Math.abs(b[0] - a[0]) * 0.5);
  return `M ${a[0]} ${a[1]} C ${a[0] + dx} ${a[1]}, ${b[0] - dx} ${b[1]}, ${b[0]} ${b[1]}`;
}

export function splitPort(s: string): [string, string] | null {
  const i = s.indexOf(".");
  return i > 0 ? [s.slice(0, i), s.slice(i + 1)] : null;
}

/** The type of the port a wire's end names, or null when there is none. */
export function portType(g: GraphJson, ends: Ends, ref: string, input: boolean): string | null {
  const s = splitPort(ref);
  if (!s) return null;
  const n = g.nodes.find((x) => x.id === s[0]);
  if (!n) return null;
  const p = portsOf(n, ends);
  return (input ? p.inputs : p.outputs).find((x) => x.name === s[1])?.type ?? null;
}

/** The box around every node, for *frame all*. */
export function bounds(g: GraphJson, ends: Ends): [number, number, number, number] {
  if (g.nodes.length === 0) return [0, 0, NODE_WIDTH, 100];
  let [x0, y0, x1, y1] = [Infinity, Infinity, -Infinity, -Infinity];
  for (const n of g.nodes) {
    const [x, y] = placeOf(n);
    x0 = Math.min(x0, x);
    y0 = Math.min(y0, y);
    x1 = Math.max(x1, x + NODE_WIDTH);
    y1 = Math.max(y1, y + nodeHeight(n, ends));
  }
  return [x0, y0, x1, y1];
}

/** The pan and zoom that show the whole graph in a view of this size. */
export function frame(g: GraphJson, ends: Ends, width: number, height: number): { x: number; y: number; zoom: number } {
  const [x0, y0, x1, y1] = bounds(g, ends);
  const pad = 40;
  const zoom = Math.min(1.25, Math.max(0.25, Math.min((width - 2 * pad) / (x1 - x0), (height - 2 * pad) / (y1 - y0))));
  return { x: (width - (x1 - x0) * zoom) / 2 - x0 * zoom, y: (height - (y1 - y0) * zoom) / 2 - y0 * zoom, zoom };
}

// ------------------------------------------------------------------------------- edits

/** An id no node of the graph has: the type, or the type with the first number free. */
export function freshId(g: GraphJson, base: string): string {
  const ids = new Set(g.nodes.map((n) => n.id));
  if (!ids.has(base)) return base;
  for (let i = 2; ; i++) if (!ids.has(`${base}${i}`)) return `${base}${i}`;
}

/** A new graph for a route (Graphs.md §4): Source, Stream, Destination, and a wire from each
 * source field to the destination field of the same name and type. */
export function newGraph(ends: Ends): GraphJson {
  const g: GraphJson = {
    nodes: [
      { id: "source", type: "source", at: [0, 0] },
      { id: "stream", type: "stream", at: [0, 40 + 24 * ends.from.length] },
      { id: "destination", type: "destination", at: [480, 0] },
    ],
    wires: [],
  };
  for (const f of ends.from) {
    if (ends.to.some((t) => t.name === f.name && t.type === f.type)) g.wires.push({ from: `source.${f.name}`, to: `destination.${f.name}` });
  }
  return g;
}

export function addNode(g: GraphJson, type: string, at: [number, number], options?: Record<string, unknown>): { graph: GraphJson; id: string } {
  const id = freshId(g, type);
  const n: NodeJson = { id, type, at: [Math.round(at[0]), Math.round(at[1])] };
  if (options && Object.keys(options).length > 0) n.options = { ...options };
  return { graph: { ...g, nodes: [...g.nodes, n] }, id };
}

/** Removes nodes and every wire to or from them. */
export function removeNodes(g: GraphJson, ids: string[]): GraphJson {
  const gone = new Set(ids);
  const touches = (w: WireJson) => gone.has(splitPort(w.from)?.[0] ?? "") || gone.has(splitPort(w.to)?.[0] ?? "");
  return { ...g, nodes: g.nodes.filter((n) => !gone.has(n.id)), wires: g.wires.filter((w) => !touches(w)) };
}

export function moveNodes(g: GraphJson, ids: string[], dx: number, dy: number): GraphJson {
  const moving = new Set(ids);
  return { ...g, nodes: g.nodes.map((n) => (moving.has(n.id) ? { ...n, at: [Math.round(placeOf(n)[0] + dx), Math.round(placeOf(n)[1] + dy)] as [number, number] } : n)) };
}

/** Joins an output to an input; a wire already into that input is replaced (plan §5.9). */
export function connect(g: GraphJson, from: string, to: string): GraphJson {
  const wires = g.wires.filter((w) => w.to !== to);
  wires.push({ from, to });
  return { ...g, wires };
}

export function disconnect(g: GraphJson, to: string): GraphJson {
  return { ...g, wires: g.wires.filter((w) => w.to !== to) };
}

export function setOption(g: GraphJson, id: string, name: string, value: unknown): GraphJson {
  return {
    ...g,
    nodes: g.nodes.map((n) => {
      if (n.id !== id) return n;
      const options = { ...(n.options ?? {}) };
      if (value === undefined) delete options[name];
      else options[name] = value;
      const next: NodeJson = { ...n, options };
      if (Object.keys(options).length === 0) delete next.options;
      return next;
    }),
  };
}

/** Sets the value of an input with no wire; undefined clears it to the default. */
export function setInput(g: GraphJson, id: string, name: string, value: unknown): GraphJson {
  return {
    ...g,
    nodes: g.nodes.map((n) => {
      if (n.id !== id) return n;
      const inputs = { ...(n.inputs ?? {}) };
      if (value === undefined) delete inputs[name];
      else inputs[name] = value;
      const next: NodeJson = { ...n, inputs };
      if (Object.keys(inputs).length === 0) delete next.inputs;
      return next;
    }),
  };
}

/** What a copy holds: the nodes and the wires between them. */
export interface Clip {
  nodes: NodeJson[];
  wires: WireJson[];
}

export function copyOf(g: GraphJson, ids: string[]): Clip {
  const set = new Set(ids);
  const inside = (w: WireJson) => set.has(splitPort(w.from)?.[0] ?? "") && set.has(splitPort(w.to)?.[0] ?? "");
  return { nodes: g.nodes.filter((n) => set.has(n.id)).map((n) => structuredClone(n)), wires: g.wires.filter(inside).map((w) => ({ ...w })) };
}

/** Pastes a copy, moved by an offset, with new ids; a Source or Destination is not pasted
 * where the graph has one. Returns the ids pasted. */
export function paste(g: GraphJson, clip: Clip, dx: number, dy: number): { graph: GraphJson; ids: string[] } {
  let next: GraphJson = { ...g, nodes: [...g.nodes], wires: [...g.wires] };
  const map = new Map<string, string>();
  for (const n of clip.nodes) {
    const single = n.type === "source" || n.type === "destination";
    if (single && next.nodes.some((x) => x.type === n.type)) continue;
    const id = freshId(next, n.id.replace(/\d+$/, "") || n.type);
    map.set(n.id, id);
    const [x, y] = placeOf(n);
    next.nodes.push({ ...structuredClone(n), id, at: [x + dx, y + dy] });
  }
  for (const w of clip.wires) {
    const f = splitPort(w.from);
    const t = splitPort(w.to);
    if (!f || !t || !map.has(f[0]) || !map.has(t[0])) continue;
    next = connect(next, `${map.get(f[0])}.${f[1]}`, `${map.get(t[0])}.${t[1]}`);
  }
  return { graph: next, ids: [...map.values()] };
}

/** Whether a node of this type has a port of this type on the given side, its type option
 * chosen to fit; and which option and port, for the menu that opens where a wire is dropped. */
export function fits(def: NodeDef, type: string, input: boolean): { port: string; typed?: string } | null {
  const ports = input ? def.inputs : def.outputs;
  if (def.schema) return null;
  for (const p of ports) {
    if (p.type === type && (!p.types || (def.typed && p.types.includes(def.typed.default)))) return { port: p.name };
    if (p.type === "T" && def.typed?.types.includes(type) && (!p.types || p.types.includes(type))) return { port: p.name, typed: type === def.typed.default ? undefined : type };
  }
  return null;
}

/** The nodes of the menu, by category, filtered by a search and by the wire being dropped. */
export function menuOf(search: string, dropped: { type: string; input: boolean } | null, g: GraphJson): { category: string; nodes: NodeDef[] }[] {
  const q = search.trim().toLowerCase();
  const out: { category: string; nodes: NodeDef[] }[] = [];
  for (const category of CATALOGUE.categories) {
    const nodes = CATALOGUE.nodes.filter((d) => {
      if (d.category !== category) return false;
      if (d.schema && g.nodes.some((n) => n.type === d.type)) return false;
      if (q && !d.title.toLowerCase().includes(q) && !d.type.toLowerCase().includes(q)) return false;
      if (dropped && !fits(d, dropped.type, dropped.input)) return false;
      return true;
    });
    if (nodes.length > 0) out.push({ category, nodes });
  }
  return out;
}

/** Whether a graph is one of time: a node of time, or a Stream port of time wired (Graphs.md §5).
 * The hub decides; this is for the window's own hints, before the hub has answered. */
export function ofTime(g: GraphJson): boolean {
  return g.nodes.some((n) => {
    const d = nodeDef(n.type);
    if (!d) return false;
    if (d.time === true) return true;
    if (Array.isArray(d.time)) return g.wires.some((w) => d.time !== false && (d.time as string[]).some((p) => w.from === `${n.id}.${p}`));
    return false;
  });
}

/**
 * Whether a graph has a node that works with ticks (Graphs.md §6.3): a filter, a speed or an
 * envelope. The stream's age alone does not: a route of the earlier form reads it at each
 * record, at tick 0, as Phase 3 did.
 */
export function needsTicks(g: GraphJson): boolean {
  return g.nodes.some((n) => nodeDef(n.type)?.time === true);
}

/** JSON with its keys sorted, to tell whether two drafts are the same whatever their order. */
export function canonical(x: unknown): string {
  return JSON.stringify(x, (_, v) => (v && typeof v === "object" && !Array.isArray(v) ? Object.fromEntries(Object.entries(v).sort(([a], [b]) => a.localeCompare(b))) : v));
}

// ------------------------------------------------------------------------------- history

/** The undo and redo of a draft: each finished change is one step. */
export class History<T> {
  private past: T[] = [];
  private future: T[] = [];
  constructor(private limit = 200) {}
  push(before: T) {
    this.past.push(before);
    if (this.past.length > this.limit) this.past.shift();
    this.future = [];
  }
  undo(now: T): T | null {
    const before = this.past.pop();
    if (before === undefined) return null;
    this.future.push(now);
    return before;
  }
  redo(now: T): T | null {
    const after = this.future.pop();
    if (after === undefined) return null;
    this.past.push(now);
    return after;
  }
  get canUndo() {
    return this.past.length > 0;
  }
  get canRedo() {
    return this.future.length > 0;
  }
  clear() {
    this.past = [];
    this.future = [];
  }
}
