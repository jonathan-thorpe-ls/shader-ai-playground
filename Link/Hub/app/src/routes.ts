// The Routes tab (plan §5.7, M8): the routes as rows, and the editor of the one selected: its
// name, switch, admission and limits, the two schemas side by side, an assignment editor for
// each destination field with the present values of the source beside it. A route whose
// client is absent is edited against the schemas it kept (Channels.md §6). Every change is one
// `set_route` of the whole route; a name is changed with `rename_route`.

import { useEffect, useRef, useState } from "preact/hooks";
import { AssignmentEditor } from "./assignment";
import type { Backend } from "./backend";
import { readerOf, type Reader } from "./curve";
import { html } from "./html";
import type { Assignment, ChannelSummary, EndJson, FieldSummary, HubSummary, RouteJson, RouteSummary } from "./types";
import { count } from "./view";

/** JSON with its keys sorted, to tell whether two routes are the same whatever their order. */
export function canonical(x: unknown): string {
  return JSON.stringify(x, (_, v) => (v && typeof v === "object" && !Array.isArray(v) ? Object.fromEntries(Object.entries(v).sort(([a], [b]) => a.localeCompare(b))) : v));
}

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

export function newRoute(name: string, from: EndJson, to: EndJson): RouteJson {
  return { name, on: true, from, to, mapping: { assignments: [] }, streams: 64, whenFull: "refuse", rate: 0 };
}

