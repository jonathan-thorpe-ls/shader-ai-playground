// The Routes tab (Phase 3, M8; Phase 4, M5): the routes as rows, and the one selected as its
// graph (graphview.ts) with its settings beside it. A route whose client is absent is drawn
// against the schemas it kept (Channels.md §6). Every change is one `set_route` of the whole
// route; a name is changed with `rename_route`. The assignment editor of Phase 3 is gone (D21):
// a route of that form is shown as the graph the hub turns it into.

import { useEffect, useRef, useState } from "preact/hooks";
import type { Backend } from "./backend";
import { graphOf, newGraph, templateFits } from "./graph";
import { GraphView } from "./graphview";
import { html } from "./html";
import type { ChannelSummary, EndJson, GraphFile, HubSummary, RouteGraph, RouteJson, RouteSummary } from "./types";
import { count } from "./view";

export { canonical } from "./graph";

export function endText(e: EndJson): string {
  return `${e.owner}/${e.channel}`;
}

/** The channel an end names now, when it is shared. */
export function channelOf(s: HubSummary, e: EndJson): ChannelSummary | undefined {
  return s.channels?.channels.find((c) => c.channel === e.channel && (e.owner === "*" || c.ownerName === e.owner));
}

/** A name no route has: the base, or the base with the first number free. */
export function uniqueName(s: HubSummary, base: string): string {
  const names = new Set((s.channels?.routes ?? []).map((r) => r.route.name));
  if (!names.has(base)) return base;
  for (let i = 2; ; i++) if (!names.has(`${base} ${i}`)) return `${base} ${i}`;
}

/** `owner/channel`, the owner's name possibly holding no slash. */
export function parseEnd(text: string): EndJson | null {
  const i = text.lastIndexOf("/");
  if (i <= 0 || i === text.length - 1) return null;
  return { owner: text.slice(0, i).trim(), channel: text.slice(i + 1).trim(), schema: { name: "", fields: [] } };
}

/** A new route: its graph the new graph of Graphs.md §4 against the channels its ends name, as
 * far as they are known. */
/** The fields of an end: those it names, else those of the channel it finds. */
export function endFields(e: EndJson, s?: HubSummary) {
  return e.schema.fields.length > 0 ? e.schema.fields : s ? channelOf(s, e)?.fields ?? [] : [];
}

/** A new route: its graph a template's, or a new one (Graphs.md §4). */
export function newRoute(name: string, from: EndJson, to: EndJson, s?: HubSummary, template?: GraphFile): RouteJson {
  const graph = template ? graphOf(template) : newGraph({ from: endFields(from, s), to: endFields(to, s) });
  return { name, on: true, from, to, graph, streams: 64, whenFull: "refuse", rate: 0, tick: 100, tail: 10 };
}

function stateText(r: RouteSummary): string {
  if (!r.route.on) return "off";
  if (r.bound) return r.errors.length > 0 ? `bound, ${r.errors.length} error${r.errors.length === 1 ? "" : "s"}` : "bound";
  return r.errors.map((e) => e.code).join(", ") || "not bound";
}

function Row(props: { r: RouteSummary; selected: boolean; onSelect: () => void; act: (command: string, args: Record<string, unknown>) => void }) {
  const { r, act } = props;
  const k = r.counters;
  const problem = r.route.on && (!r.bound || r.errors.length > 0);
  return html`<tr class=${props.selected ? "selected" : ""} data-route=${r.route.name} onClick=${props.onSelect}>
    <td><b>${r.route.name}</b></td>
    <td>${endText(r.route.from)}</td>
    <td>${endText(r.route.to)}</td>
    <td class=${problem ? "problem" : r.bound ? "on-text" : "dim"} title=${r.errors.map((e) => `${e.code}: ${e.text}`).join("\n")}>${stateText(r)}</td>
    <td class="num">${r.streams}${r.inTail ? html` <span class="dim" title="in their tail">(${r.inTail})</span>` : ""}</td>
    <td class="num">${count(k.begun)} / ${count(k.ended)}</td>
    <td class="num">${count(k.sets)}</td>
    <td class=${`num ${k.refused + k.stolen > 0 ? "problem" : ""}`}>${count(k.refused)} / ${count(k.stolen)} / ${count(k.notAdmitted)}</td>
    <td class="num dim">${count(k.held)}</td>
    <td class="controls-cell" onClick=${(e: Event) => e.stopPropagation()}>
      <button class=${`switch ${r.route.on ? "on" : "off"}`} onPointerDown=${(e: PointerEvent) => { e.preventDefault(); act("set_route", { route: { ...r.route, on: !r.route.on } }); }}>${r.route.on ? "On" : "Off"}</button>
    </td>
  </tr>`;
}

