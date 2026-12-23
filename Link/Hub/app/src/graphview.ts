// A route's graph in the Routes tab (Phase 4, plan §5.9), in the manner of Graph Toolkit: a
// canvas dragged and zoomed, nodes drawn from the catalogue with their options under the title
// and their ports in rows, wires in their type's colour, a menu of nodes by category, a panel
// for the selected node or the route. The view holds its own draft, as Phase 3's editors did:
// summaries re-render it and lose nothing being dragged or typed, and each finished change is
// one `set_route`. Values come from the hub's probe; errors from its check (`route_graph`).

import { useEffect, useRef, useState } from "preact/hooks";
import type { Backend } from "./backend";
import { css, EASES, gradientAt, keysAt, plot, pulseAt, pulseLength, trackedRelease, ads, addKey, moveKey, type Key, type Stages } from "./curve";
import {
  addNode,
  canonical,
  colourOf,
  connect,
  copyOf,
  disconnect,
  type Ends,
  fits,
  frame,
  History,
  HEADER,
  menuOf,
  moveNodes,
  nodeDef,
  nodeHeight,
  NODE_WIDTH,
  type OptionDef,
  optionHeight,
  optionValue,
  paste,
  type Port,
  portPoint,
  portsOf,
  portType,
  PORT_ROW,
  removeNodes,
  setInput,
  setOption,
  shownOptions,
  splitPort,
  needsTicks,
  templateFits,
  graphOf,
  typedOf,
  OPTION_ROW,
  type Clip,
} from "./graph";
import { html } from "./html";
import type { GraphError, GraphFile, GraphJson, GraphProbe, HubSummary, NodeJson, RouteGraph, RouteJson, RouteSummary } from "./types";

/** What a copy holds, shared by every graph view of the window. */
let clipboard: Clip | null = null;

const CATEGORY_COLOURS: Record<string, string> = {
  Input: "#5f8fbf",
  Output: "#bf6f5f",
  Math: "#7f7fbf",
  Shape: "#5fa88f",
  Vectors: "#b8a050",
  Time: "#a070c0",
  Envelopes: "#c07090",
};

const fmt = (v: number) => (Math.abs(v) >= 100 ? v.toFixed(0) : Math.abs(v) >= 10 ? v.toFixed(1) : v.toFixed(2));

function num(text: string): number | undefined {
  const v = Number(text.trim());
  return text.trim() === "" || !Number.isFinite(v) ? undefined : v;
}

/** Numbers written with commas or spaces. */
function numbers(text: string): number[] | undefined {
  const parts = text.split(/[,\s]+/).filter(Boolean).map(Number);
  return parts.length > 0 && parts.every(Number.isFinite) ? parts : undefined;
}

function valuesText(v: unknown): string {
  if (Array.isArray(v)) return v.map((x) => (typeof x === "number" ? String(x) : JSON.stringify(x))).join(", ");
  if (v === undefined || v === null) return "";
  return typeof v === "string" ? v : JSON.stringify(v);
}

/** A number field that sends when it is left or Enter is pressed. */
function NumberField(props: { value: number | undefined; placeholder?: string; step?: string; class?: string; onSet: (v: number | undefined) => void }) {
  return html`<input class=${`num-field ${props.class ?? ""}`} type="number" step=${props.step ?? "any"} placeholder=${props.placeholder ?? ""} value=${props.value === undefined ? "" : String(props.value)}
    onChange=${(e: Event) => props.onSet(num((e.target as HTMLInputElement).value))} />`;
}

// ------------------------------------------------------------------------------- options

/**
 * What a range set to `declared` took (Graphs.md §3.3), beside its tick: the range declared, or 0 to 1
 * when none is. Unity's editor says the same.
 */
export function declaredText(declared: [number, number] | undefined, wired = true): string {
  if (declared) return `${fmt(declared[0])} … ${fmt(declared[1])}`;
  return wired ? "none, taken as 0 … 1" : "nothing wired, 0 … 1";
}

/** The editor of one option, compact in a node or full in the panel. */
function OptionEditor(props: { o: OptionDef; n: NodeJson; full: boolean; onSet: (v: unknown) => void; declared?: [number, number]; wired?: boolean }) {
  const { o, n } = props;
  const v = optionValue(n, o.name);
  switch (o.kind) {
    case "number":
      return html`<${NumberField} value=${typeof v === "number" ? v : undefined} step="0.01" onSet=${(x: number | undefined) => props.onSet(x)} />`;
    case "bool":
      return html`<input type="checkbox" checked=${v === true} onChange=${(e: Event) => props.onSet((e.target as HTMLInputElement).checked)} />`;
    case "choice":
    case "ease":
      return html`<select value=${String(v)} onChange=${(e: Event) => props.onSet((e.target as HTMLSelectElement).value)}>
        ${(o.kind === "ease" ? [...EASES] : o.values ?? []).map((x) => html`<option value=${x}>${x}</option>`)}</select>`;
    case "range": {
      const declared = v === "declared";
      const pair = Array.isArray(v) ? (v as number[]) : props.declared ?? [0, 1];
      return html`<span class="range-edit">
        ${o.declared ? html`<label class="declared" title="Take the range its input or its field declares"><input type="checkbox" checked=${declared} onChange=${(e: Event) => props.onSet((e.target as HTMLInputElement).checked ? "declared" : [...pair])} />${props.full || declared ? " declared" : ""}</label>` : ""}
        ${declared
          ? html`<span class=${props.declared || props.wired === false ? "dim" : "warning"}>${declaredText(props.declared, props.wired)}</span>`
          : html`<${NumberField} value=${pair[0]} onSet=${(x: number | undefined) => x !== undefined && props.onSet([x, pair[1]])} /> … <${NumberField} value=${pair[1]} onSet=${(x: number | undefined) => x !== undefined && props.onSet([pair[0], x])} />`}
      </span>`;
    }
    case "numbers":
    case "values":
      return html`<input type="text" class="text-field" value=${valuesText(v)} onChange=${(e: Event) => {
        const t = (e.target as HTMLInputElement).value;
        if (o.kind === "values" && t.trim() === "type") return props.onSet("type");
        const x = numbers(t);
        if (x) props.onSet(o.kind === "values" && x.length === 1 ? x[0] : x);
      }} />`;
    case "keys":
      return props.full ? html`<${KeysEditor} keys=${(v as Key[]) ?? []} span=${n.type === "envelope" ? "seconds" : "unit"} onSet=${props.onSet} />` : html`<${KeysThumb} keys=${(v as Key[]) ?? []} span=${n.type === "envelope" ? "seconds" : "unit"} />`;
    case "stops":
      return props.full ? html`<${StopsEditor} stops=${(v as number[][]) ?? []} onSet=${props.onSet} />` : html`<${GradientBar} stops=${(v as number[][]) ?? []} />`;
    default:
      return html`<span class="dim">${JSON.stringify(v)}</span>`;
  }
}

function spanOf(keys: Key[], span: string): number {
  return span === "seconds" ? Math.max(0.05, ...keys.map((k) => k.t)) : 1;
}

function rangeOf(keys: Key[]): [number, number] {
  const vs = keys.map((k) => k.v);
  const lo = Math.min(0, ...vs);
  const hi = Math.max(1, ...vs);
  return [lo, hi === lo ? lo + 1 : hi];
}

