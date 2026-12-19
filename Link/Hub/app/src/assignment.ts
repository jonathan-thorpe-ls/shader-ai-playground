// One assignment of a mapping (Channels.md §5) as an editor: its kind, the form of that kind,
// `when` and a step, and for a curve the curve itself, drawn and dragged. It keeps its own
// draft: summaries that arrive ten times a second re-render it with the same assignment, and
// the draft holds; it takes the assignment again only when the route changed elsewhere. It
// calls `onChange` when a value is set (a field left, a choice made, a point let go), never on
// each keystroke or each move of a drag. Used by the Routes tab (M8); S6 asked whether it holds.

import { useEffect, useRef, useState } from "preact/hooks";
import { CURVE_TYPES, KINDS, OPS, SCALES, changeCurveType, changeKind, curveAt, evaluate, movePoint, type Ranged, type Reader, type Step } from "./curve";
import { html } from "./html";
import type { Assignment, Curve, FieldSummary } from "./types";

const W = 200;
const H = 120;
/** Room around the curve, so that a handle at an end is drawn whole. */
const PAD = 8;

function pair(v: [number, number] | undefined): [number, number] {
  return v ?? [0, 1];
}

function NumberInput(props: { value: number; label: string; step?: number; class?: string; onSet: (v: number) => void }) {
  return html`<label class=${`num-input ${props.class ?? ""}`}>${props.label} <input type="number" step=${props.step ?? 0.1} value=${String(props.value)}
    onChange=${(e: Event) => { const v = Number((e.target as HTMLInputElement).value); if (Number.isFinite(v)) props.onSet(v); }} /></label>`;
}

/** The curve drawn from 0 to 1, its points dragged when it has them. */
export function CurveView(props: { curve: Curve; onSet: (c: Curve) => void }) {
  const [dragging, setDragging] = useState<{ index: number; curve: Curve } | null>(null);
  const svg = useRef<SVGSVGElement>(null);
  const curve = dragging?.curve ?? props.curve;
  const path: string[] = [];
  for (let i = 0; i <= 64; i++) {
    const t = i / 64;
    path.push(`${i === 0 ? "M" : "L"}${(t * W).toFixed(1)},${(H - curveAt(curve, t) * H).toFixed(1)}`);
  }
  const at = (e: PointerEvent): [number, number] => {
    const r = svg.current!.getBoundingClientRect();
    const x = ((e.clientX - r.left) / r.width) * (W + 2 * PAD) - PAD;
    const y = ((e.clientY - r.top) / r.height) * (H + 2 * PAD) - PAD;
    return [Math.min(1, Math.max(0, x / W)), Math.min(1.2, Math.max(-0.2, 1 - y / H))];
  };
  const letGo = () => {
    if (dragging) {
      props.onSet(dragging.curve);
      setDragging(null);
    }
  };
  return html`<svg ref=${svg} class="curve" viewBox=${`${-PAD} ${-PAD} ${W + 2 * PAD} ${H + 2 * PAD}`} width=${W + 2 * PAD} height=${H + 2 * PAD}
    onPointerMove=${(e: PointerEvent) => { if (dragging) { const [x, y] = at(e); setDragging({ index: dragging.index, curve: movePoint(dragging.curve, dragging.index, x, y) }); } }}
    onPointerUp=${letGo} onPointerLeave=${letGo}>
    <rect x="0" y="0" width=${W} height=${H} class="frame" />
    <path d=${path.join(" ")} class="line" />
    ${curve.type === "points"
      ? (curve.points ?? []).map(([x, y], i) => html`<circle key=${i} cx=${x * W} cy=${H - y * H} r="6" class="handle"
          onPointerDown=${(e: PointerEvent) => { e.preventDefault(); (e.target as Element).setPointerCapture?.(e.pointerId); setDragging({ index: i, curve }); }} />`)
      : ""}
  </svg>`;
}

