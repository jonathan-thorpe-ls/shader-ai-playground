// The hub's window as HTML made from a summary. Pure functions, so that they are tested with
// no window and no hub (plan rule 6). Controls carry a data-action attribute that main.ts
// handles; nothing here talks to the core.

import type { Delay, FeedSummary, HubSummary, MonitorLine, PeerSummary, PortSummary } from "./types";

const ROLES = ["", "client", "source"];

export function escape(text: string): string {
  return text.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);
}

/** Microseconds as milliseconds, with the precision a reader needs. */
export function ms(us: number): string {
  const v = us / 1000;
  if (Math.abs(v) >= 100) return `${v.toFixed(0)} ms`;
  if (Math.abs(v) >= 10) return `${v.toFixed(1)} ms`;
  return `${v.toFixed(2)} ms`;
}

/** A delay summary: median / 99th percentile / worst, and the count, or a dash. */
export function delay(d: Delay | null | undefined): string {
  if (!d || d.count === 0) return "–";
  return `${ms(d.median)} / ${ms(d.p99)} / ${ms(d.worst)} <span class="dim">(${d.count})</span>`;
}

export function duration(seconds: number): string {
  if (seconds < 60) return `${seconds.toFixed(0)} s`;
  const m = Math.floor(seconds / 60);
  if (m < 60) return `${m} min ${Math.floor(seconds % 60)} s`;
  return `${Math.floor(m / 60)} h ${m % 60} min`;
}

export function count(n: number): string {
  return n >= 10_000 ? `${(n / 1000).toFixed(0)} k` : `${n}`;
}

function toggle(action: string, on: boolean, label: string, args: Record<string, string | number> = {}, title = ""): string {
  const data = Object.entries(args)
    .map(([k, v]) => ` data-${k}="${escape(String(v))}"`)
    .join("");
  return `<button class="switch ${on ? "on" : "off"}" data-action="${action}" data-on="${on ? 0 : 1}"${data}${title ? ` title="${escape(title)}"` : ""}>${escape(label)}</button>`;
}

/** True when a version, `major.minor`, is before another. */
export function isOlder(version: string | undefined, than: string | undefined): boolean {
  if (!version || !than) return false;
  const [a, b] = [version, than].map((v) => v.split(".").map(Number));
  return a[0] !== b[0] ? a[0] < b[0] : (a[1] ?? 0) < (b[1] ?? 0);
}

export function header(s: HubSummary): string {
  const where = s.local_only ? "this machine only" : "the local network";
  const discovery = s.discovery ? "announced by DNS-SD" : "not announced";
  return `<h1>${escape(s.name)}</h1>
<p class="dim">ws://${escape(s.address)}/link, ${where}, ${discovery}. ${s.version ? `Protocol ${escape(s.version)}. ` : ""}Id ${escape(s.id)}. Ports by ${escape(s.backend)}. Up ${duration(s.now / 1e6)}.</p>
<p>${toggle("test-pattern", s.test_pattern, s.test_pattern ? "Test pattern on" : "Test pattern off")}
${toggle("accept-graphs", !!s.accept_graphs, `Accept graphs from tools: ${s.accept_graphs ? "on" : "off"}`, {}, "When this is on, a tool such as the Unity Editor may replace the graph of a route. The hub remembers it.")}</p>`;
}

export function ports(list: PortSummary[], feeds: FeedSummary[]): string {
  if (list.length === 0) return `<p class="dim">No MIDI port on this machine.</p>`;
  const rows = [...list]
    .sort((a, b) => Number(b.input) - Number(a.input) || a.name.localeCompare(b.name))
    .map((p) => {
      const feed = p.feed != null ? feeds.find((f) => f.id === p.feed)?.name ?? `#${p.feed}` : "";
      const clock = p.input ? toggle("clock-port", p.clock, p.clock ? "Followed" : "Follow clock", { port: p.name }) : "";
      return `<tr><td>${p.input ? "in" : "out"}</td><td>${escape(p.name)}</td>
<td>${toggle("port", p.open, p.open ? "Open" : "Closed", { port: p.name, input: p.input ? 1 : 0 })}</td>
<td>${escape(feed)}</td><td>${clock}</td><td class="problem">${escape(p.error ?? "")}</td></tr>`;
    })
    .join("");
  return `<table><thead><tr><th></th><th>Port</th><th></th><th>Feed</th><th>MIDI clock</th><th></th></tr></thead><tbody>${rows}</tbody></table>`;
}

export function feeds(list: FeedSummary[], peers: PeerSummary[]): string {
  if (list.length === 0) return `<p class="dim">No feed.</p>`;
  const name = (id: number) => (id === 0 ? "hub" : peers.find((p) => p.id === id)?.name ?? `peer ${id}`);
  const rows = [...list]
    .sort((a, b) => a.name.localeCompare(b.name))
    .map((f) => {
      const extra: string[] = [];
      if (f.kind === "state") extra.push(`${f.nodes} nodes, revision ${f.revision}`);
      if (f.tempo != null) extra.push(`${f.tempo.toFixed(2)} BPM`);
      if (f.takes_commands) extra.push(`${f.commands} commands`);
      const commands = f.takes_commands ? toggle("commands", f.commands_on, f.commands_on ? "Commands on" : "Commands off", { feed: f.id }) : "";
      return `<tr><td>${escape(f.name)}</td><td>${escape(f.kind)}${f.writable ? " (out)" : ""}</td><td>${escape(name(f.publisher))}</td>
<td>${toggle("feed", f.on, f.on ? "On" : "Off", { feed: f.id })} ${commands}</td>
<td>${f.subscribers.map((s) => escape(name(s))).join(", ")}</td>
<td class="num">${count(f.messages)}</td><td class="num">${count(f.frames)}</td><td class="num ${f.dropped > 0 ? "problem" : ""}">${count(f.dropped)}</td>
<td class="dim">${extra.join(", ")}</td></tr>`;
    })
    .join("");
  return `<table><thead><tr><th>Feed</th><th>Kind</th><th>From</th><th></th><th>To</th><th>Messages</th><th>Frames</th><th>Dropped</th><th></th></tr></thead><tbody>${rows}</tbody></table>`;
}