function KeysThumb(props: { keys: Key[]; span: string }) {
  const w = 150;
  const h = 40;
  const end = spanOf(props.keys, props.span);
  const [lo, hi] = rangeOf(props.keys);
  return html`<svg class="keys-thumb" width=${w} height=${h} viewBox=${`0 0 ${w} ${h}`}>
    <path d=${plot((t) => keysAt(props.keys, t * end), w, h, lo, hi)} />
  </svg>`;
}

/** The keys of a curve, dragged; a double click adds a key, a key's menu its way to the next. */
export function KeysEditor(props: { keys: Key[]; span: string; onSet: (keys: Key[]) => void; mark?: number }) {
  const w = 260;
  const h = 150;
  const pad = 8;
  const [draft, setDraft] = useState<Key[] | null>(null);
  const [picked, setPicked] = useState(0);
  const dragging = useRef<number | null>(null);
  const keys = draft ?? props.keys;
  const end = spanOf(props.keys, props.span);
  const [lo, hi] = rangeOf(props.keys);
  const X = (t: number) => pad + (t / end) * (w - 2 * pad);
  const Y = (v: number) => h - pad - ((v - lo) / (hi - lo)) * (h - 2 * pad);
  const fromPoint = (e: PointerEvent): [number, number] => {
    const r = (e.currentTarget as SVGElement).getBoundingClientRect();
    const t = ((e.clientX - r.left - pad) / (w - 2 * pad)) * end;
    const v = lo + ((h - pad - (e.clientY - r.top)) / (h - 2 * pad)) * (hi - lo);
    return [Math.round(t * 1000) / 1000, Math.round(v * 1000) / 1000];
  };
  const k = keys[Math.min(picked, keys.length - 1)];
  const setKey = (i: number, next: Partial<Key>) => props.onSet(keys.map((x, j) => (j === i ? { ...x, ...next } : x)));
  return html`<div class="keys-editor">
    <svg class="keys" width=${w} height=${h} viewBox=${`0 0 ${w} ${h}`}
      onPointerMove=${(e: PointerEvent) => { if (dragging.current === null) return; const [t, v] = fromPoint(e); setDraft(moveKey(keys, dragging.current, Math.max(0, props.span === "unit" ? Math.min(1, t) : t), v)); }}
      onPointerUp=${() => { if (dragging.current !== null && draft) props.onSet(draft); dragging.current = null; setDraft(null); }}
      onDblClick=${(e: MouseEvent) => { const [t] = fromPoint(e as unknown as PointerEvent); if (t >= 0 && t <= end) props.onSet(addKey(keys, t)); }}>
      <rect class="frame" x=${pad} y=${pad} width=${w - 2 * pad} height=${h - 2 * pad} />
      <path class="curve" d=${plot((t) => keysAt(keys, t * end), w - 2 * pad, h - 2 * pad, lo, hi, 96)} transform=${`translate(${pad} ${pad})`} />
      ${props.mark !== undefined ? html`<line class="mark" x1=${X(props.mark)} x2=${X(props.mark)} y1=${pad} y2=${h - pad} />` : ""}
      ${keys.map((x, i) => html`<circle class=${`handle ${i === picked ? "picked" : ""}`} cx=${X(x.t)} cy=${Y(x.v)} r="5"
        onPointerDown=${(e: PointerEvent) => { e.stopPropagation(); (e.currentTarget as Element).parentElement?.setPointerCapture?.(e.pointerId); dragging.current = i; setPicked(i); }} />`)}
    </svg>
    ${k
      ? html`<div class="key-fields">
          <label>t <${NumberField} value=${k.t} onSet=${(x: number | undefined) => x !== undefined && props.onSet(moveKey(keys, picked, x, k.v))} /></label>
          <label>v <${NumberField} value=${k.v} onSet=${(x: number | undefined) => x !== undefined && setKey(picked, { v: x })} /></label>
          <label>in <${NumberField} value=${k.in ?? 0} onSet=${(x: number | undefined) => setKey(picked, { in: x ?? 0 })} /></label>
          <label>out <${NumberField} value=${k.out ?? 0} onSet=${(x: number | undefined) => setKey(picked, { out: x ?? 0 })} /></label>
          <label>to next <select value=${k.to ?? "smooth"} onChange=${(e: Event) => setKey(picked, { to: (e.target as HTMLSelectElement).value })}>${["smooth", "linear", "step"].map((x) => html`<option value=${x}>${x}</option>`)}</select></label>
          <button class="link" disabled=${keys.length <= 1} onClick=${() => { props.onSet(keys.filter((_, j) => j !== picked)); setPicked(0); }}>Remove key</button>
        </div>`
      : ""}
    <p class="dim">Drag a key; double-click to add one. ${keys.length} of 16.</p>
  </div>`;
}

function GradientBar(props: { stops: number[][] }) {
  const s = props.stops;
  const css2 = s.map((x) => `${css(x.slice(1))} ${(x[0] * 100).toFixed(1)}%`).join(", ");
  return html`<div class="gradient-bar" style=${`background: linear-gradient(to right, ${css2 || "transparent"})`}></div>`;
}

const hex = (c: number[]) => `#${c.slice(0, 3).map((x) => Math.round(Math.min(1, Math.max(0, x)) * 255).toString(16).padStart(2, "0")).join("")}`;
const fromHex = (h: string): number[] => [1, 3, 5].map((i) => parseInt(h.slice(i, i + 2), 16) / 255);

/** A gradient's stops: each dragged along the bar, its colour chosen, added and removed. */
export function StopsEditor(props: { stops: number[][]; onSet: (stops: number[][]) => void }) {
  const [draft, setDraft] = useState<number[][] | null>(null);
  const dragging = useRef<number | null>(null);
  const stops = draft ?? props.stops;
  const w = 260;
  const sorted = (s: number[][]) => [...s].sort((a, b) => a[0] - b[0]);
  return html`<div class="stops-editor">
    <div class="stops-track" style=${`width:${w}px`}
      onPointerMove=${(e: PointerEvent) => { if (dragging.current === null) return; const r = (e.currentTarget as HTMLElement).getBoundingClientRect(); const t = Math.min(1, Math.max(0, (e.clientX - r.left) / w)); setDraft(stops.map((s, i) => (i === dragging.current ? [Math.round(t * 1000) / 1000, ...s.slice(1)] : s))); }}
      onPointerUp=${() => { if (draft) props.onSet(sorted(draft)); dragging.current = null; setDraft(null); }}>
      <${GradientBar} stops=${sorted(stops)} />
      ${stops.map((s, i) => html`<span class="stop" style=${`left:${s[0] * w}px; background:${css(s.slice(1))}`}
        onPointerDown=${(e: PointerEvent) => { e.stopPropagation(); (e.currentTarget as Element).parentElement?.setPointerCapture?.(e.pointerId); dragging.current = i; }}></span>`)}
    </div>
    <table class="compact stops"><tbody>${props.stops.map((s, i) => html`<tr>
      <td><${NumberField} value=${s[0]} onSet=${(x: number | undefined) => x !== undefined && props.onSet(sorted(props.stops.map((y, j) => (j === i ? [x, ...y.slice(1)] : y))))} /></td>
      <td><input type="color" value=${hex(s.slice(1))} onChange=${(e: Event) => props.onSet(props.stops.map((y, j) => (j === i ? [y[0], ...fromHex((e.target as HTMLInputElement).value), y[4]] : y)))} /></td>
      <td>alpha <${NumberField} value=${s[4]} onSet=${(x: number | undefined) => x !== undefined && props.onSet(props.stops.map((y, j) => (j === i ? [...y.slice(0, 4), x] : y)))} /></td>
      <td><button class="link" disabled=${props.stops.length <= 2} onClick=${() => props.onSet(props.stops.filter((_, j) => j !== i))}>Remove</button></td></tr>`)}</tbody></table>
    <button class="link" disabled=${props.stops.length >= 8} onClick=${() => {
      const t = 0.5;
      props.onSet(sorted([...props.stops, [t, ...gradientAt(props.stops, t)]]));
    }}>Add a stop</button>
  </div>`;
}