function NewRoute(props: { s: HubSummary; templates: GraphFile[]; act: (command: string, args: Record<string, unknown>) => Promise<boolean>; onMade: (name: string) => void }) {
  const [name, setName] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [template, setTemplate] = useState("");
  const [problem, setProblem] = useState("");
  const channels = props.s.channels?.channels ?? [];
  // The templates that fit the two channels named, once both are known.
  const [f0, t0] = [parseEnd(from), parseEnd(to)];
  const fitting = f0 && t0 ? props.templates.filter((x) => templateFits(x, { from: endFields(f0, props.s), to: endFields(t0, props.s) })) : [];
  const chosen = fitting.find((x) => x.name === template);
  return html`<form class="new-route" onSubmit=${async (e: Event) => {
      e.preventDefault();
      const f = parseEnd(from);
      const t = parseEnd(to);
      if (!f || !t) return setProblem("Each end is owner/channel: a peer's name, hub or *, then the channel's.");
      const n = name.trim() || uniqueName(props.s, `${f.channel} to ${t.channel}`);
      if ((props.s.channels?.routes ?? []).some((r) => r.route.name === n)) return setProblem(`A route is named '${n}'.`);
      setProblem("");
      if (await props.act("set_route", { route: newRoute(n, f, t, props.s, chosen) })) {
        props.onMade(n);
        setName("");
      }
    }}>
    <b>A new route</b>
    <input class="new-name" type="text" size="18" placeholder="its name" value=${name} onInput=${(e: Event) => setName((e.target as HTMLInputElement).value)} />
    from <input class="new-from" list="readable-channels" type="text" size="22" placeholder="owner/channel" value=${from} onInput=${(e: Event) => setFrom((e.target as HTMLInputElement).value)} />
    to <input class="new-to" list="writable-channels" type="text" size="22" placeholder="owner/channel" value=${to} onInput=${(e: Event) => setTo((e.target as HTMLInputElement).value)} />
    <datalist id="readable-channels">${channels.filter((c) => c.access.includes("r")).map((c) => html`<option value=${`${c.ownerName}/${c.channel}`} />`)}</datalist>
    <datalist id="writable-channels">${channels.filter((c) => c.access.includes("w")).map((c) => html`<option value=${`${c.ownerName}/${c.channel}`} />`)}</datalist>
    <select class="new-template" title="The graph it starts with: a new one, or a template that fits the two channels" value=${chosen ? template : ""} onChange=${(e: Event) => setTemplate((e.target as HTMLSelectElement).value)}>
      <option value="">a new graph</option>
      ${fitting.map((x) => html`<option value=${x.name}>${x.name}</option>`)}
    </select>
    <button type="submit">Make</button>
    <span class="problem">${problem}</span>
  </form>`;
}

function OptionalNumber(props: { label: string; value: number | undefined; onSet: (v: number | undefined) => void }) {
  return html`<label class="num-input">${props.label} <input type="number" step="0.1" placeholder="none" value=${props.value === undefined ? "" : String(props.value)}
    onChange=${(e: Event) => { const t = (e.target as HTMLInputElement).value.trim(); const v = Number(t); props.onSet(t === "" || !Number.isFinite(v) ? undefined : v); }} /></label>`;
}

