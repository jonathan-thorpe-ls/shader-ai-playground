// A fake of what link.js uses in Max (Docs/Link/Done/Phase2-AbletonLive.md §5.11): the js object's
// globals (outlet, post, messagename, arrayfromargs, Task) and a Live API built from a session
// fixture of Link/Specs/Fixtures/session (LiveSession.md §8). The Live is small but behaves as
// Live 11's API does where link.js depends on it: values come as arrays, observers are called
// at once when their property is set, ids are "id n" pairs, lists are counted.

"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");

const HERE = __dirname;
const FIXTURES = path.join(HERE, "..", "..", "..", "Specs", "Fixtures", "session");

function readSession(name) {
    return JSON.parse(fs.readFileSync(path.join(FIXTURES, name + ".session.json"), "utf8"));
}

function readTree(name) {
    return JSON.parse(fs.readFileSync(path.join(FIXTURES, name + ".tree.json"), "utf8")).nodes;
}

const rgb = (c) => (c[0] << 16) | (c[1] << 8) | c[2];

// ---------------------------------------------------------------------------- the Live

class FakeLive {
    constructor(session) {
        this.objects = new Map();
        this.next = 1000;
        this.observers = new Map(); // "id prop" -> Set of fake LiveAPI objects
        this.calls = [];
        this.sets = [];
        this.created = 0;
        // Properties set on LiveAPI objects: each costs Live as much as a path (M9).
        this.propertySets = 0;
        this.build(session);
    }

    add(id, props, lists = {}, singles = {}, calls = {}) {
        if (id === undefined || id === null) id = this.next++;
        this.objects.set(id, { id, props, lists, singles, calls });
        return id;
    }

    parameter(name, value, min, max, quantized, display) {
        // Live's text of a value, for the values the fixture gives; others are shown as numbers.
        const shown = new Map([[value, display === undefined ? String(value) : display]]);
        return this.add(null, { name, value, min, max, is_quantized: quantized ? 1 : 0 }, {}, {}, { str_for_value: (v) => (shown.has(v) ? shown.get(v) : String(v)) });
    }

    mixer(t) {
        const sends = (t.sends || []).map((v, i) => this.parameter("Send " + i, v, 0, 1, false));
        return this.add(null, {}, { sends }, { volume: this.parameter("Volume", t.volume, 0, 1, false), panning: this.parameter("Pan", t.pan, -1, 1, false) });
    }

    // A clip; its notes as Live 11 gives them, a JSON text from get_notes_extended, in no order.
    clip(c) {
        const notes = (c.notes || []).map(([pitch, start, duration, velocity, mute], k) => ({ note_id: k + 1, pitch, start_time: start, duration, velocity, mute: mute ? 1 : 0, probability: 1, velocity_deviation: 0, release_velocity: 64 }));
        const o = { notes: notes.slice().reverse() };
        const id = this.add(null, { name: c.name, color: rgb(c.colour), length: c.length, looping: c.looping ? 1 : 0, loop_start: c.loop_start, loop_end: c.loop_end, launch_quantization: c.launch_quantization || 0, notes: "bang" }, {}, {}, {
            get_notes_extended: () => JSON.stringify(o),
        });
        this.obj(id).notesOf = o;
        return id;
    }

    // The notes of a clip changed: Live tells the observers of `notes`.
    setNotes(clip, notes) {
        this.obj(clip).notesOf.notes = notes.map(([pitch, start, duration, velocity, mute], k) => ({ note_id: k + 1, pitch, start_time: start, duration, velocity, mute }));
        this.change(clip, "notes", "bang");
    }

    devices(list) {
        return (list || []).map((d) =>
            this.add(null, { name: d.name, class_name: d.class, is_active: d.on ? 1 : 0 }, {
                parameters: d.parameters.map((p) => this.parameter(p.name, p.value, p.min, p.max, p.quantized, p.display)),
            })
        );
    }

