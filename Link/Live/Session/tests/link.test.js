// link.js under Node with a fake Live built from each session fixture (Docs/Link/Phase2-
// AbletonLive.md §5.11, M7). Run from Link/Live/Session: `node --test tests`.

"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { load, readSession, readTree } = require("./fake_max.js");

const FIXTURES = ["empty", "small", "group"];

// ---------------------------------------------------------------------------- helpers

// The size of an OSC message as udpsend would write it (LiveSession.md §7.1).
function oscSize(list) {
    const str = (s) => (Buffer.byteLength(String(s)) + 4) & ~3;
    let n = str(list[0]) + str("," + "x".repeat(list.length - 1));
    for (const a of list.slice(1)) n += typeof a == "number" ? 4 : str(a);
    return n;
}

// Starts the device on a session, welcomed, with an interest; returns the fake Max.
function started(name, interest) {
    const session = readSession(name);
    const max = load(session);
    max.call("name", session.song.name);
    if (session.source.buffer !== null) max.call("buffer", session.source.buffer);
    max.call("offset", session.source.output_offset);
    max.call("ready");
    const hello = max.sent();
    assert.deepEqual(hello, [["/link/hello", 1, "0.1.0", "11.3.22", 47402]]);
    max.receive("/link/welcome", 1, "Test Hub");
    max.receive("/link/interest", ...(interest || ["**"]));
    max.advance(100);
    return max;
}

// The snapshot of one generation, slices checked; returns its records as [path, tag, value].
function snapshotOf(messages) {
    const slices = messages.filter((m) => m[0] == "/link/snapshot");
    assert.ok(slices.length > 0, "no snapshot");
    const generation = slices[0][1];
    const records = [];
    slices.forEach((s, i) => {
        assert.equal(s[1], generation);
        assert.equal(s[2], i, "slices in order");
        assert.equal(s[3], i == slices.length - 1 ? 1 : 0, "only the last is last");
        assert.ok(oscSize(s) <= 8192, `slice ${i}: ${oscSize(s)} bytes`);
        assert.equal((s.length - 4) % 3, 0);
        for (let k = 4; k < s.length; k += 3) records.push([s[k], s[k + 1], s[k + 2]]);
    });
    return { generation, records, slices: slices.length };
}

// A text after its guard (LiveSession.md §7.3).
function unguard(v) {
    assert.equal(typeof v, "string", "a text is sent as a string");
    assert.equal(v.charAt(0), ":", "a text is sent after its guard");
    return v.slice(1);
}

// Records into a tree as the bridge makes it: ancestors declared when first named, in order.
function treeOf(records) {
    const nodes = new Map();
    const node = (p) => {
        if (!nodes.has(p)) {
            const i = p.lastIndexOf("/");
            if (i > 0) node(p.slice(0, i));
            nodes.set(p, { type: "nothing", value: null, actions: [] });
        }
        return nodes.get(p);
    };
    for (const [p, tag, v] of records) {
        if (tag == "x") {
            for (const k of [...nodes.keys()]) if (k == p || k.startsWith(p + "/")) nodes.delete(k);
            continue;
        }
        const n = node(p);
        if (tag == "a") n.actions = v === 0 ? [] : String(v).split(",").filter(Boolean);
        else if (tag == "n") Object.assign(n, { type: "nothing", value: null });
        else if (tag == "b") Object.assign(n, { type: "bool", value: !!v });
        else if (tag == "i") Object.assign(n, { type: "int", value: v });
        else if (tag == "f") Object.assign(n, { type: "float", value: v });
        else if (tag == "s") Object.assign(n, { type: "text", value: unguard(v) });
        else if (tag == "c") Object.assign(n, { type: "colour", value: [(v >> 16) & 255, (v >> 8) & 255, v & 255, 255] });
        else if (tag == "v") Object.assign(n, { type: "floats", value: unguard(v).split(" ").filter(Boolean).map(Number) });
        else assert.fail("tag " + tag);
    }
    return nodes;
}

