// Candidates A and A2 (plan §5.3): the Live API in the js object, answering the requests of
// LinkSpike (get, set, call, many, observe, ping) as JSON. SpiderMonkey 1.8.5 (Max 8.5.6): no
// let, no arrow functions. LiveAPI runs on Max's low-priority thread only.
autowatch = 1;
inlets = 1;
outlets = 2; // 0: to Node (A); 1: to udpsend (A2)

var isReady = false;
var api = null;
var observers = [];
var events = 0;

function ready() {
    isReady = true;
}

// "song.tracks.0.mixer_device.volume.value" -> path "live_set tracks 0 mixer_device volume",
// property "value".
function split(dotted) {
    var parts = dotted.split(".");
    if (parts[0] == "song") parts[0] = "live_set";
    else if (parts[0] == "app") parts[0] = "live_app";
    var prop = parts.pop();
    return { path: parts.join(" "), prop: prop };
}

function at(path) {
    if (api === null) api = new LiveAPI(path);
    else api.path = path;
    return api;
}

function one(v) {
    if (v instanceof Array && v.length == 1) return v[0];
    return v;
}

function plainValue(v) {
    if (v === true) return 1;
    if (v === false) return 0;
    return v;
}

function send(via, kind, text) {
    outlet(via == "udp" ? 1 : 0, kind, text);
}

function observe(via, dotted) {
    var p = split(dotted);
    var o = new LiveAPI(function (args) {
        if (args[0] != p.prop) return;
        var v = args.length == 2 ? args[1] : args.slice(1);
        send(via, "ev", JSON.stringify({ event: dotted, value: v }));
    }, p.path);
    o.property = p.prop;
    observers.push(o);
    return one(at(p.path).get(p.prop));
}

// Spike S8: the walk of the set, the same values as LinkSpike's (handlers.py, walk).
function walk(via, obs, snd) {
    var t0 = Date.now();
    var count = 0;
    events = 0;
    function visit(path, prop) {
        at(path).get(prop);
        count++;
        if (obs) {
            var o = new LiveAPI(function (args) {
                if (args[0] != prop) return;
                events++;
                if (snd) send(via, "ev", JSON.stringify({ event: prop, value: args.slice(1) }));
            }, path);
            o.property = prop;
            observers.push(o);
        }
    }
    var nt = at("live_set").getcount("tracks");
    for (var i = 0; i < nt; i++) {
        var tp = "live_set tracks " + i;
        visit(tp, "name");
        visit(tp, "mute");
        visit(tp, "solo");
        var mp = tp + " mixer_device";
        visit(mp + " volume", "value");
        visit(mp + " panning", "value");
        var ns = at(mp).getcount("sends");
        for (var k = 0; k < ns; k++) visit(mp + " sends " + k, "value");
        var nd = at(tp).getcount("devices");
        for (var d = 0; d < nd; d++) {
            var np = at(tp + " devices " + d).getcount("parameters");
            for (var q = 0; q < np; q++) visit(tp + " devices " + d + " parameters " + q, "value");
        }
        var nc = at(tp).getcount("clip_slots");
        for (var c = 0; c < nc; c++) {
            var cp = tp + " clip_slots " + c;
            visit(cp, "has_clip");
            if (one(at(cp).get("has_clip"))) {
                visit(cp + " clip", "name");
                visit(cp + " clip", "color");
            }
        }
    }
    var nsc = at("live_set").getcount("scenes");
    for (var j = 0; j < nsc; j++) visit("live_set scenes " + j, "name");
    // The observers' first calls, at their creation, are not changes.
    events = 0;
    return { values: count, listeners: observers.length, ms: Date.now() - t0 };
}

// Spike S8: an observer on every track's output meter.
function meters(via, snd) {
    events = 0;
    var paths = [];
    var nt = at("live_set").getcount("tracks");
    for (var i = 0; i < nt; i++) paths.push("live_set tracks " + i);
    var nr = at("live_set").getcount("return_tracks");
    for (var k = 0; k < nr; k++) paths.push("live_set return_tracks " + k);
    paths.push("live_set master_track");
    var n = 0;
    for (var j = 0; j < paths.length; j++) {
        if (!one(at(paths[j]).get("has_audio_output"))) continue;
        (function (path) {
            var o = new LiveAPI(function (args) {
                if (args[0] != "output_meter_level") return;
                events++;
                if (snd) send(via, "ev", JSON.stringify({ event: "meter", value: args[1] }));
            }, path);
            o.property = "output_meter_level";
            observers.push(o);
        })(paths[j]);
        n++;
    }
    events = 0;
    return n;
}

function forget() {
    for (var i = 0; i < observers.length; i++) observers[i].property = "";
    observers = [];
}

function req(via, text) {
    var r = JSON.parse(text);
    var reply = { id: r.id, via: "device" };
    try {
        if (!isReady) throw "the device is not ready";
        if (r.op == "ping") reply.result = { observers: observers.length };
        else if (r.op == "get") {
            var p = split(r.path);
            reply.result = one(at(p.path).get(p.prop));
        } else if (r.op == "many") {
            var res = [];
            for (var i = 0; i < r.paths.length; i++) {
                var q = split(r.paths[i]);
                res.push(one(at(q.path).get(q.prop)));
            }
            reply.result = res;
        } else if (r.op == "set") {
            var s = split(r.path);
            at(s.path).set(s.prop, plainValue(r.value));
            reply.result = null;
        } else if (r.op == "call") {
            var c = split(r.path);
            var a = at(c.path);
            var args = r.args || [];
            reply.result = one(a.call.apply(a, [c.prop].concat(args)));
        } else if (r.op == "observe") {
            reply.result = observe(via, r.path);
        } else if (r.op == "walk") {
            reply.result = walk(via, !!r.observe, !!r.send);
        } else if (r.op == "meters") {
            reply.result = meters(via, !!r.send);
        } else if (r.op == "stats") {
            reply.result = { events: events, listeners: observers.length };
        } else if (r.op == "forget") {
            forget();
            reply.result = null;
        } else throw "unknown op " + r.op;
    } catch (e) {
        reply.error = "" + e;
    }
    send(via, "rep", JSON.stringify(reply));
}
