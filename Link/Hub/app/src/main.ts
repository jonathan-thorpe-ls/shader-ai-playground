// The hub's window: shows the summaries the core sends at a fixed rate (event "summary") and
// sends the switches back as Tauri commands. It never speaks the Link protocol.

import { invoke } from "@tauri-apps/api/core";
import { listen } from "@tauri-apps/api/event";
import type { HubSettings, HubSummary } from "./types";
import { action, sections } from "./view";
import "./styles.css";

const shown: Record<string, string> = {};
let last: HubSummary | null = null;
let paused = false;

function element<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T;
}

function show(s: HubSummary) {
  last = s;
  const filter = element<HTMLInputElement>("monitor-filter").value;
  for (const [id, html] of Object.entries(sections(s, filter))) {
    if (id === "monitor" && paused) continue;
    // Only what changed is replaced, so that a control under the pointer stays put.
    if (shown[id] === html) continue;
    shown[id] = html;
    element(id).innerHTML = html;
  }
}

async function refresh() {
  show(await invoke<HubSummary>("summary"));
}

// Controls act on pointer down: the tables are replaced several times a second, and a click
// would be lost if its element were replaced between press and release.
document.addEventListener("pointerdown", async (e) => {
  const target = (e.target as HTMLElement).closest<HTMLElement>("[data-action]");
  if (!target) return;
  const a = action(target.dataset);
  if (!a) return;
  e.preventDefault();
  try {
    switch (a.kind) {
      case "test-pattern":
        await invoke("set_test_pattern", { on: a.on });
        break;
      case "feed":
        await invoke("switch_feed", { id: a.feed, on: a.on });
        break;
      case "commands":
        await invoke("switch_commands", { id: a.feed, on: a.on });
        break;
      case "port":
        await invoke("set_port", { port: a.port, input: a.input, open: a.open });
        break;
      case "clock-port":
        await invoke("set_clock_port", { port: a.port });
        break;
    }
  } catch (problem) {
    element("problem").textContent = String(problem);
  }
  await refresh();
});

element<HTMLInputElement>("monitor-pause").addEventListener("change", (e) => {
  paused = (e.target as HTMLInputElement).checked;
});
element<HTMLInputElement>("monitor-filter").addEventListener("input", () => {
  if (last) show(last);
});
element<HTMLSelectElement>("rate").addEventListener("change", async (e) => {
  await invoke("set_rate", { hz: Number((e.target as HTMLSelectElement).value) });
});

async function loadSettings() {
  const s = await invoke<HubSettings>("settings");
  element<HTMLInputElement>("settings-name").value = s.name;
  element<HTMLInputElement>("settings-port").value = String(s.port);
  element<HTMLInputElement>("settings-local").checked = s.local_only;
  element<HTMLInputElement>("settings-discovery").checked = s.discovery;
  element("settings-form").onsubmit = async (e) => {
    e.preventDefault();
    s.name = element<HTMLInputElement>("settings-name").value.trim() || s.name;
    s.port = Number(element<HTMLInputElement>("settings-port").value) || s.port;
    s.local_only = element<HTMLInputElement>("settings-local").checked;
    s.discovery = element<HTMLInputElement>("settings-discovery").checked;
    await invoke("save_settings", { settings: s });
    element("settings-saved").textContent = "Saved: they apply when the hub starts again.";
  };
}

await listen<HubSummary>("summary", (e) => show(e.payload));
await refresh();
await loadSettings();
