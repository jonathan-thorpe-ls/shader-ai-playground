// Above the tabs (plan §5.7): the hub session's name and file, New, Open, Save and Save as, and
// the count of errors, which opens their list with the route each belongs to.

import { useState } from "preact/hooks";
import type { Backend } from "./backend";
import { html } from "./html";
import type { HubSummary, RouteError } from "./types";

/** Every error of the session, with the route it belongs to. */
export function sessionErrors(s: HubSummary): { route: string; error: RouteError }[] {
  return (s.channels?.routes ?? []).flatMap((r) => r.errors.map((error) => ({ route: r.route.name, error })));
}

export function SessionBar(props: { s: HubSummary; backend: Backend | null; onProblem?: (p: string) => void }) {
  const { s, backend } = props;
  const session = s.channels?.session ?? null;
  const [listOpen, setListOpen] = useState(false);
  const [asking, setAsking] = useState<"open" | "save-as" | null>(null);
  const [path, setPath] = useState("");
  const [name, setName] = useState<string | null>(null);
  const act = async (command: string, args: Record<string, unknown> = {}) => {
    try {
      await backend?.invoke(command, args);
    } catch (problem) {
      props.onProblem?.(String(problem));
    }
  };
  const errors = sessionErrors(s);
  const shownName = name ?? session?.name ?? "";
  return html`<div class="session">
    <label>Hub session <input class="session-name" type="text" size="24" value=${shownName}
      onInput=${(e: Event) => setName((e.target as HTMLInputElement).value)}
      onChange=${(e: Event) => { const v = (e.target as HTMLInputElement).value.trim(); setName(null); if (v) act("set_hub_session_name", { name: v }); }} /></label>
    <span class="dim">${session?.file ?? "not saved yet"}</span>
    <button onClick=${() => act("new_hub_session")}>New</button>
    <button onClick=${() => { setAsking("open"); setPath(""); }}>Open…</button>
    <button onClick=${() => act("save_hub_session", { path: null })} disabled=${!session?.file}>Save</button>
    <button onClick=${() => { setAsking("save-as"); setPath(session?.file ?? ""); }}>Save as…</button>
    <button class=${`errors ${errors.length > 0 ? "problem" : "dim"}`} onClick=${() => setListOpen(!listOpen)}>${errors.length} error${errors.length === 1 ? "" : "s"}</button>
    ${asking
      ? html`<form class="ask" onSubmit=${(e: Event) => {
          e.preventDefault();
          const p = path.trim();
          if (p) act(asking === "open" ? "open_hub_session" : "save_hub_session", { path: p });
          setAsking(null);
        }}>
          <input type="text" size="48" placeholder="A path, ending .hubsession.json" value=${path} onInput=${(e: Event) => setPath((e.target as HTMLInputElement).value)} />
          <button type="submit">${asking === "open" ? "Open" : "Save"}</button>
          <button type="button" onClick=${() => setAsking(null)}>Cancel</button>
        </form>`
      : ""}
    ${listOpen
      ? html`<ul class="error-list">${errors.length === 0 ? html`<li class="dim">No error.</li>` : errors.map((e) => html`<li><b>${e.route}</b>: <span class="problem">${e.error.code}</span> ${e.error.text}</li>`)}</ul>`
      : ""}
  </div>`;
}
