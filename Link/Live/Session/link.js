// The Link device's code (Link/Specs/LiveSession.md; Docs/Link/Done/Phase2-AbletonLive.md §5.6): the
// Live API in Max's js object. It says hello to the hub's Live bridge, walks the set in slices
// and sends it as records, observes what clients asked for and sends its changes, and carries
// out commands. Musical time does not pass here: the patcher sends it from plugsync~.
//
// SpiderMonkey 1.8.5 (Max 8): no let, const, arrow functions, template strings, Map or Set,
// and no String.prototype.startsWith. The Live API is called on Max's low-priority thread only:
// from messages of the patcher and from Tasks. The same file runs under Node, with a fake Live
// API, for its tests (tests/fake_max.js).

autowatch = 1;
inlets = 1;
outlets = 3; // 0: OSC to the bridge (udpsend); 1: status for the interface; 2: the time gate

var VERSION = "0.1.0";
var MESSAGES = 1;
// The port the patcher's udpreceive listens on, given in the hello.
var PORT = 47402;
// A slice of the snapshot is sent when it reaches this many bytes, estimated. Max's udpsend
// cut messages of about 5 KB in Live 11.3.22 (M8, 2026-12-19): a slice stays well below.
var SLICE_BYTES = 3000;
// A clip's notes: at most this many, the first by start, so that the record (about 21 bytes
// a note) passes through udpsend in one message. The script, not bound by Max, gives 256
// (LiveSession.md §3.3).
var MAX_NOTES = 128;
// The walk runs this long, then lets Live run (Design §18.7).
var SLICE_MS = 5;
var SILENT_MS = 2000;
var NAMES_QUANTISATION = ["None", "8 Bars", "4 Bars", "2 Bars", "1 Bar", "1/2", "1/2T", "1/4", "1/4T", "1/8", "1/8T", "1/16", "1/16T", "1/32"];
// Nodes of the song, names and source are published whatever clients ask (§7.4).
var ALWAYS = ["song/**", "names/**", "source/**"];
var PARTS = ["mixer", "clips", "devices", "notes"];

var dev = {
    ready: false,
    welcomed: false,
    hub: "",
    live: "",
    name: "Live",
    part: "all",
    buffer: null,
    samplerate: null,
    offset: null,
    errors: 0,
    generation: 0,
    step: 0,
    walkMs: 0,
    interest: null,
    // The device walks and observes the tree unless the bridge says the Remote Script tells it
    // (`/link/tree`, LiveSession §7.4); it keeps commands and time either way.
    tells: true,
    heard: 0,
    nodes: 0
};

// ---------------------------------------------------------------------------- clocks and tasks

// The time of the device's own timers, in ms. Replaced by the tests.
function now() {
    return Date.now();
}

var helloTask = new Task(sayHello, this);
helloTask.interval = 1000;
var keepTask = new Task(keep, this);
keepTask.interval = 500;
var walkTask = new Task(walkSome, this);
var fallbackTask = new Task(fallbackWalk, this);

// When Max loads this file again (autowatch, while it is being worked on), live.thisdevice does
// not say ready again: the Live API is tried a second later instead.
var initTask = new Task(function () {
    if (dev.ready) return;
    try {
        if (Number(new LiveAPI("live_set").id) > 0) ready();
    } catch (e) {}
}, this);
initTask.schedule(1000);

// ---------------------------------------------------------------------------- the patcher's messages

function ready() {
    if (dev.ready) return;
    dev.ready = true;
    dev.live = liveVersion();
    sayHello();
    helloTask.repeat();
    keepTask.repeat();
    status();
}

// The name published as song/name: Live 11's API gives no name of the set.
function name() {
    dev.name = arrayfromargs(arguments).join(" ");
}

// What the user publishes: `all`, or some of mixer, clips, devices, notes.
function part() {
    var a = arrayfromargs(arguments);
    var p = [];
    for (var i = 0; i < a.length; i++) if (PARTS.indexOf("" + a[i]) >= 0) p.push("" + a[i]);
    dev.part = p.length == 0 || a.indexOf("all") >= 0 ? "all" : p.join(",");
    if (dev.welcomed && dev.tells) startWalk();
}

// The audio buffer and sample rate, from adstatus; an offset measured, which wins over them.
function buffer(n) {
    dev.buffer = n > 0 ? n : null;
}
function samplerate(sr) {
    dev.samplerate = sr > 0 ? sr : null;
}
function offset(ms) {
    dev.offset = ms;
}

// Messages of the bridge, from udpreceive: the OSC address is the message's name.
function anything() {
    var m = messagename;
    if (("" + m).charAt(0) != "/") return;
    var a = arrayfromargs(arguments);
    dev.heard = now();
    if (m == "/link/welcome") {
        dev.welcomed = true;
        dev.tells = true;
        dev.hub = a.length > 1 ? "" + a[1] : "";
        helloTask.cancel();
        outlet(2, 1);
        // The bridge sends its interest at once; without it, the walk starts anyway.
        fallbackTask.schedule(500);
        status();
    } else if (m == "/link/refuse") {
        dev.welcomed = false;
        outlet(2, 0);
        helloTask.cancel();
        helloTask.repeat();
        status("refused: " + a.join(" "));
    } else if (m == "/link/interest") {
        dev.interest = [];
        for (var i = 0; i < a.length; i++) dev.interest.push("" + a[i]);
        fallbackTask.cancel();
        if (dev.welcomed && dev.tells) startWalk();
    } else if (m == "/link/again") {
        if (dev.welcomed && dev.tells) startWalk();
    } else if (m == "/link/tree") {
        tree(a[0]);
    } else if (m == "/link/ping") {
        send(["/link/pong", a[0]]);
    } else if (m == "/link/command") {
        command(a);
    }
}

