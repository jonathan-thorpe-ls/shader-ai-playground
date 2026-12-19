// The window (plan §5.7): the session bar above tabs, the Hub tab as the window was, and the
// Channels tab. Each tab is a function of the latest summary; editors keep their own state.

import { useEffect, useState } from "preact/hooks";
import { AssignmentEditor } from "./assignment";
import type { Backend } from "./backend";
import { ChannelsTab } from "./channels";
import { readerOf } from "./curve";
import { html } from "./html";
import { NotesTab } from "./notes";
import { Peers } from "./peers";
import { RoutesTab } from "./routes";
import { SessionBar } from "./session";
import type { Assignment, HubSettings, HubSummary } from "./types";
import { action, commands, feeds, header, monitor, ports } from "./view";

export const TABS = ["hub", "channels", "routes", "notes"] as const;
export type Tab = (typeof TABS)[number];
const TAB_NAMES: Record<Tab, string> = { hub: "Hub", channels: "Channels", routes: "Routes", notes: "Notes" };

/** HTML made by `view.ts`, whose controls carry `data-action`, set as such. */
function Raw(props: { html: string; class?: string }) {
  return html`<div class=${props.class ?? ""} dangerouslySetInnerHTML=${{ __html: props.html }}></div>`;
}

function Settings(props: { backend: Backend | null }) {
  const [s, setS] = useState<HubSettings | null>(null);
  const [saved, setSaved] = useState("");
  useEffect(() => {
    props.backend?.invoke<HubSettings>("settings").then(setS, () => {});
  }, [props.backend]);
  if (!s) return html`<p class="dim">Reading the settings…</p>`;
  return html`<form class="settings" onSubmit=${async (e: Event) => {
      e.preventDefault();
      await props.backend?.invoke("save_settings", { settings: s });
      setSaved("Saved: they apply when the hub starts again.");
    }}>
    <label>Name <input type="text" size="32" value=${s.name} onInput=${(e: Event) => setS({ ...s, name: (e.target as HTMLInputElement).value })} /></label>
    <label>Port <input type="number" min="1" max="65535" value=${String(s.port)} onInput=${(e: Event) => setS({ ...s, port: Number((e.target as HTMLInputElement).value) || s.port })} /></label>
    <label><input type="checkbox" checked=${s.local_only} onChange=${(e: Event) => setS({ ...s, local_only: (e.target as HTMLInputElement).checked })} /> This machine only</label>
    <label><input type="checkbox" checked=${s.discovery} onChange=${(e: Event) => setS({ ...s, discovery: (e.target as HTMLInputElement).checked })} /> Announce by DNS-SD</label>
    <button type="submit">Save for the next start</button>
    <span class="dim">${saved}</span>
  </form>`;
}

export function HubTab(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void }) {
  const { s, backend } = props;
  const [paused, setPaused] = useState<string | null>(null);
  const [filter, setFilter] = useState("");
  // Controls act on pointer down: the tables are replaced several times a second, and a click
  // would be lost if its element were replaced between press and release.
  const onPointerDown = async (e: PointerEvent) => {
    const target = (e.target as HTMLElement).closest<HTMLElement>("[data-action]");
    if (!target) return;
    const a = action(target.dataset);
    if (!a || !backend) return;
    e.preventDefault();
    try {
      switch (a.kind) {
        case "test-pattern":
          await backend.invoke("set_test_pattern", { on: a.on });
          break;
        case "feed":
          await backend.invoke("switch_feed", { id: a.feed, on: a.on });
          break;
        case "commands":
          await backend.invoke("switch_commands", { id: a.feed, on: a.on });
          break;
        case "port":
          await backend.invoke("set_port", { port: a.port, input: a.input, open: a.open });
          break;
        case "clock-port":
          await backend.invoke("set_clock_port", { port: a.port });
          break;
      }
    } catch (problem) {
      props.onProblem?.(String(problem));
    }
  };
  const monitorHtml = monitor(s.monitor, s.feeds, filter);
  return html`<div onPointerDown=${onPointerDown}>
    <${Raw} html=${header(s)} />
    <section><h2>Peers</h2><${Peers} peers=${s.peers} /></section>
    <section><h2>Feeds</h2><${Raw} html=${feeds(s.feeds, s.peers)} /></section>
    <section><h2>MIDI ports</h2><${Raw} html=${ports(s.ports, s.feeds)} /></section>
    <section><h2>Monitor</h2>
      <p class="controls">
        <label><input type="checkbox" checked=${paused !== null} onChange=${(e: Event) => setPaused((e.target as HTMLInputElement).checked ? monitorHtml : null)} /> Pause</label>
        <input type="search" placeholder="Feed or message" value=${filter} onInput=${(e: Event) => setFilter((e.target as HTMLInputElement).value)} />
      </p>
      <${Raw} html=${paused ?? monitorHtml} />
    </section>
    <section><h2>Commands</h2><${Raw} html=${commands(s)} /></section>
    <section><h2>Settings</h2>
      <${Settings} backend=${backend} />
      <p class="controls"><label>Window refreshed
        <select onChange=${(e: Event) => backend?.invoke("set_rate", { hz: Number((e.target as HTMLSelectElement).value) })}>
          ${[2, 5, 10, 30].map((r) => html`<option value=${String(r)} selected=${r === 10}>${r}</option>`)}
        </select> times a second</label></p>
    </section>
  </div>`;
}