    build(s) {
        const song = s.song;
        const tracks = s.tracks.map((t) => {
            const slots = t.clips.map((c) => {
                const clip = c ? this.clip(c) : null;
                return this.add(null, { has_clip: c ? 1 : 0 }, {}, clip ? { clip } : {});
            });
            return {
                t,
                slots,
            };
        });
        const ids = tracks.map((x) => x.t.id);
        const trackIds = tracks.map(({ t, slots }) => this.makeTrack(t, slots, t.group >= 0 ? ids[t.group] : 0));
        const scenes = s.scenes.map((c) =>
            this.add(c.id, {
                name: c.name,
                color: rgb(c.colour),
                is_triggered: c.triggered ? 1 : 0,
                tempo: c.tempo === null ? -1 : c.tempo,
                tempo_enabled: c.tempo === null ? 0 : 1,
                time_signature_numerator: c.numerator === null ? 4 : c.numerator,
                time_signature_denominator: c.denominator === null ? 4 : c.denominator,
                time_signature_enabled: c.numerator === null ? 0 : 1,
            })
        );
        const returns = s.returns.map((r) =>
            this.add(r.id, { name: r.name, color: rgb(r.colour), mute: r.mute ? 1 : 0, solo: r.solo ? 1 : 0, can_be_armed: 0 }, { clip_slots: [], devices: this.devices(r.devices) }, { mixer_device: this.mixer(r) })
        );
        const masterMixer = this.add(null, {}, { sends: [] }, { volume: this.parameter("Master", s.master.volume, 0, 1, false), panning: this.parameter("Pan", s.master.pan, -1, 1, false) });
        const master = this.add(null, { name: "Master" }, { devices: this.devices(s.master.devices), clip_slots: [] }, { mixer_device: masterMixer });
        const cues = song.locators.map((l) => this.add(null, { name: l.name, time: l.beat }));
        this.liveSet = this.add(
            1,
            {
                tempo: song.tempo,
                signature_numerator: song.numerator,
                signature_denominator: song.denominator,
                is_playing: song.playing ? 1 : 0,
                clip_trigger_quantization: song.quantisation,
                loop: song.loop ? 1 : 0,
                loop_start: song.loop_start,
                loop_length: song.loop_length,
                root_note: song.root,
                scale_name: song.scale,
                scale_intervals: song.intervals,
                current_song_time: song.position || 0,
            },
            { tracks: trackIds, scenes, return_tracks: returns, cue_points: cues },
            { master_track: master }
        );
        const v = (s.source.live || "11.3.22").split(".").map(Number);
        this.liveApp = this.add(2, {}, {}, {}, { get_major_version: v[0], get_minor_version: v[1], get_bugfix_version: v[2] });
    }

    makeTrack(t, slots, groupId) {
        return this.add(
            t.id,
            {
                name: t.name,
                color: rgb(t.colour),
                has_midi_input: t.type == "midi" ? 1 : 0,
                is_foldable: t.type == "group" ? 1 : 0,
                group_track: ["id", groupId],
                mute: t.mute ? 1 : 0,
                solo: t.solo ? 1 : 0,
                arm: t.arm ? 1 : 0,
                can_be_armed: t.arm === null ? 0 : 1,
                playing_slot_index: t.playing_slot,
                fired_slot_index: t.fired_slot,
            },
            { clip_slots: slots, devices: this.devices(t.devices) },
            { mixer_device: this.mixer(t) }
        );
    }

    // A track added in Live at `index`, with empty slots, one per scene: the list's observers
    // are told.
    insertTrack(index, t) {
        const set = this.obj(this.liveSet);
        const slots = set.lists.scenes.map(() => this.add(null, { has_clip: 0 }));
        const id = this.makeTrack(Object.assign({ type: "midi", group: -1, mute: false, solo: false, arm: false, volume: 0.85, pan: 0, sends: set.lists.return_tracks.map(() => 0), playing_slot: -1, fired_slot: -1, devices: [], colour: [1, 2, 3] }, t), slots, 0);
        set.lists.tracks.splice(index, 0, id);
        this.changeList("live_set", "tracks");
        return id;
    }

    deleteTrack(index) {
        const set = this.obj(this.liveSet);
        set.lists.tracks.splice(index, 1);
        this.changeList("live_set", "tracks");
    }

