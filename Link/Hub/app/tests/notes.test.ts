// The Notes tab (plan M11) rendered from summaries recorded from the real hub
// (`record_the_notes_summaries` in link-hub-core's window_fixtures.rs).

import type { VNode } from "preact";
import { render as renderNode } from "preact-render-to-string";
import { describe, expect, it } from "vitest";
import { html } from "../src/html";
import { bendRangeOf, KeyStrip, keyName, keyPlace, NEW_PORT, newOutput, NotesTab, pitchPlace, PortPicker, portGroups, stripRange } from "../src/notes";
import type { NoteOutputSummary } from "../src/types";
import type { HubSummary } from "../src/types";
import one from "./fixtures/notes-1.json";
import two from "./fixtures/notes-2.json";

const s1 = one as unknown as HubSummary;
const s2 = two as unknown as HubSummary;
const render = (v: VNode | VNode[]) => renderNode(v as VNode);
const text = (markup: string) => markup.replace(/<[^>]+>/g, " ").replace(/&nbsp;|\s+/g, " ");

describe("the Notes tab", () => {
  it("shows the hub channel, made, with the streams in flight", () => {
    const t = text(render(html`<${NotesTab} s=${s1} backend=${null} />`));
    expect(t).toContain("hub/notes");
    expect(t).toMatch(/2 of 64/);
    expect(t).toContain("made");
  });

  it("shows each output, its port and state, and the route that feeds it", () => {
    const m = render(html`<${NotesTab} s=${s1} backend=${null} />`);
    const t = text(m);
    expect(m).toContain('data-output="bars"');
    expect(m).toContain('data-output="a synth"');
    expect(t).toContain("IAC Driver Bus 1");
    expect(t).toContain("playing");
    expect(t).toContain("missing-port");
    expect(t).toContain("fed by strikes to notes");
    expect(m).toContain("has-problem");
  });

  it("marks the keys that sound, with their member channels", () => {
    const m = render(html`<${NotesTab} s=${s1} backend=${null} />`);
    expect(m).toMatch(/class="key white sounding[^"]*" data-key="60"/);
    expect(m).toMatch(/class="key white sounding[^"]*" data-key="67"/);
    expect(m.match(/class="key [a-z]+ sounding/g)?.length).toBe(2);
  });

  it("draws the bend and the pressure a later summary carries", () => {
    const o = s2.channels!.noteOutputs![0];
    const n = o.notes.find((x) => x.bend !== 0)!;
    expect(n).toBeDefined();
    const m = render(html`<${KeyStrip} notes=${o.notes} />`);
    expect(m).toContain(`height:${Math.round(n.pressure * 100)}%`);
    expect(m).toContain(`class="bend" style="left:${pitchPlace(n.key + n.bend, 36).toFixed(1)}px"`);
    expect(m.match(/class="bend"/g)?.length).toBe(o.notes.filter((x) => Math.abs(x.bend) >= 0.01).length);
  });

  it("tells the hub's own delay of a contact to its bytes", () => {
    const o = s1.channels!.noteOutputs!.find((x) => x.output.name === "bars")!;
    expect(o.delay!.count).toBeGreaterThan(0);
    const t = text(render(html`<${NotesTab} s=${s1} backend=${null} />`));
    expect(t).toContain(`contact to bytes ${(o.delay!.median / 1000).toFixed(2)} ms`);
  });

  it("offers a route to notes from the contact channels", () => {
    const t = text(render(html`<${NotesTab} s=${s1} backend=${null} />`));
    expect(t).toContain("Strikes To Notes/strikes (pitchedCollision)");
    expect(t).toContain("Strikes To Notes/keys (pitchedTouch)");
  });

  it("says what is missing when no hub channel or no output exists", () => {
    const empty = { ...s1, channels: { ...s1.channels!, hubChannels: [], noteOutputs: [] } } as HubSummary;
    const t = text(render(html`<${NotesTab} s=${empty} backend=${null} />`));
    expect(t).toContain("No hub channel");
    expect(t).toContain("No note output");
    expect(t).toContain("make a hub channel of the note schema");
  });
});

describe("its helpers", () => {
  it("names keys as the MIDI section does, middle C being C4", () => {
    expect(keyName(60)).toBe("C4");
    expect(keyName(61)).toBe("C♯4");
    expect(keyName(21)).toBe("A0");
  });

  it("widens the strip to the octaves of every note", () => {
    expect(stripRange([])).toEqual([36, 83]);
    expect(stripRange([{ stream: 1, channel: 2, key: 100, bend: 0, pressure: 0, slide: 0, ending: false }])).toEqual([36, 107]);
    expect(stripRange([{ stream: 1, channel: 2, key: 20, bend: 0, pressure: 0, slide: 0, ending: false }])).toEqual([12, 83]);
  });

  it("lays the keys out as a keyboard, a bend between two keys' centres", () => {
    expect(keyPlace(36, 36)).toEqual({ left: 0, width: 14, black: false });
    expect(keyPlace(37, 36)).toEqual({ left: 9.5, width: 9, black: true });
    expect(keyPlace(48, 36).left).toBe(7 * 14);
    expect(pitchPlace(36, 36)).toBe(7);
    expect(pitchPlace(36.5, 36)).toBe((7 + 14) / 2);
    expect(pitchPlace(48, 36) - pitchPlace(36, 36)).toBe(7 * 14);
  });

  it("gives the bend range the hub uses when none is written", () => {
    expect(bendRangeOf(newOutput("a", "notes", ""))).toBe(48);
    expect(bendRangeOf({ ...newOutput("a", "notes", ""), mode: "plain" })).toBe(2);
    expect(bendRangeOf({ ...newOutput("a", "notes", ""), bendRange: 24 })).toBe(24);
  });

  it("lists the machine's ports, those the hub made, and a missing choice apart", () => {
    const outputs = (s1.channels?.noteOutputs ?? []) as NoteOutputSummary[];
    const made = { ...outputs[0], portOpen: true, output: { ...outputs[0].output, port: "Link Notes" } };
    const g = portGroups(["IAC Driver Bus 1", "Link Hub"], [made], "Gone Synth");
    expect(g.map((x) => x.label)).toEqual(["This machine's ports", "Made by the hub", "Not found now"]);
    expect(g[1].ports).toEqual(["Link Notes"]);
    expect(g[2].ports).toEqual(["Gone Synth"]);
    // A port of the machine, or one the hub made, is not repeated as missing.
    expect(portGroups(["IAC Driver Bus 1"], [made], "Link Notes").map((x) => x.label)).toEqual(["This machine's ports", "Made by the hub"]);
    // An output whose port is not open made nothing.
    expect(portGroups(["IAC Driver Bus 1"], [{ ...made, portOpen: false }], "").map((x) => x.label)).toEqual(["This machine's ports"]);
  });

  it("chooses a port from a list, with New port… only where ports can be made", () => {
    const groups = portGroups(["IAC Driver Bus 1", "Link Hub"], [], "Link Hub");
    const m = render(html`<${PortPicker} cls="output-port" value="Link Hub" groups=${groups} canMake=${true} onPick=${() => {}} />`);
    expect(m).toContain("<select");
    expect(m).toMatch(/<optgroup label="This machine(&#39;|')s ports">/);
    expect(m).toContain(`value="${NEW_PORT}"`);
    expect(m).toContain("New port…");
    expect(m).not.toContain("<input");
    const none = render(html`<${PortPicker} cls="output-port" value="" groups=${groups} canMake=${false} onPick=${() => {}} />`);
    expect(none).toContain("choose a port");
    expect(none).not.toContain("New port…");
    const missing = render(html`<${PortPicker} cls="output-port" value="Gone Synth" groups=${portGroups(["IAC Driver Bus 1"], [], "Gone Synth")} canMake=${true} onPick=${() => {}} />`);
    expect(missing).toContain("Gone Synth (not found)");
  });
});