function sayHello() {
    if (!dev.ready) return;
    // A device just loaded can read 0.0.0 from live_app at its first bang (M9): ask again.
    if (dev.live == "0.0.0") dev.live = liveVersion();
    send(["/link/hello", MESSAGES, VERSION, dev.live, PORT]);
}

var lastKeep = 0;

function keep() {
    var t = now();
    var late = lastKeep > 0 && t - lastKeep > SILENT_MS / 2;
    lastKeep = t;
    // Live served this thread late (a long walk, a busy set): the bridge's pings wait in the
    // same queue, so the silence is ours, not the hub's. Count it again from now.
    if (late) {
        dev.heard = t;
        return;
    }
    if (dev.welcomed && t - dev.heard > SILENT_MS) {
        // The bridge is gone (the hub stopped): hello again until one answers.
        dev.welcomed = false;
        outlet(2, 0);
        walkTask.cancel();
        unbindAll();
        sayHello();
        helloTask.repeat();
        status("the hub is silent");
    }
}

function fallbackWalk() {
    if (dev.welcomed && dev.tells && walk === null) startWalk();
}

// `/link/tree 1`: the device walks the tree (no Remote Script); its interest follows, or the walk
// starts half a second later. `/link/tree 0`: the script tells the tree; the device stops walking
// and observing. Its LiveAPI objects stay until it is removed (Design §20.4), but none is added.
function tree(on) {
    if (on) {
        dev.tells = true;
        fallbackTask.schedule(500);
    } else {
        dev.tells = false;
        fallbackTask.cancel();
        walkTask.cancel();
        restartTask.cancel();
        queue = [];
        walk = null;
        sink = null;
        unbindAll();
        dev.nodes = 0;
    }
    status();
}

function send(list) {
    outlet(0, list);
}

function status(text) {
    var t = text || (!dev.welcomed ? "looking for the hub" : dev.tells ? "connected to " + dev.hub + ", " + dev.nodes + " values" : "connected to " + dev.hub + ", the tree from the script");
    outlet(1, "set", t);
}

function bumpError(e) {
    dev.errors++;
    post("Link: " + e + "\n");
    if (dev.welcomed && wanted("source/errors")) {
        changes(function () {
            emit("source/errors", "i", dev.errors);
        });
    }
}

// ---------------------------------------------------------------------------- the Live API

var api = null;

// Every LiveAPI the device makes stays until the device is removed (no freepeer; a property
// cleared or a reference dropped frees nothing), and each costs Live about 0.25 µs at every
// later change of any LiveAPI's path or property: 0.14 ms to point one with none, 2.5 ms with
// 8,000 (M9, measured in Live). A get without a change of path stays cheap. So the getter is
// pointed again only when its path changes, and the values of an object are read in a row.
// (Max ignores "id N" given as a path; setting `id` costs as much as the path.)
var apiPath = null;

function rawAt(path) {
    if (api === null) {
        api = new LiveAPI(path);
        // The object at the path, even after the set changed (a track inserted before it), as
        // the path is not given again.
        api.mode = 1;
    } else if (path !== apiPath) api.path = path;
    apiPath = path;
    return api;
}

// "id 3 id 4", as Live gives a list, as ["id 3", "id 4"].
function idList(v) {
    var out = [];
    if (!Array.isArray(v)) return out;
    for (var i = 0; i + 1 < v.length; i += 2) if (v[i] == "id") out.push("id " + v[i + 1]);
    return out;
}

function at(path) {
    return rawAt(path);
}

function one(v) {
    if (Array.isArray(v)) return v.length == 1 ? v[0] : v;
    return v;
}

function get(path, prop) {
    return one(at(path).get(prop));
}

function count(path, list) {
    return at(path).getcount(list);
}

function idOf(path) {
    return Number(at(path).id);
}

function liveVersion() {
    var a = at("live_app");
    return one(a.call("get_major_version")) + "." + one(a.call("get_minor_version")) + "." + one(a.call("get_bugfix_version"));
}

// ---------------------------------------------------------------------------- paths and interest

function matchSeg(p, pi, n, ni) {
    if (pi == p.length) return ni == n.length;
    if (p[pi] == "**") {
        for (var k = ni; k <= n.length; k++) if (matchSeg(p, pi + 1, n, k)) return true;
        return false;
    }
    return ni < n.length && (p[pi] == "*" || p[pi] == n[ni]) && matchSeg(p, pi + 1, n, ni + 1);
}

function prefixSeg(p, pi, n, ni) {
    if (ni == n.length) return true;
    if (pi == p.length) return false;
    if (p[pi] == "**") return true;
    return (p[pi] == "*" || p[pi] == n[ni]) && prefixSeg(p, pi + 1, n, ni + 1);
}

function patterns() {
    return ALWAYS.concat(dev.interest || []);
}

// True when the node is published.
function wanted(path) {
    var n = path.split("/");
    var ps = patterns();
    for (var i = 0; i < ps.length; i++) if (matchSeg(ps[i].split("/"), 0, n, 0)) return true;
    return false;
}

// True when the node or something under it is published.
function wantedBelow(path) {
    var n = path.split("/");
    var ps = patterns();
    for (var i = 0; i < ps.length; i++) if (prefixSeg(ps[i].split("/"), 0, n, 0)) return true;
    return false;
}

function partHas(p) {
    return dev.part == "all" || dev.part.split(",").indexOf(p) >= 0;
}

// ---------------------------------------------------------------------------- records

// Records go to the snapshot being walked, or to a step of changes.
var sink = null;

function emit(path, tag, value) {
    if (sink === null || !(tag == "x" ? wantedBelow(path) : wanted(path))) return;
    // Texts after a guard (§7.3): Max reads "1" as a number and drops an empty text.
    if (tag == "s" || tag == "v") value = ":" + value;
    var size = recordBytes(path, value);
    // A large record (a clip's notes) goes in the next slice rather than past the limit.
    if (sink === walk && walk.records.length && walk.bytes + size > SLICE_BYTES) flushSlice(false);
    sink.records.push(path, tag, value);
    sink.bytes += size;
    if (sink === walk && walk.bytes > SLICE_BYTES) flushSlice(false);
}

