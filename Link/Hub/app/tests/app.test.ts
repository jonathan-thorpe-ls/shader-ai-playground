// The window's components (plan M6), rendered to HTML against summaries recorded from the real
// hub (core/tests/window_fixtures.rs). What needs a page (the editor keeping its draft while
// summaries arrive, S6) is checked by the capture harness, tests/capture.mjs.

import { describe, expect, it } from "vitest";
import type { VNode } from "preact";
import { render as renderNode } from "preact-render-to-string";
import { App, EditorProbe, HubTab } from "../src/app";
import { AssignmentEditor } from "../src/assignment";
import { standInBackend } from "../src/backend";
import { ChannelsTab, demandText, groups, scales } from "../src/channels";
import { changeCurveType, changeKind, curveAt, mapValue, movePoint } from "../src/curve";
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

describe("curves (Channels.md §5)", () => {
  it("gives each type's value", () => {
    expect(curveAt({ type: "linear" }, 0.25)).toBeCloseTo(0.25);
    expect(curveAt({ type: "power", exponent: 2 }, 0.5)).toBeCloseTo(0.25);
    expect(curveAt({ type: "smoothstep" }, 0.5)).toBeCloseTo(0.5);
    expect(curveAt({ type: "smoothstep" }, 0.25)).toBeCloseTo(0.15625);
    expect(curveAt({ type: "steps", count: 4 }, 0.6)).toBeCloseTo(0.5);
    expect(curveAt({ type: "steps", count: 4 }, 1)).toBe(1);
    const p = { type: "points", points: [[0.2, 0.1], [0.6, 0.9]] as [number, number][] };
    expect(curveAt(p, 0)).toBeCloseTo(0.1);
    expect(curveAt(p, 0.4)).toBeCloseTo(0.5);
    expect(curveAt(p, 1)).toBeCloseTo(0.9);
  });

  it("maps a value through in, curve and out, clamped unless told", () => {
    const a = { to: "level", kind: "curve", from: "pressure", in: [0, 1] as [number, number], out: [0, 10] as [number, number], curve: { type: "power", exponent: 2 } };
    expect(mapValue(a, 0.6)).toBeCloseTo(3.6);
    expect(mapValue(a, 2)).toBeCloseTo(10);
    expect(mapValue({ ...a, kind: "remap", clamp: false }, 2)).toBeCloseTo(20);
  });

  it("changes kind keeping the source and the ranges", () => {
    const a = { to: "level", kind: "curve", from: "pressure", in: [0, 1] as [number, number], out: [0, 10] as [number, number], curve: { type: "power", exponent: 2 } };
    expect(changeKind(a, "remap")).toEqual({ to: "level", kind: "remap", from: "pressure", in: [0, 1], out: [0, 10] });
    expect(changeKind(a, "copy")).toEqual({ to: "level", kind: "copy", from: "pressure" });
    expect(changeKind(a, "constant")).toEqual({ to: "level", kind: "constant", value: 0 });
    expect(changeKind(changeKind(a, "copy"), "curve").curve).toEqual({ type: "power", exponent: 2 });
    expect(changeCurveType(undefined, "points").points).toHaveLength(3);
  });

  it("keeps a moved point between its neighbours", () => {
    const c = { type: "points", points: [[0, 0], [0.5, 0.5], [1, 1]] as [number, number][] };
    expect(movePoint(c, 1, 1.4, 0.7).points![1]).toEqual([1, 0.7]);
    expect(movePoint(c, 1, -1, 0.2).points![1]).toEqual([0, 0.2]);
    expect(c.points[1]).toEqual([0.5, 0.5]);
  });
});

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
    expect(sessionErrors(s2)).toEqual([{ route: "pad to the studio", error: { code: "missing-client", text: "no peer named 'Studio' is connected" } }]);
    const out = render(html`<${SessionBar} s=${s2} backend=${null} />`);
    expect(out).toContain('value="Window"');
    expect(text(out)).toContain("not saved yet");
    expect(text(out)).toContain("1 error");
    expect(out).toMatch(/<button[^>]*disabled[^>]*>Save<\/button>/);
  });

  it("opens on the tab it is asked for", () => {
    const backend = standInBackend([s1, s2], 0);
    expect(render(html`<${App} backend=${backend} initial=${s2} initialTab="channels" />`)).toContain('class="tab selected" data-tab="channels"');
    expect(render(html`<${App} backend=${backend} initial=${s2} />`)).toContain('class="tab selected" data-tab="hub"');
  });
});

describe("the assignment editor", () => {
  const pad = s2.channels!.channels.find((c) => c.channel === "pad")!;
  const route = s2.channels!.routes[0].route;

  it("shows a curve's form, its curve and the live value through it", () => {
    const out = render(html`<${EditorProbe} s=${s2} route="pad to lights" to="level" backend=${null} />`);
    expect(out).toContain('data-to="level"');
    expect(out).toContain('<svg class="curve"');
    expect(out).toMatch(/<path d="M0\.0,120\.0 L/);
    expect(text(out)).toContain("now 0.60");
    expect(text(out)).toContain("gives 3.60");
    for (const f of pad.fields) expect(out).toMatch(new RegExp(`<option (selected )?value="${f.name}">`));
    expect(out).toContain('<option selected value="pressure">');
  });

  it("shows each kind's own form", () => {
    const form = (i: number) => text(render(html`<${AssignmentEditor} assignment=${route.mapping.assignments[i]} sources=${pad.fields} onChange=${() => {}} />`));
    expect(form(1)).toContain("from");
    expect(form(1)).not.toContain("clamp");
    expect(form(2)).toContain("value");
    const points = render(html`<${AssignmentEditor} assignment=${{ to: "level", kind: "curve", from: "pressure", curve: { type: "points", points: [[0, 0], [0.5, 0.2], [1, 1]] } }} sources=${pad.fields} onChange=${() => {}} />`);
    expect((points.match(/class="handle"/g) ?? []).length).toBe(3);
  });
});
