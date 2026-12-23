// What the window talks to: the hub's core through Tauri, or, for the capture harness and the
// tests (plan §5.7, D27), a stand-in that plays summaries recorded from the real hub and
// records the commands it is sent. The window never speaks the Link protocol.

import type { GraphFile, GraphOffer, HubSettings, HubSummary, RouteGraph } from "./types";

export interface Backend {
  /** Sends a command to the core; resolves with its answer. */
  invoke<T>(command: string, args?: Record<string, unknown>): Promise<T>;
  /** Calls back with each summary the core sends, at its rate. */
  onSummary(callback: (s: HubSummary) => void): Promise<void>;
}

export async function tauriBackend(): Promise<Backend> {
  const { invoke } = await import("@tauri-apps/api/core");
  const { listen } = await import("@tauri-apps/api/event");
  return {
    invoke: (command, args) => invoke(command, args),
    onSummary: async (callback) => {
      await listen<HubSummary>("summary", (e) => callback(e.payload));
    },
  };
}

/** A command the stand-in was sent, in order. */
export interface RecordedCommand {
  command: string;
  args: Record<string, unknown>;
}

const SETTINGS: HubSettings = {
  id: "0000000000005eed",
  name: "Studio Hub",
  port: 47400,
  local_only: true,
  discovery: false,
  open_inputs: [],
  open_outputs: [],
  clock_port: null,
  signature: [4, 4],
  pass_clock: false,
  test_pattern: true,
  accept_graphs: false,
};

/**
 * Plays the summaries in turn, one every `interval` ms, looping, and records every command.
 * A command answers what the hub would where the window reads the answer (the summary, the
 * settings, the session's file); the others answer nothing.
 */
export function standInBackend(summaries: HubSummary[], interval = 100, recorded: RecordedCommand[] = [], graphs: Record<string, RouteGraph> = {}, templates: GraphFile[] = [], offers: GraphOffer[] = []): Backend & { recorded: RecordedCommand[]; next(): HubSummary } {
  let at = 0;
  const callbacks: ((s: HubSummary) => void)[] = [];
  const next = () => {
    const s = summaries[at % summaries.length];
    at++;
    callbacks.forEach((c) => c(s));
    return s;
  };
  if (interval > 0 && typeof setInterval !== "undefined") setInterval(next, interval);
  return {
    recorded,
    next,
    invoke: async <T>(command: string, args: Record<string, unknown> = {}): Promise<T> => {
      recorded.push({ command, args });
      switch (command) {
        case "summary":
          return summaries[Math.max(0, at - 1) % summaries.length] as T;
        case "settings":
          return SETTINGS as T;
        case "save_hub_session":
          return (String(args.path ?? "") || "Window.hubsession.json") as T;
        case "open_hub_session_dialog":
          return null as T;
        case "save_hub_session_dialog":
          return "Window.hubsession.json" as T;
        case "route_graph":
          return (graphs[String(args.name)] ?? null) as T;
        case "graph_templates":
          return templates as T;
        case "import_graph_dialog":
          // The last template stands for the file picked.
          return (templates.at(-1) ?? null) as T;
        case "graph_offers":
          // A file taken is offered no more.
          return offers.filter((o) => !recorded.some((c) => c.command === "take_graph_offer" && c.args.route === o.route)) as T;
        case "take_graph_offer":
          return (templates.at(-1) ?? null) as T;
        case "export_graph_dialog":
          return `Graphs/${String(args.route)}.linkgraph.json` as T;
        case "note_ports":
          return { ports: ["IAC Driver Bus 1", "Link Hub", "Prophet Rev2"], canMake: true } as T;
        default:
          return undefined as T;
      }
    },
    onSummary: async (callback) => {
      callbacks.push(callback);
    },
  };
}

/**
 * The stand-in named by the page's address (`?harness=channels-1,channels-2`), fetched from the
 * recorded fixtures; null in the window. `&watch=none` plays them with no channel watched.
 */
export async function harnessFromAddress(search: string): Promise<(Backend & { recorded: RecordedCommand[] }) | null> {
  const names = new URLSearchParams(search).get("harness");
  if (!names) return null;
  const summaries: HubSummary[] = [];
  for (const name of names.split(",")) {
    const response = await fetch(`/tests/fixtures/${encodeURIComponent(name)}.json`);
    const s = (await response.json()) as HubSummary;
    if (new URLSearchParams(search).get("watch") === "none" && s.channels) s.channels.watched = null;
    summaries.push(s);
  }
  const interval = Number(new URLSearchParams(search).get("interval") ?? "100");
  // `&graphs=graph-routes`: what `route_graph` answers, by route, recorded from the hub.
  const graphsName = new URLSearchParams(search).get("graphs");
  const graphs = graphsName ? ((await (await fetch(`/tests/fixtures/${encodeURIComponent(graphsName)}.json`)).json()) as Record<string, RouteGraph>) : {};
  // `&templates=graph-templates`: what `graph_templates` answers, recorded from the hub.
  const templatesName = new URLSearchParams(search).get("templates");
  const templates = templatesName ? ((await (await fetch(`/tests/fixtures/${encodeURIComponent(templatesName)}.json`)).json()) as GraphFile[]) : [];
  // `&offer=<route>`: a graph file of that name is offered to the route.
  const offers = new URLSearchParams(search).getAll("offer").map((route) => ({ route, file: `${route}.linkgraph.json`, written: Date.UTC(2026, 11, 23, 14, 30) }));
  const backend = standInBackend(summaries, interval, [], graphs, templates, offers);
  (globalThis as unknown as { __linkCommands: RecordedCommand[] }).__linkCommands = backend.recorded;
  // What it plays, for a capture that changes it while the page is open.
  (globalThis as unknown as { __linkPlays: unknown }).__linkPlays = { summaries, graphs };
  return backend;
}