function emitActions(path, actions) {
    // `i 0` for none (§7.3): an empty text may not pass through Max.
    emit(path, "a", actions.length ? actions.join(",") : 0);
}

// Runs `f` with its records sent as one step of changes, in slices if it is large (§7.3).
function changes(f) {
    var saved = sink;
    var step = { records: [], bytes: 0 };
    sink = step;
    try {
        f();
    } finally {
        sink = saved;
    }
    if (step.records.length && dev.welcomed && dev.tells) sendStep(step.records);
}

function recordBytes(path, value) {
    return path.length + 16 + (typeof value == "string" ? value.length : 4);
}

function sendStep(records) {
    dev.step++;
    var slices = [];
    var cur = [];
    var bytes = 0;
    for (var i = 0; i < records.length; i += 3) {
        var size = recordBytes(records[i], records[i + 2]);
        if (cur.length && bytes + size > SLICE_BYTES) {
            slices.push(cur);
            cur = [];
            bytes = 0;
        }
        cur.push(records[i], records[i + 1], records[i + 2]);
        bytes += size;
        if (bytes > SLICE_BYTES) {
            slices.push(cur);
            cur = [];
            bytes = 0;
        }
    }
    if (cur.length) slices.push(cur);
    for (var k = 0; k < slices.length; k++) send(["/link/changes", dev.generation, dev.step, k, k == slices.length - 1 ? 1 : 0].concat(slices[k]));
}

// ---------------------------------------------------------------------------- observers

// One LiveAPI object a value observed, kept and pointed again (Design §18.7, §20). Each knows
// the node it was bound for (`owner`), so that a part of the tree walked again releases its own.
// A LiveAPI is never freed, and every change of any LiveAPI's path or property costs Live more
// for each one there is (M9): so the pool only grows to the most values observed at once, an
// observer released keeps its property (clearing it would cost as much as pointing it again,
// and free nothing; its calls are ignored), and one is taken again, when it can be, from those
// that observed the same property, which then needs only its path changed.
var pool = [];
var free = {};
var owner = "";

function observe(path, prop, f) {
    var e;
    var same = free[prop];
    if (same && same.length) {
        e = same.pop();
        e.skip = true;
    } else {
        e = takeFree();
        if (e !== null) {
            e.skip = true;
            e.api.property = "";
            e.prop = "";
        } else {
            e = { api: null, prop: "", f: null, skip: true, owner: "" };
            e.api = makeObserver(e, path);
            pool.push(e);
        }
    }
    e.owner = owner;
    e.f = f;
    e.skip = true;
    e.api.path = path;
    // The call that setting the property (or the path) makes at once is not a change.
    if (e.prop !== prop) e.api.property = prop;
    e.prop = prop;
    e.skip = false;
}

// A free observer of any property, or null.
function takeFree() {
    for (var k in free) {
        if (free[k].length) return free[k].pop();
    }
    return null;
}

function freeOne(e) {
    e.f = null;
    if (!free[e.prop]) free[e.prop] = [];
    free[e.prop].push(e);
}

function makeObserver(e, path) {
    return new LiveAPI(function (args) {
        if (e.skip || e.f === null || args[0] != e.prop) return;
        var f = e.f;
        var v = args.slice(1);
        try {
            changes(function () {
                f(v);
            });
        } catch (x) {
            bumpError(x);
        }
    }, path);
}

function watch(path, lomPath, prop, tag, conv) {
    if (!wanted(path)) return;
    observe(lomPath, prop, function (v) {
        emit(path, tag, conv ? conv(one(v)) : one(v));
    });
}

function under(path, prefix) {
    return path == prefix || path.indexOf(prefix + "/") == 0;
}

// Releases the observers bound for a node and what is under it.
function release(prefix) {
    for (var i = 0; i < pool.length; i++) {
        var e = pool[i];
        if (e.f !== null && under(e.owner, prefix)) freeOne(e);
    }
}

// Every observer is free again.
function unbindAll() {
    free = {};
    for (var i = pool.length - 1; i >= 0; i--) freeOne(pool[i]);
}

// ---------------------------------------------------------------------------- the walk

// The walk in progress: a snapshot, or a step of changes that walks part of the tree again.
var walk = null;
// Work still to do, as functions, run from the front.
var queue = [];

function later(units) {
    queue = units.concat(queue);
}

function startWalk() {
    walkTask.cancel();
    dev.generation++;
    dev.step = 0;
    unbindAll();
    walk = { kind: "snapshot", generation: dev.generation, slice: 0, records: [], bytes: 0, count: 0, started: Date.now() };
    idToTrack = {};
    trackIds = [];
    queue = [walkSong, walkTracks, walkScenes, walkReturns, walkMaster, walkNames, walkSource];
    walkSome();
}

// Part of the tree again, as one step (§4): what `gone` names is removed, then `units` walk.
function startStep(gone, units) {
    if (!dev.tells) return;
    if (walk !== null) {
        // A walk in progress read what has just changed: the whole tree again.
        restartTask.schedule(1);
        return;
    }
    for (var i = 0; i < gone.length; i++) release(gone[i]);
    dev.step++;
    walk = { kind: "step", generation: dev.generation, step: dev.step, slice: 0, records: [], bytes: 0, count: 0, started: Date.now() };
    sink = walk;
    for (var k = 0; k < gone.length; k++) emit(gone[k], "x", 0);
    sink = null;
    queue = units;
    walkSome();
}