function components(f: FieldSummary): string[] {
  switch (f.type) {
    case "vector2":
      return ["x", "y"];
    case "vector3":
      return ["x", "y", "z"];
    case "quaternion":
      return ["x", "y", "z", "w"];
    case "colour":
      return ["r", "g", "b", "a"];
    default:
      return [];
  }
}

function SourceSelect(props: { value: string | undefined; sources: FieldSummary[]; onSet: (v: string) => void; class?: string }) {
  const names = props.sources.flatMap((f) => [f.name, ...components(f).map((c) => `${f.name}.${c}`)]);
  const known = !props.value || props.value === "age" || names.includes(props.value);
  return html`<select class=${props.class ?? "from"} value=${props.value ?? ""} onChange=${(e: Event) => props.onSet((e.target as HTMLSelectElement).value)}>
    <option value="">(choose)</option>
    ${names.map((n) => html`<option value=${n}>${n}</option>`)}
    <option value="age">age</option>
    ${known ? "" : html`<option value=${props.value}>${props.value} (not in the schema)</option>`}
  </select>`;
}

/** A source with its ranges, and a curve when it may have one: a remap's form, a modulation's base and each of its modulators. */
function RangedForm(props: { r: Ranged; sources: FieldSummary[]; withCurve: boolean; onSet: (r: Ranged) => void }) {
  const { r, onSet } = props;
  return html`<span class="ranged">
    <label>from <${SourceSelect} value=${r.from} sources=${props.sources} onSet=${(v: string) => onSet({ ...r, from: v })} /></label>
    in <${NumberInput} label="" value=${pair(r.in)[0]} onSet=${(v: number) => onSet({ ...r, in: [v, pair(r.in)[1]] })} />
    <${NumberInput} label="to" value=${pair(r.in)[1]} onSet=${(v: number) => onSet({ ...r, in: [pair(r.in)[0], v] })} />
    out <${NumberInput} label="" value=${pair(r.out)[0]} onSet=${(v: number) => onSet({ ...r, out: [v, pair(r.out)[1]] })} />
    <${NumberInput} label="to" value=${pair(r.out)[1]} onSet=${(v: number) => onSet({ ...r, out: [pair(r.out)[0], v] })} />
    ${props.withCurve
      ? html`<select class="curve-type" value=${r.curve?.type ?? ""} onChange=${(e: Event) => {
          const t = (e.target as HTMLSelectElement).value;
          const next = { ...r };
          if (t) next.curve = changeCurveType(r.curve, t);
          else delete next.curve;
          onSet(next);
        }}><option value="">no curve</option>${CURVE_TYPES.map((t) => html`<option value=${t}>${t}</option>`)}</select>`
      : ""}
  </span>`;
}

function CurveFields(props: { curve: Curve; onSet: (c: Curve) => void }) {
  const c = props.curve;
  return html`${c.type === "power" ? html`<${NumberInput} label="exponent" value=${c.exponent ?? 2} onSet=${(v: number) => props.onSet({ ...c, exponent: v })} />` : ""}
    ${c.type === "steps" ? html`<${NumberInput} label="steps" step=${1} value=${c.count ?? 4} onSet=${(v: number) => props.onSet({ ...c, count: Math.max(1, Math.round(v)) })} />` : ""}`;
}

function scaleName(degrees: number[]): string {
  const key = JSON.stringify(degrees);
  return Object.entries(SCALES).find(([, d]) => JSON.stringify(d) === key)?.[0] ?? "custom";
}

