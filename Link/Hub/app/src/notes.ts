// The Notes tab (plan §5.7, M11): the session's hub channels, and a card for each note output
// with its port and mode, the notes it sounds on a keyboard strip with their bend and pressure,
// the routes that feed it, and its counts (Channels.md §8). A card edits a draft and sends the
// whole output with Apply; the switch, Panic and Test note act at once. A route from a contact
// channel is started with the default mapping of its schema (§8.4).

import { useEffect, useRef, useState } from "preact/hooks";
import type { Backend } from "./backend";
import { html } from "./html";
import { canonical, uniqueName } from "./routes";
import type { HubSummary, NoteOutputJson, NoteOutputSummary, SoundingNote } from "./types";
import { count } from "./view";

/** The schemas a route with a default mapping can start from (Channels.md §8.4). */
export const CONTACT_SCHEMAS = ["pointer", "collision", "touch", "pitchedPointer", "pitchedCollision", "pitchedTouch"];

/** The schemas the hub knows by name, for a new hub channel. */
export const KNOWN_SCHEMAS = ["note", ...CONTACT_SCHEMAS];

export function newOutput(name: string, channel: string, port: string): NoteOutputJson {
  return { name, channel, port, on: true, mode: "mpe", zone: "lower", members: 15, midiChannel: 1, polyPressure: true, slideController: 74, velocity: 0.8, releaseVelocity: 0.5, leastLength: 0 };
}

export function bendRangeOf(o: NoteOutputJson): number {
  return o.bendRange ?? (o.mode === "plain" ? 2 : 48);
}

const BLACK = new Set([1, 3, 6, 8, 10]);
const NAMES = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];

export function keyName(key: number): string {
  return `${NAMES[key % 12]}${Math.floor(key / 12) - 1}`;
}

/** The keys a strip shows: three octaves from C2 to B4 at least, widened to every note sounding. */
export function stripRange(notes: SoundingNote[]): [number, number] {
  let lo = 36;
  let hi = 83;
  for (const n of notes) {
    lo = Math.min(lo, Math.floor(n.key / 12) * 12);
    hi = Math.max(hi, Math.floor(n.key / 12) * 12 + 11);
  }
  return [lo, hi];
}

const WHITE = 14;
const BLACK_W = 9;

/** Where a key is drawn: its left edge and width in pixels from the strip's first key. */
export function keyPlace(key: number, lo: number): { left: number; width: number; black: boolean } {
  const whites = (k: number) => Math.floor(k / 12) * 7 + [0, 1, 1, 2, 2, 3, 4, 4, 5, 5, 6, 6][k % 12];
  const x = (whites(key) - whites(lo)) * WHITE;
  return BLACK.has(key % 12) ? { left: x - BLACK_W / 2, width: BLACK_W, black: true } : { left: x, width: WHITE, black: false };
}

/** The pitch a note reaches, key and bend, as a place along the strip: one octave is seven keys wide. */
export function pitchPlace(pitch: number, lo: number): number {
  const k = Math.floor(pitch);
  const a = keyPlace(k, lo);
  const b = keyPlace(k + 1, lo);
  return a.left + a.width / 2 + (pitch - k) * (b.left + b.width / 2 - (a.left + a.width / 2));
}

/** The keys with the notes sounding on them, the pressure filling the key, and a mark where the
 *  bend takes each note (its key plus its bend in semitones). */
export function KeyStrip(props: { notes: SoundingNote[] }) {
  const [lo, hi] = stripRange(props.notes);
  const keys = [];
  for (let k = lo; k <= hi; k++) {
    const here = props.notes.filter((n) => n.key === k);
    const at = keyPlace(k, lo);
    const title = here.map((n) => `${keyName(k)} on channel ${n.channel}: bend ${n.bend.toFixed(2)} semitones, pressure ${n.pressure.toFixed(2)}, slide ${n.slide.toFixed(2)}${n.ending ? ", ending" : ""}`).join("\n");
    keys.push(html`<div key=${k} class=${`key ${at.black ? "black" : "white"}${here.length > 0 ? " sounding" : ""}${here.some((n) => n.ending) ? " ending" : ""}`} data-key=${k} title=${title}
      style=${`left:${at.left}px;width:${at.width}px`}>
      ${here.length > 0
        ? html`<span class="pressure" style=${`height:${Math.round(Math.min(1, Math.max(0, here[0].pressure)) * 100)}%`}></span><span class="ch">${here.map((n) => n.channel).join(",")}</span>`
        : k % 12 === 0 ? html`<span class="c">${keyName(k)}</span>` : ""}
    </div>`);
  }
  const width = keyPlace(hi, lo).left + WHITE;
  const bends = props.notes.filter((n) => Math.abs(n.bend) >= 0.01).map((n) => {
    const p = Math.max(lo, Math.min(hi + 1, n.key + n.bend));
    return html`<span key=${`b${n.stream}`} class="bend" style=${`left:${pitchPlace(p, lo).toFixed(1)}px`} title=${`channel ${n.channel}: ${n.bend.toFixed(2)} semitones`}></span>`;
  });
  return html`<div class="keystrip" style=${`width:${width}px`}>${keys}${bends}</div>`;
}