function flushSlice(last) {
    var head = walk.kind == "snapshot" ? ["/link/snapshot", walk.generation, walk.slice, last ? 1 : 0] : ["/link/changes", walk.generation, walk.step, walk.slice, last ? 1 : 0];
    send(head.concat(walk.records));
    walk.count += walk.records.length / 3;
    walk.slice++;
    walk.records = [];
    walk.bytes = 0;
}

function walkSome() {
    if (walk === null) return;
    var t0 = Date.now();
    sink = walk;
    try {
        while (queue.length && Date.now() - t0 < SLICE_MS) {
            var u = queue.shift();
            u();
        }
    } catch (e) {
        sink = null;
        bumpError(e);
        walk = null;
        restartTask.schedule(1000);
        return;
    }
    sink = null;
    if (queue.length) {
        walkTask.schedule(1);
        return;
    }
    flushSlice(true);
    if (walk.kind == "snapshot") {
        dev.nodes = walk.count;
        dev.walkMs = Date.now() - walk.started;
    }
    walk = null;
    status();
}

function bool(v) {
    return v ? 1 : 0;
}

function walkSong() {
    var s = "live_set";
    owner = "song";
    emitActions("song", ["start", "stop", "continue", "stop_clips"]);
    emit("song/name", "s", dev.name);
    var values = [
        ["tempo", "tempo", "f", null],
        ["numerator", "signature_numerator", "i", null],
        ["denominator", "signature_denominator", "i", null],
        ["playing", "is_playing", "b", bool],
        ["quantisation", "clip_trigger_quantization", "i", null],
        ["loop", "loop", "b", bool],
        ["loop_start", "loop_start", "f", null],
        ["loop_length", "loop_length", "f", null],
        ["root", "root_note", "i", null],
        ["scale", "scale_name", "s", null]
    ];
    for (var i = 0; i < values.length; i++) {
        var v = values[i];
        var path = "song/" + v[0];
        var x = get(s, v[1]);
        emit(path, v[2], v[3] ? v[3](x) : x);
        watch(path, s, v[1], v[2], v[3]);
    }
    emit("song/intervals", "v", floats(at(s).get("scale_intervals")));
    if (wanted("song/intervals")) {
        observe(s, "scale_intervals", function (v) {
            emit("song/intervals", "v", floats(v));
        });
    }
    emit("song/locators", "n", 0);
    walkLocators();
    // A locator added, moved or removed: the locators again, as one step (§4).
    owner = "song";
    if (wantedBelow("song/locators")) {
        observe(s, "cue_points", function () {
            defer(function () {
                var gone = [];
                for (var k = 0; k < locatorCount; k++) gone.push("song/locators/" + k);
                startStep(gone, [walkLocators]);
            });
        });
    }
}

var locatorCount = 0;

function walkLocators() {
    var s = "live_set";
    locatorCount = count(s, "cue_points");
    for (var k = 0; k < locatorCount; k++) {
        var lp = "song/locators/" + k;
        var cp = s + " cue_points " + k;
        owner = lp;
        emitActions(lp, ["jump"]);
        emit(lp + "/name", "s", get(cp, "name"));
        watch(lp + "/name", cp, "name", "s");
        emit(lp + "/beat", "f", get(cp, "time"));
        watch(lp + "/beat", cp, "time", "f");
    }
}

function floats(v) {
    if (!(Array.isArray(v))) v = [v];
    return v.join(" ");
}

// The scenes or the returns changed: every track's slots or sends change with them, so the
// whole tree again (§4).
function structure(lomPath, list) {
    observe(lomPath, list, function () {
        walkTask.cancel();
        queue = [];
        walk = null;
        restartTask.schedule(1);
    });
}
var restartTask = new Task(function () {
    if (dev.welcomed && dev.tells) startWalk();
}, this);

// Work that observes more is not done in Live's notification, where Live forbids changes, but
// in the next Task: `defer` runs it there, `soon` as one step of changes.
var deferList = [];
var deferTask = new Task(runDeferred, this);

function defer(f) {
    deferList.push(f);
    deferTask.schedule(0);
}

function soon(f) {
    defer(function () {
        changes(f);
    });
}

function runDeferred() {
    var l = deferList;
    deferList = [];
    for (var i = 0; i < l.length; i++) {
        try {
            l[i]();
        } catch (e) {
            bumpError(e);
        }
    }
}

var idToTrack = {};
var trackIds = [];

function walkTracks() {
    owner = "tracks";
    emit("tracks", "n", 0);
    if (!wantedBelow("tracks")) return;
    var n = count("live_set", "tracks");
    var units = [];
    trackIds = [];
    for (var i = 0; i < n; i++) {
        var id = idOf("live_set tracks " + i);
        idToTrack[id] = i;
        trackIds.push(id);
        units.push(trackUnit("tracks", i));
    }
    observe("live_set", "tracks", function () {
        defer(tracksChanged);
    });
    later(units);
}

// Tracks added, moved or deleted: from the first index that changed to the end, removed and
// declared again, as one step (§4).
function tracksChanged() {
    // The tracks' ids, in one call: "id 3" -> 3.
    var listed = idList(rawAt("live_set").get("tracks"));
    var order = [];
    for (var i = 0; i < listed.length; i++) order.push(Number(listed[i].substring(3)));
    var n = order.length;
    var k = 0;
    while (k < n && k < trackIds.length && order[k] == trackIds[k]) k++;
    if (k == n && k == trackIds.length) return;
    var gone = [];
    for (var g = k; g < trackIds.length; g++) gone.push("tracks/" + g);
    idToTrack = {};
    for (var j = 0; j < n; j++) idToTrack[order[j]] = j;
    trackIds = order;
    var units = [];
    for (var u = k; u < n; u++) units.push(trackUnit("tracks", u));
    startStep(gone, units);
}

function trackUnit(kind, i) {
    return function () {
        walkTrack(kind, i);
    };
}

