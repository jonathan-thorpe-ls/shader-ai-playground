// Above the tabs (plan §5.7): the hub session's name and file, New, Open, Save and Save as, and
// the count of errors, which opens their list with the route each belongs to. Open and Save as
// show the system's file dialog in the sessions folder (`Link/Sessions` in the repository).

import { useState } from "preact/hooks";
import type { Backend } from "./backend";
import { html } from "./html";
import { waitingFor } from "./routes";
import type { HubSummary, RouteError, RouteSummary } from "./types";

/** Every error of the session, with the route it belongs to. A route that only waits for its client has none. */
export function sessionErrors(s: HubSummary): { route: string; error: RouteError }[] {
  return (s.channels?.routes ?? []).filter((r) => !waitingFor(s, r)).flatMap((r) => r.errors.map((error) => ({ route: r.route.name, error })));
}

/** Every warning of the session (Graphs.md §5), which stops no route. */
export function sessionWarnings(s: HubSummary): { route: string; error: RouteError }[] {
  return (s.channels?.routes ?? []).filter((r) => r.route.on).flatMap((r) => (r.warnings ?? []).map((error) => ({ route: r.route.name, error })));
}

export function SessionBar(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void }) {
  const { s, backend } = props;
  const session = s.channels?.session ?? null;
  const [listOpen, setListOpen] = useState(false);
  const [name, setName] = useState<string | null>(null);
  const act = async (command: string, args: Record<string, unknown> = {}) => {
    try {
      await backend?.invoke(command, args);
    } catch (problem) {
      props.onProblem?.(String(problem));
    }
  };
  const errors = sessionErrors(s);
  const warnings = sessionWarnings(s);
  const waiting = (s.channels?.routes ?? []).map((r: RouteSummary) => ({ r, names: waitingFor(s, r) })).filter((x) => x.names);
  const nothing = errors.length + warnings.length + waiting.length === 0;
  const shownName = name ?? session?.name ?? "";
  return html`<div class="session">
    <label>Hub session <input class="session-name" type="text" size="24" value=${shownName}
      onInput=${(e: Event) => setName((e.target as HTMLInputElement).value)}
      onChange=${(e: Event) => { const v = (e.target as HTMLInputElement).value.trim(); setName(null); if (v) act("set_hub_session_name", { name: v }); }} /></label>
    <span class="dim">${session?.file ?? "not saved yet"}</span>
    <button onClick=${() => act("new_hub_session")}>New</button>
    <button onClick=${() => act("open_hub_session_dialog")}>Open…</button>
    <button onClick=${() => act("save_hub_session", { path: null })} disabled=${!session?.file}>Save</button>
    <button onClick=${() => act("save_hub_session_dialog")}>Save as…</button>
    <button class=${`errors ${errors.length > 0 ? "problem" : warnings.length > 0 ? "warning" : "dim"}`} onClick=${() => setListOpen(!listOpen)}>${errors.length} error${errors.length === 1 ? "" : "s"}${warnings.length > 0 ? `, ${warnings.length} warning${warnings.length === 1 ? "" : "s"}` : ""}${waiting.length > 0 ? `, ${waiting.length} waiting` : ""}</button>
    ${listOpen
      ? html`<ul class="error-list">${nothing ? html`<li class="dim">No error.</li>` : ""}
        ${errors.map((e) => html`<li><b>${e.route}</b>: <span class="problem">${e.error.code}</span> ${e.error.text}</li>`)}
        ${warnings.map((e) => html`<li><b>${e.route}</b>: <span class="warning">${e.error.code}</span> ${e.error.text}</li>`)}
        ${waiting.map((x) => html`<li class="dim"><b>${x.r.route.name}</b>: waiting for ${x.names!.join(" and ") || "its client"}</li>`)}</ul>`
      : ""}
  </div>`;
}