/** The route's own settings, in the graph view's panel when no node is selected. */
function RouteSettings(props: { s: HubSummary; route: RouteJson; send: (r: RouteJson) => void }) {
  const d = props.route;
  const source = channelOf(props.s, d.from);
  const sources = d.from.schema.fields.length > 0 ? d.from.schema.fields : source?.fields ?? [];
  const send = props.send;
  return html`<div class="route-settings">
    <h3>The route</h3>
    <label>admit when <select class="admit-field" value=${d.admit?.field ?? ""} onChange=${(e: Event) => {
      const f = (e.target as HTMLSelectElement).value;
      const next = { ...d };
      if (f) next.admit = { ...(d.admit ?? {}), field: f };
      else delete next.admit;
      send(next);
    }}><option value="">every stream</option>${sources.map((f) => html`<option value=${f.name}>${f.name}</option>`)}</select></label>
    ${d.admit ? html`<${OptionalNumber} label="is at least" value=${d.admit.min} onSet=${(v: number | undefined) => send({ ...d, admit: { field: d.admit!.field, min: v, max: d.admit!.max } })} />
      <${OptionalNumber} label="and at most" value=${d.admit.max} onSet=${(v: number | undefined) => send({ ...d, admit: { field: d.admit!.field, min: d.admit!.min, max: v } })} />` : ""}
    <label class="num-input">streams <input class="route-streams" type="number" min="1" max="256" value=${String(d.streams)} onChange=${(e: Event) => { const v = Math.round(Number((e.target as HTMLInputElement).value)); if (v >= 1) send({ ...d, streams: v }); }} /></label>
    <label>when full <select class="when-full" value=${d.whenFull} onChange=${(e: Event) => send({ ...d, whenFull: (e.target as HTMLSelectElement).value })}>
      <option value="refuse">refuse</option><option value="stealOldest">steal the oldest</option></select></label>
    <label class="num-input">sets a second <input class="route-rate" type="number" min="0" max="100" placeholder="no limit" value=${d.rate > 0 ? String(d.rate) : ""} onChange=${(e: Event) => { const v = Math.round(Number((e.target as HTMLInputElement).value) || 0); send({ ...d, rate: Math.max(0, v) }); }} /></label>
    <label class="num-input" title="Evaluations a second of a graph of time when no record comes; 0 for none">ticks a second <input class="route-tick" type="number" min="0" max="1000" value=${String(d.tick ?? 100)} onChange=${(e: Event) => { const v = Math.round(Number((e.target as HTMLInputElement).value) || 0); send({ ...d, tick: Math.max(0, v) }); }} /></label>
    <label class="num-input" title="The most seconds a destination stream outlives its source">tail, seconds <input class="route-tail" type="number" min="0" step="0.5" value=${String(d.tail ?? 10)} onChange=${(e: Event) => { const v = Number((e.target as HTMLInputElement).value); if (Number.isFinite(v) && v >= 0) send({ ...d, tail: v }); }} /></label>
  </div>`;
}