function lomTrack(kind, i) {
    if (kind == "tracks") return "live_set tracks " + i;
    if (kind == "returns") return "live_set return_tracks " + i;
    return "live_set master_track";
}

function walkTrack(kind, i) {
    var path = kind == "master" ? "master" : kind + "/" + i;
    if (!wantedBelow(path)) return;
    owner = path;
    var t = lomTrack(kind, i);
    var units = [];
    if (kind != "master") {
        emitActions(path, ["stop"]);
        emit(path + "/id", "i", idOf(t));
        emit(path + "/name", "s", get(t, "name"));
        watch(path + "/name", t, "name", "s");
        emit(path + "/colour", "c", get(t, "color"));
        watch(path + "/colour", t, "color", "c");
    } else {
        emit("master", "n", 0);
    }
    if (kind == "tracks") {
        var type = get(t, "is_foldable") ? "group" : get(t, "has_midi_input") ? "midi" : "audio";
        emit(path + "/type", "s", type);
        emit(path + "/group", "i", groupIndex(at(t).get("group_track")));
    }
    if (partHas("mixer")) {
        if (kind != "master") {
            emit(path + "/mute", "b", bool(get(t, "mute")));
            watch(path + "/mute", t, "mute", "b", bool);
            emit(path + "/solo", "b", bool(get(t, "solo")));
            watch(path + "/solo", t, "solo", "b", bool);
        }
        if (kind == "tracks" && get(t, "can_be_armed")) {
            emit(path + "/arm", "b", bool(get(t, "arm")));
            watch(path + "/arm", t, "arm", "b", bool);
        }
        var m = t + " mixer_device";
        emit(path + "/volume", "f", get(m + " volume", "value"));
        watch(path + "/volume", m + " volume", "value", "f");
        emit(path + "/pan", "f", get(m + " panning", "value"));
        watch(path + "/pan", m + " panning", "value", "f");
        if (kind != "master") {
            emit(path + "/sends", "n", 0);
            var ns = count(m, "sends");
            for (var s = 0; s < ns; s++) {
                emit(path + "/sends/" + s, "f", get(m + " sends " + s, "value"));
                watch(path + "/sends/" + s, m + " sends " + s, "value", "f");
            }
        }
    }
    if (kind == "tracks" && partHas("clips")) {
        var playing = get(t, "playing_slot_index");
        var fired = get(t, "fired_slot_index");
        emit(path + "/playing_slot", "i", playing < 0 ? -1 : playing);
        emit(path + "/fired_slot", "i", fired);
        emit(path + "/clips", "n", 0);
        var nc = count(t, "clip_slots");
        var slots = { path: path, lom: t, n: nc, playing: playing, fired: fired, midi: !!get(t, "has_midi_input"), notesOn: {} };
        if (wantedBelow(path + "/clips") || wanted(path + "/playing_slot") || wanted(path + "/fired_slot")) watchSlots(slots);
        for (var j = 0; j < nc; j++) units.push(slotUnit(slots, j));
    }
    if (partHas("devices")) units.push(devicesUnit(path, t));
    later(units);
}

function groupIndex(v) {
    // ["id", n]; id 0 when the track is in no group.
    var id = Array.isArray(v) ? Number(v[v.length - 1]) : Number(v);
    return id && idToTrack[id] !== undefined ? idToTrack[id] : -1;
}

function slotUnit(slots, j) {
    return function () {
        walkSlot(slots, j);
    };
}

function walkSlot(slots, j) {
    var path = slots.path + "/clips/" + j;
    if (!wantedBelow(path)) return;
    owner = path;
    var c = slots.lom + " clip_slots " + j;
    var has = get(c, "has_clip") ? 1 : 0;
    emitActions(path, has ? ["launch"] : []);
    emit(path + "/has_clip", "b", has);
    if (has) emitClip(path, c);
    emit(path + "/playing", "b", slots.playing == j ? 1 : 0);
    emit(path + "/triggered", "b", slots.fired == j ? 1 : 0);
    emitStart(path, c, slots.fired == j);
    if (has) watchNotes(slots, j);
    owner = path;
    if (wantedBelow(path)) {
        observe(c, "has_clip", function (v) {
            var has = one(v) ? 1 : 0;
            soon(function () {
                emitActions(path, has ? ["launch"] : []);
                emit(path + "/has_clip", "b", has);
                // The notes' observer of the clip that was there is freed with it.
                release(path + "/clip");
                if (has) {
                    emitClip(path, c);
                    watchNotes(slots, j);
                } else {
                    for (var k = 0; k < CLIP.length; k++) emit(path + "/" + CLIP[k][0], "x", 0);
                    emit(path + "/notes", "x", 0);
                    delete slots.notesOn[j];
                }
            });
        });
    }
}

// A MIDI clip's notes, while it plays or is triggered (LiveSession.md §3.3, M13): five numbers
// a note, pitch, start and duration in beats of the clip, velocity, muted; sorted by start then
// pitch. Published with the part `notes`.
function readNotes(cl) {
    var r = one(at(cl).call("get_notes_extended", 0, 128, -16384, 32768));
    var notes = (typeof r == "string" ? JSON.parse(r) : r).notes || [];
    notes.sort(function (a, b) {
        return a.start_time - b.start_time || a.pitch - b.pitch;
    });
    var out = [];
    for (var k = 0; k < notes.length && k < MAX_NOTES; k++) {
        var n = notes[k];
        out.push(n.pitch, num(n.start_time), num(n.duration), num(n.velocity), n.mute ? 1 : 0);
    }
    return out.join(" ");
}

function num(x) {
    return Number(Number(x).toPrecision(7));
}

function notesActive(slots, j) {
    return slots.playing == j || slots.fired == j;
}