/** An envelope's shape drawn from its options, with a mark where the probed stream is. */
function EnvelopeView(props: { n: NodeJson; probe: GraphProbe | null }) {
  const { n } = props;
  const w = 260;
  const h = 90;
  const o = (name: string) => optionValue(n, name);
  const s: Stages = {
    attack: Number(o("attack") ?? 0),
    attackEase: String(o("attackEase") ?? "linear"),
    decay: Number(o("decay") ?? 0),
    decayEase: String(o("decayEase") ?? "linear"),
    sustain: Number(o("sustain") ?? 1),
    hold: n.type === "envelope" ? Number(o("hold") ?? 0) : 0,
    release: Number(o("release") ?? 0),
    releaseEase: String(o("releaseEase") ?? "linear"),
  };
  if (n.type === "envelope" && o("mode") === "keys") return html``;
  const tracked = n.type === "trackedEnvelope";
  // A tracked envelope is drawn held for a while at its sustain, then released.
  const live = tracked ? Math.max(0.2, (s.attack + s.decay) * 1.5) : 0;
  const length = tracked ? live + s.release : pulseLength(s);
  const total = Math.max(0.05, length * 1.05);
  const f = (t: number) => {
    const age = t * total;
    if (!tracked) return pulseAt(s, age);
    return age < live ? ads(s, age) : trackedRelease(s, live, age - live);
  };
  const p = props.probe;
  const mark = p && p.stream !== null && !tracked ? Math.min(1, p.age / total) : null;
  return html`<svg class="envelope" width=${w} height=${h} viewBox=${`0 0 ${w} ${h}`}>
    <path class="curve" d=${plot(f, w, h - 4, 0, 1, 128)} transform="translate(0 2)" />
    ${tracked ? html`<line class="release-at" x1=${(live / total) * w} x2=${(live / total) * w} y1="0" y2=${h} />` : ""}
    ${mark !== null ? html`<line class="mark" x1=${mark * w} x2=${mark * w} y1="0" y2=${h} />` : ""}
    <text x="4" y=${h - 4}>${total.toFixed(2)} s${tracked ? ", released at the line" : ""}</text>
  </svg>`;
}

// ------------------------------------------------------------------------------- nodes

interface Live {
  values: Map<string, number[]>;
  ranges: Map<string, [number, number]>;
}

function PortValue(props: { v: number[] | undefined; range?: [number, number] }) {
  if (!props.v) return html``;
  const v = props.v;
  const r = props.range;
  const bar = r && v.length === 1 ? Math.min(1, Math.max(0, (v[0] - r[0]) / (r[1] - r[0] || 1))) : null;
  return html`<span class="live-value" title=${v.map(fmt).join(", ")}>${v.length === 4 && r && r[0] === 0 && r[1] === 1 ? html`<span class="swatch" style=${`background:${css(v)}`}></span>` : v.map(fmt).join(" ")}${bar !== null ? html`<span class="bar"><span style=${`width:${(bar * 100).toFixed(0)}%`}></span></span>` : ""}</span>`;
}

function rangeText(p: Port): string {
  return Array.isArray(p.range) ? ` ${fmt(p.range[0])}…${fmt(p.range[1])}` : "";
}

function inputValue(n: NodeJson, p: Port): string {
  const v = n.inputs?.[p.name] ?? p.default;
  return valuesText(v);
}

function NodeBox(props: {
  n: NodeJson;
  ends: Ends;
  selected: boolean;
  errors: GraphError[]; warnings: GraphError[];
  wired: Set<string>;
  live: Live;
  worked: boolean;
  offset: [number, number] | null;
  dragType: { type: string; input: boolean; from: string } | null;
  onOption: (id: string, name: string, v: unknown) => void;
  onInput: (id: string, name: string, v: unknown) => void;
  declared: (n: NodeJson, option: string) => [number, number] | undefined;
  fed: (n: NodeJson, option: string) => boolean;
}) {
  const { n, ends } = props;
  const d = nodeDef(n.type);
  const ports = portsOf(n, ends);
  const [x, y] = n.at ?? [0, 0];
  const at = props.offset ? [x + props.offset[0], y + props.offset[1]] : [x, y];
  const nodeErrors = props.errors.filter((e) => !e.port);
  const portError = (p: string) => props.errors.filter((e) => e.port === p);
  const rows = Math.max(1, ports.inputs.length, ports.outputs.length);
  const typed = d?.typed ? typedOf(n, d) : undefined;
  const can = (p: Port, input: boolean) => {
    const t = props.dragType;
    return t && t.input !== input && t.type === p.type && splitPort(t.from)?.[0] !== n.id;
  };
  const cls = ["gnode", props.selected ? "selected" : "", nodeErrors.length > 0 ? "has-error" : "", d ? "" : "unknown", props.worked ? "" : "idle"].join(" ");
  return html`<div class=${cls} data-node=${n.id} style=${`left:${at[0]}px; top:${at[1]}px; width:${NODE_WIDTH}px; height:${nodeHeight(n, ends)}px`}>
    <div class="gnode-head" data-warnings=${props.warnings.length} style=${`border-top-color:${CATEGORY_COLOURS[d?.category ?? ""] ?? "#888"}`} title=${[...nodeErrors, ...props.warnings].map((e) => `${e.code}: ${e.text}`).join("\n")}>
      <span class="title">${d?.title ?? n.type}</span><span class="id">${n.id}</span>
      ${nodeErrors.length > 0 ? html`<span class="error-badge">${nodeErrors[0].code}</span>` : props.warnings.length > 0 ? html`<span class="error-badge warning-badge">${props.warnings[0].code}</span>` : ""}
    </div>
    <div class="gnode-options">
      ${d?.typed ? html`<div class="opt" style=${`height:${OPTION_ROW}px`}><span class="opt-name">type</span>
        <select value=${typed} onChange=${(e: Event) => props.onOption(n.id, "type", (e.target as HTMLSelectElement).value)}>${d.typed.types.map((t) => html`<option value=${t}>${t}</option>`)}</select></div>` : ""}
      ${shownOptions(n).map((o) => html`<div class=${`opt opt-${o.kind}`} style=${`height:${optionHeight(o)}px`}><span class="opt-name">${o.name}</span>
        <${OptionEditor} o=${o} n=${n} full=${false} declared=${props.declared(n, o.name)} wired=${props.fed(n, o.name)} onSet=${(v: unknown) => props.onOption(n.id, o.name, v)} /></div>`)}
    </div>
    <div class="gnode-ports">
      ${Array.from({ length: rows }, (_, i) => {
        const a = ports.inputs[i];
        const b = ports.outputs[i];
        const aRef = a ? `${n.id}.${a.name}` : "";
        const bRef = b ? `${n.id}.${b.name}` : "";
        const aErr = a ? portError(a.name) : [];
        const bErr = b ? portError(b.name) : [];
        return html`<div class="port-row" style=${`height:${PORT_ROW}px`}>
          ${a
            ? html`<span class="port in">
                <span class=${`dot ${props.wired.has(aRef) ? "wired" : ""} ${aErr.length ? "error" : ""} ${can(a, true) ? "can-take" : ""}`} data-port=${aRef} data-input="1" data-type=${a.type} style=${`--c:${colourOf(a.type)}`} title=${`${a.type}${aErr.map((e) => `\n${e.code}: ${e.text}`).join("")}`}></span>
                <span class="port-name">${a.name}</span>
                ${a.mode ? html`<span class="mode">${a.mode}${rangeText(a)}</span>` : ""}
                ${!props.wired.has(aRef) && !a.mode ? html`<input class="in-value" type="text" value=${inputValue(n, a)} onChange=${(e: Event) => {
                  const t = (e.target as HTMLInputElement).value;
                  if (t.trim() === "") return props.onInput(n.id, a.name, undefined);
                  const v = numbers(t);
                  if (v) props.onInput(n.id, a.name, v.length === 1 ? v[0] : v);
                }} />` : ""}
                ${a.mode && !props.wired.has(aRef) && n.inputs?.[a.name] !== undefined ? html`<span class="fixed-value">= ${valuesText(n.inputs[a.name])}</span>` : ""}
              </span>`
            : html`<span class="port in"></span>`}
          ${b
            ? html`<span class="port out">
                <${PortValue} v=${props.live.values.get(bRef)} range=${props.live.ranges.get(bRef)} />
                ${b.mode ? html`<span class="mode">${b.mode}${rangeText(b)}</span>` : ""}
                <span class="port-name">${b.name}</span>
                <span class=${`dot ${props.wired.has(bRef) ? "wired" : ""} ${bErr.length ? "error" : ""} ${can(b, false) ? "can-take" : ""}`} data-port=${bRef} data-input="0" data-type=${b.type} style=${`--c:${colourOf(b.type)}`} title=${`${b.type}${bErr.map((e) => `\n${e.code}: ${e.text}`).join("")}`}></span>
              </span>`
            : html`<span class="port out"></span>`}
        </div>`;
      })}
    </div>
  </div>`;
}

