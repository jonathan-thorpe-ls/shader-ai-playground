// The Channels tab (plan §5.7): a group for each peer and one for the hub, each channel with
// its access, schema and fields, the demand on it, its streams and counters, and the routes
// that read or write it; the channel that is watched shows its streams as bars. Its controls
// switch a channel, set its rate and watch it, as commands to the core.

import { useState } from "preact/hooks";
import type { Backend } from "./backend";
import { html } from "./html";
import type { ChannelSummary, HubSummary, PeerSummary, WatchedStream } from "./types";
import { count } from "./view";

export const RATES = [10, 20, 30, 50, 100];

export function accessLabel(access: string): string {
  return access.toUpperCase();
}

/** What the hub asks of a channel, in words. */
export function demandText(c: ChannelSummary): string {
  if (!c.access.includes("r")) return "written by the hub";
  if (!c.on) return "off";
  if (!c.wanted) return "not wanted";
  const all = c.demanded.length === c.fields.length;
  return `wanted at ${c.rate}/s, ${all ? "every field" : c.demanded.join(" ")}`;
}

/** The channels by owner: the hub's first, then the peers' in the order of the summary. */
export function groups(s: HubSummary): { owner: number; name: string; peer: PeerSummary | null; channels: ChannelSummary[] }[] {
  const list = s.channels?.channels ?? [];
  const owners = [0, ...s.peers.map((p) => p.id)];
  for (const c of list) if (!owners.includes(c.owner)) owners.push(c.owner);
  return owners
    .map((owner) => {
      const channels = list.filter((c) => c.owner === owner).sort((a, b) => a.channel.localeCompare(b.channel));
      const peer = s.peers.find((p) => p.id === owner) ?? null;
      return { owner, name: owner === 0 ? "The hub" : peer?.name ?? channels[0]?.ownerName ?? `peer ${owner}`, peer, channels };
    })
    .filter((g) => g.channels.length > 0 || g.owner !== 0);
}

/** The largest magnitude of each field over the watched streams, at least 1: the bars' scale. */
export function scales(streams: WatchedStream[]): Record<string, number> {
  const out: Record<string, number> = {};
  for (const s of streams)
    for (const [name, values] of s.values) for (const v of values) out[name] = Math.max(out[name] ?? 1, Math.abs(v));
  return out;
}

function Switch(props: { on: boolean; label: string; onPress: () => void }) {
  return html`<button class=${`switch ${props.on ? "on" : "off"}`} onPointerDown=${(e: PointerEvent) => { e.preventDefault(); props.onPress(); }}>${props.label}</button>`;
}

function Fields(props: { c: ChannelSummary }) {
  const { c } = props;
  return html`<details class="fields">
    <summary>${c.schema || "(no schema)"} <span class="dim">· ${c.fields.length} field${c.fields.length === 1 ? "" : "s"}</span></summary>
    <table class="compact"><tbody>
      ${c.fields.map((f) => html`<tr key=${f.name} class=${c.demanded.includes(f.name) ? "asked" : ""}><td>${f.name}</td><td class="dim">${f.type}</td><td class="dim">${f.mode}</td></tr>`)}
    </tbody></table>
  </details>`;
}

function ChannelRow(props: { c: ChannelSummary; watched: boolean; act: (command: string, args: Record<string, unknown>) => void }) {
  const { c, watched, act } = props;
  const readable = c.access.includes("r");
  const k = c.counters;
  return html`<tr class=${watched ? "watched" : ""} data-channel=${c.id}>
    <td><b>${c.channel}</b><div class="dim">#${c.id}</div></td>
    <td><span class=${`chip access-${c.access}`}>${accessLabel(c.access)}</span></td>
    <td><${Fields} c=${c} /></td>
    <td class=${c.wanted ? "on-text" : "dim"}>${demandText(c)}</td>
    <td class="num">${c.streams} <span class="dim">/ ${c.mostStreams > 0 ? c.mostStreams : "–"}</span></td>
    <td class="num">${count(k.begun)} / ${count(k.ended)}</td>
    <td class="num">${count(k.sets)}</td>
    <td class=${`num ${k.dropped + k.gaps + k.unknown > 0 ? "problem" : ""}`}>${count(k.dropped)} / ${count(k.gaps)} / ${count(k.unknown)}</td>
    <td class="num dim">${count(k.notWanted)}</td>
    <td class="dim">${[...c.readBy.map((r) => `→ ${r}`), ...c.writtenBy.map((r) => `← ${r}`)].join(", ")}</td>
    <td class="controls-cell">
      ${c.owner !== 0 ? html`<${Switch} on=${c.on} label=${c.on ? "On" : "Off"} onPress=${() => act("switch_feed", { id: c.id, on: !c.on })} />` : ""}
      ${readable
        ? html`<select title="The most frames of sets a second the hub asks for" value=${String(c.rate)} onChange=${(e: Event) => act("set_channel_rate", { id: c.id, rate: Number((e.target as HTMLSelectElement).value) })}>
            ${RATES.map((r) => html`<option value=${String(r)}>${r}/s</option>`)}
          </select>
          <${Switch} on=${watched} label=${watched ? "Watched" : "Watch"} onPress=${() => act("watch_channel", { id: watched ? null : c.id })} />`
        : ""}
    </td>
  </tr>`;
}