// The notes when the slot starts or stops being active, or when they changed.
function emitNotes(slots, j, changed) {
    var path = slots.path + "/clips/" + j + "/notes";
    if (!slots.midi || !partHas("notes") || !wanted(path)) return;
    var c = slots.lom + " clip_slots " + j;
    if (!get(c, "has_clip")) return;
    var active = notesActive(slots, j);
    if (active && (changed || !slots.notesOn[j])) {
        slots.notesOn[j] = true;
        emit(path, "v", readNotes(c + " clip"));
    } else if (!active && (changed || slots.notesOn[j])) {
        delete slots.notesOn[j];
        emit(path, "n", 0);
    }
}

function watchNotes(slots, j) {
    var path = slots.path + "/clips/" + j;
    if (!slots.midi || !partHas("notes") || !wanted(path + "/notes")) return;
    delete slots.notesOn[j];
    emitNotes(slots, j, true);
    var saved = owner;
    owner = path + "/clip";
    observe(slots.lom + " clip_slots " + j + " clip", "notes", function () {
        soon(function () {
            if (notesActive(slots, j)) emitNotes(slots, j, true);
        });
    });
    owner = saved;
}

function notesMoved(slots, old, now) {
    if (old >= 0 && old < slots.n) emitNotes(slots, old, false);
    if (now != old && now >= 0 && now < slots.n) emitNotes(slots, now, false);
}

var CLIP = [
    ["name", "name", "s"],
    ["colour", "color", "c"],
    ["length", "length", "f"],
    ["looping", "looping", "b"],
    ["loop_start", "loop_start", "f"],
    ["loop_end", "loop_end", "f"]
];

function emitClip(path, c) {
    var cl = c + " clip";
    for (var k = 0; k < CLIP.length; k++) {
        var x = get(cl, CLIP[k][1]);
        var conv = CLIP[k][2] == "b" ? bool : null;
        emit(path + "/" + CLIP[k][0], CLIP[k][2], conv ? conv(x) : x);
        watch(path + "/" + CLIP[k][0], cl, CLIP[k][1], CLIP[k][2], conv);
    }
}

// The beat at which a triggered slot starts: the next boundary of its launch quantisation
// after the song's position now (LiveSession.md §3.3, S7).
function emitStart(path, c, triggered) {
    if (!triggered) {
        emit(path + "/start_beat", "n", 0);
        return;
    }
    emit(path + "/start_beat", "f", startBeat(c));
}

function quantum(q) {
    var bar = (get("live_set", "signature_numerator") * 4) / get("live_set", "signature_denominator");
    var beats = [0, 8 * bar, 4 * bar, 2 * bar, bar, 2, 4 / 3, 1, 2 / 3, 0.5, 1 / 3, 0.25, 1 / 6, 0.125];
    return beats[q] || 0;
}

function startBeat(c) {
    var q = get("live_set", "clip_trigger_quantization");
    if (get(c, "has_clip")) {
        var own = get(c + " clip", "launch_quantization");
        if (own > 0) q = own - 1;
    }
    var pos = get("live_set", "current_song_time");
    var len = quantum(q);
    if (len <= 0) return pos;
    return (Math.floor(pos / len + 1e-9) + 1) * len;
}

// The track's playing and fired slots give every slot's playing, triggered and start beat.
function watchSlots(slots) {
    observe(slots.lom, "playing_slot_index", function (v) {
        var p = one(v);
        var old = slots.playing;
        slots.playing = p;
        emit(slots.path + "/playing_slot", "i", p < 0 ? -1 : p);
        if (old >= 0 && old < slots.n) emit(slots.path + "/clips/" + old + "/playing", "b", 0);
        if (p >= 0 && p < slots.n) emit(slots.path + "/clips/" + p + "/playing", "b", 1);
        notesMoved(slots, old, p);
    });
    observe(slots.lom, "fired_slot_index", function (v) {
        var f = one(v);
        var old = slots.fired;
        slots.fired = f;
        emit(slots.path + "/fired_slot", "i", f);
        if (old >= 0 && old < slots.n) {
            emit(slots.path + "/clips/" + old + "/triggered", "b", 0);
            emit(slots.path + "/clips/" + old + "/start_beat", "n", 0);
        }
        if (f >= 0 && f < slots.n) {
            var c = slots.lom + " clip_slots " + f;
            emit(slots.path + "/clips/" + f + "/triggered", "b", 1);
            emit(slots.path + "/clips/" + f + "/start_beat", "f", startBeat(c));
        }
        notesMoved(slots, old, f);
    });
}

function devicesUnit(path, t) {
    return function () {
        walkDevices(path, t);
    };
}

function walkDevices(path, t) {
    var dp = path + "/devices";
    owner = dp;
    emit(dp, "n", 0);
    if (!wantedBelow(dp)) return;
    var nd = count(t, "devices");
    var units = [];
    for (var k = 0; k < nd; k++) units.push(deviceUnit(dp + "/" + k, t + " devices " + k));
    // A device added, moved or removed: the track's devices again, in one step (§4).
    observe(t, "devices", function () {
        defer(function () {
            startStep([dp], [devicesUnit(path, t)]);
        });
    });
    later(units);
}

function deviceUnit(path, d) {
    return function () {
        owner = path;
        emit(path, "n", 0);
        emit(path + "/name", "s", get(d, "name"));
        watch(path + "/name", d, "name", "s");
        emit(path + "/class", "s", get(d, "class_name"));
        emit(path + "/on", "b", bool(get(d, "is_active")));
        watch(path + "/on", d, "is_active", "b", bool);
        emit(path + "/parameters", "n", 0);
        var np = count(d, "parameters");
        // A few parameters a unit: a large device does not hold Live's thread in one (M9).
        var units = [];
        for (var p = 0; p < np; p += PARAMETERS_A_UNIT) units.push(parametersUnit(path, d, p, Math.min(np, p + PARAMETERS_A_UNIT)));
        later(units);
    };
}