    // "live_set tracks 0 mixer_device volume" -> the object's id, or 0.
    resolve(p) {
        const w = String(p).trim().split(/\s+/);
        let id;
        let i = 1;
        if (w[0] == "live_set") id = this.liveSet;
        else if (w[0] == "live_app") id = this.liveApp;
        else if (w[0] == "id") {
            id = Number(w[1]);
            i = 2;
        } else return 0;
        while (i < w.length) {
            const o = this.objects.get(id);
            if (!o) return 0;
            if (o.lists[w[i]] !== undefined) {
                id = o.lists[w[i]][Number(w[i + 1])];
                i += 2;
            } else if (o.singles[w[i]] !== undefined) {
                id = o.singles[w[i]];
                i += 1;
            } else return 0;
            if (id === undefined) return 0;
        }
        return id;
    }

    // The path of an object from live_set, however the device named it: "id 1001" ->
    // "live_set tracks 0 clip_slots 0".
    pathOf(target) {
        const seen = new Set();
        const todo = [[this.liveSet, "live_set"], [this.liveApp, "live_app"]];
        while (todo.length) {
            const [id, p] = todo.shift();
            if (id == target) return p;
            if (seen.has(id) || !this.objects.has(id)) continue;
            seen.add(id);
            const o = this.objects.get(id);
            for (const [name, list] of Object.entries(o.lists)) list.forEach((x, k) => todo.push([x, p + " " + name + " " + k]));
            for (const [name, x] of Object.entries(o.singles)) todo.push([x, p + " " + name]);
        }
        return "id " + target;
    }

    obj(id) {
        const o = this.objects.get(id);
        if (!o) throw new Error("no object " + id);
        return o;
    }

    // A change made in Live (by the user, or by a command): observers are told.
    change(p, prop, value) {
        const id = typeof p == "number" ? p : this.resolve(p);
        this.obj(id).props[prop] = value;
        this.notify(id, prop);
    }

    notify(id, prop) {
        const set = this.observers.get(id + " " + prop);
        if (!set) return;
        const value = this.obj(id).props[prop];
        for (const o of [...set]) o._cb([prop].concat(Array.isArray(value) ? value : [value]));
    }

    // A list changed: observers of the list are told, with the ids as Live gives them.
    changeList(p, list) {
        const id = this.resolve(p);
        const set = this.observers.get(id + " " + list);
        if (!set) return;
        for (const o of [...set]) o._cb([list].concat(...this.obj(id).lists[list].map((x) => ["id", x])));
    }
}

function makeLiveAPI(live) {
    class LiveAPI {
        constructor(a, b) {
            live.created++;
            this._cb = typeof a == "function" ? a : null;
            this._prop = "";
            this._id = 0;
            this.path = typeof a == "function" ? b || "" : a || "";
            this._constructed = true;
        }
        set id(n) {
            if (this._prop) this._unobserve();
            this._id = live.objects.has(Number(n)) ? Number(n) : 0;
            this._path = live.pathOf(this._id);
            if (this._prop) this._observe();
        }
        get path() {
            return this._path;
        }
        set path(p) {
            // As Max: "id N" given as a path is ignored (M9, in Live); the constructor takes it.
            if (String(p).indexOf("id ") == 0 && this._constructed) return;
            if (this._prop) this._unobserve();
            this._path = p;
            this._id = live.resolve(p);
            if (this._prop) this._observe();
        }
        get id() {
            return String(this._id);
        }
        get property() {
            return this._prop;
        }
        set property(p) {
            live.propertySets++;
            if (this._prop) this._unobserve();
            this._prop = p;
            if (p) this._observe();
        }
        _key() {
            return this._id + " " + this._prop;
        }
        _observe() {
            if (!this._cb || !this._id) return;
            const k = this._key();
            if (!live.observers.has(k)) live.observers.set(k, new Set());
            live.observers.get(k).add(this);
            // As Max does: the callback at once, with the value now.
            const o = live.obj(this._id);
            if (o.lists[this._prop] !== undefined) this._cb([this._prop].concat(...o.lists[this._prop].map((x) => ["id", x])));
            else {
                const v = o.props[this._prop];
                this._cb([this._prop].concat(Array.isArray(v) ? v : [v]));
            }
        }
        _unobserve() {
            const set = live.observers.get(this._key());
            if (set) set.delete(this);
        }
        // Mode 1 follows the path: the object at the path now (mode 0, the default, follows
        // the object).
        _now() {
            if (this.mode == 1) this._id = live.resolve(this._path);
        }
        get(prop) {
            this._now();
            const o = live.obj(this._id);
            // A list or a child, as Live gives them: "id 3 id 4", "id 5" ("id 0" for none).
            if (o.lists[prop] !== undefined) return [].concat(...o.lists[prop].map((x) => ["id", x]));
            if (o.singles[prop] !== undefined) return ["id", o.singles[prop]];
            if (!(prop in o.props)) throw new Error(this._path + " has no property " + prop);
            const v = o.props[prop];
            return Array.isArray(v) ? v.slice() : [v];
        }
        set(prop, value) {
            this._now();
            live.sets.push([live.pathOf(this._id), prop, value]);
            live.change(this._id, prop, value);
        }
        getcount(list) {
            this._now();
            const o = live.obj(this._id);
            return (o.lists[list] || []).length;
        }
        call(name, ...args) {
            this._now();
            live.calls.push([live.pathOf(this._id), name].concat(args));
            const o = live.obj(this._id);
            if (typeof o.calls[name] == "function") return [o.calls[name](...args)];
            if (o.calls[name] !== undefined) return [o.calls[name]];
            if (name == "fire" && "has_clip" in o.props) {
                // A slot fired: its track's fired slot is this one.
                for (const t of live.objects.values()) {
                    const i = (t.lists.clip_slots || []).indexOf(this._id);
                    if (i >= 0) live.change(t.id, "fired_slot_index", i);
                }
            }
            if (name == "start_playing" || name == "continue_playing") live.change(live.liveSet, "is_playing", 1);
            if (name == "stop_playing") live.change(live.liveSet, "is_playing", 0);
            return [0];
        }
    }
    return LiveAPI;
}