function StepForm(props: { step: Step | undefined; onSet: (s: Step | undefined) => void }) {
  const s = props.step;
  const kind = s?.size !== undefined ? "size" : s?.scale ? "scale" : "";
  return html`<span class="step">step
    <select class="step-kind" value=${kind} onChange=${(e: Event) => {
      const k = (e.target as HTMLSelectElement).value;
      props.onSet(k === "size" ? { size: 1 } : k === "scale" ? { scale: { root: 60, degrees: SCALES.major } } : undefined);
    }}><option value="">none</option><option value="size">to a size</option><option value="scale">to a scale</option></select>
    ${s?.size !== undefined ? html`<${NumberInput} label="" value=${s.size} onSet=${(v: number) => props.onSet({ size: v > 0 ? v : 1 })} />` : ""}
    ${s?.scale
      ? html`<${NumberInput} label="root" step=${1} value=${s.scale.root} onSet=${(v: number) => props.onSet({ scale: { ...s.scale!, root: Math.round(v) } })} />
        <select class="scale" value=${scaleName(s.scale.degrees)} onChange=${(e: Event) => { const d = SCALES[(e.target as HTMLSelectElement).value]; if (d) props.onSet({ scale: { ...s.scale!, degrees: d } }); }}>
          ${Object.keys(SCALES).map((n) => html`<option value=${n}>${n}</option>`)}
          ${scaleName(s.scale.degrees) === "custom" ? html`<option value="custom">${s.scale.degrees.join(" ")}</option>` : ""}
        </select>`
      : ""}
  </span>`;
}

function ModulationForm(props: { a: Assignment; sources: FieldSummary[]; set: (a: Assignment) => void }) {
  const { a, set } = props;
  const base = (a.base as Ranged | undefined) ?? { from: "", in: [0, 1], out: [0, 1] };
  const mods = (a.modulators as Ranged[] | undefined) ?? [];
  const setMod = (i: number, m: Ranged) => set({ ...a, modulators: mods.map((x, k) => (k === i ? m : x)) });
  return html`<div class="modulation">
    <div class="row">base <${RangedForm} r=${base} sources=${props.sources} withCurve=${true} onSet=${(r: Ranged) => set({ ...a, base: r })} />
      ${base.curve ? html`<${CurveFields} curve=${base.curve} onSet=${(c: Curve) => set({ ...a, base: { ...base, curve: c } })} />` : ""}</div>
    ${mods.map((m, i) => html`<div class="row modulator" key=${i}>
      <select class="op" value=${m.op ?? "multiply"} onChange=${(e: Event) => setMod(i, { ...m, op: (e.target as HTMLSelectElement).value })}>${OPS.map((o) => html`<option value=${o}>${o}</option>`)}</select>
      <${NumberInput} label="by" value=${m.amount ?? 1} onSet=${(v: number) => setMod(i, { ...m, amount: v })} />
      <${RangedForm} r=${m} sources=${props.sources} withCurve=${true} onSet=${(r: Ranged) => setMod(i, r)} />
      <button class="link" onClick=${() => set({ ...a, modulators: mods.filter((_, k) => k !== i) })}>remove</button>
    </div>`)}
    <div class="row">
      ${mods.length < 3
        ? html`<button class="add-modulator" onClick=${() => set({ ...a, modulators: [...mods, { from: "", in: [0, 1], out: [0, 1], amount: 1, op: "multiply" }] })}>Add a modulator</button>`
        : html`<span class="dim">three modulators at most</span>`}
    </div>
  </div>`;
}

export interface AssignmentEditorProps {
  assignment: Assignment;
  /** The source's fields, for `from`. */
  sources: FieldSummary[];
  /** The present values of the source, from the latest stream of the watched channel. */
  live?: Reader;
  onChange: (a: Assignment) => void;
  onRemove?: () => void;
}