var PARAMETERS_A_UNIT = 8;

function parametersUnit(path, d, from, to) {
    return function () {
        owner = path;
        for (var p = from; p < to; p++) walkParameter(path + "/parameters/" + p, d + " parameters " + p);
    };
}

function walkParameter(path, q) {
    if (!wantedBelow(path)) return;
    emit(path, "n", 0);
    emit(path + "/name", "s", get(q, "name"));
    var v = get(q, "value");
    emit(path + "/value", "f", v);
    emit(path + "/min", "f", get(q, "min"));
    emit(path + "/max", "f", get(q, "max"));
    emit(path + "/display", "s", display(q, v));
    emit(path + "/quantized", "b", bool(get(q, "is_quantized")));
    if (wanted(path + "/value") || wanted(path + "/display")) {
        observe(q, "value", function (x) {
            var value = one(x);
            emit(path + "/value", "f", value);
            emit(path + "/display", "s", display(q, value));
        });
    }
}

function display(q, v) {
    return "" + one(at(q).call("str_for_value", v));
}

function walkScenes() {
    owner = "scenes";
    emit("scenes", "n", 0);
    if (!wantedBelow("scenes")) return;
    var n = count("live_set", "scenes");
    for (var j = 0; j < n; j++) walkScene(j);
    structure("live_set", "scenes");
}

function walkScene(j) {
    var path = "scenes/" + j;
    if (!wantedBelow(path)) return;
    owner = path;
    var s = "live_set scenes " + j;
    emitActions(path, ["launch"]);
    emit(path + "/id", "i", idOf(s));
    emit(path + "/name", "s", get(s, "name"));
    watch(path + "/name", s, "name", "s");
    emit(path + "/colour", "c", get(s, "color"));
    watch(path + "/colour", s, "color", "c");
    emit(path + "/triggered", "b", bool(get(s, "is_triggered")));
    watch(path + "/triggered", s, "is_triggered", "b", bool);
    var tempo = function () {
        if (get(s, "tempo_enabled")) emit(path + "/tempo", "f", get(s, "tempo"));
        else emit(path + "/tempo", "n", 0);
    };
    var signature = function () {
        if (get(s, "time_signature_enabled")) {
            emit(path + "/numerator", "i", get(s, "time_signature_numerator"));
            emit(path + "/denominator", "i", get(s, "time_signature_denominator"));
        } else {
            emit(path + "/numerator", "n", 0);
            emit(path + "/denominator", "n", 0);
        }
    };
    tempo();
    signature();
    if (wanted(path + "/tempo")) {
        observe(s, "tempo", tempo);
        observe(s, "tempo_enabled", tempo);
    }
    if (wanted(path + "/numerator") || wanted(path + "/denominator")) {
        observe(s, "time_signature_numerator", signature);
        observe(s, "time_signature_denominator", signature);
        observe(s, "time_signature_enabled", signature);
    }
}

function walkReturns() {
    owner = "returns";
    emit("returns", "n", 0);
    if (!wantedBelow("returns")) return;
    var n = count("live_set", "return_tracks");
    var units = [];
    for (var r = 0; r < n; r++) units.push(trackUnit("returns", r));
    structure("live_set", "return_tracks");
    later(units);
}

function walkMaster() {
    walkTrack("master", 0);
}

function walkNames() {
    emit("names", "n", 0);
    emit("names/quantisation", "n", 0);
    for (var i = 0; i < NAMES_QUANTISATION.length; i++) emit("names/quantisation/" + i, "s", NAMES_QUANTISATION[i]);
}

function outputOffset() {
    if (dev.offset !== null) return dev.offset;
    if (dev.buffer && dev.samplerate) return (dev.buffer / dev.samplerate) * 1000 + 1.6;
    return null;
}

function walkSource() {
    emit("source", "n", 0);
    emit("source/form", "s", "device");
    emit("source/version", "s", VERSION);
    if (dev.live == "0.0.0") dev.live = liveVersion();
    emit("source/live", "s", dev.live);
    emit("source/part", "s", dev.part);
    if (dev.buffer) emit("source/buffer", "i", dev.buffer);
    else emit("source/buffer", "n", 0);
    var o = outputOffset();
    if (o !== null) emit("source/output_offset", "f", o);
    else emit("source/output_offset", "n", 0);
    emit("source/errors", "i", dev.errors);
}

// ---------------------------------------------------------------------------- commands

var DONE = 0;
var REFUSED = 1;
var NO_SUCH_NODE = 3;
var NO_SUCH_ACTION = 5;
var BAD_VALUE = 6;
var READ_ONLY = 7;
var OTHER = 8;

// /link/command: number, path, then `set` tag value, or `call` action and arguments (§7.4).
function command(a) {
    var r;
    try {
        r = carryOut("" + a[1], "" + a[2], a.slice(3));
    } catch (e) {
        bumpError(e);
        r = [REFUSED, OTHER, "" + e];
    }
    // The text after the guard `:`, as every text (§7.3).
    send(["/link/result", a[0], r[0], r[1], ":" + (r[2] || "done")]);
}

function refused(reason, text) {
    return [REFUSED, reason, text];
}

function inRange(n, list, path) {
    return n >= 0 && n < count(path, list);
}