// ------------------------------------------------------------------------------- the panel

function NodePanel(props: { n: NodeJson; errors: GraphError[]; warnings: GraphError[]; probe: GraphProbe | null; live: Live; ends: Ends; trace: number[]; tracePort: string | null; onOption: (name: string, v: unknown) => void; onRemove: () => void; declared: (option: string) => [number, number] | undefined; fed: (option: string) => boolean }) {
  const { n } = props;
  const d = nodeDef(n.type);
  const ports = portsOf(n, props.ends);
  return html`<div class="node-panel" data-panel-node=${n.id}>
    <h3>${d?.title ?? n.type} <span class="dim">${n.id}</span></h3>
    ${!d ? html`<p class="problem">A node of a type the catalogue does not have: kept as it is.</p>` : ""}
    ${props.errors.length > 0 ? html`<ul class="route-errors">${props.errors.map((e) => html`<li><span class="problem">${e.code}</span> ${e.port ? html`<b>${e.port}</b> ` : ""}${e.text}</li>`)}</ul>` : ""}
    ${props.warnings.length > 0 ? html`<ul class="route-errors route-warnings">${props.warnings.map((e) => html`<li><span class="warning">${e.code}</span> ${e.text}</li>`)}</ul>` : ""}
    ${(n.type === "envelope" || n.type === "trackedEnvelope") ? html`<${EnvelopeView} n=${n} probe=${props.probe} />` : ""}
    ${d?.typed ? html`<label class="opt-full">type <select value=${typedOf(n, d)} onChange=${(e: Event) => props.onOption("type", (e.target as HTMLSelectElement).value)}>${d.typed.types.map((t) => html`<option value=${t}>${t}</option>`)}</select></label>` : ""}
    ${shownOptions(n).map((o) => html`<div class=${`opt-full opt-${o.kind}`}><span class="opt-name">${o.name}</span>
      <${OptionEditor} o=${o} n=${n} full=${true} declared=${props.declared(o.name)} wired=${props.fed(o.name)} onSet=${(v: unknown) => props.onOption(o.name, v)} /></div>`)}
    ${ports.outputs.length > 0
      ? html`<table class="compact port-values"><tbody>${ports.outputs.map((p) => {
          const ref = `${n.id}.${p.name}`;
          return html`<tr><td>${p.name}</td><td class="dim">${p.type}</td><td><${PortValue} v=${props.live.values.get(ref)} range=${props.live.ranges.get(ref)} /></td></tr>`;
        })}</tbody></table>`
      : ""}
    ${props.tracePort && props.trace.length > 1 ? html`<${Trace} port=${props.tracePort} values=${props.trace} range=${props.live.ranges.get(props.tracePort)} />` : ""}
    ${n.type !== "source" && n.type !== "destination" ? html`<button class="link" onClick=${props.onRemove}>Remove the node</button>` : ""}
  </div>`;
}

/** The last seconds of the selected port of the probed stream. */
function Trace(props: { port: string; values: number[]; range?: [number, number] }) {
  const w = 260;
  const h = 60;
  const lo = props.range?.[0] ?? Math.min(...props.values);
  const hi = props.range?.[1] ?? Math.max(...props.values);
  const n = props.values.length;
  const d = props.values.map((v, i) => `${i === 0 ? "M" : "L"} ${((i / (n - 1)) * w).toFixed(1)} ${(h - ((v - lo) / (hi - lo || 1)) * h).toFixed(1)}`).join(" ");
  return html`<div class="trace"><span class="dim">${props.port}, the last ${n} summaries</span>
    <svg width=${w} height=${h} viewBox=${`0 0 ${w} ${h}`}><path d=${d} /></svg></div>`;
}

// ------------------------------------------------------------------------------- the view

interface View {
  x: number;
  y: number;
  zoom: number;
}

type Drag =
  | { kind: "nodes"; ids: string[]; start: [number, number]; dx: number; dy: number }
  | { kind: "wire"; from: string; input: boolean; type: string; point: [number, number] }
  | { kind: "pan"; start: [number, number]; view: View }
  | { kind: "box"; start: [number, number]; end: [number, number]; add: boolean };

interface Menu {
  screen: [number, number];
  world: [number, number];
  search: string;
  dropped: { from: string; input: boolean; type: string } | null;
}

export interface GraphViewProps {
  s: HubSummary;
  r: RouteSummary;
  backend: Backend | null;
  act: (command: string, args: Record<string, unknown>) => Promise<boolean>;
  /** The route's graph as `route_graph` answered it: given by tests; fetched otherwise. */
  initial?: RouteGraph | null;
  /** The settings of the route, drawn in the panel when no node is selected. */
  settings: (send: (route: RouteJson) => void) => unknown;
  /** The templates a route can start from (`graph_templates`); those that fit are offered. */
  templates?: GraphFile[];
  /** A graph file to put in the route once its graph is known, as one change that Undo takes back. */
  incoming?: GraphFile | null;
  onTaken?: () => void;
}

