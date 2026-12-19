// The Routes tab (plan M8) rendered from summaries recorded from the real hub, and the
// window's own working of a mapping (`evaluate`) against the specification's fixtures, so that
// the values the editor shows are those the hub gives.

import type { VNode } from "preact";
import { render as renderNode } from "preact-render-to-string";
import { describe, expect, it } from "vitest";
import { AssignmentEditor } from "../src/assignment";
import { applyStep, evaluate, readerOf } from "../src/curve";
import { html } from "../src/html";
import { canonical, channelOf, newRoute, parseEnd, plan, RoutesTab, uniqueName } from "../src/routes";
import type { Assignment, HubSummary } from "../src/types";
import two from "./fixtures/channels-2.json";

const s2 = two as unknown as HubSummary;
const render = (v: VNode | VNode[]) => renderNode(v as VNode);
const text = (markup: string) => markup.replace(/<[^>]+>/g, " ").replace(/&nbsp;|\s+/g, " ");
const LETTERS: Record<string, number> = { x: 0, y: 1, z: 2, w: 3, r: 0, g: 1, b: 2, a: 3 };

describe("the window's working of a mapping, against Channels.md's fixtures", () => {
  const fixtures = import.meta.glob("../../../Specs/Fixtures/mapping/*.json", { eager: true, import: "default" }) as Record<string, any>;
  expect(Object.keys(fixtures).length).toBeGreaterThanOrEqual(4);
  for (const [path, j] of Object.entries(fixtures)) {
    const name = path.split("/").pop()!;
    it(`gives at the begin what ${name} gives`, () => {
      const modes: Record<string, string> = Object.fromEntries(j.to.fields.map((f: { name: string; mode: string }) => [f.name, f.mode]));
      // The first begin the route admits (Channels.md §6, *admit*) is the one the first begin out comes from.
      const admit = j.route?.admit;
      const begin = j.in.find((r: { record: string; fields: Record<string, number[]> }) => {
        if (r.record !== "begin") return false;
        if (!admit) return true;
        const v = r.fields[admit.field]?.[0] ?? 0;
        return v >= (admit.min ?? -Infinity) && v <= (admit.max ?? Infinity);
      });
      const out = j.out.find((r: { record: string; stream: number }) => r.record === "begin");
      const read = readerOf(begin.fields, 0);
      let checked = 0;
      for (const a of j.mapping.assignments as Assignment[]) {
        const [field, part] = a.to.split(".");
        if (modes[field] === "final" || !out?.fields[field]) continue;
        const v = evaluate(a, read);
        if (v === undefined) continue;
        expect(v, `${name} ${a.to}`).toBeCloseTo(out.fields[field][part ? LETTERS[part] : 0], 5);
        checked++;
      }
      expect(checked).toBeGreaterThan(0);
    });
  }

  it("steps to the nearest note of a scale, the lower at equal distance", () => {
    const major = { scale: { root: 60, degrees: [0, 2, 4, 5, 7, 9, 11] } };
    expect(applyStep(major, 66)).toBe(65);
    expect(applyStep(major, 66.2)).toBe(67);
    expect(applyStep(major, 49.4)).toBe(50);
    expect(applyStep({ size: 0.25 }, 0.6)).toBeCloseTo(0.5);
  });
});

describe("the Routes tab", () => {
  it("shows each route with its state", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} />`);
    const t = text(out);
    expect(out).toContain('data-route="pad to lights"');
    expect(t).toContain("Left/pad");
    expect(t).toContain("Right/lights");
    expect(t).toMatch(/pad to the studio .*missing-client/);
    expect(out).not.toContain("route-editor");
    expect(t).toContain("A new route");
  });

  it("opens a route's editor: the source with its present values, each destination field with what writes it", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} initialSelected="pad to lights" />`);
    expect(out).toContain('data-editing="pad to lights"');
    for (const f of ["key", "level", "tint", "fade"]) expect(out).toContain(`data-field="${f}"`);
    expect((out.match(/class="assignment"/g) ?? []).length).toBe(4);
    const t = text(out);
    expect(t).toContain("0.30 0.55");
    expect(t).toContain("gives 3.60");
    expect(t).toMatch(/the latest stream, 0\.\d\d s old/);
  });

  it("edits a route whose client is absent against the schema it kept", () => {
    const out = render(html`<${RoutesTab} s=${s2} backend=${null} initialSelected="pad to the studio" />`);
    const t = text(out);
    expect(t).toContain("Its client is not connected");
    expect(t).toContain("Studio/lights schema not known yet");
    expect(t).toContain("missing-client no peer named 'Studio' is connected");
  });

  it("says what writes each destination field", () => {
    const r = newRoute("t", { owner: "A", channel: "a", schema: { name: "a", fields: [{ name: "level", type: "float", mode: "changing" }, { name: "x", type: "vector2", mode: "changing" }] } }, { owner: "B", channel: "b", schema: { name: "b", fields: [{ name: "level", type: "float", mode: "changing" }, { name: "glow", type: "float", mode: "changing" }, { name: "x", type: "float", mode: "changing" }] } });
    r.mapping.assignments.push({ to: "glow", kind: "constant", value: 1 });
    expect(plan(r).map((p) => [p.field.name, p.assignments.length, p.copies])).toEqual([["level", 0, true], ["glow", 1, false], ["x", 0, false]]);
  });

  it("reads an end, finds a free name and compares routes whatever their order", () => {
    expect(parseEnd("Left/pad")).toEqual({ owner: "Left", channel: "pad", schema: { name: "", fields: [] } });
    expect(parseEnd("pad")).toBeNull();
    expect(parseEnd("*/pad")?.owner).toBe("*");
    expect(uniqueName(s2, "pad to lights")).toBe("pad to lights 2");
    expect(uniqueName(s2, "fresh")).toBe("fresh");
    expect(canonical({ b: 1, a: { d: 2, c: 3 } })).toBe(canonical({ a: { c: 3, d: 2 }, b: 1 }));
    expect(channelOf(s2, { owner: "*", channel: "pad", schema: { name: "", fields: [] } })?.id).toBe(4);
  });
});

describe("the assignment editor's forms", () => {
  const pad = s2.channels!.channels.find((c) => c.channel === "pad")!;
  const form = (a: Assignment) => render(html`<${AssignmentEditor} assignment=${a} sources=${pad.fields} onChange=${() => {}} onRemove=${() => {}} />`);

  it("shows a modulation's base and modulators", () => {
    const out = form({ to: "level", kind: "modulation", base: { from: "pressure", in: [0, 1], out: [0, 1] }, modulators: [{ from: "speed", in: [0, 1], out: [0, 1], amount: 0.5, op: "add" }] });
    expect(out).toContain('class="modulation"');
    expect(out).toContain('<option selected value="add">');
    expect(text(out)).toContain("Add a modulator");
  });

  it("shows a step and when", () => {
    const out = form({ to: "level", kind: "remap", from: "pressure", in: [0, 1], out: [48, 72], when: "begin", step: { scale: { root: 60, degrees: [0, 2, 4, 5, 7, 9, 11] } } });
    expect(out).toContain('<option selected value="begin">');
    expect(out).toContain('<option selected value="scale">');
    expect(out).toContain('<option selected value="major">');
    expect(out).toContain('class="link remove-assignment"');
  });

  it("offers each component of a source", () => {
    expect(form({ to: "level", kind: "copy", from: "position.y" })).toContain('<option selected value="position.y">');
  });

  it("keeps a kind it does not know as it is", () => {
    expect(text(form({ to: "level", kind: "formula", text: "x * 2" }))).toContain("A kind this window does not know");
  });
});