function stateText(o: NoteOutputSummary): string {
  if (!o.output.on) return "off";
  if (o.errors.length > 0) return o.errors.map((e) => e.code).join(", ");
  return o.portOpen ? "playing" : "not open";
}

function Num(props: { label: string; value: number; min?: number; max?: number; step?: number; cls: string; onSet: (v: number) => void }) {
  return html`<label class="num-input">${props.label} <input class=${props.cls} type="number" min=${props.min} max=${props.max} step=${props.step ?? 1} value=${String(props.value)}
    onChange=${(e: Event) => { const v = Number((e.target as HTMLInputElement).value); if (Number.isFinite(v)) props.onSet(v); }} /></label>`;
}

/** The value of the port picker's last choice, which asks for a new port's name. */
export const NEW_PORT = "\u0000new";

export interface PortGroup {
  label: string;
  ports: string[];
}

/**
 * The choices of the port picker, in groups: this machine's output ports, as the hub lists them;
 * ports the hub made for note outputs (named by an output and not among the machine's); and the
 * present choice if it is neither, so that a missing port shows as missing rather than as
 * another one.
 */
export function portGroups(machine: string[], outputs: NoteOutputSummary[], current: string): PortGroup[] {
  const made = [...new Set(outputs.filter((o) => o.portOpen && o.output.port && !machine.includes(o.output.port)).map((o) => o.output.port))].sort();
  const groups: PortGroup[] = [{ label: "This machine's ports", ports: machine }];
  if (made.length > 0) groups.push({ label: "Made by the hub", ports: made });
  if (current && !machine.includes(current) && !made.includes(current)) groups.push({ label: "Not found now", ports: [current] });
  return groups;
}

/**
 * A port chosen from a list rather than typed: the machine's ports, asked again each time the
 * list opens; those the hub made; and, where the system can make ports, "New port…", which
 * shows a field for its name.
 */
export function PortPicker(props: { cls: string; value: string; groups: PortGroup[]; canMake: boolean; onPick: (port: string) => void; onOpen?: () => void }) {
  const [naming, setNaming] = useState(false);
  if (naming)
    return html`<span class="port-picker">
      <input class=${`${props.cls} new-port-name`} type="text" size="18" placeholder="the new port's name" value=${props.value}
        onInput=${(e: Event) => props.onPick((e.target as HTMLInputElement).value)} />
      <button type="button" class="port-list" title="Choose from the list" onClick=${() => setNaming(false)}>List</button>
    </span>`;
  return html`<select class=${props.cls} value=${props.value} onFocus=${() => props.onOpen?.()} onPointerDown=${() => props.onOpen?.()}
    onChange=${(e: Event) => {
      const v = (e.target as HTMLSelectElement).value;
      if (v === NEW_PORT) {
        setNaming(true);
        props.onPick("");
      } else props.onPick(v);
    }}>
    ${props.value ? "" : html`<option value="" disabled>choose a port</option>`}
    ${props.groups.filter((g) => g.ports.length > 0).map((g) => html`<optgroup label=${g.label}>${g.ports.map((p) => html`<option value=${p}>${g.label === "Not found now" ? `${p} (not found)` : p}</option>`)}</optgroup>`)}
    ${props.canMake ? html`<option value=${NEW_PORT}>New port…</option>` : ""}
  </select>`;
}