/** The route as the window sends it: its settings and the draft graph, no mapping. */
export function routeWithGraph(route: RouteJson, graph: GraphJson): RouteJson {
  const next: RouteJson = { ...route, graph };
  delete next.mapping;
  return next;
}

export function GraphView(props: GraphViewProps) {
  const { s, r, act, backend } = props;
  const name = r.route.name;
  const [info, setInfo] = useState<RouteGraph | null>(props.initial ?? null);
  const [draft, setDraft] = useState<GraphJson | null>(props.initial ? structuredClone(props.initial.graph) : null);
  const taken = useRef(props.initial ? canonical(props.initial.graph) : "");
  // The graphs this view sent lately: one of them fetched back is an echo, not a change made
  // elsewhere, even when a later one was sent since.
  const sent = useRef<string[]>([]);
  const remember = (c: string) => {
    taken.current = c;
    sent.current.push(c);
    if (sent.current.length > 32) sent.current.shift();
  };
  const history = useRef(new History<GraphJson>());
  const [view, setView] = useState<View>({ x: 40, y: 40, zoom: 0.8 });
  const framed = useRef(false);
  const [selection, setSelection] = useState<string[]>([]);
  const [drag, setDrag] = useState<Drag | null>(null);
  const [menu, setMenu] = useState<Menu | null>(null);
  const [tracePort, setTracePort] = useState<string | null>(null);
  const traces = useRef(new Map<string, number[]>());
  const canvas = useRef<HTMLDivElement>(null);
  const pointer = useRef<[number, number]>([200, 150]);
  const [note, setNote] = useState("");

  // What it shows now, and how many graphs tools had sent the route when it was fetched.
  const shown = useRef<GraphJson | null>(null);
  shown.current = draft;
  const sentHere = useRef<number | null>(null);

  // The graph, asked for whenever the route's revision is new.
  useEffect(() => {
    if (!backend) return;
    let gone = false;
    backend.invoke<RouteGraph | null>("route_graph", { name }).then((g) => {
      if (gone || !g) return;
      setInfo(g);
      const c = canonical(g.graph);
      const before = sentHere.current;
      sentHere.current = g.sent ?? 0;
      if (before !== null && sentHere.current > before && c !== taken.current && shown.current) {
        // A tool sent it (Channels.md §4.1): one change, that Undo takes back.
        history.current.push(shown.current);
        remember(c);
        setDraft(structuredClone(g.graph));
        setNote(`'${g.sentBy}' sent this graph. Undo brings the earlier one back.`);
        return;
      }
      if (c !== taken.current && !sent.current.includes(c)) {
        taken.current = c;
        setDraft(structuredClone(g.graph));
        history.current.clear();
      }
    }, () => {});
    return () => {
      gone = true;
    };
  }, [name, r.revision, backend]);

  // The probe, while the view is open.
  useEffect(() => {
    act("watch_graph", { route: name, stream: null });
    return () => {
      act("watch_graph", { route: null, stream: null });
    };
  }, [name]);

  const ends: Ends = {
    from: info?.from.fields.length ? info.from.fields : r.route.from.schema.fields,
    to: info?.to.fields.length ? info.to.fields : r.route.to.schema.fields,
  };
  const g = draft;

  // Frame the graph once it is known and the canvas measured.
  useEffect(() => {
    if (!g || framed.current) return;
    const el = canvas.current;
    const w = el?.clientWidth || 900;
    const h = el?.clientHeight || 560;
    framed.current = true;
    setView(frame(g, ends, w, h));
  }, [g !== null]);

  const probe = s.channels?.graphProbe && s.channels.graphProbe.route === name ? s.channels.graphProbe : null;
  const live: Live = { values: new Map(probe?.values ?? []), ranges: new Map((info?.ports ?? []).filter((p) => p.range).map((p) => [p.port, p.range!])) };
  // The trace of the selected port: a value a summary, the last 120.
  if (tracePort) {
    const v = live.values.get(tracePort)?.[0];
    const list = traces.current.get(tracePort) ?? [];
    if (v !== undefined && probe) {
      list.push(v);
      if (list.length > 120) list.shift();
      traces.current.set(tracePort, list);
    }
  }
  const readOnly = !!info && info.earlier && !info.known;
  const errors = info?.errors ?? [];
  const warnings = info?.warnings ?? [];
  const worked = new Set(info?.order ?? []);

  const commit = (next: GraphJson, why = "") => {
    if (!g || readOnly) return;
    history.current.push(g);
    setDraft(next);
    remember(canonical(next));
    const route = routeWithGraph({ ...r.route }, next);
    // A route of the earlier form keeps its manner of work: at tick 0 when its graph is of time.
    if (info?.earlier && r.form === "mapping") route.tick = info.time ? 0 : (r.route.tick ?? 100);
    // A node of time put in a route that does not tick makes it tick (Graphs.md §6.3): a filter
    // or an envelope, not the stream's age, which a route at tick 0 reads at each record.
    if ((route.tick ?? 100) === 0 && needsTicks(next) && !needsTicks(g)) {
      route.tick = 100;
      why = why || "The route now ticks 100 times a second, for its node of time.";
    }
    setNote(why);
    act("set_route", { route });
  };
  // Files (Graphs.md §10). A template or a file imported replaces the draft, as one change that
  // Undo takes back; one made for other schemas is bound as a session is, its missing ports
  // shown.
  const fitting = (props.templates ?? []).filter((t) => templateFits(t, ends));
  const useFile = (f: GraphFile, what: string) => {
    if (!g || readOnly) return;
    setSelection([]);
    commit(graphOf(f), templateFits(f, ends) ? `${what} '${f.name}'.` : `${what} '${f.name}': made for other channels, so some of its ports may be missing here.`);
  };
  // The file of the route's name, taken in the Routes tab: once the graph is known.
  const incoming = props.incoming ?? null;
  useEffect(() => {
    if (!incoming || !g || !info) return;
    if (readOnly) setNote(`'${incoming.name}' was not taken: the route's channels are not known yet.`);
    else useFile(incoming, "Imported");
    props.onTaken?.();
  }, [incoming, g !== null, info !== null]);
  const importFile = async () => {
    try {
      const f = await backend?.invoke<GraphFile | null>("import_graph_dialog");
      if (f) useFile(f, "Imported");
    } catch (problem) {
      setNote(String(problem));
    }
  };
  const exportFile = async () => {
    try {
      const path = await backend?.invoke<string | null>("export_graph_dialog", { route: name });
      if (path) setNote(`Written to ${path}.`);
    } catch (problem) {
      setNote(String(problem));
    }
  };
  const undo = () => {
    if (!g) return;
    setNote("");
    const b = history.current.undo(g);
    if (b) {
      setDraft(b);
      remember(canonical(b));
      act("set_route", { route: routeWithGraph({ ...r.route }, b) });
    }
  };
  const redo = () => {
    if (!g) return;
    setNote("");
    const a = history.current.redo(g);
    if (a) {
      setDraft(a);
      remember(canonical(a));
      act("set_route", { route: routeWithGraph({ ...r.route }, a) });
    }
  };

  const toWorld = (clientX: number, clientY: number): [number, number] => {
    const rect = canvas.current?.getBoundingClientRect();
    const sx = clientX - (rect?.left ?? 0);
    const sy = clientY - (rect?.top ?? 0);
    return [(sx - view.x) / view.zoom, (sy - view.y) / view.zoom];
  };
  const toScreen = (clientX: number, clientY: number): [number, number] => {
    const rect = canvas.current?.getBoundingClientRect();
    return [clientX - (rect?.left ?? 0), clientY - (rect?.top ?? 0)];
  };
  const openMenu = (clientX: number, clientY: number, dropped: Menu["dropped"] = null) => {
    if (readOnly) return;
    setMenu({ screen: toScreen(clientX, clientY), world: toWorld(clientX, clientY), search: "", dropped });
  };
  const pick = (type: string) => {
    if (!g || !menu) return;
    const d = nodeDef(type);
    const dropped = menu.dropped;
    // A wire dropped from an output asks for a node with an input of its type, and the reverse.
    const f = d && dropped ? fits(d, dropped.type, !dropped.input) : null;
    const added = addNode(g, type, menu.world, f?.typed ? { type: f.typed } : undefined);
    let next = added.graph;
    if (dropped && f) next = dropped.input ? connect(next, `${added.id}.${f.port}`, dropped.from) : connect(next, dropped.from, `${added.id}.${f.port}`);
    commit(next);
    setSelection([added.id]);
    setMenu(null);
  };
  const selectAll = () => g && setSelection(g.nodes.map((n) => n.id));
  const removeSelected = () => {
    if (!g) return;
    const ids = selection.filter((id) => !["source", "destination"].includes(g.nodes.find((n) => n.id === id)?.type ?? ""));
    if (ids.length === 0) return;
    commit(removeNodes(g, ids));
    setSelection([]);
  };
  const duplicate = () => {
    if (!g || selection.length === 0) return;
    const p = paste(g, copyOf(g, selection), 30, 30);
    commit(p.graph);
    setSelection(p.ids);
  };
  const frameAll = () => {
    if (!g) return;
    const el = canvas.current;
    setView(frame(g, ends, el?.clientWidth || 900, el?.clientHeight || 560));
  };

  const onKeyDown = (e: KeyboardEvent) => {
    if ((e.target as HTMLElement).closest("input, select, textarea")) return;
    const cmd = e.metaKey || e.ctrlKey;
    if (e.key === " ") {
      e.preventDefault();
      const rect = canvas.current?.getBoundingClientRect();
      openMenu((rect?.left ?? 0) + pointer.current[0], (rect?.top ?? 0) + pointer.current[1]);
    } else if (e.key === "Escape") {
      setMenu(null);
      setSelection([]);
    } else if (e.key === "Delete" || e.key === "Backspace") {
      e.preventDefault();
      removeSelected();
    } else if (cmd && e.key.toLowerCase() === "z") {
      e.preventDefault();
      if (e.shiftKey) redo();
      else undo();
    } else if (cmd && e.key.toLowerCase() === "y") {
      e.preventDefault();
      redo();
    } else if (cmd && e.key.toLowerCase() === "d") {
      e.preventDefault();
      duplicate();
    } else if (cmd && e.key.toLowerCase() === "c") {
      if (g && selection.length > 0) clipboard = copyOf(g, selection);
    } else if (cmd && e.key.toLowerCase() === "v") {
      if (g && clipboard && !readOnly) {
        const [wx, wy] = [(pointer.current[0] - view.x) / view.zoom, (pointer.current[1] - view.y) / view.zoom];
        const [x0, y0] = clipboard.nodes.reduce(([a, b], n) => [Math.min(a, n.at?.[0] ?? 0), Math.min(b, n.at?.[1] ?? 0)], [Infinity, Infinity]);
        const p = paste(g, clipboard, Math.round(wx - x0), Math.round(wy - y0));
        commit(p.graph);
        setSelection(p.ids);
      }
    } else if (cmd && e.key.toLowerCase() === "a") {
      e.preventDefault();
      selectAll();
    } else if (e.key.toLowerCase() === "f") {
      frameAll();
    }
  };

  const onPointerDown = (e: PointerEvent) => {
    const t = e.target as HTMLElement;
    if (t.closest("input, select, textarea, button, .gmenu, .keys-editor, .stops-editor")) return;
    if (!g) return;
    canvas.current?.focus({ preventScroll: true });
    setMenu(null);
    const port = t.closest<HTMLElement>("[data-port]");
    if (port && !readOnly) {
      const ref = port.dataset.port!;
      const input = port.dataset.input === "1";
      canvas.current?.setPointerCapture?.(e.pointerId);
      // From an input with a wire: the wire is taken up from its output.
      const existing = input ? g.wires.find((w) => w.to === ref) : undefined;
      if (existing) {
        commit(disconnect(g, ref));
        const type = portType(g, ends, existing.from, false) ?? port.dataset.type!;
        setDrag({ kind: "wire", from: existing.from, input: false, type, point: toWorld(e.clientX, e.clientY) });
      } else {
        setDrag({ kind: "wire", from: ref, input, type: port.dataset.type!, point: toWorld(e.clientX, e.clientY) });
      }
      return;
    }
    const node = t.closest<HTMLElement>("[data-node]");
    if (node) {
      const id = node.dataset.node!;
      const ids = e.shiftKey ? (selection.includes(id) ? selection.filter((x) => x !== id) : [...selection, id]) : selection.includes(id) ? selection : [id];
      setSelection(ids);
      if (t.closest(".gnode-head") && !readOnly) {
        canvas.current?.setPointerCapture?.(e.pointerId);
        setDrag({ kind: "nodes", ids, start: toWorld(e.clientX, e.clientY), dx: 0, dy: 0 });
      }
      return;
    }
    canvas.current?.setPointerCapture?.(e.pointerId);
    if (e.button === 1 || e.altKey || e.button === 2) {
      setDrag({ kind: "pan", start: [e.clientX, e.clientY], view });
    } else {
      const p = toWorld(e.clientX, e.clientY);
      if (!e.shiftKey) setSelection([]);
      setDrag({ kind: "box", start: p, end: p, add: e.shiftKey });
    }
  };
  const onPointerMove = (e: PointerEvent) => {
    pointer.current = toScreen(e.clientX, e.clientY);
    if (!drag) return;
    if (drag.kind === "nodes") {
      const [x, y] = toWorld(e.clientX, e.clientY);
      setDrag({ ...drag, dx: x - drag.start[0], dy: y - drag.start[1] });
    } else if (drag.kind === "wire") {
      setDrag({ ...drag, point: toWorld(e.clientX, e.clientY) });
    } else if (drag.kind === "pan") {
      setView({ ...drag.view, x: drag.view.x + e.clientX - drag.start[0], y: drag.view.y + e.clientY - drag.start[1] });
    } else if (drag.kind === "box") {
      setDrag({ ...drag, end: toWorld(e.clientX, e.clientY) });
    }
  };
  const onPointerUp = (e: PointerEvent) => {
    if (!drag || !g) return setDrag(null);
    if (drag.kind === "nodes" && (Math.abs(drag.dx) > 1 || Math.abs(drag.dy) > 1)) {
      commit(moveNodes(g, drag.ids, drag.dx, drag.dy));
    } else if (drag.kind === "wire") {
      const under = (typeof document !== "undefined" ? document.elementFromPoint(e.clientX, e.clientY) : null) as HTMLElement | null;
      const port = under?.closest<HTMLElement>("[data-port]");
      if (port) {
        const ref = port.dataset.port!;
        const input = port.dataset.input === "1";
        const sameNode = splitPort(ref)?.[0] === splitPort(drag.from)?.[0];
        if (input !== drag.input && port.dataset.type === drag.type && !sameNode) {
          commit(input ? connect(g, drag.from, ref) : connect(g, ref, drag.from));
        } else if (port.dataset.type !== drag.type) {
          setNote(`A ${drag.type} port joins only a ${drag.type} port.`);
        }
      } else {
        openMenu(e.clientX, e.clientY, { from: drag.from, input: drag.input, type: drag.type });
      }
    } else if (drag.kind === "box") {
      const [x0, x1] = [Math.min(drag.start[0], drag.end[0]), Math.max(drag.start[0], drag.end[0])];
      const [y0, y1] = [Math.min(drag.start[1], drag.end[1]), Math.max(drag.start[1], drag.end[1])];
      if (x1 - x0 > 4 || y1 - y0 > 4) {
        const inside = g.nodes.filter((n) => {
          const [x, y] = n.at ?? [0, 0];
          return x < x1 && x + NODE_WIDTH > x0 && y < y1 && y + nodeHeight(n, ends) > y0;
        });
        setSelection(drag.add ? [...new Set([...selection, ...inside.map((n) => n.id)])] : inside.map((n) => n.id));
      }
    }
    setDrag(null);
  };
  const onWheel = (e: WheelEvent) => {
    e.preventDefault();
    if (e.ctrlKey || e.metaKey) {
      const [sx, sy] = toScreen(e.clientX, e.clientY);
      const zoom = Math.min(2, Math.max(0.2, view.zoom * Math.exp(-e.deltaY * 0.01)));
      setView({ zoom, x: sx - ((sx - view.x) / view.zoom) * zoom, y: sy - ((sy - view.y) / view.zoom) * zoom });
    } else {
      setView({ ...view, x: view.x - e.deltaX, y: view.y - e.deltaY });
    }
  };

  if (!g) return html`<section class="graph-view" data-graph=${name}><p class="dim">Asking the hub for the graph…</p></section>`;

  const wired = new Set<string>();
  for (const w of g.wires) {
    wired.add(w.from);
    wired.add(w.to);
  }
  const offsetOf = (id: string): [number, number] | null => (drag?.kind === "nodes" && drag.ids.includes(id) ? [drag.dx, drag.dy] : null);
  const placed = (n: NodeJson): NodeJson => {
    const o = offsetOf(n.id);
    return o ? { ...n, at: [(n.at?.[0] ?? 0) + o[0], (n.at?.[1] ?? 0) + o[1]] } : n;
  };
  const byId = new Map(g.nodes.map((n) => [n.id, placed(n)]));
  const wireError = (to: string) => errors.some((e) => e.node && e.port && `${e.node}.${e.port}` === to);
  const declaredOf = (n: NodeJson, option: string): [number, number] | undefined => {
    // The range a `declared` option takes: of what feeds the node, or of the field it writes.
    if (option === "in") {
      const w = g.wires.find((x) => x.to === `${n.id}.value`);
      return w ? live.ranges.get(w.from) : undefined;
    }
    if (option === "out") {
      const w = g.wires.find((x) => x.from === `${n.id}.value` && splitPort(x.to)?.[0] === g.nodes.find((m) => m.type === "destination")?.id);
      const f = w ? ends.to.find((x) => x.name === splitPort(w.to)?.[1]) : undefined;
      return f?.range;
    }
    return undefined;
  };
  /** True when something feeds the option's port, or it feeds something: only then is a missing range a warning. */
  const wiredOf = (n: NodeJson, option: string): boolean =>
    option === "in" ? g.wires.some((x) => x.to === `${n.id}.value`) : option === "out" ? g.wires.some((x) => x.from === `${n.id}.value`) : true;
  const selected = selection.length === 1 ? g.nodes.find((n) => n.id === selection[0]) : undefined;
  const routeErrors = errors.filter((e) => !e.node);
  const dragType = drag?.kind === "wire" ? { type: drag.type, input: drag.input, from: drag.from } : null;
  const box = drag?.kind === "box" ? drag : null;
  const sendRoute = (route: RouteJson) => act("set_route", { route: g && !(info?.earlier && r.form === "mapping") ? routeWithGraph(route, g) : route });

  return html`<section class="graph-view" data-graph=${name}>
    <div class="graph-toolbar">
      <button class="add-node" disabled=${readOnly} onClick=${() => { const rect = canvas.current?.getBoundingClientRect(); openMenu((rect?.left ?? 0) + 120, (rect?.top ?? 0) + 60); }}>Add a node</button>
      <button onClick=${frameAll} title="F">Frame all</button>
      <button class="undo" disabled=${!history.current.canUndo} onClick=${undo} title="⌘Z">Undo</button>
      <button class="redo" disabled=${!history.current.canRedo} onClick=${redo} title="⇧⌘Z">Redo</button>
      <select class="templates" disabled=${readOnly || fitting.length === 0} title="Replace the graph with a template that fits the route's channels" value="" onChange=${(e: Event) => {
        const el = e.target as HTMLSelectElement;
        const t = fitting.find((x) => x.name === el.value);
        el.value = "";
        if (t) useFile(t, "From the template");
      }}>
        <option value="">${fitting.length === 0 ? "No template fits" : "Templates…"}</option>
        ${fitting.map((t) => html`<option value=${t.name}>${t.name}</option>`)}
      </select>
      <button class="import" disabled=${readOnly} onClick=${importFile} title="Replace the graph with one from a file">Import…</button>
      <button class="export" onClick=${exportFile} title="Write the graph to a file, with its channels' schemas">Export…</button>
      <span class="dim graph-facts">${g.nodes.length} nodes, ${g.wires.length} wires${info?.time ? ", of time" : ""}${info?.holds ? ", holds" : ""}${info && !info.live ? ", checked against the schemas it kept" : ""}</span>
      ${note ? html`<span class="graph-note">${note}</span>` : ""}
      <span class="spacer"></span>
      ${probe ? html`<span class="probe-state">${probe.stream === null ? "no stream in flight" : `stream ${probe.stream}, ${probe.age.toFixed(2)} s${probe.ended ? ", in its tail" : ""}`}</span>` : ""}
    </div>
    ${readOnly ? html`<p class="problem">This route holds assignments (Phase 3), and one of its channels has not been seen: it is shown, and is edited once both are known, so that nothing of it is lost.</p>` : ""}
    ${info?.earlier && !readOnly ? html`<p class="dim earlier-note">This route was written as assignments (Phase 3) and is shown as the graph the hub works. The first change saves it as a graph.</p>` : ""}
    <div class="graph-body">
      <div class=${`graph-canvas ${drag?.kind === "pan" ? "panning" : ""}`} ref=${canvas} tabIndex=${0}
        onPointerDown=${onPointerDown} onPointerMove=${onPointerMove} onPointerUp=${onPointerUp} onWheel=${onWheel} onKeyDown=${onKeyDown}
        onContextMenu=${(e: MouseEvent) => { e.preventDefault(); if (!drag || drag.kind === "pan") openMenu(e.clientX, e.clientY); }}
        style=${`background-size:${24 * view.zoom}px ${24 * view.zoom}px; background-position:${view.x}px ${view.y}px`}>
        <div class="graph-world" style=${`transform: translate(${view.x}px, ${view.y}px) scale(${view.zoom})`}>
          <svg class="wires" width="1" height="1">
            ${g.wires.map((w) => {
              const f = splitPort(w.from);
              const t = splitPort(w.to);
              const a = f && byId.get(f[0]) ? portPoint(byId.get(f[0])!, ends, f[1], false) : null;
              const b = t && byId.get(t[0]) ? portPoint(byId.get(t[0])!, ends, t[1], true) : null;
              if (!a || !b) return "";
              const type = portType(g, ends, w.from, false) ?? "float";
              return html`<path class=${`wire ${wireError(w.to) ? "error" : ""} ${worked.has(f![0]) || byId.get(f![0])?.type === "source" ? "" : "idle"}`} data-wire=${`${w.from}>${w.to}`} d=${pathOf(a, b)} style=${`stroke:${colourOf(type)}`} />`;
            })}
            ${drag?.kind === "wire"
              ? (() => {
                  const s2 = splitPort(drag.from);
                  const n = s2 ? byId.get(s2[0]) : undefined;
                  const p = n ? portPoint(n, ends, s2![1], drag.input) : null;
                  if (!p) return "";
                  return html`<path class="wire pending" d=${drag.input ? pathOf(drag.point, p) : pathOf(p, drag.point)} style=${`stroke:${colourOf(drag.type)}`} />`;
                })()
              : ""}
          </svg>
          ${g.nodes.map((n) => html`<${NodeBox} key=${n.id} n=${n} ends=${ends} selected=${selection.includes(n.id)} errors=${errors.filter((e) => e.node === n.id)} warnings=${warnings.filter((e) => e.node === n.id)} wired=${wired} live=${live}
            worked=${worked.has(n.id) || n.type === "source" || n.type === "destination" || !info} offset=${offsetOf(n.id)} dragType=${dragType}
            declared=${declaredOf}
            fed=${wiredOf}
            onOption=${(id: string, o: string, v: unknown) => commit(setOption(g, id, o, v))}
            onInput=${(id: string, p: string, v: unknown) => commit(setInput(g, id, p, v))} />`)}
          ${box ? html`<div class="select-box" style=${`left:${Math.min(box.start[0], box.end[0])}px; top:${Math.min(box.start[1], box.end[1])}px; width:${Math.abs(box.end[0] - box.start[0])}px; height:${Math.abs(box.end[1] - box.start[1])}px`}></div>` : ""}
        </div>
        ${menu ? html`<${NodeMenu} menu=${menu} g=${g} area=${[canvas.current?.clientWidth ?? 800, canvas.current?.clientHeight ?? 600]} onSearch=${(search: string) => setMenu({ ...menu, search })} onPick=${pick} onClose=${() => setMenu(null)} />` : ""}
      </div>
      <aside class="graph-panel">
        ${selected
          ? html`<${NodePanel} n=${selected} ends=${ends} errors=${errors.filter((e) => e.node === selected.id)} warnings=${warnings.filter((e) => e.node === selected.id)} probe=${probe} live=${live}
              trace=${tracePort ? traces.current.get(tracePort) ?? [] : []} tracePort=${tracePort && splitPort(tracePort)?.[0] === selected.id ? tracePort : null}
              declared=${(o: string) => declaredOf(selected, o)}
              fed=${(o: string) => wiredOf(selected, o)}
              onOption=${(o: string, v: unknown) => commit(setOption(g, selected.id, o, v))}
              onRemove=${() => { commit(removeNodes(g, [selected.id])); setSelection([]); }} />
            <p class="dim">Trace <select class="trace-port" value=${tracePort ?? ""} onChange=${(e: Event) => setTracePort((e.target as HTMLSelectElement).value || null)}>
              <option value="">no port</option>${portsOf(selected, ends).outputs.map((p) => html`<option value=${`${selected.id}.${p.name}`}>${p.name}</option>`)}</select></p>`
          : html`${routeErrors.length > 0 ? html`<ul class="route-errors">${routeErrors.map((e) => html`<li><span class="problem">${e.code}</span> ${e.text}</li>`)}</ul>` : ""}
            ${props.settings(sendRoute)}
            ${selection.length > 1 ? html`<p class="dim">${selection.length} nodes selected: ⌘D duplicates, ⌫ removes.</p>` : ""}
            <p class="dim help">Right-click or space: add a node. Drag from a port: a wire; drop it on nothing: a node for it. Drag the canvas: select; with ⌥ or the middle button: move. ⌘ and the wheel, or a pinch: zoom. F: frame all. ⌘Z, ⇧⌘Z, ⌘C, ⌘V, ⌘D, ⌫.</p>`}
      </aside>
    </div>
  </section>`;
}