/** The watched channel's live streams, a row each, a bar for each component. */
export function Watched(props: { s: HubSummary }) {
  const w = props.s.channels?.watched;
  if (!w) return html`<p class="dim">Watch a readable channel to see its streams in flight. Watching asks for every field of it.</p>`;
  const c = props.s.channels?.channels.find((x) => x.id === w.feed);
  if (w.streams.length === 0) return html`<p class="dim">${c ? `${c.ownerName}/${c.channel}` : `#${w.feed}`}: no stream in flight.</p>`;
  const scale = scales(w.streams);
  return html`<div class="watched-streams">
    <p><b>${c ? `${c.ownerName}/${c.channel}` : `#${w.feed}`}</b> <span class="dim">· ${w.streams.length} stream${w.streams.length === 1 ? "" : "s"} in flight</span></p>
    <table class="compact"><thead><tr><th>Stream</th><th>Age</th>${w.streams[0].values.map(([name]) => html`<th>${name}</th>`)}</tr></thead>
    <tbody>${w.streams.map((s) => html`<tr key=${s.stream}>
      <td>${s.stream}</td><td class="num">${s.age.toFixed(2)} s</td>
      ${s.values.map(([name, values]) => html`<td><div class="bars">${values.map((v) => html`<div class="bar" title=${String(v)}><div class=${`fill ${v < 0 ? "negative" : ""}`} style=${`width:${Math.round((Math.abs(v) / (scale[name] ?? 1)) * 100)}%`}></div><span>${v.toFixed(2)}</span></div>`)}</div></td>`)}
    </tr>`)}</tbody></table>
  </div>`;
}

export function ChannelsTab(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void }) {
  const { s, backend } = props;
  const [, setBusy] = useState(0);
  const act = async (command: string, args: Record<string, unknown>) => {
    try {
      await backend?.invoke(command, args);
    } catch (problem) {
      props.onProblem?.(String(problem));
    }
    setBusy((n) => n + 1);
  };
  const watched = s.channels?.watched?.feed ?? null;
  const list = groups(s);
  if (!s.channels || s.channels.channels.length === 0) return html`<p class="dim">No channel is shared. A peer shares one by declaring a channel feed (Protocol §16).</p>`;
  return html`<div>
    <table class="channels"><thead><tr><th>Channel</th><th>Access</th><th>Schema</th><th>Demand</th><th title="In flight / the most the channel declared">Streams</th><th>Begun / ended</th><th>Sets</th><th>Dropped / gaps / unknown</th><th>Not wanted</th><th>Routes</th><th></th></tr></thead>
    ${list.map((g) => html`<tbody key=${g.owner}>
      <tr class="group"><th colspan="11">${g.name} ${g.peer?.kind ? html`<span class=${`chip kind-${g.peer.kind}`}>${g.peer.kind}</span>` : ""} <span class="dim">${g.peer ? g.peer.application : "its own channels"}</span></th></tr>
      ${g.channels.length === 0
        ? html`<tr><td colspan="11" class="dim">Shares no channel.</td></tr>`
        : g.channels.map((c) => html`<${ChannelRow} key=${c.id} c=${c} watched=${c.id === watched} act=${act} />`)}
    </tbody>`)}
    </table>
    <h2>Watched</h2>
    <${Watched} s=${s} />
  </div>`;
}