function differences(nodes, fixture) {
    const out = [];
    const got = [...nodes.entries()];
    if (got.length != fixture.length) out.push(`${got.length} nodes, the fixture ${fixture.length}`);
    for (let i = 0; i < Math.min(got.length, fixture.length); i++) {
        const [p, n] = got[i];
        const [fp, ft, fv, fa] = fixture[i];
        if (p != fp) {
            out.push(`${p} where the fixture has ${fp}`);
            break;
        }
        const close = (a, b) => Math.abs(a - b) < 1e-6;
        const same =
            n.type == ft &&
            (ft == "float" ? close(n.value, fv) : ft == "floats" ? n.value.length == fv.length && n.value.every((x, k) => close(x, fv[k])) : JSON.stringify(n.value) == JSON.stringify(fv));
        if (!same) out.push(`${p}: ${n.type} ${JSON.stringify(n.value)}, the fixture ${ft} ${JSON.stringify(fv)}`);
        if (JSON.stringify(n.actions) != JSON.stringify(fa || [])) out.push(`${p}: actions ${n.actions}, the fixture ${fa || []}`);
    }
    return out;
}

// The steps of changes, slices joined, in order; each slice checked (LiveSession.md §7.3).
function changesOf(messages) {
    const steps = [];
    let open = null;
    for (const m of messages.filter((m) => m[0] == "/link/changes")) {
        const [, , step, slice, last] = m;
        assert.ok(oscSize(m) <= 8192, `step ${step} slice ${slice}: ${oscSize(m)} bytes`);
        if (slice == 0) {
            assert.equal(open, null, "a step begins while another is open");
            open = { step, records: [] };
        }
        assert.ok(open && open.step == step, "slices of one step together");
        for (let k = 5; k < m.length; k += 3) open.records.push([m[k], m[k + 1], m[k + 1] == "s" || m[k + 1] == "v" ? unguard(m[k + 2]) : m[k + 2]]);
        if (last) {
            if (steps.length) assert.equal(step, steps.at(-1).step + 1, "steps in order");
            steps.push(open);
            open = null;
        }
    }
    assert.equal(open, null, "a step left open");
    return steps.map((s) => s.records);
}

function result(max, ...command) {
    max.receive("/link/command", ...command);
    const r = max.sent().filter((m) => m[0] == "/link/result");
    assert.equal(r.length, 1);
    // The text after its guard (LiveSession §7.4).
    const text = r[0][4];
    assert.ok(typeof text == "string" && text.charAt(0) == ":", "a guarded text: " + text);
    return r[0].slice(1, 4).concat([text.substring(1)]);
}

// ---------------------------------------------------------------------------- tests

for (const name of FIXTURES) {
    test(`${name}: the snapshot is the fixture's tree`, () => {
        const max = started(name);
        const snap = snapshotOf(max.sent());
        const diff = differences(treeOf(snap.records), readTree(name));
        assert.deepEqual(diff, [], diff.join("\n"));
    });
}

test("a value changed in Live is one step of changes", () => {
    const max = started("small");
    const { generation } = snapshotOf(max.sent());
    max.live.change("live_set tracks 0", "mute", 1);
    max.live.change("live_set tracks 0 devices 0 parameters 1", "value", 0.25);
    max.live.change("live_set", "tempo", 98.5);
    const sent = max.sent();
    assert.ok(sent.every((m) => m[0] != "/link/changes" || m[1] == generation));
    assert.deepEqual(changesOf(sent), [
        [["tracks/0/mute", "b", 1]],
        [
            ["tracks/0/devices/0/parameters/1/value", "f", 0.25],
            ["tracks/0/devices/0/parameters/1/display", "s", "0.25"],
        ],
        [["song/tempo", "f", 98.5]],
    ]);
});

test("a launch: triggered with its start beat, then playing", () => {
    const max = started("small");
    snapshotOf(max.sent());
    max.live.change("live_set", "current_song_time", 5.5);
    max.receive("/link/command", 3, "tracks/0/clips/0", "call", "launch");
    const first = max.sent();
    assert.deepEqual(first.at(-1), ["/link/result", 3, 0, 0, ":done"]);
    assert.deepEqual(max.live.calls.filter((c) => c[1] == "fire"), [["live_set tracks 0 clip_slots 0", "fire"]]);
    max.live.change("live_set tracks 0", "playing_slot_index", 0);
    max.live.change("live_set tracks 0", "fired_slot_index", -1);
    const steps = changesOf(first.concat(max.sent()));
    assert.deepEqual(steps, [
        [
            ["tracks/0/fired_slot", "i", 0],
            ["tracks/0/clips/0/triggered", "b", 1],
            // 1 Bar in 4/4 after beat 5.5.
            ["tracks/0/clips/0/start_beat", "f", 8],
            // The notes from the launch on, sorted, five numbers each (LiveSession.md §3.3).
            ["tracks/0/clips/0/notes", "v", "45 0 1 100 0 48 1 0.5 90 0 52 2 1 100 1"],
        ],
        [
            ["tracks/0/playing_slot", "i", 0],
            ["tracks/0/clips/0/playing", "b", 1],
        ],
        [
            ["tracks/0/fired_slot", "i", -1],
            ["tracks/0/clips/0/triggered", "b", 0],
            ["tracks/0/clips/0/start_beat", "n", 0],
        ],
    ]);
    // Notes edited while it plays, in the next task; then stopped: nothing.
    const clip = max.live.obj(max.live.obj(max.live.obj(max.live.liveSet).lists.tracks[0]).lists.clip_slots[0]).singles.clip;
    max.live.setNotes(clip, [[45, 0, 1, 100, 0]]);
    max.advance(10);
    max.live.change("live_set tracks 0", "playing_slot_index", -2);
    assert.deepEqual(changesOf(max.sent()), [
        [["tracks/0/clips/0/notes", "v", "45 0 1 100 0"]],
        [
            ["tracks/0/playing_slot", "i", -1],
            ["tracks/0/clips/0/playing", "b", 0],
            ["tracks/0/clips/0/notes", "n", 0],
        ],
    ]);
});