export function AssignmentEditor(props: AssignmentEditorProps) {
  const incoming = JSON.stringify(props.assignment);
  const [draft, setDraft] = useState<Assignment>(() => structuredClone(props.assignment));
  const taken = useRef(incoming);
  // Taken again only when the assignment itself changed elsewhere, not at each summary.
  useEffect(() => {
    if (incoming !== taken.current) {
      taken.current = incoming;
      setDraft(structuredClone(props.assignment));
    }
  }, [incoming]);
  const set = (next: Assignment) => {
    setDraft(next);
    taken.current = JSON.stringify(next);
    props.onChange(next);
  };
  const a = draft;
  const known = KINDS.includes(a.kind as (typeof KINDS)[number]);
  const now = a.from && props.live ? props.live(a.from) : undefined;
  const gives = props.live && a.kind !== "constant" ? evaluate(a, props.live) : undefined;
  const clampBox = (label: string) =>
    html`<label><input type="checkbox" checked=${a.clamp !== false} onChange=${(e: Event) => { const next = { ...a }; if ((e.target as HTMLInputElement).checked) delete next.clamp; else next.clamp = false; set(next); }} /> ${label}</label>`;
  return html`<div class="assignment" data-to=${a.to}>
    <div class="row">
      <b>${a.to}</b> =
      <select class="kind" value=${a.kind} onChange=${(e: Event) => set(changeKind(a, (e.target as HTMLSelectElement).value))}>
        ${KINDS.map((k) => html`<option value=${k}>${k}</option>`)}
        ${known ? "" : html`<option value=${a.kind}>${a.kind} (unknown)</option>`}
      </select>
      ${a.kind === "constant"
        ? html`<label class="num-input">value <input class="value" type="text" size="16" value=${Array.isArray(a.value) ? a.value.join(", ") : String(a.value ?? 0)}
            onChange=${(e: Event) => { const parts = (e.target as HTMLInputElement).value.split(",").map((x) => Number(x.trim())).filter(Number.isFinite); set({ ...a, value: parts.length === 1 ? parts[0] : parts }); }} /></label>`
        : ""}
      ${a.kind === "copy" ? html`<label>from <${SourceSelect} value=${a.from} sources=${props.sources} onSet=${(v: string) => set({ ...a, from: v })} /></label>` : ""}
      ${now !== undefined && a.kind !== "modulation" ? html`<span class="live" title="The present value, from the watched channel">now ${now.toFixed(2)}</span>` : ""}
      ${gives !== undefined ? html`<span class="live gives">gives ${gives.toFixed(2)}</span>` : ""}
      <span class="spacer"></span>
      <select class="when" title="When the field is worked out" value=${a.when ?? "always"} onChange=${(e: Event) => { const w = (e.target as HTMLSelectElement).value; const next = { ...a }; if (w === "begin") next.when = "begin"; else delete next.when; set(next); }}>
        <option value="always">always</option><option value="begin">at the begin</option>
      </select>
      ${props.onRemove ? html`<button class="link remove-assignment" onClick=${props.onRemove}>remove</button>` : ""}
    </div>
    ${a.kind === "remap" || a.kind === "curve"
      ? html`<div class="row">
          <${RangedForm} r=${{ from: a.from, in: a.in, out: a.out }} sources=${props.sources} withCurve=${false} onSet=${(r: Ranged) => set({ ...a, from: r.from, in: r.in, out: r.out })} />
          ${clampBox("clamp")}
        </div>`
      : ""}
    ${a.kind === "curve"
      ? html`<div class="row">
          <select class="curve-type" value=${a.curve?.type ?? "linear"} onChange=${(e: Event) => set({ ...a, curve: changeCurveType(a.curve, (e.target as HTMLSelectElement).value) })}>
            ${CURVE_TYPES.map((t) => html`<option value=${t}>${t}</option>`)}
          </select>
          <${CurveFields} curve=${a.curve ?? { type: "linear" }} onSet=${(c: Curve) => set({ ...a, curve: c })} />
        </div>
        <${CurveView} curve=${a.curve ?? { type: "linear" }} onSet=${(c: Curve) => set({ ...a, curve: c })} />`
      : ""}
    ${a.kind === "modulation" ? html`<${ModulationForm} a=${a} sources=${props.sources} set=${set} /><div class="row">${clampBox("clamp to the base's range")}</div>` : ""}
    ${!known ? html`<p class="dim">A kind this window does not know, kept as it is: ${JSON.stringify(a)}</p>` : ""}
    ${a.kind !== "constant" && known
      ? html`<div class="row"><${StepForm} step=${a.step as Step | undefined} onSet=${(st: Step | undefined) => { const next = { ...a }; if (st) next.step = st; else delete next.step; set(next); }} /></div>`
      : ""}
  </div>`;
}