/** The destination fields with what writes each: its assignments, the default copy, or nothing. */
export function plan(r: RouteJson): { field: FieldSummary; assignments: { a: Assignment; index: number }[]; copies: boolean }[] {
  const sources = r.from.schema.fields;
  return r.to.schema.fields.map((field) => {
    const assignments = r.mapping.assignments.map((a, index) => ({ a, index })).filter(({ a }) => a.to === field.name || a.to.startsWith(`${field.name}.`));
    const same = sources.find((f) => f.name === field.name && f.type === field.type);
    return { field, assignments, copies: assignments.length === 0 && !!same };
  });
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
    <td class="num">${r.streams}</td>
    <td class="num">${count(k.begun)} / ${count(k.ended)}</td>
    <td class="num">${count(k.sets)}</td>
    <td class=${`num ${k.refused + k.stolen > 0 ? "problem" : ""}`}>${count(k.refused)} / ${count(k.stolen)} / ${count(k.notAdmitted)}</td>
    <td class="num dim">${count(k.held)}</td>
    <td class="controls-cell" onClick=${(e: Event) => e.stopPropagation()}>
      <button class=${`switch ${r.route.on ? "on" : "off"}`} onPointerDown=${(e: PointerEvent) => { e.preventDefault(); act("set_route", { route: { ...r.route, on: !r.route.on } }); }}>${r.route.on ? "On" : "Off"}</button>
    </td>
  </tr>`;
}

function NewRoute(props: { s: HubSummary; act: (command: string, args: Record<string, unknown>) => Promise<boolean>; onMade: (name: string) => void }) {
  const [name, setName] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [problem, setProblem] = useState("");
  const channels = props.s.channels?.channels ?? [];
  return html`<form class="new-route" onSubmit=${async (e: Event) => {
      e.preventDefault();
      const f = parseEnd(from);
      const t = parseEnd(to);
      if (!f || !t) return setProblem("Each end is owner/channel: a peer's name, hub or *, then the channel's.");
      const n = name.trim() || uniqueName(props.s, `${f.channel} to ${t.channel}`);
      if ((props.s.channels?.routes ?? []).some((r) => r.route.name === n)) return setProblem(`A route is named '${n}'.`);
      setProblem("");
      if (await props.act("set_route", { route: newRoute(n, f, t) })) {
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
    <button type="submit">Make</button>
    <span class="problem">${problem}</span>
  </form>`;
}

function OptionalNumber(props: { label: string; value: number | undefined; onSet: (v: number | undefined) => void }) {
  return html`<label class="num-input">${props.label} <input type="number" step="0.1" placeholder="none" value=${props.value === undefined ? "" : String(props.value)}
    onChange=${(e: Event) => { const t = (e.target as HTMLInputElement).value.trim(); const v = Number(t); props.onSet(t === "" || !Number.isFinite(v) ? undefined : v); }} /></label>`;
}

/** While the destination's schema is not known: an assignment to a field named by hand. */
function FreeAssign(props: { onAssign: (to: string) => void }) {
  const [to, setTo] = useState("");
  return html`<form class="free-to" onSubmit=${(e: Event) => { e.preventDefault(); if (to.trim()) { props.onAssign(to.trim()); setTo(""); } }}>
    <span class="dim">Its fields are known once its client has connected; meanwhile, assign to</span>
    <input type="text" placeholder="a field, or field.x" value=${to} onInput=${(e: Event) => setTo((e.target as HTMLInputElement).value)} />
    <button type="submit">Assign</button>
  </form>`;
}

export function RouteEditor(props: { s: HubSummary; r: RouteSummary; act: (command: string, args: Record<string, unknown>) => Promise<boolean>; onRenamed: (name: string) => void; onClose: () => void }) {
  const { s, r, act } = props;
  const incoming = canonical(r.route);
  const [draft, setDraft] = useState<RouteJson>(() => structuredClone(r.route));
  const taken = useRef(incoming);
  const [removing, setRemoving] = useState(false);
  useEffect(() => {
    if (incoming !== taken.current) {
      taken.current = incoming;
      setDraft(structuredClone(r.route));
    }
  }, [incoming]);
  const send = (next: RouteJson) => {
    setDraft(next);
    taken.current = canonical(next);
    act("set_route", { route: next });
  };
  const d = draft;
  const source = channelOf(s, d.from);
  const sources = d.from.schema.fields.length > 0 ? d.from.schema.fields : source?.fields ?? [];
  const w = s.channels?.watched;
  const latest = w && source && w.feed === source.id && w.streams.length > 0 ? w.streams[0] : null;
  const live: Reader | undefined = latest ? readerOf(latest.values, latest.age) : undefined;
  const setAssignment = (index: number, a: Assignment) => send({ ...d, mapping: { assignments: d.mapping.assignments.map((x, i) => (i === index ? a : x)) } });
  const removeAssignment = (index: number) => send({ ...d, mapping: { assignments: d.mapping.assignments.filter((_, i) => i !== index) } });
  const addAssignment = (field: FieldSummary) => {
    const same = sources.find((f) => f.name === field.name && f.type === field.type);
    send({ ...d, mapping: { assignments: [...d.mapping.assignments, { to: field.name, kind: "copy", from: same?.name ?? "" }] } });
  };
  const rows = plan(d);
  const strays = d.mapping.assignments.map((a, index) => ({ a, index })).filter(({ a }) => !d.to.schema.fields.some((f) => a.to === f.name || a.to.startsWith(`${f.name}.`)));
  const absent = !r.bound && r.errors.some((e) => e.code === "missing-client");
  return html`<section class="route-editor" data-editing=${d.name}>
    <div class="row editor-head">
      <label>Route <input class="route-name" type="text" size="22" value=${d.name} onChange=${async (e: Event) => {
        const to = (e.target as HTMLInputElement).value.trim();
        if (!to || to === d.name) return;
        if (await act("rename_route", { from: d.name, to })) props.onRenamed(to);
      }} /></label>
      <b>${endText(d.from)}</b> → <b>${endText(d.to)}</b>
      <span class=${r.bound ? "on-text" : "problem"}>${stateText(r)}</span>
      <span class="spacer"></span>
      <button onClick=${() => act("set_route", { route: { ...structuredClone(d), name: uniqueName(s, `${d.name} copy`) } })}>Copy</button>
      <button class=${removing ? "danger" : ""} onClick=${async () => { if (!removing) return setRemoving(true); if (await act("remove_route", { name: d.name })) props.onClose(); }}>${removing ? "Remove it?" : "Remove"}</button>
      <button onClick=${props.onClose}>Close</button>
    </div>
    ${r.errors.length > 0 ? html`<ul class="route-errors">${r.errors.map((e) => html`<li><span class="problem">${e.code}</span> ${e.text}</li>`)}</ul>` : ""}
    ${absent ? html`<p class="dim">Its client is not connected: edited against the schemas the route kept.</p>` : ""}
    <div class="row limits">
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
    </div>
    <div class="schemas">
      <div class="source">
        <h3>${endText(d.from)} <span class="dim">${d.from.schema.name || source?.schema || "schema not known yet"}</span></h3>
        <table class="compact"><tbody>${sources.map((f) => {
          const v = live?.(f.name);
          const all = latest?.values.find(([n]) => n === f.name)?.[1];
          return html`<tr key=${f.name}><td>${f.name}</td><td class="dim">${f.type}</td><td class="dim">${f.mode}</td><td class="num live">${all ? all.map((x) => x.toFixed(2)).join(" ") : v !== undefined ? v.toFixed(2) : ""}</td></tr>`;
        })}</tbody></table>
        <p class="dim">${latest ? `the latest stream, ${latest.age.toFixed(2)} s old` : source ? "no stream in flight" : "not connected"}</p>
      </div>
      <div class="destination">
        <h3>${endText(d.to)} <span class="dim">${d.to.schema.name || "schema not known yet"}</span></h3>
        ${rows.map(({ field, assignments, copies }) => html`<div class="dest-field" key=${field.name} data-field=${field.name}>
          <div class="row"><b>${field.name}</b> <span class="dim">${field.type}, ${field.mode}</span>
            ${assignments.length === 0 ? html`<span class="dim">${copies ? `copied from ${field.name}` : "not written"}</span>` : ""}
            <span class="spacer"></span>
            <button class="link add-assignment" onClick=${() => addAssignment(field)}>${assignments.length === 0 ? "Assign" : "Another"}</button>
          </div>
          ${assignments.map(({ a, index }) => html`<${AssignmentEditor} key=${`${d.name}/${index}/${a.to}`} assignment=${a} sources=${sources} live=${live}
            onChange=${(next: Assignment) => setAssignment(index, next)} onRemove=${() => removeAssignment(index)} />`)}
        </div>`)}
        ${d.to.schema.fields.length === 0 ? html`<${FreeAssign} onAssign=${(to: string) => send({ ...d, mapping: { assignments: [...d.mapping.assignments, { to, kind: "copy", from: "" }] } })} />` : ""}
        ${strays.length > 0
          ? html`<div class="dest-field">${d.to.schema.fields.length > 0 ? html`<p class="problem">Assignments to fields the destination does not have:</p>` : html`<p class="dim">Assigned by hand, to be checked when the destination connects:</p>`}
            ${strays.map(({ a, index }) => html`<${AssignmentEditor} key=${`${d.name}/${index}/${a.to}`} assignment=${a} sources=${sources} live=${live}
              onChange=${(next: Assignment) => setAssignment(index, next)} onRemove=${() => removeAssignment(index)} />`)}</div>`
          : ""}
      </div>
    </div>
  </section>`;
}

export function RoutesTab(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void; initialSelected?: string | null }) {
  const { s, backend } = props;
  const [selected, setSelected] = useState<string | null>(props.initialSelected ?? null);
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
    <${NewRoute} s=${s} act=${act} onMade=${setSelected} />
    ${r ? html`<${RouteEditor} key=${r.route.name} s=${s} r=${r} act=${act} onRenamed=${setSelected} onClose=${() => setSelected(null)} />` : ""}
  </div>`;
}