test("a clip's notes are cut to 128, and only with the part notes", () => {
    const session = readSession("small");
    session.tracks[0].playing_slot = 0;
    session.tracks[0].clips[0].notes = Array.from({ length: 300 }, (_, k) => [36 + (k % 48), k * 0.125, 0.125, 100, 0]);
    let max = load(session);
    max.call("ready");
    max.sent();
    max.receive("/link/welcome", 1, "Test Hub");
    max.receive("/link/interest", "**");
    max.advance(100);
    const { records } = snapshotOf(max.sent());
    const notes = records.find((r) => r[0] == "tracks/0/clips/0/notes");
    assert.equal(unguard(notes[2]).split(" ").length, 5 * 128);
    max = load(session);
    max.call("part", "mixer", "clips");
    max.call("ready");
    max.sent();
    max.receive("/link/welcome", 1, "Test Hub");
    max.receive("/link/interest", "**");
    max.advance(100);
    assert.equal(snapshotOf(max.sent()).records.find((r) => r[0] == "tracks/0/clips/0/notes"), undefined);
});

test("a clip added to a slot brings its nodes, in the next task", () => {
    const max = started("small");
    snapshotOf(max.sent());
    const live = max.live;
    const slot = live.resolve("live_set tracks 0 clip_slots 1");
    const clip = live.add(null, { name: "Fill", color: 0x10a4ee, length: 2, looping: 1, loop_start: 0, loop_end: 2, launch_quantization: 0 });
    live.obj(slot).singles.clip = clip;
    live.change(slot, "has_clip", 1);
    assert.deepEqual(changesOf(max.sent()), [], "nothing in Live's notification");
    max.advance(1);
    const steps = changesOf(max.sent());
    assert.equal(steps.length, 1);
    assert.deepEqual(steps[0].slice(0, 3), [
        ["tracks/0/clips/1", "a", "launch"],
        ["tracks/0/clips/1/has_clip", "b", 1],
        ["tracks/0/clips/1/name", "s", "Fill"],
    ]);
});

test("commands: sets in range, calls, and refusals with their reasons", () => {
    const max = started("small");
    snapshotOf(max.sent());
    const live = max.live;
    assert.deepEqual(result(max, 1, "tracks/0/volume", "set", "f", 0.5), [1, 0, 0, "done"]);
    assert.deepEqual(live.sets.at(-1), ["live_set tracks 0 mixer_device volume", "value", 0.5]);
    assert.deepEqual(result(max, 2, "tracks/0/volume", "set", "f", 1.5).slice(0, 3), [2, 1, 6]);
    assert.deepEqual(result(max, 3, "song/tempo", "set", "i", 140), [3, 0, 0, "done"]);
    assert.deepEqual(result(max, 4, "song/tempo", "set", "s", ":fast").slice(0, 3), [4, 1, 6]);
    assert.deepEqual(result(max, 5, "tracks/0/name", "set", "s", ":X").slice(0, 3), [5, 1, 7]);
    assert.deepEqual(result(max, 6, "tracks/9/mute", "set", "b", 1).slice(0, 3), [6, 1, 3]);
    assert.deepEqual(result(max, 7, "tracks/0/clips/1", "call", "launch").slice(0, 3), [7, 1, 5], "an empty slot");
    assert.deepEqual(result(max, 8, "scenes/1", "call", "launch"), [8, 0, 0, "done"]);
    assert.deepEqual(live.calls.at(-1), ["live_set scenes 1", "fire"]);
    assert.deepEqual(result(max, 9, "song", "call", "start"), [9, 0, 0, "done"]);
    assert.deepEqual(live.calls.at(-1), ["live_set", "start_playing"]);
    assert.deepEqual(result(max, 10, "song", "call", "rewind").slice(0, 3), [10, 1, 5]);
    assert.deepEqual(result(max, 11, "tracks/0/devices/0/parameters/1/value", "set", "f", 0.75), [11, 0, 0, "done"]);
    assert.deepEqual(result(max, 12, "tracks/1/arm", "set", "b", 1), [12, 0, 0, "done"]);
    assert.deepEqual(result(max, 13, "returns/0/sends/0", "set", "f", 0.1), [13, 0, 0, "done"]);
    assert.deepEqual(result(max, 14, "song/locators/0", "call", "jump"), [14, 0, 0, "done"]);
    assert.deepEqual(result(max, 15, "song/playing", "set", "b", 0), [15, 0, 0, "done"]);
    assert.deepEqual(live.calls.at(-1), ["live_set", "stop_playing"]);
    assert.deepEqual(result(max, 16, "tracks/1", "call", "stop"), [16, 0, 0, "done"]);
    assert.deepEqual(result(max, 17, "master/volume", "set", "f", 0.7), [17, 0, 0, "done"]);
});