export function OutputCard(props: { o: NoteOutputSummary; hubChannels: string[]; ports: string[]; outputs: NoteOutputSummary[]; canMake: boolean; onOpenPorts?: () => void; act: (command: string, args: Record<string, unknown>) => Promise<boolean> }) {
  const { o, act } = props;
  const incoming = canonical(o.output);
  const [d, setD] = useState<NoteOutputJson>(() => structuredClone(o.output));
  const taken = useRef(incoming);
  const [removing, setRemoving] = useState(false);
  useEffect(() => {
    if (incoming !== taken.current) {
      taken.current = incoming;
      setD(structuredClone(o.output));
    }
  }, [incoming]);
  // The switch acts at once on the output as the hub has it; the draft holds the rest, and its
  // own `on` is never compared or sent.
  const changed = canonical({ ...d, on: o.output.on }) !== incoming;
  const apply = (next: NoteOutputJson) => {
    taken.current = canonical(next);
    setD(next);
    act("set_note_output", { output: next });
  };
  const toggle = () => act("set_note_output", { output: { ...structuredClone(o.output), on: !o.output.on } });
  const mpe = d.mode !== "plain";
  const k = o.counters;
  return html`<section class=${`note-output ${o.errors.length > 0 && o.output.on ? "has-problem" : ""}`} data-output=${o.output.name}>
    <div class="row">
      <b>${o.output.name}</b>
      <span class="dim">plays</span> <b>hub/${o.output.channel}</b> <span class="dim">on</span> <b>${o.output.port || "no port"}</b>
      <span class=${o.output.on && o.errors.length === 0 ? "on-text" : o.output.on ? "problem" : "dim"}>${stateText(o)}</span>
      <span class="spacer"></span>
      <button class=${`switch ${o.output.on ? "on" : "off"}`} onPointerDown=${(e: PointerEvent) => { e.preventDefault(); toggle(); }}>${o.output.on ? "On" : "Off"}</button>
      <button class="panic" onPointerDown=${(e: PointerEvent) => { e.preventDefault(); act("note_panic", { name: o.output.name }); }}>Panic</button>
      <button class="test-note" disabled=${!o.portOpen} onPointerDown=${(e: PointerEvent) => { e.preventDefault(); act("note_test", { name: o.output.name }); }}>Test note</button>
      <button class=${removing ? "danger" : ""} onClick=${async () => { if (!removing) return setRemoving(true); await act("remove_note_output", { name: o.output.name }); }}>${removing ? "Remove it?" : "Remove"}</button>
    </div>
    ${o.errors.length > 0 ? html`<ul class="route-errors">${o.errors.map((e) => html`<li><span class="problem">${e.code}</span> ${e.text}</li>`)}</ul>` : ""}
    <${KeyStrip} notes=${o.notes} />
    <p class="dim counts">${`${o.notes.length} sounding · ${count(k.notes)} notes · ${count(k.messages)} messages`}${o.delay && o.delay.count > 0 ? ` · contact to bytes ${(o.delay.median / 1000).toFixed(2)} ms (worst ${(o.delay.worst / 1000).toFixed(2)})` : ""}${k.shared > 0 ? ` · ${count(k.shared)} shared a channel` : ""}${k.refused + k.dropped > 0 ? html` · <span class="problem">${count(k.refused)} refused, ${count(k.dropped)} dropped</span>` : ""}${` · fed by ${o.routes.length > 0 ? o.routes.join(", ") : "no route"}`}</p>
    <form class="row output-form" onSubmit=${(e: Event) => { e.preventDefault(); apply({ ...d, on: o.output.on }); }}>
      <label>channel <select class="output-channel" value=${d.channel} onChange=${(e: Event) => setD({ ...d, channel: (e.target as HTMLSelectElement).value })}>
        ${[...new Set([d.channel, ...props.hubChannels])].map((c) => html`<option value=${c}>hub/${c}</option>`)}</select></label>
      <label>port <${PortPicker} cls="output-port" value=${d.port} groups=${portGroups(props.ports, props.outputs, d.port)} canMake=${props.canMake}
        onOpen=${props.onOpenPorts} onPick=${(port: string) => setD({ ...d, port })} /></label>
      <label>mode <select class="output-mode" value=${mpe ? "mpe" : "plain"} onChange=${(e: Event) => setD({ ...d, mode: (e.target as HTMLSelectElement).value })}>
        <option value="mpe">MPE</option><option value="plain">plain MIDI</option></select></label>
      ${mpe
        ? html`<label>zone <select class="output-zone" value=${d.zone} onChange=${(e: Event) => setD({ ...d, zone: (e.target as HTMLSelectElement).value })}><option value="lower">lower</option><option value="upper">upper</option></select></label>
          <${Num} label="members" cls="output-members" value=${d.members} min=${1} max=${15} onSet=${(v: number) => setD({ ...d, members: Math.round(v) })} />`
        : html`<${Num} label="MIDI channel" cls="output-midi-channel" value=${d.midiChannel} min=${1} max=${16} onSet=${(v: number) => setD({ ...d, midiChannel: Math.round(v) })} />
          <label><input class="output-poly" type="checkbox" checked=${d.polyPressure} onChange=${(e: Event) => setD({ ...d, polyPressure: (e.target as HTMLInputElement).checked })} /> polyphonic pressure</label>`}
      <${Num} label="bend range" cls="output-bend" value=${bendRangeOf(d)} min=${1} max=${96} onSet=${(v: number) => setD({ ...d, bendRange: v })} />
      <${Num} label="slide CC" cls="output-slide" value=${d.slideController} min=${0} max=${127} onSet=${(v: number) => setD({ ...d, slideController: Math.round(v) })} />
      <${Num} label="velocity" cls="output-velocity" value=${d.velocity} min=${0} max=${1} step=${0.05} onSet=${(v: number) => setD({ ...d, velocity: v })} />
      <${Num} label="release" cls="output-release" value=${d.releaseVelocity} min=${0} max=${1} step=${0.05} onSet=${(v: number) => setD({ ...d, releaseVelocity: v })} />
      <${Num} label="least length (s)" cls="output-least" value=${d.leastLength} min=${0} max=${2} step=${0.01} onSet=${(v: number) => setD({ ...d, leastLength: v })} />
      <button type="submit" class="apply" disabled=${!changed}>Apply</button>
      ${changed ? html`<button type="button" onClick=${() => setD(structuredClone(o.output))}>Undo</button>` : ""}
    </form>
  </section>`;
}