/**
 * The editor of one assignment of a route alone, with the live values of its source, for the
 * harness, which S6 drives (`?view=editor`). In the window it is part of the Routes tab.
 */
export function EditorProbe(props: { s: HubSummary; route: string; to: string; backend: Backend | null }) {
  const r = props.s.channels?.routes.find((x) => x.route.name === props.route);
  const a = r?.route.mapping.assignments.find((x) => x.to === props.to);
  if (!r || !a) return html`<p class="dim">No assignment ${props.to} in ${props.route}.</p>`;
  const source = props.s.channels?.channels.find((c) => c.ownerName === r.route.from.owner && c.channel === r.route.from.channel);
  const w = props.s.channels?.watched;
  const latest = w && source && w.feed === source.id && w.streams.length > 0 ? w.streams[0] : null;
  const live = latest ? readerOf(latest.values, latest.age) : undefined;
  return html`<section><h2>${r.route.name}: ${r.route.from.owner}/${r.route.from.channel} → ${r.route.to.owner}/${r.route.to.channel}</h2>
    <${AssignmentEditor} key=${`${r.route.name}/${a.to}`} assignment=${a} sources=${source?.fields ?? []} live=${live} onChange=${(next: Assignment) => {
      const assignments = r.route.mapping.assignments.map((x) => (x.to === next.to ? next : x));
      props.backend?.invoke("set_route", { route: { ...r.route, mapping: { ...r.route.mapping, assignments } } });
    }} />
  </section>`;
}

export function App(props: { backend: Backend | null; initialTab?: Tab; view?: string; probe?: { route: string; to: string }; route?: string | null; initial?: HubSummary | null }) {
  const [s, setS] = useState<HubSummary | null>(props.initial ?? null);
  const [tab, setTab] = useState<Tab>(props.initialTab ?? "hub");
  const [problem, setProblem] = useState("");
  useEffect(() => {
    if (!props.backend) return;
    props.backend.onSummary(setS);
    props.backend.invoke<HubSummary>("summary").then(setS, (p) => setProblem(String(p)));
  }, [props.backend]);
  if (!s) return html`<p class="dim">Waiting for the hub…</p>`;
  if (props.view === "editor")
    return html`<${EditorProbe} s=${s} route=${props.probe?.route ?? "pad to lights"} to=${props.probe?.to ?? "level"} backend=${props.backend} />`;
  return html`<div>
    <${SessionBar} s=${s} backend=${props.backend} onProblem=${setProblem} />
    <nav class="tabs">${TABS.map((t) => html`<button class=${`tab ${t === tab ? "selected" : ""}`} data-tab=${t} onClick=${() => setTab(t)}>${TAB_NAMES[t]}</button>`)}</nav>
    <p class="problem">${problem}</p>
    <main>
      ${tab === "hub" ? html`<${HubTab} s=${s} backend=${props.backend} onProblem=${setProblem} />` : ""}
      ${tab === "channels" ? html`<${ChannelsTab} s=${s} backend=${props.backend} onProblem=${setProblem} />` : ""}
      ${tab === "routes" ? html`<${RoutesTab} s=${s} backend=${props.backend} onProblem=${setProblem} initialSelected=${props.route ?? null} />` : ""}
      ${tab === "notes" ? html`<${NotesTab} s=${s} backend=${props.backend} onProblem=${setProblem} />` : ""}
    </main>
  </div>`;
}