// ---------------------------------------------------------------------------- Max

// Loads link.js in a context of its own, with a fake Live made from the session, a clock that
// moves only when told, and every outlet call kept.
function load(session) {
    const live = new FakeLive(session);
    const out = [];
    const tasks = [];
    let clock = 0;
    class Task {
        constructor(fn, ctx) {
            this.fn = fn;
            this.ctx = ctx;
            this.interval = 0;
            this.due = null;
            this.repeating = false;
            tasks.push(this);
        }
        schedule(ms) {
            this.due = clock + (ms || 0);
            this.repeating = false;
        }
        repeat() {
            this.due = clock + this.interval;
            this.repeating = true;
        }
        cancel() {
            this.due = null;
            this.repeating = false;
        }
    }
    const context = {
        Task,
        LiveAPI: makeLiveAPI(live),
        outlet: (n, ...a) => out.push({ n, a: a.length == 1 && Array.isArray(a[0]) ? Array.from(a[0]) : a }),
        post: (...a) => { if (process.env.LINK_POST) process.stderr.write(a.join(" ")); },
        messagename: "",
        arrayfromargs: (args) => Array.prototype.slice.call(args),
        Date,
        Math,
        Number,
        String,
        JSON,
        isNaN,
    };
    vm.createContext(context);
    const code = fs.readFileSync(path.join(HERE, "..", "link.js"), "utf8");
    vm.runInContext(code, context, { filename: "link.js" });
    context.now = () => clock;
    const max = {
        live,
        out,
        context,
        // Runs the Tasks due in the next `ms` milliseconds, in order.
        advance(ms) {
            const until = clock + ms;
            for (;;) {
                const due = tasks.filter((t) => t.due !== null && t.due <= until).sort((a, b) => a.due - b.due)[0];
                if (!due) break;
                clock = Math.max(clock, due.due);
                if (due.repeating) due.due += Math.max(1, due.interval);
                else due.due = null;
                due.fn.call(due.ctx);
            }
            clock = until;
        },
        // A message of the bridge, as udpreceive gives it.
        receive(address, ...args) {
            context.messagename = address;
            context.anything(...args);
        },
        call(name, ...args) {
            context.messagename = name;
            context[name](...args);
        },
        // The OSC messages sent since the last call, as [address, ...args].
        sent() {
            const s = out.filter((o) => o.n == 0).map((o) => o.a);
            out.length = 0;
            return s;
        },
    };
    return max;
}

module.exports = { load, readSession, readTree, FakeLive };