export function RouteEditor(props: { s: HubSummary; r: RouteSummary; backend: Backend | null; act: (command: string, args: Record<string, unknown>) => Promise<boolean>; onRenamed: (name: string) => void; onClose: () => void; initial?: RouteGraph | null; templates?: GraphFile[] }) {
  const { s, r, act } = props;
  const d = r.route;
  const [removing, setRemoving] = useState(false);
  const absent = !r.bound && r.errors.some((e) => e.code === "missing-client");
  const copy = async () => {
    const g = props.initial ?? (await props.backend?.invoke<RouteGraph | null>("route_graph", { name: d.name }));
    const route: RouteJson = { ...structuredClone(d), name: uniqueName(s, `${d.name} copy`) };
    if (g) {
      route.graph = structuredClone(g.graph);
      if (g.earlier) route.tick = g.time ? 0 : (d.tick ?? 100);
    }
    act("set_route", { route });
  };
  return html`<section class="route-editor" data-editing=${d.name}>
    <div class="row editor-head">
      <label>Route <input class="route-name" type="text" size="22" value=${d.name} onChange=${async (e: Event) => {
        const to = (e.target as HTMLInputElement).value.trim();
        if (!to || to === d.name) return;
        if (await act("rename_route", { from: d.name, to })) props.onRenamed(to);
      }} /></label>
      <b>${endText(d.from)}</b> <span class="dim">${d.from.schema.name}</span> → <b>${endText(d.to)}</b> <span class="dim">${d.to.schema.name}</span>
      <span class=${r.bound ? "on-text" : "problem"} title=${r.errors.map((e) => `${e.code}: ${e.text}`).join("\n")}>${stateText(r)}</span>
      <span class="spacer"></span>
      <button onClick=${copy}>Copy</button>
      <button class=${removing ? "danger" : ""} onClick=${async () => { if (!removing) return setRemoving(true); if (await act("remove_route", { name: d.name })) props.onClose(); }}>${removing ? "Remove it?" : "Remove"}</button>
      <button onClick=${props.onClose}>Close</button>
    </div>
    ${r.errors.length > 0 ? html`<ul class="route-errors">${r.errors.map((e) => html`<li><span class="problem">${e.code}</span> ${e.text}</li>`)}</ul>` : ""}
    ${absent ? html`<p class="dim">Its client is not connected: drawn against the schemas the route kept.</p>` : ""}
    <${GraphView} key=${d.name} s=${s} r=${r} backend=${props.backend} act=${act} initial=${props.initial} templates=${props.templates}
      settings=${(send: (route: RouteJson) => void) => html`<${RouteSettings} s=${s} route=${d} send=${send} />`} />
  </section>`;
}

export function RoutesTab(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void; initialSelected?: string | null; graphs?: Record<string, RouteGraph>; templates?: GraphFile[] }) {
  const { s, backend } = props;
  const [selected, setSelected] = useState<string | null>(props.initialSelected ?? null);
  // The templates, asked for once (given by tests).
  const [templates, setTemplates] = useState<GraphFile[]>(props.templates ?? []);
  useEffect(() => {
    if (props.templates || !backend) return;
    backend.invoke<GraphFile[]>("graph_templates").then((t) => setTemplates(t ?? []), () => setTemplates([]));
  }, [backend]);
  const act = async (command: string, args: Record<string, unknown>): Promise<boolean> => {
    try {
      await backend?.invoke(command, args);
      return true;
    } catch (problem) {
      props.onProblem?.(String(problem));
      return false;
    }
  };
  const routes = s.channels?.routes ?? [];
  const r = routes.find((x) => x.route.name === selected) ?? null;
  // The editor shows the present values of the route's source: it watches it while open, as
  // the Channels tab does, and stops when it closes if it was the one that started.
  const source = r ? channelOf(s, r.route.from) : undefined;
  const sourceId = source && source.access.includes("r") ? source.id : null;
  const started = useRef<number | null>(null);
  useEffect(() => {
    if (sourceId === null || s.channels?.watched?.feed === sourceId) return;
    started.current = sourceId;
    act("watch_channel", { id: sourceId });
    return () => {
      if (started.current === sourceId) {
        started.current = null;
        act("watch_channel", { id: null });
      }
    };
  }, [sourceId]);
  return html`<div>
    ${routes.length === 0
      ? html`<p class="dim">No route. A route maps the streams of one channel into another, between peers or back to the same one.</p>`
      : html`<table class="routes"><thead><tr><th>Route</th><th>From</th><th>To</th><th>State</th><th>Streams</th><th>Begun / ended</th><th>Sets</th><th>Refused / stolen / not admitted</th><th>Held</th><th></th></tr></thead>
        <tbody>${routes.map((x) => html`<${Row} key=${x.route.name} r=${x} selected=${x.route.name === selected} onSelect=${() => setSelected(x.route.name === selected ? null : x.route.name)} act=${act} />`)}</tbody></table>`}
    <${NewRoute} s=${s} templates=${templates} act=${act} onMade=${setSelected} />
    ${r ? html`<${RouteEditor} key=${r.route.name} s=${s} r=${r} backend=${backend} act=${act} initial=${props.graphs?.[r.route.name] ?? null} templates=${templates} onRenamed=${setSelected} onClose=${() => setSelected(null)} />` : ""}
  </div>`;
}
