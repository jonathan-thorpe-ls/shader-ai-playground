// The hub's window: shows the summaries the core sends at a fixed rate (event "summary") and
// sends its controls back as Tauri commands. It never speaks the Link protocol. Opened with
// `?harness=channels-1,channels-2` (the capture harness, plan D27), it plays recorded summaries
// instead and records the commands in `window.__linkCommands`.

import { render } from "preact";
import { App, TABS, type Tab } from "./app";
import { harnessFromAddress, tauriBackend } from "./backend";
import { html } from "./html";
import "./styles.css";

const address = new URLSearchParams(location.search);
const backend = (await harnessFromAddress(location.search)) ?? (await tauriBackend());
const asked = address.get("tab") as Tab | null;
render(
  html`<${App} backend=${backend} initialTab=${asked && TABS.includes(asked) ? asked : "hub"} view=${address.get("view") ?? undefined} route=${address.get("route")} />`,
  document.getElementById("app")!,
);