function HubChannels(props: { s: HubSummary; act: (command: string, args: Record<string, unknown>) => Promise<boolean> }) {
  const hubChannels = props.s.channels?.hubChannels ?? [];
  const [name, setName] = useState("");
  const [schema, setSchema] = useState("note");
  return html`<section><h2>Hub channels</h2>
    ${hubChannels.length === 0
      ? html`<p class="dim">No hub channel. A hub channel is a channel of the hub's own: routes write into it, and note outputs play it.</p>`
      : html`<table class="compact hub-channels"><thead><tr><th>Channel</th><th>Schema</th><th>Streams</th><th>State</th><th></th></tr></thead><tbody>
        ${hubChannels.map((h) => {
          const feed = props.s.channels?.channels.find((c) => c.id === h.feed);
          return html`<tr key=${h.hubChannel.channel} data-hub-channel=${h.hubChannel.channel}>
            <td><b>hub/${h.hubChannel.channel}</b></td>
            <td>${typeof h.hubChannel.schema === "string" ? h.hubChannel.schema : `${h.hubChannel.schema.name} (written out)`}</td>
            <td class="num">${feed ? `${feed.streams} of ${h.hubChannel.streams}` : h.hubChannel.streams}</td>
            <td class=${h.problem ? "problem" : feed ? "on-text" : "dim"}>${h.problem ?? (feed ? "made" : "not made yet")}</td>
            <td><button onClick=${() => props.act("remove_hub_channel", { channel: h.hubChannel.channel })}>Remove</button></td>
          </tr>`;
        })}</tbody></table>`}
    <form class="row new-hub-channel" onSubmit=${async (e: Event) => {
        e.preventDefault();
        if (!name.trim()) return;
        if (await props.act("set_hub_channel", { hubChannel: { channel: name.trim(), schema, streams: 64 } })) setName("");
      }}>
      <b>A new hub channel</b>
      <input class="hub-channel-name" type="text" size="14" placeholder="its name" value=${name} onInput=${(e: Event) => setName((e.target as HTMLInputElement).value)} />
      of <select class="hub-channel-schema" value=${schema} onChange=${(e: Event) => setSchema((e.target as HTMLSelectElement).value)}>${KNOWN_SCHEMAS.map((x) => html`<option value=${x}>${x}</option>`)}</select>
      <button type="submit">Make</button>
    </form>
  </section>`;
}

function NoteRoute(props: { s: HubSummary; act: (command: string, args: Record<string, unknown>) => Promise<boolean> }) {
  const contacts = (props.s.channels?.channels ?? []).filter((c) => c.ownerName !== "hub" && c.access.includes("r") && CONTACT_SCHEMAS.includes(c.schema));
  const notes = (props.s.channels?.hubChannels ?? []).filter((h) => h.hubChannel.schema === "note").map((h) => h.hubChannel.channel);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const f = contacts.find((c) => `${c.ownerName}/${c.channel}` === from) ?? contacts[0];
  const t = notes.includes(to) ? to : notes[0];
  if (contacts.length === 0 || notes.length === 0)
    return html`<p class="dim">A route with the default mapping starts from a pointer, collision or touch channel, pitched or not, into a hub channel of the note schema: ${contacts.length === 0 ? "no peer shares one" : "make a hub channel of the note schema"}.</p>`;
  return html`<form class="row note-route" onSubmit=${async (e: Event) => {
      e.preventDefault();
      if (!f || !t) return;
      await props.act("make_note_route", { name: uniqueName(props.s, `${f.channel} to ${t}`), fromOwner: f.ownerName, fromChannel: f.channel, toChannel: t });
    }}>
    <b>A route to notes</b> from
    <select class="note-route-from" value=${f ? `${f.ownerName}/${f.channel}` : ""} onChange=${(e: Event) => setFrom((e.target as HTMLSelectElement).value)}>
      ${contacts.map((c) => html`<option value=${`${c.ownerName}/${c.channel}`}>${c.ownerName}/${c.channel} (${c.schema})</option>`)}</select>
    to <select class="note-route-to" value=${t} onChange=${(e: Event) => setTo((e.target as HTMLSelectElement).value)}>${notes.map((n) => html`<option value=${n}>hub/${n}</option>`)}</select>
    <button type="submit">Make, with the default mapping</button>
    <span class="dim">then edit it in Routes</span>
  </form>`;
}

function NewOutput(props: { s: HubSummary; ports: string[]; canMake: boolean; onOpenPorts?: () => void; act: (command: string, args: Record<string, unknown>) => Promise<boolean> }) {
  const hubChannels = (props.s.channels?.hubChannels ?? []).map((h) => h.hubChannel.channel);
  const [name, setName] = useState("");
  const [channel, setChannel] = useState("");
  const [port, setPort] = useState("");
  const names = new Set((props.s.channels?.noteOutputs ?? []).map((o) => o.output.name));
  const c = hubChannels.includes(channel) ? channel : hubChannels[0] ?? "notes";
  return html`<form class="row new-output" onSubmit=${async (e: Event) => {
      e.preventDefault();
      let n = name.trim() || "notes out";
      for (let i = 2; names.has(n); i++) n = `${name.trim() || "notes out"} ${i}`;
      if (await props.act("set_note_output", { output: newOutput(n, c, port.trim()) })) {
        setName("");
        setPort("");
      }
    }}>
    <b>A new note output</b>
    <input class="new-output-name" type="text" size="14" placeholder="its name" value=${name} onInput=${(e: Event) => setName((e.target as HTMLInputElement).value)} />
    plays <select class="new-output-channel" value=${c} onChange=${(e: Event) => setChannel((e.target as HTMLSelectElement).value)}>
      ${[...new Set([c, ...hubChannels])].map((x) => html`<option value=${x}>hub/${x}</option>`)}</select>
    on <${PortPicker} cls="new-output-port" value=${port} groups=${portGroups(props.ports, props.s.channels?.noteOutputs ?? [], port)} canMake=${props.canMake}
      onOpen=${props.onOpenPorts} onPick=${setPort} />
    <button type="submit" disabled=${!port.trim()}>Make</button>
  </form>`;
}

export function NotesTab(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void }) {
  const { s, backend } = props;
  const [ports, setPorts] = useState<{ ports: string[]; canMake: boolean }>({ ports: [], canMake: false });
  const act = async (command: string, args: Record<string, unknown>): Promise<boolean> => {
    try {
      await backend?.invoke(command, args);
      return true;
    } catch (problem) {
      props.onProblem?.(String(problem));
      return false;
    }
  };
  // Asked when the tab opens and again each time a port list is opened, so that a port plugged
  // in or made by another program since is there to choose.
  const askPorts = () => {
    backend?.invoke<{ ports: string[]; canMake: boolean }>("note_ports").then(
      (p) => p && setPorts((was) => (JSON.stringify(was) === JSON.stringify(p) ? was : p)),
      () => {},
    );
  };
  useEffect(askPorts, [backend]);
  const outputs = s.channels?.noteOutputs ?? [];
  const hubChannels = (s.channels?.hubChannels ?? []).map((h) => h.hubChannel.channel);
  return html`<div>
    <${HubChannels} s=${s} act=${act} />
    <section><h2>Note outputs</h2>
      ${outputs.length === 0 ? html`<p class="dim">No note output. A note output plays a hub channel as notes, plain or MPE, on a MIDI port of this machine.</p>` : ""}
      ${outputs.map((o) => html`<${OutputCard} key=${o.output.name} o=${o} hubChannels=${hubChannels} ports=${ports.ports} outputs=${outputs} canMake=${ports.canMake} onOpenPorts=${askPorts} act=${act} />`)}
      <${NewOutput} s=${s} ports=${ports.ports} canMake=${ports.canMake} onOpenPorts=${askPorts} act=${act} />
      <p class="dim">${ports.canMake ? "New port… makes a port of the name you give, which other programs see once the output is on." : "This system cannot make ports: choose one of this machine's."}</p>
      <${NoteRoute} s=${s} act=${act} />
    </section>
  </div>`;
}
