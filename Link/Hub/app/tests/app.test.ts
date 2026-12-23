// The window's components (plan M6), rendered to HTML against summaries recorded from the real
// hub (core/tests/window_fixtures.rs). What needs a page (the editor keeping its draft while
// summaries arrive, S6) is checked by the capture harness, tests/capture.mjs.

import { describe, expect, it } from "vitest";
import type { VNode } from "preact";
import { render as renderNode } from "preact-render-to-string";
import { App, HubTab } from "../src/app";
import { standInBackend } from "../src/backend";
import { ChannelsTab, demandText, groups, scales } from "../src/channels";
import { html } from "../src/html";
import { SessionBar, sessionErrors } from "../src/session";
import type { HubSummary } from "../src/types";
import one from "./fixtures/channels-1.json";
import two from "./fixtures/channels-2.json";

const s1 = one as unknown as HubSummary;
const s2 = two as unknown as HubSummary;
// htm types its result as a node or a list of them; each template here makes one.
const render = (v: VNode | VNode[]) => renderNode(v as VNode);
const text = (markup: string) => markup.replace(/<[^>]+>/g, " ").replace(/&nbsp;|\s+/g, " ");

describe("the Channels tab", () => {
  it("groups channels by owner, the hub first", () => {
    expect(groups(s2).map((g) => [g.name, g.channels.map((c) => c.channel)])).toEqual([
      ["The hub", ["testPattern"]],
      ["Left", ["echo", "pad"]],
      ["Right", ["lights"]],
      ["Live", ["macros"]],
    ]);
  });

  it("says what the hub asks of each channel", () => {
    const by = (name: string) => s2.channels!.channels.find((c) => c.channel === name)!;
    expect(demandText(by("pad"))).toBe("wanted at 100/s, every field");
    expect(demandText(by("macros"))).toBe("not wanted");
    expect(demandText(by("lights"))).toBe("written by the hub");
  });

  it("shows every channel with its access, demand, routes and controls", () => {
    const out = render(html`<${ChannelsTab} s=${s2} backend=${null} />`);
    const t = text(out);
    for (const name of ["testPattern", "pad", "echo", "lights", "macros"]) expect(out).toContain(`<b>${name}</b>`);
    expect(out).toContain('class="chip access-rw"');
    expect(t).toContain("→ pad to lights");
    expect(t).toContain("← pad to lights");
    // A written-only channel has no rate and cannot be watched.
    const lights = out.slice(out.indexOf('data-channel="6"'), out.indexOf("</tr>", out.indexOf('data-channel="6"')));
    expect(lights).not.toContain("Watch");
    expect(lights).not.toContain("<select");
    // The watched channel is marked and its streams are shown as bars.
    expect(out).toMatch(/<tr class="watched" data-channel="4">/);
    expect(t).toContain("Left/pad · 2 streams in flight");
    expect((out.match(/class="bar"/g) ?? []).length).toBe(2 * (1 + 2 + 1 + 1 + 1));
  });

  it("scales the bars by the largest value of each field", () => {
    const sc = scales(s2.channels!.watched!.streams);
    expect(sc.source).toBe(2);
    expect(sc.pressure).toBe(1);
  });

  it("says when nothing is watched", () => {
    const quiet = { ...s1, channels: { ...s1.channels!, watched: null } };
    expect(text(render(html`<${ChannelsTab} s=${quiet} backend=${null} />`))).toContain("Watch a readable channel");
  });
});

describe("the Hub tab and the session bar", () => {
  it("shows each peer's kind and offers its description", () => {
    const out = render(html`<${HubTab} s=${s2} backend=${null} />`);
    expect(out).toContain('class="chip kind-engine"');
    expect(out).toContain('class="chip kind-workstation"');
    expect(text(out)).toContain("Description (6)");
    expect(text(out)).toContain("Feeds");
    expect(text(out)).toContain("MIDI ports");
  });

  it("shows the session's name, its file and its errors", () => {
    expect(sessionErrors(s2)).toEqual([]);
    const spoilt = structuredClone(s2);
    spoilt.channels!.routes.find((r) => r.route.name === "pad to the studio")!.errors.push({ code: "schema", text: "no field" });
    expect(sessionErrors(spoilt).map((e) => `${e.route} ${e.error.code}`)).toEqual(["pad to the studio missing-client", "pad to the studio schema"]);
    const out = render(html`<${SessionBar} s=${s2} backend=${null} />`);
    expect(out).toContain('value="Window"');
    expect(text(out)).toContain("not saved yet");
    expect(text(out)).toContain("0 errors, 1 waiting");
    spoilt.channels!.routes[0].warnings = [{ code: "no-range", text: "taken as 0 to 1" }];
    expect(text(render(html`<${SessionBar} s=${spoilt} backend=${null} />`))).toContain("2 errors, 1 warning");
    expect(out).toMatch(/<button[^>]*disabled[^>]*>Save<\/button>/);
  });

  it("marks a peer that speaks an older protocol than the hub", () => {
    const s = structuredClone(s2);
    s.version = "0.10";
    [s.peers[0].version, s.peers[1].version] = ["0.9", "0.10"];
    const out = render(html`<${HubTab} s=${s} backend=${null} />`);
    expect(out.match(/older than the hub/g)).toHaveLength(1);
    expect(text(out)).toContain("Protocol 0.10");
    expect(text(out)).toContain("0.9 △ older than the hub");
    expect(render(html`<${HubTab} s=${s2} backend=${null} />`)).not.toContain("peer-version");
  });

  it("opens on the tab it is asked for", () => {
    const backend = standInBackend([s1, s2], 0);
    expect(render(html`<${App} backend=${backend} initial=${s2} initialTab="channels" />`)).toContain('class="tab selected" data-tab="channels"');
    expect(render(html`<${App} backend=${backend} initial=${s2} />`)).toContain('class="tab selected" data-tab="hub"');
  });
});