export function peers(list: PeerSummary[]): string {
  if (list.length === 0) return `<p class="dim">No peer connected.</p>`;
  const rows = list
    .map((p) => {
      const stale = p.statistics_age != null && p.statistics_age > 3 ? " (old)" : "";
      return `<tr><td>${escape(p.name)}<div class="dim">${escape(p.application)}, ${ROLES[p.role] ?? p.role}, ${escape(p.address)}</div></td>
<td>${duration(p.connected_for)}</td><td class="num">${count(p.frames_in)} / ${count(p.frames_out)}</td>
<td class="num ${p.dropped > 0 ? "problem" : ""}">${count(p.dropped)}</td><td class="num">${p.queued}</td>
<td>${delay(p.hub_delay)}</td><td>${delay(p.round_trip)}</td><td>${delay(p.arrival)}</td><td>${delay(p.application_age)}${stale}</td>
<td class="num">${p.offset != null ? ms(p.offset) : "–"}</td><td class="num ${p.gaps ? "problem" : ""}">${p.gaps ?? "–"}</td>
<td class="dim">${p.subscriptions.map(escape).join(", ")}</td></tr>`;
    })
    .join("");
  return `<table><thead><tr><th>Peer</th><th>For</th><th>Frames in / out</th><th>Dropped</th><th>Queued</th>
<th>Hub delay</th><th>Round trip</th><th>Age at arrival</th><th>Age when read</th><th>Offset</th><th>Gaps</th><th>Subscriptions</th></tr></thead><tbody>${rows}</tbody></table>
<p class="dim">Delays: median / 99th percentile / worst (samples) over each peer's last second. The hub delay is the hub's own, from a message's stamp to its frame written to the peer; the others are measured by the client and sent once a second.</p>`;
}

/** The monitor, newest first, at most `limit` lines, of the feeds that pass `filter`. */
export function monitor(lines: MonitorLine[], feeds: FeedSummary[], filter = "", limit = 64): string {
  const name = (id: number) => feeds.find((f) => f.id === id)?.name ?? `#${id}`;
  const wanted = filter.trim().toLowerCase();
  const shown = [...lines]
    .sort((a, b) => b.time - a.time)
    .filter((l) => !wanted || name(l.feed).toLowerCase().includes(wanted) || l.text.toLowerCase().includes(wanted))
    .slice(0, limit);
  if (shown.length === 0) return `<p class="dim">Nothing has passed yet.</p>`;
  return `<pre>${shown
    .map((l) => `${(l.time / 1e6).toFixed(3).padStart(10)} ${l.outgoing ? "→" : "←"} ${escape(name(l.feed)).padEnd(28)} ${escape(l.text)}`)
    .join("\n")}</pre>`;
}

export function commands(s: HubSummary): string {
  if (s.commands.length === 0) return `<p class="dim">No command yet.</p>`;
  const peer = (id: number) => s.peers.find((p) => p.id === id)?.name ?? `peer ${id}`;
  const rows = [...s.commands]
    .reverse()
    .map((c) => `<tr><td class="num">${(c.time / 1e6).toFixed(3)}</td><td>${escape(peer(c.peer))}</td><td>${escape(c.node)}</td><td>${escape(c.what)}</td><td>${escape(c.result)}</td><td>${c.delay != null ? ms(c.delay) : ""}</td></tr>`)
    .join("");
  return `<table><thead><tr><th>Time</th><th>From</th><th>Node</th><th>Command</th><th>Result</th><th>Delay</th></tr></thead><tbody>${rows}</tbody></table>`;
}

/** Every section of the window, by the id of its element. */
export function sections(s: HubSummary, monitorFilter = ""): Record<string, string> {
  return {
    header: header(s),
    ports: ports(s.ports, s.feeds),
    feeds: feeds(s.feeds, s.peers),
    peers: peers(s.peers),
    monitor: monitor(s.monitor, s.feeds, monitorFilter),
    commands: commands(s),
  };
}

/** What a control asks of the core, read from its data attributes. */
export type Action =
  | { kind: "test-pattern"; on: boolean }
  | { kind: "accept-graphs"; on: boolean }
  | { kind: "feed"; feed: number; on: boolean }
  | { kind: "commands"; feed: number; on: boolean }
  | { kind: "port"; port: string; input: boolean; open: boolean }
  | { kind: "clock-port"; port: string | null };

export function action(data: DOMStringMap): Action | null {
  const on = data.on === "1";
  switch (data.action) {
    case "test-pattern":
      return { kind: "test-pattern", on };
    case "accept-graphs":
      return { kind: "accept-graphs", on };
    case "feed":
      return { kind: "feed", feed: Number(data.feed), on };
    case "commands":
      return { kind: "commands", feed: Number(data.feed), on };
    case "port":
      return { kind: "port", port: data.port ?? "", input: data.input === "1", open: on };
    case "clock-port":
      return { kind: "clock-port", port: on ? data.port ?? null : null };
    default:
      return null;
  }
}
