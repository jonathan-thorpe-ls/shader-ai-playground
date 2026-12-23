// The window's view against a summary the real hub wrote (tests/fixtures/summary.json: the
// headless hub with its test pattern and one Unity client, taken from the M5 run), with no
// window and no hub.

import { describe, expect, it } from "vitest";
import summaryJson from "./fixtures/summary.json";
import type { HubSummary } from "../src/types";
import { action, delay, escape, feeds, header, monitor, ms, peers, ports, sections } from "../src/view";

const summary = summaryJson as HubSummary;

function withState(): HubSummary {
  const s: HubSummary = structuredClone(summary);
  s.feeds.push({
    id: 7, name: "live/state", kind: "state", publisher: 9, on: false, takes_commands: true, commands_on: true, writable: false,
    subscribers: [1], frames: 3, messages: 40, dropped: 0, commands: 2, nodes: 31, revision: 12, tempo: null,
  });
  s.peers.push({ ...s.peers[0], id: 9, name: "Mock <Live>", role: 2, round_trip: null, arrival: null, application_age: null, offset: null, gaps: null, statistics_age: null });
  s.commands.push({ time: 12_000_000, peer: 1, feed: 7, node: "tracks/0/clips/1", what: "call fire", result: "done", delay: 1_250 });
  return s;
}

describe("numbers", () => {
  it("writes microseconds as milliseconds", () => {
    expect(ms(108)).toBe("0.11 ms");
    expect(ms(11_496)).toBe("11.5 ms");
    expect(ms(250_000)).toBe("250 ms");
  });
  it("writes a delay as median, 99th percentile and worst, or a dash", () => {
    expect(delay({ count: 48, median: 108, p99: 172, worst: 172 })).toContain("0.11 ms / 0.17 ms / 0.17 ms");
    expect(delay(null)).toBe("–");
    expect(delay({ count: 0, median: 0, p99: 0, worst: 0 })).toBe("–");
  });
  it("escapes what peers name", () => {
    expect(escape(`<a href="x">&'`)).toBe("&lt;a href=&quot;x&quot;&gt;&amp;&#39;");
  });
});

describe("the sections", () => {
  it("say where the hub listens and whether the test pattern plays", () => {
    const h = header(summary);
    expect(h).toContain("Spike");
    expect(h).toContain("this machine only");
    expect(h).toContain("not announced");
    expect(h).toContain(`data-action="test-pattern" data-on="0"`);
    // Graphs from tools: off until its user puts it on.
    expect(h).toContain(`switch off" data-action="accept-graphs" data-on="1"`);
    expect(header({ ...summary, accept_graphs: true })).toContain(`switch on" data-action="accept-graphs" data-on="0"`);
  });
  it("list the ports with their feed", () => {
    const p = ports(summary.ports, summary.feeds);
    expect(p).toContain("Microsoft GS Wavetable Synth");
    expect(p).toContain(`data-action="port"`);
  });
  it("list the feeds with their switch, publisher and subscribers", () => {
    const s = withState();
    const f = feeds(s.feeds, s.peers);
    expect(f).toContain("midi/in/Link Test Pattern");
    expect(f).toContain(`data-action="feed" data-on="0" data-feed="1"`);
    expect(f).toContain(`data-action="feed" data-on="1" data-feed="7"`);
    expect(f).toContain(`data-action="commands" data-on="0" data-feed="7"`);
    expect(f).toContain("31 nodes, revision 12");
    expect(f).toContain("Mock &lt;Live&gt;");
    expect(f).toContain("SoundSynthesis");
  });
  it("show each peer's delays and its statistics", () => {
    const p = peers(summary.peers);
    expect(p).toContain("SoundSynthesis");
    expect(p).toContain("Unity 6000.7.0f1");
    expect(p).toContain("0.11 ms / 0.17 ms / 0.17 ms");
    expect(p).toContain("11.5 ms / 30.5 ms / 30.5 ms");
  });
  it("show the monitor newest first, filtered", () => {
    const m = monitor(summary.monitor, summary.feeds, "", 3);
    const lines = m.split("\n");
    expect(lines.length).toBe(3);
    expect(lines[0]).toContain("12.054");
    expect(monitor(summary.monitor, summary.feeds, "bend", 64).split("\n").every((l) => l.includes("bend"))).toBe(true);
    expect(monitor([], summary.feeds)).toContain("Nothing has passed");
  });
  it("give every section from one summary", () => {
    const all = sections(withState());
    expect(Object.keys(all).sort()).toEqual(["commands", "feeds", "header", "monitor", "peers", "ports"]);
    expect(all.commands).toContain("call fire");
    expect(all.commands).toContain("1.25 ms");
  });
});

describe("actions", () => {
  it("read what a control asks for", () => {
    expect(action({ action: "feed", feed: "7", on: "1" })).toEqual({ kind: "feed", feed: 7, on: true });
    expect(action({ action: "commands", feed: "7", on: "0" })).toEqual({ kind: "commands", feed: 7, on: false });
    expect(action({ action: "port", port: "Keys", input: "1", on: "1" })).toEqual({ kind: "port", port: "Keys", input: true, open: true });
    expect(action({ action: "clock-port", port: "Keys", on: "1" })).toEqual({ kind: "clock-port", port: "Keys" });
    expect(action({ action: "clock-port", port: "Keys", on: "0" })).toEqual({ kind: "clock-port", port: null });
    expect(action({ action: "accept-graphs", on: "1" })).toEqual({ kind: "accept-graphs", on: true });
    expect(action({ action: "test-pattern", on: "1" })).toEqual({ kind: "test-pattern", on: true });
    expect(action({ action: "nothing" })).toBeNull();
  });
});