test("interest narrows the snapshot and what is observed; the pool is reused", () => {
    const max = started("small", ["tracks/*/name"]);
    const snap = snapshotOf(max.sent());
    const paths = new Set(snap.records.map((r) => r[0]));
    assert.ok(paths.has("tracks/0/name") && paths.has("tracks/1/name") && paths.has("song/tempo") && paths.has("source/form"));
    assert.ok(!paths.has("tracks/0/mute") && !paths.has("scenes") && !paths.has("tracks/0/volume"), [...paths].join(" "));
    max.live.change("live_set tracks 0", "mute", 1);
    assert.deepEqual(changesOf(max.sent()), [], "not observed");
    // Everything now: a new generation.
    max.receive("/link/interest", "**");
    max.advance(100);
    const all = snapshotOf(max.sent());
    assert.equal(all.generation, snap.generation + 1);
    const created = max.live.created;
    const sets = max.live.propertySets;
    // The same again: no new LiveAPI object, and each observer taken again for the property it
    // observed, so only its path is set.
    max.receive("/link/again");
    max.advance(100);
    snapshotOf(max.sent());
    assert.equal(max.live.created, created, "observers are pointed again, not made again");
    assert.equal(max.live.propertySets, sets, "no property set again");
    max.live.change("live_set tracks 0", "mute", 0);
    assert.deepEqual(changesOf(max.sent()), [[["tracks/0/mute", "b", 0]]]);
});

test("the scenes changed in Live: a new snapshot", () => {
    const max = started("small");
    const first = snapshotOf(max.sent());
    max.live.changeList("live_set", "scenes");
    max.advance(10);
    assert.equal(snapshotOf(max.sent()).generation, first.generation + 1);
});

test("a track added at the start: every track removed and declared again, in one step", () => {
    const max = started("small");
    const snap = snapshotOf(max.sent());
    const before = treeOf(snap.records);
    max.live.insertTrack(0, { id: 99, name: "First" });
    assert.deepEqual(max.sent().filter((m) => m[0] == "/link/changes"), [], "nothing in Live's notification");
    max.advance(10);
    const steps = changesOf(max.sent());
    assert.equal(steps.length, 1);
    const step = steps[0];
    assert.deepEqual(step.slice(0, 2), [["tracks/0", "x", 0], ["tracks/1", "x", 0]]);
    const guard = (r) => (r[1] == "s" || r[1] == "v" ? [r[0], r[1], ":" + r[2]] : r);
    const after = treeOf(snap.records.concat(step.map(guard)));
    assert.equal(after.get("tracks/0/name").value, "First");
    assert.equal(after.get("tracks/0/id").value, 99);
    assert.equal(after.get("tracks/1/name").value, "Bass");
    assert.equal(after.get("tracks/2/name").value, "Drums");
    assert.equal(after.get("tracks/2/clips/1/has_clip").value, false);
    assert.equal([...after.keys()].filter((k) => /^tracks\/\d+$/.test(k)).length, 3);
    assert.equal(after.size, before.size + [...after.keys()].filter((k) => k.startsWith("tracks/0")).length);
    // The old observers are released: Bass, now track 1, is told under its new path.
    max.live.change(max.live.resolve("live_set tracks 1"), "mute", 1);
    assert.deepEqual(changesOf(max.sent()), [[["tracks/1/mute", "b", 1]]]);
});