function pathOf(a: [number, number], b: [number, number]): string {
  const dx = Math.max(40, Math.abs(b[0] - a[0]) * 0.5);
  return `M ${a[0]} ${a[1]} C ${a[0] + dx} ${a[1]}, ${b[0] - dx} ${b[1]}, ${b[0]} ${b[1]}`;
}

/** The menu's width and greatest height, as styles.css draws it (.gmenu). */
const MENU_SIZE: [number, number] = [230, 360];

function NodeMenu(props: { menu: Menu; g: GraphJson; area: [number, number]; onSearch: (s: string) => void; onPick: (type: string) => void; onClose: () => void }) {
  const { menu } = props;
  const groups = menuOf(menu.search, menu.dropped ? { type: menu.dropped.type, input: !menu.dropped.input } : null, props.g);
  const first = groups[0]?.nodes[0];
  // Kept inside the canvas: near its right or bottom edge the menu opens to the left or above.
  const [w, h] = props.area;
  const left = Math.max(4, Math.min(menu.screen[0], w - MENU_SIZE[0] - 4));
  const top = menu.screen[1] + MENU_SIZE[1] + 4 > h ? Math.max(4, menu.screen[1] - MENU_SIZE[1]) : menu.screen[1];
  return html`<div class="gmenu" style=${`left:${left}px; top:${top}px`} onPointerDown=${(e: Event) => e.stopPropagation()}>
    <input class="gmenu-search" type="search" placeholder=${menu.dropped ? `a node that takes ${menu.dropped.type}` : "Search the nodes"} value=${menu.search} ref=${(el: HTMLInputElement | null) => el?.focus({ preventScroll: true })}
      onInput=${(e: Event) => props.onSearch((e.target as HTMLInputElement).value)}
      onKeyDown=${(e: KeyboardEvent) => { if (e.key === "Enter" && first) props.onPick(first.type); if (e.key === "Escape") props.onClose(); }} />
    <div class="gmenu-list">
      ${groups.length === 0 ? html`<p class="dim">No node fits.</p>` : ""}
      ${groups.map((x) => html`<div class="gmenu-group"><div class="gmenu-category" style=${`border-left-color:${CATEGORY_COLOURS[x.category] ?? "#888"}`}>${x.category}</div>
        ${x.nodes.map((d) => html`<button class="gmenu-node" data-node-type=${d.type} onClick=${() => props.onPick(d.type)}>${d.title}</button>`)}</div>`)}
    </div>
  </div>`;
}

export { HEADER };