// A settable value: the LOM's path and property, its type and range.
function settable(seg) {
    var s = "live_set";
    if (seg[0] == "song" && seg.length == 2) {
        var song = {
            tempo: [s, "tempo", "f", 20, 999],
            quantisation: [s, "clip_trigger_quantization", "i", 0, 13],
            loop: [s, "loop", "b"],
            loop_start: [s, "loop_start", "f", 0, 1e9],
            loop_length: [s, "loop_length", "f", 1e-9, 1e9]
        };
        return song[seg[1]] || null;
    }
    var t = trackOf(seg);
    if (t === null) return null;
    if (t === false) return false;
    var rest = seg.slice(t.used);
    var m = t.lom + " mixer_device";
    if (rest.length == 1) {
        if (t.kind != "master" && (rest[0] == "mute" || rest[0] == "solo")) return [t.lom, rest[0], "b"];
        if (t.kind == "tracks" && rest[0] == "arm") return get(t.lom, "can_be_armed") ? [t.lom, "arm", "b"] : false;
        if (rest[0] == "volume") return [m + " volume", "value", "f", 0, 1];
        if (rest[0] == "pan") return [m + " panning", "value", "f", -1, 1];
    }
    if (rest.length == 2 && rest[0] == "sends" && t.kind != "master") {
        var sn = Number(rest[1]);
        return inRange(sn, "sends", m) ? [m + " sends " + sn, "value", "f", 0, 1] : false;
    }
    if (rest.length == 5 && rest[0] == "devices" && rest[2] == "parameters" && rest[4] == "value") {
        var k = Number(rest[1]);
        var p = Number(rest[3]);
        if (!inRange(k, "devices", t.lom)) return false;
        var d = t.lom + " devices " + k;
        if (!inRange(p, "parameters", d)) return false;
        var q = d + " parameters " + p;
        return [q, "value", "f", get(q, "min"), get(q, "max")];
    }
    return null;
}

// The track a path names: its kind, LOM path and how many segments name it; null when the path
// names no track, false when the track does not exist.
function trackOf(seg) {
    if (seg[0] == "master") return { kind: "master", lom: "live_set master_track", used: 1 };
    if ((seg[0] == "tracks" || seg[0] == "returns") && seg.length >= 2) {
        var i = Number(seg[1]);
        var list = seg[0] == "tracks" ? "tracks" : "return_tracks";
        if (!(i >= 0 && i < count("live_set", list))) return false;
        return { kind: seg[0], lom: lomTrack(seg[0], i), used: 2 };
    }
    return null;
}

function carryOut(path, kind, args) {
    var seg = path.split("/");
    if (kind == "set") {
        var target = settable(seg);
        if (target === false) return refused(NO_SUCH_NODE, "Live has no " + path);
        if (target === null) {
            if (path == "song/playing") return setPlaying(args);
            return refused(READ_ONLY, path + " is not set from outside");
        }
        var tag = "" + args[0];
        var v = args[1];
        if (typeof v == "string" && v.charAt(0) == ":") v = v.substring(1);
        if (typeof v != "number" || isNaN(v)) return refused(BAD_VALUE, "not a number: " + v);
        if (target[2] == "b") {
            if (tag != "b" && tag != "i") return refused(BAD_VALUE, path + " takes a bool");
            v = v ? 1 : 0;
        } else {
            if (tag != "f" && tag != "i") return refused(BAD_VALUE, path + " takes a number");
            if (v < target[3] || v > target[4]) return refused(BAD_VALUE, path + " takes " + target[3] + " to " + target[4]);
            if (target[2] == "i") v = Math.round(v);
        }
        at(target[0]).set(target[1], v);
        return [DONE, 0, "done"];
    }
    if (kind != "call") return refused(OTHER, "neither set nor call: " + kind);
    var action = "" + args[0];
    var s = "live_set";
    if (path == "song") {
        if (action == "start") {
            at(s).set("current_song_time", 0);
            at(s).call("start_playing");
        } else if (action == "stop") at(s).call("stop_playing");
        else if (action == "continue") at(s).call("continue_playing");
        else if (action == "stop_clips") at(s).call("stop_all_clips");
        else return refused(NO_SUCH_ACTION, "song takes start, stop, continue and stop_clips");
        return [DONE, 0, "done"];
    }
    if (seg[0] == "song" && seg[1] == "locators" && seg.length == 3) {
        var n = Number(seg[2]);
        if (!inRange(n, "cue_points", s)) return refused(NO_SUCH_NODE, "Live has no " + path);
        if (action != "jump") return refused(NO_SUCH_ACTION, "a locator takes jump");
        at(s + " cue_points " + n).call("jump");
        return [DONE, 0, "done"];
    }
    if (seg[0] == "scenes" && seg.length == 2) {
        var j = Number(seg[1]);
        if (!inRange(j, "scenes", s)) return refused(NO_SUCH_NODE, "Live has no " + path);
        if (action != "launch") return refused(NO_SUCH_ACTION, "a scene takes launch");
        at(s + " scenes " + j).call("fire");
        return [DONE, 0, "done"];
    }
    var t = trackOf(seg);
    if (t === false) return refused(NO_SUCH_NODE, "Live has no " + path);
    if (t !== null && seg.length == 2 && t.kind != "master") {
        if (action != "stop") return refused(NO_SUCH_ACTION, "a track takes stop");
        at(t.lom).call("stop_all_clips");
        return [DONE, 0, "done"];
    }
    if (t !== null && t.kind == "tracks" && seg.length == 4 && seg[2] == "clips") {
        var c = Number(seg[3]);
        if (!inRange(c, "clip_slots", t.lom)) return refused(NO_SUCH_NODE, "Live has no " + path);
        var slot = t.lom + " clip_slots " + c;
        if (action != "launch" || !get(slot, "has_clip")) return refused(NO_SUCH_ACTION, "only a slot with a clip takes launch");
        at(slot).call("fire");
        return [DONE, 0, "done"];
    }
    return refused(NO_SUCH_ACTION, path + " takes no action");
}

function setPlaying(args) {
    var v = args[1];
    if (typeof v != "number") return refused(BAD_VALUE, "song/playing takes a bool");
    at("live_set").call(v ? "continue_playing" : "stop_playing");
    return [DONE, 0, "done"];
}