test("a track deleted at the end costs only that track", () => {
    const max = started("small");
    snapshotOf(max.sent());
    max.live.deleteTrack(1);
    max.advance(10);
    assert.deepEqual(changesOf(max.sent()), [[["tracks/1", "x", 0]]]);
});

test("a track's devices changed: its devices again, in one step, in slices if large", () => {
    const max = started("small");
    snapshotOf(max.sent());
    const live = max.live;
    const track = live.obj(live.resolve("live_set tracks 0"));
    // A large device: 120 parameters.
    const params = [];
    for (let i = 0; i < 120; i++) params.push({ name: "P" + i, value: 0.5, min: 0, max: 1, quantized: false, display: "50 %" });
    track.lists.devices = live.devices([{ name: "Big", class: "InstrumentGroupDevice", on: true, parameters: params }]).concat(track.lists.devices);
    live.changeList("live_set tracks 0", "devices");
    max.advance(10);
    const sent = max.sent();
    const slices = sent.filter((m) => m[0] == "/link/changes");
    assert.ok(slices.length > 1, "in slices");
    const steps = changesOf(sent);
    assert.equal(steps.length, 1);
    assert.deepEqual(steps[0][0], ["tracks/0/devices", "x", 0]);
    const names = steps[0].filter((r) => /^tracks\/0\/devices\/\d+\/name$/.test(r[0])).map((r) => r[2]);
    assert.deepEqual(names, ["Big", "Operator"]);
});

test("a silent hub, a refusal: the device says hello again", () => {
    const max = started("empty");
    max.sent();
    max.receive("/link/ping", 4);
    assert.deepEqual(max.sent(), [["/link/pong", 4]]);
    max.advance(2600);
    const hellos = max.sent().filter((m) => m[0] == "/link/hello");
    assert.ok(hellos.length >= 1, "hello after silence");
    max.receive("/link/refuse", "the feeds are taken by Mock Live");
    max.advance(2100);
    assert.ok(max.sent().filter((m) => m[0] == "/link/hello").length >= 2);
});

test("Link.amxd is what make_device.py gives", () => {
    const here = path.join(__dirname, "..");
    const tmp = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "link-")), "Link.amxd");
    execFileSync("python3", [path.join(here, "make_device.py"), "--out", tmp]);
    assert.ok(fs.readFileSync(tmp).equals(fs.readFileSync(path.join(here, "Link.amxd"))), "run python3 make_device.py");
});


// M9: the getter is pointed again only when its path changes; it follows its path (mode 1),
// so a track inserted before the object it last read does not make it read the wrong one.
test("after a track is inserted, the same path reaches the object now at that path", () => {
    const max = started("small");
    const first = max.context.get("live_set tracks 0", "name");
    max.live.insertTrack(0, { id: 99, name: "First" });
    assert.notEqual(first, "First");
    assert.equal(max.context.get("live_set tracks 0", "name"), "First");
});

// Design §21: while the Remote Script tells the tree, the device walks nothing and observes
// nothing, and still carries out commands; told to walk again, it does.
test("told that the script has the tree, the device walks nothing and still takes commands", () => {
    const session = readSession("small");
    const max = load(session);
    max.call("ready");
    max.sent();
    max.receive("/link/welcome", 1, "Test Hub");
    max.receive("/link/tree", 0);
    max.advance(1000);
    max.receive("/link/again");
    max.advance(100);
    assert.deepEqual(max.sent().filter((m) => m[0] == "/link/snapshot"), [], "no walk");
    const created = max.live.created;
    max.live.change("live_set", "tempo", 99);
    assert.deepEqual(max.sent(), [], "no change told");
    assert.deepEqual(result(max, 5, "song/tempo", "set", "f", 100), [5, 0, 0, "done"]);
    assert.ok(max.live.created - created <= 1, "at most the getter: " + (max.live.created - created));
    // The script left: the device walks again.
    max.receive("/link/tree", 1);
    max.receive("/link/interest", "**");
    max.advance(100);
    const snap = snapshotOf(max.sent());
    const diff = differences(treeOf(snap.records), readTree("small").map((n) => (n[0] == "song/tempo" ? ["song/tempo", "float", 100] : n)));
    assert.ok(diff.every((d) => d.startsWith("source/") || d.startsWith("song/name")), diff.join("\n"));
});
