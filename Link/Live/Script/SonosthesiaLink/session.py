# The Link Remote Script's session (Link/Specs/LiveSession.md §7; Docs/Link/Design.md §21): the
# tree of `live/state`, read and observed through Live's Python API, which costs Live far less
# than the Live API in Max (Design §20.4): every value of a 64 x 32 set is read in tens of
# milliseconds and observed by listeners that are freed when removed.
#
# Nothing here imports Live: the session is given the song and a way to send, so that its tests
# run it on a fake Live built from the session fixtures (../tests). Python 3.7, as in Live 11.
# Everything runs on Live's main thread: in a listener, or at the script's tick.
from __future__ import absolute_import, division

import time

from . import osc

VERSION = "0.1.0"
MESSAGES = 1
# The script's port; the bridge's is LiveSession §7.1's.
PORT = 47403
BRIDGE_PORT = 47401
# A message stays under macOS's largest datagram on the loopback (net.inet.udp.maxdgram, 9,216):
# a slice is sent when it passes SLICE_BYTES, and no record is near 1,000.
SLICE_BYTES = 7000
# A walk runs this long at a time, then lets Live run until the next tick (M9's test: Live's
# display never held for more than 100 ms). The whole 64 x 32 set takes about 170 ms.
BUDGET = 0.040
SILENT = 2.0
HELLO_EVERY = 1.0
ALWAYS = ["song/**", "names/**", "source/**"]
NAMES_QUANTISATION = ["None", "8 Bars", "4 Bars", "2 Bars", "1 Bar", "1/2", "1/2T", "1/4", "1/4T", "1/8", "1/8T", "1/16", "1/16T", "1/32"]

DONE = 0
REFUSED = 1
NO_SUCH_NODE = 3
NO_SUCH_ACTION = 5
BAD_VALUE = 6
READ_ONLY = 7
OTHER = 8

SONG = [
    ("tempo", "tempo", "f"),
    ("numerator", "signature_numerator", "i"),
    ("denominator", "signature_denominator", "i"),
    ("playing", "is_playing", "b"),
    ("quantisation", "clip_trigger_quantization", "i"),
    ("loop", "loop", "b"),
    ("loop_start", "loop_start", "f"),
    ("loop_length", "loop_length", "f"),
    ("root", "root_note", "i"),
    ("scale", "scale_name", "s"),
]

# A clip's values. Live has no listener on `length`: it is told again with the loop's.
CLIP = [
    ("name", "name", "s"),
    ("colour", "color", "c"),
    ("length", "length", "f"),
    ("looping", "looping", "b"),
    ("loop_start", "loop_start", "f"),
    ("loop_end", "loop_end", "f"),
]


def ptr(o):
    """Live's own identity of an object, while it lives (the script's `id` of tracks and scenes)."""
    p = getattr(o, "_live_ptr", None)
    return int(p) if p is not None else id(o)


def _match(p, pi, n, ni):
    if pi == len(p):
        return ni == len(n)
    if p[pi] == "**":
        return any(_match(p, pi + 1, n, k) for k in range(ni, len(n) + 1))
    return ni < len(n) and (p[pi] == "*" or p[pi] == n[ni]) and _match(p, pi + 1, n, ni + 1)


def _prefix(p, pi, n, ni):
    if ni == len(n):
        return True
    if pi == len(p):
        return False
    if p[pi] == "**":
        return True
    return (p[pi] == "*" or p[pi] == n[ni]) and _prefix(p, pi + 1, n, ni + 1)


def under(path, prefix):
    return prefix == "" or path == prefix or path.startswith(prefix + "/")


class Sink(object):
    """Records being gathered, and their size in a message."""

    def __init__(self):
        self.records = []
        self.bytes = 0


class Walk(object):
    """A walk in progress: a snapshot, or a step that walks part of the tree again (§4)."""

    def __init__(self, kind, generation, step, units):
        self.kind = kind
        self.generation = generation
        self.step = step
        self.units = units
        self.slice = 0
        self.sink = Sink()
        self.count = 0
        self.started = time.perf_counter()
        self.busy = 0.0


def floats(v):
    return " ".join(repr(float(x)) if isinstance(x, float) and x != int(x) else str(int(x)) for x in v)


# A clip's notes: at most this many, the first by start, so that one record fits a datagram
# (LiveSession §3.3).
MAX_NOTES = 256


def notes_text(notes):
    """Five numbers a note: pitch, start and duration in beats of the clip, velocity, muted."""
    out = []
    for n in notes[:MAX_NOTES]:
        out.append("%d %s %s %s %d" % (int(n[0]), "%.7g" % n[1], "%.7g" % n[2], "%.7g" % n[3], 1 if n[4] else 0))
    return " ".join(out)


def read_notes(clip):
    """A MIDI clip's notes, sorted by start then pitch (Live 11's get_notes_extended)."""
    found = clip.get_notes_extended(0, 128, -16384.0, 2 * 16384.0)
    notes = [(n.pitch, n.start_time, n.duration, n.velocity, n.mute) for n in found]
    notes.sort(key=lambda n: (n[1], n[0]))
    return notes


class Session(object):
    def __init__(self, song, live_version, send, log=None, name="Live", clock=time.monotonic):
        self.song = song
        self.live = live_version
        self._send = send
        self.log = log or (lambda text: None)
        self.name = name
        self.clock = clock
        self.welcomed = False
        self.hub = ""
        self.heard = 0.0
        self.last_tick = None
        self.next_hello = 0.0
        self.walk_at = None
        self.generation = 0
        self.step = 0
        self.interest = None
        self._patterns = None
        self._everything = False
        self.errors = 0
        self.nodes = 0
        self.walk_ms = 0.0
        self.sent_bytes = 0
        # [owner, subject, property, function]
        self.listeners = []
        self.sink = None
        self.walk = None
        self.owner = ""
        self.track_ptrs = []
        self.ptr_index = {}
        self.locator_count = 0
        self._patterns_from(None)

    # ------------------------------------------------------------------ messages

    def send(self, address, args):
        self._send(address, args)

    def hello(self):
        self.send("/link/hello", [MESSAGES, VERSION, self.live, PORT, "script"])

    def receive(self, address, args):
        """A message of the bridge (§7)."""
        self.heard = self.clock()
        if address == "/link/welcome":
            self.welcomed = True
            self.hub = str(args[1]) if len(args) > 1 else ""
            # The bridge sends its interest at once; without it, the walk starts anyway.
            self.walk_at = self.clock() + 0.5
        elif address == "/link/refuse":
            self.welcomed = False
            self.log("Link: refused: %s" % " ".join(str(a) for a in args))
        elif address == "/link/interest":
            self._patterns_from([str(a) for a in args])
            self.walk_at = None
            if self.welcomed:
                self.start_walk()
        elif address == "/link/again":
            if self.welcomed:
                self.start_walk()
        elif address == "/link/ping":
            self.send("/link/pong", list(args[:1]))
        elif address == "/link/command":
            self.command(args)

    def tick(self):
        """The script's display tick, about every 100 ms."""
        t = self.clock()
        late = self.last_tick is not None and t - self.last_tick > SILENT / 2
        self.last_tick = t
        if late:
            # Live held its thread: the bridge's messages wait for us, the silence is ours.
            self.heard = t
        if self.welcomed and t - self.heard > SILENT:
            # The bridge is gone (the hub stopped): hello again until one answers.
            self.welcomed = False
            self.walk = None
            self.release("")
            self.log("Link: the hub is silent")
        if not self.welcomed and t >= self.next_hello:
            self.next_hello = t + HELLO_EVERY
            self.hello()
        if self.welcomed and self.walk_at is not None and t >= self.walk_at:
            self.walk_at = None
            self.start_walk()
        elif self.walk is not None:
            self.walk_some()

    def bye(self):
        self.walk = None
        self.release("")
        self.send("/link/bye", [])
        self.welcomed = False

    def error(self, e):
        self.errors += 1
        self.log("Link: %s: %s" % (type(e).__name__, e))
        if self.welcomed and self.sink is None and self.wanted("source/errors"):
            self.changes(lambda: self.emit("source/errors", "i", self.errors))

    # ------------------------------------------------------------------ interest

    def _patterns_from(self, interest):
        self.interest = interest
        ps = ALWAYS + (interest or [])
        self._everything = "**" in ps
        self._patterns = [p.split("/") for p in ps]

    def wanted(self, path):
        """The node is published."""
        if self._everything:
            return True
        n = path.split("/")
        return any(_match(p, 0, n, 0) for p in self._patterns)

    def wanted_below(self, path):
        """The node or something under it is published."""
        if self._everything:
            return True
        n = path.split("/")
        return any(_prefix(p, 0, n, 0) for p in self._patterns)

    # ------------------------------------------------------------------ records

    def emit(self, path, tag, value):
        if self.sink is None or not (self.wanted_below(path) if tag == "x" else self.wanted(path)):
            return
        if tag == "s":
            value = ":" + str(value)
        elif tag == "v":
            value = ":" + (value if isinstance(value, str) else floats(value))
        elif tag == "f":
            value = float(value)
        elif tag == "b":
            value = 1 if value else 0
        elif tag in ("i", "c"):
            value = int(value)
        elif tag in ("n", "x"):
            value = 0
        sink = self.sink
        size = osc.size(path) + osc.size(tag) + osc.size(value) + 3
        walking = self.walk is not None and sink is self.walk.sink
        # A large record (a clip's notes) goes in the next slice rather than past the limit.
        if walking and sink.records and sink.bytes + size > SLICE_BYTES:
            self.flush(False)
        sink.records.append((path, tag, value))
        sink.bytes += size
        if walking and sink.bytes > SLICE_BYTES:
            self.flush(False)

    def actions(self, path, names):
        # `i 0` for none (§7.3).
        self.emit(path, "a", ",".join(names) if names else 0)

    def send_records(self, head, records):
        """Records in slices of at most SLICE_BYTES, each a message headed by head(slice, last)."""
        slices = []
        cur = []
        size = 64
        for r in records:
            s = osc.size(r[0]) + osc.size(r[1]) + osc.size(r[2]) + 3
            if cur and size + s > SLICE_BYTES:
                slices.append(cur)
                cur = []
                size = 64
            cur.append(r)
            size += s
        slices.append(cur)
        for k, sl in enumerate(slices):
            args = head(k, k == len(slices) - 1)
            for r in sl:
                args.extend(r)
            self.send(args[0], args[1:])

    def changes(self, f):
        """Runs f with its records sent as one step of changes (§7.3)."""
        saved = self.sink
        self.sink = Sink()
        try:
            f()
        except Exception as e:  # a Live object gone under us, or a bug: told, never raised into Live
            self.sink, records = saved, self.sink.records
            self.error(e)
        else:
            self.sink, records = saved, self.sink.records
        if records and self.welcomed:
            self.step += 1
            g, s = self.generation, self.step
            self.send_records(lambda k, last: ["/link/changes", g, s, k, 1 if last else 0], records)

    # ------------------------------------------------------------------ listeners

    def listen(self, subject, prop, f, raw=False):
        """f runs when subject's prop changes: as a step of changes, or by itself (raw)."""
        add = getattr(subject, "add_%s_listener" % prop, None)
        if add is None:
            return

        def changed():
            if raw:
                try:
                    f()
                except Exception as e:
                    self.error(e)
            else:
                self.changes(f)

        add(changed)
        self.listeners.append([self.owner, subject, prop, changed])

    def value(self, path, subject, prop, tag, also=None):
        """A value read now and observed: emitted, then told when it changes."""
        self.emit(path, tag, getattr(subject, prop))
        if self.wanted(path):

            def told():
                self.emit(path, tag, getattr(subject, prop))
                if also:
                    also()

            self.listen(subject, prop, told)

    def release(self, prefix):
        """Removes the listeners bound for a node and what is under it ("" for all)."""
        keep = []
        for l in self.listeners:
            if under(l[0], prefix):
                try:
                    getattr(l[1], "remove_%s_listener" % l[2])(l[3])
                except Exception:  # the object is gone: Live dropped its listeners
                    pass
            else:
                keep.append(l)
        self.listeners = keep

    # ------------------------------------------------------------------ the walk

    def start_walk(self):
        """The whole tree, as a new generation, walked a budget at a time (§7.3)."""
        self.generation += 1
        self.step = 0
        self.release("")
        self.walk = Walk("snapshot", self.generation, 0, self.snapshot_units())
        self.walk_some()

    def snapshot_units(self):
        self.walk_song()
        yield
        for u in self.walk_tracks():
            yield u
        for u in self.walk_scenes():
            yield u
        for u in self.walk_returns():
            yield u
        for u in self.walk_track("master", self.song.master_track, 0):
            yield u
        self.walk_names()
        self.walk_source()

    def structure_step(self, gone, units):
        """Part of the tree again as one step (§4): what `gone` names is removed, then `units`
        walk, a budget at a time."""
        if self.walk is not None:
            # A walk in progress read what has just changed: the whole tree again.
            return self.start_walk()
        for g in gone:
            self.release(g)
        self.step += 1
        self.walk = Walk("step", self.generation, self.step, units)
        saved = self.sink
        self.sink = self.walk.sink
        for g in gone:
            self.emit(g, "x", 0)
        self.sink = saved
        self.walk_some()

    def walk_some(self):
        w = self.walk
        if w is None:
            return
        t0 = time.perf_counter()
        saved = self.sink
        self.sink = w.sink
        done = False
        try:
            while time.perf_counter() - t0 < BUDGET:
                next(w.units)
        except StopIteration:
            done = True
        except Exception as e:  # an object deleted under the walk, or a bug: the whole tree again
            self.sink = saved
            self.walk = None
            self.release("")
            self.error(e)
            self.walk_at = self.clock() + 1.0
            return
        finally:
            w.busy += time.perf_counter() - t0
        self.sink = saved
        if not done:
            return
        self.flush(True)
        self.walk = None
        if w.kind == "snapshot":
            self.nodes = w.count
            self.walk_ms = (time.perf_counter() - w.started) * 1000
            self.log("Link: generation %d, %d records in %d slices, %d listeners: %.0f ms in Live over %.0f ms" % (w.generation, w.count, w.slice, len(self.listeners), w.busy * 1000, self.walk_ms))

    def flush(self, last):
        w = self.walk
        if w.kind == "snapshot":
            args = [w.generation, w.slice, 1 if last else 0]
            address = "/link/snapshot"
        else:
            args = [w.generation, w.step, w.slice, 1 if last else 0]
            address = "/link/changes"
        for r in w.sink.records:
            args.extend(r)
        self.send(address, args)
        w.count += len(w.sink.records)
        w.slice += 1
        w.sink.records = []
        w.sink.bytes = 0

    def again(self):
        """The scenes or the returns changed: every track's slots or sends with them (§4)."""
        self.start_walk()

    def walk_song(self):
        s = self.song
        self.owner = "song"
        self.actions("song", ["start", "stop", "continue", "stop_clips"])
        self.emit("song/name", "s", self.name)
        for name, prop, tag in SONG:
            self.value("song/" + name, s, prop, tag)
        self.value("song/intervals", s, "scale_intervals", "v")
        self.emit("song/locators", "n", 0)
        self.walk_locators()
        self.owner = "song"
        if self.wanted_below("song/locators"):

            def locators():
                gone = ["song/locators/%d" % k for k in range(self.locator_count)]
                self.structure_step(gone, self.locator_units())

            self.listen(s, "cue_points", locators, raw=True)

    def locator_units(self):
        self.walk_locators()
        yield

    def walk_locators(self):
        cues = list(self.song.cue_points)
        self.locator_count = len(cues)
        for k, cp in enumerate(cues):
            lp = "song/locators/%d" % k
            self.owner = lp
            self.actions(lp, ["jump"])
            self.value(lp + "/name", cp, "name", "s")
            self.value(lp + "/beat", cp, "time", "f")

    def walk_tracks(self):
        self.owner = "tracks"
        self.emit("tracks", "n", 0)
        if not self.wanted_below("tracks"):
            return
        yield
        tracks = list(self.song.tracks)
        self.track_ptrs = [ptr(t) for t in tracks]
        self.ptr_index = dict((p, i) for i, p in enumerate(self.track_ptrs))
        self.listen(self.song, "tracks", self.tracks_changed, raw=True)
        for i, t in enumerate(tracks):
            for u in self.walk_track("tracks", t, i):
                yield u

    def tracks_changed(self):
        """Tracks added, moved or deleted: from the first index that changed to the end, removed
        and declared again, as one step (§4)."""
        tracks = list(self.song.tracks)
        order = [ptr(t) for t in tracks]
        old = self.track_ptrs
        k = 0
        while k < len(order) and k < len(old) and order[k] == old[k]:
            k += 1
        if k == len(order) and k == len(old):
            return
        gone = ["tracks/%d" % g for g in range(k, len(old))]
        self.track_ptrs = order
        self.ptr_index = dict((p, i) for i, p in enumerate(order))

        def units():
            for u in range(k, len(tracks)):
                for x in self.walk_track("tracks", tracks[u], u):
                    yield x

        self.structure_step(gone, units())

    def walk_track(self, kind, t, i):
        path = "master" if kind == "master" else "%s/%d" % (kind, i)
        if not self.wanted_below(path):
            return
        yield
        self.owner = path
        if kind != "master":
            self.actions(path, ["stop"])
            self.emit(path + "/id", "i", ptr(t))
            self.value(path + "/name", t, "name", "s")
            self.value(path + "/colour", t, "color", "c")
        else:
            self.emit("master", "n", 0)
        if kind == "tracks":
            kind_of = "group" if t.is_foldable else "midi" if t.has_midi_input else "audio"
            self.emit(path + "/type", "s", kind_of)
            g = t.group_track
            self.emit(path + "/group", "i", self.ptr_index.get(ptr(g), -1) if g is not None else -1)
        if kind != "master":
            self.value(path + "/mute", t, "mute", "b")
            self.value(path + "/solo", t, "solo", "b")
        if kind == "tracks" and t.can_be_armed:
            self.value(path + "/arm", t, "arm", "b")
        m = t.mixer_device
        self.value(path + "/volume", m.volume, "value", "f")
        self.value(path + "/pan", m.panning, "value", "f")
        if kind != "master":
            self.emit(path + "/sends", "n", 0)
            for s, send in enumerate(m.sends):
                self.value("%s/sends/%d" % (path, s), send, "value", "f")
        if kind == "tracks":
            for u in self.walk_slots(path, t):
                yield u
        for u in self.walk_devices(path, t):
            yield u

    # ------------------------------------------------------------------ slots and clips

    def walk_slots(self, path, t):
        playing = t.playing_slot_index
        fired = t.fired_slot_index
        self.emit(path + "/playing_slot", "i", -1 if playing < 0 else playing)
        self.emit(path + "/fired_slot", "i", fired)
        self.emit(path + "/clips", "n", 0)
        slots = list(t.clip_slots)
        state = {"path": path, "track": t, "slots": slots, "playing": playing, "fired": fired}
        if self.wanted_below(path + "/clips") or self.wanted(path + "/playing_slot") or self.wanted(path + "/fired_slot"):
            self.owner = path
            self.listen(t, "playing_slot_index", lambda: self.playing_changed(state))
            self.listen(t, "fired_slot_index", lambda: self.fired_changed(state))
        for j in range(len(slots)):
            yield
            self.walk_slot(state, j)
        self.owner = path

    def walk_slot(self, state, j):
        p = "%s/clips/%d" % (state["path"], j)
        if not self.wanted_below(p):
            return
        self.owner = p
        c = state["slots"][j]
        has = bool(c.has_clip)
        self.actions(p, ["launch"] if has else [])
        self.emit(p + "/has_clip", "b", has)
        if has:
            self.emit_clip(p, c.clip)
        self.emit(p + "/playing", "b", state["playing"] == j)
        self.emit(p + "/triggered", "b", state["fired"] == j)
        if state["fired"] == j:
            self.emit(p + "/start_beat", "f", self.start_beat(c))
        else:
            self.emit(p + "/start_beat", "n", 0)
        if has:
            self.watch_notes(state, j)
        self.owner = p
        self.listen(c, "has_clip", lambda: self.has_clip_changed(state, j))

    # A MIDI clip's notes, while it plays or is triggered (LiveSession §3.3, M13).

    def notes_active(self, state, j):
        return state["playing"] == j or state["fired"] == j

    def emit_notes(self, state, j, changed=False):
        """The notes when the slot starts or stops being active, or when they changed."""
        p = "%s/clips/%d/notes" % (state["path"], j)
        if not self.wanted(p):
            return
        c = state["slots"][j]
        if not (c.has_clip and c.clip.is_midi_clip):
            return
        on = state.setdefault("notes_on", set())
        active = self.notes_active(state, j)
        if active and (changed or j not in on):
            on.add(j)
            self.emit(p, "v", notes_text(read_notes(c.clip)))
        elif not active and (changed or j in on):
            on.discard(j)
            self.emit(p, "n", 0)

    def watch_notes(self, state, j):
        """The notes node of a MIDI clip, and a listener on its notes owned with the clip."""
        p = "%s/clips/%d" % (state["path"], j)
        c = state["slots"][j]
        if not (c.clip.is_midi_clip and self.wanted(p + "/notes")):
            return
        state.setdefault("notes_on", set()).discard(j)
        self.emit_notes(state, j, changed=True)
        saved = self.owner
        self.owner = p + "/clip"
        self.listen(c.clip, "notes", lambda: self.emit_notes(state, j, changed=True) if self.notes_active(state, j) else None)
        self.owner = saved

    def emit_clip(self, p, clip):
        """A clip's values, observed by listeners owned by `<slot>/clip`, freed with the clip."""
        saved = self.owner
        self.owner = p + "/clip"

        def length():
            self.emit(p + "/length", "f", clip.length)

        for name, prop, tag in CLIP:
            if prop == "length":
                self.emit(p + "/length", "f", clip.length)
            else:
                self.value(p + "/" + name, clip, prop, tag, also=length if prop in ("looping", "loop_start", "loop_end") else None)
        self.owner = saved

    def has_clip_changed(self, state, j):
        p = "%s/clips/%d" % (state["path"], j)
        c = state["slots"][j]
        self.release(p + "/clip")
        has = bool(c.has_clip)
        self.actions(p, ["launch"] if has else [])
        self.emit(p + "/has_clip", "b", has)
        if has:
            self.emit_clip(p, c.clip)
            self.watch_notes(state, j)
        else:
            for name, _, _ in CLIP + [("notes", None, None)]:
                self.emit(p + "/" + name, "x", 0)

    def playing_changed(self, state):
        p = state["track"].playing_slot_index
        old = state["playing"]
        state["playing"] = p
        path = state["path"]
        n = len(state["slots"])
        self.emit(path + "/playing_slot", "i", -1 if p < 0 else p)
        if 0 <= old < n:
            self.emit("%s/clips/%d/playing" % (path, old), "b", 0)
        if 0 <= p < n:
            self.emit("%s/clips/%d/playing" % (path, p), "b", 1)
        self.notes_moved(state, old, p)

    def fired_changed(self, state):
        f = state["track"].fired_slot_index
        old = state["fired"]
        state["fired"] = f
        path = state["path"]
        n = len(state["slots"])
        self.emit(path + "/fired_slot", "i", f)
        if 0 <= old < n:
            self.emit("%s/clips/%d/triggered" % (path, old), "b", 0)
            self.emit("%s/clips/%d/start_beat" % (path, old), "n", 0)
        if 0 <= f < n:
            self.emit("%s/clips/%d/triggered" % (path, f), "b", 1)
            self.emit("%s/clips/%d/start_beat" % (path, f), "f", self.start_beat(state["slots"][f]))
        self.notes_moved(state, old, f)

    def notes_moved(self, state, old, new):
        """The notes of the slots whose playing or triggered state changed."""
        n = len(state["slots"])
        for j in sorted(set([old, new])):
            if 0 <= j < n and state["slots"][j].has_clip:
                self.emit_notes(state, j)

    def quantum(self, q):
        s = self.song
        bar = s.signature_numerator * 4 / s.signature_denominator
        beats = [0, 8 * bar, 4 * bar, 2 * bar, bar, 2, 4 / 3, 1, 2 / 3, 0.5, 1 / 3, 0.25, 1 / 6, 0.125]
        return beats[q] if 0 <= q < len(beats) else 0

    def start_beat(self, c):
        """The beat at which a triggered slot starts: the next boundary of its launch quantisation
        after the song's position now (LiveSession §3.3, S7)."""
        q = int(self.song.clip_trigger_quantization)
        if c.has_clip:
            own = int(c.clip.launch_quantization)
            if own > 0:
                q = own - 1
        pos = self.song.current_song_time
        n = self.quantum(q)
        if n <= 0:
            return pos
        return (int(pos / n + 1e-9) + 1) * n

    # ------------------------------------------------------------------ devices

    def walk_devices(self, path, t):
        dp = path + "/devices"
        self.owner = dp
        self.emit(dp, "n", 0)
        if not self.wanted_below(dp):
            return
        yield
        # A device added, moved or removed: the track's devices again, in one step (§4).
        self.listen(t, "devices", lambda: self.structure_step([dp], self.walk_devices(path, t)), raw=True)
        for k, d in enumerate(t.devices):
            for u in self.walk_device("%s/%d" % (dp, k), d):
                yield u
        self.owner = path

    def walk_device(self, path, d):
        yield
        self.owner = path
        self.emit(path, "n", 0)
        self.value(path + "/name", d, "name", "s")
        self.emit(path + "/class", "s", d.class_name)
        self.value(path + "/on", d, "is_active", "b")
        self.emit(path + "/parameters", "n", 0)
        for p, q in enumerate(d.parameters):
            if p % 8 == 7:
                yield
                self.owner = path
            self.walk_parameter("%s/parameters/%d" % (path, p), q)

    def walk_parameter(self, path, q):
        if not self.wanted_below(path):
            return
        self.emit(path, "n", 0)
        self.emit(path + "/name", "s", q.name)
        v = q.value
        self.emit(path + "/value", "f", v)
        self.emit(path + "/min", "f", q.min)
        self.emit(path + "/max", "f", q.max)
        self.emit(path + "/display", "s", q.str_for_value(v))
        self.emit(path + "/quantized", "b", q.is_quantized)
        if self.wanted(path + "/value") or self.wanted(path + "/display"):

            def told():
                x = q.value
                self.emit(path + "/value", "f", x)
                self.emit(path + "/display", "s", q.str_for_value(x))

            self.listen(q, "value", told)

    # ------------------------------------------------------------------ scenes, returns, names, source

    def walk_scenes(self):
        self.owner = "scenes"
        self.emit("scenes", "n", 0)
        if not self.wanted_below("scenes"):
            return
        yield
        self.listen(self.song, "scenes", self.again, raw=True)
        for j, s in enumerate(self.song.scenes):
            yield
            self.walk_scene(j, s)

    def walk_scene(self, j, s):
        path = "scenes/%d" % j
        if not self.wanted_below(path):
            return
        self.owner = path
        self.actions(path, ["launch"])
        self.emit(path + "/id", "i", ptr(s))
        self.value(path + "/name", s, "name", "s")
        self.value(path + "/colour", s, "color", "c")
        self.value(path + "/triggered", s, "is_triggered", "b")

        def tempo():
            if s.tempo_enabled:
                self.emit(path + "/tempo", "f", s.tempo)
            else:
                self.emit(path + "/tempo", "n", 0)

        def signature():
            if s.time_signature_enabled:
                self.emit(path + "/numerator", "i", s.time_signature_numerator)
                self.emit(path + "/denominator", "i", s.time_signature_denominator)
            else:
                self.emit(path + "/numerator", "n", 0)
                self.emit(path + "/denominator", "n", 0)

        tempo()
        signature()
        if self.wanted(path + "/tempo"):
            self.listen(s, "tempo", tempo)
            self.listen(s, "tempo_enabled", tempo)
        if self.wanted(path + "/numerator") or self.wanted(path + "/denominator"):
            for prop in ("time_signature_numerator", "time_signature_denominator", "time_signature_enabled"):
                self.listen(s, prop, signature)

    def walk_returns(self):
        self.owner = "returns"
        self.emit("returns", "n", 0)
        if not self.wanted_below("returns"):
            return
        yield
        self.listen(self.song, "return_tracks", self.again, raw=True)
        for r, t in enumerate(self.song.return_tracks):
            for u in self.walk_track("returns", t, r):
                yield u

    def walk_names(self):
        self.emit("names", "n", 0)
        self.emit("names/quantisation", "n", 0)
        for i, n in enumerate(NAMES_QUANTISATION):
            self.emit("names/quantisation/%d" % i, "s", n)

    def walk_source(self):
        self.emit("source", "n", 0)
        self.emit("source/form", "s", "script")
        self.emit("source/version", "s", VERSION)
        self.emit("source/live", "s", self.live)
        self.emit("source/part", "s", "all")
        # The audio buffer and the output's offset are the device's to know (§3.8).
        self.emit("source/buffer", "n", 0)
        self.emit("source/output_offset", "n", 0)
        self.emit("source/errors", "i", self.errors)

    # ------------------------------------------------------------------ commands

    def command(self, a):
        """/link/command: number, path, then `set` tag value, or `call` action and arguments.
        The device takes commands while it is there; the script, only when it is alone."""
        try:
            r = self.carry_out(str(a[1]), str(a[2]), list(a[3:]))
        except Exception as e:
            self.error(e)
            r = (REFUSED, OTHER, str(e))
        self.send("/link/result", [a[0], r[0], r[1], ":" + (r[2] or "done")])

    def track_of(self, seg):
        """(kind, track, segments used); None when the path names no track, False when Live has
        no such track."""
        s = self.song
        if seg[0] == "master":
            return ("master", s.master_track, 1)
        if seg[0] in ("tracks", "returns") and len(seg) >= 2:
            items = list(s.tracks if seg[0] == "tracks" else s.return_tracks)
            i = _index(seg[1])
            if i is None or i >= len(items):
                return False
            return (seg[0], items[i], 2)
        return None

    def settable(self, seg):
        """(object, property, type, low, high) of a value that may be set; None when the path
        names no such value; False when Live has no such object."""
        s = self.song
        if seg[0] == "song" and len(seg) == 2:
            return {
                "tempo": (s, "tempo", "f", 20, 999),
                "quantisation": (s, "clip_trigger_quantization", "i", 0, 13),
                "loop": (s, "loop", "b", 0, 1),
                "loop_start": (s, "loop_start", "f", 0, 1e9),
                "loop_length": (s, "loop_length", "f", 1e-9, 1e9),
            }.get(seg[1])
        t = self.track_of(seg)
        if t is None or t is False:
            return t
        kind, track, used = t
        rest = seg[used:]
        m = track.mixer_device
        if len(rest) == 1:
            if kind != "master" and rest[0] in ("mute", "solo"):
                return (track, rest[0], "b", 0, 1)
            if kind == "tracks" and rest[0] == "arm":
                return (track, "arm", "b", 0, 1) if track.can_be_armed else False
            if rest[0] == "volume":
                return (m.volume, "value", "f", 0, 1)
            if rest[0] == "pan":
                return (m.panning, "value", "f", -1, 1)
        if len(rest) == 2 and rest[0] == "sends" and kind != "master":
            sends = list(m.sends)
            n = _index(rest[1])
            return (sends[n], "value", "f", 0, 1) if n is not None and n < len(sends) else False
        if len(rest) == 5 and rest[0] == "devices" and rest[2] == "parameters" and rest[4] == "value":
            devices = list(track.devices)
            k = _index(rest[1])
            if k is None or k >= len(devices):
                return False
            params = list(devices[k].parameters)
            p = _index(rest[3])
            if p is None or p >= len(params):
                return False
            q = params[p]
            return (q, "value", "f", q.min, q.max)
        return None

    def carry_out(self, path, kind, args):
        seg = path.split("/")
        s = self.song
        if kind == "set":
            target = self.settable(seg)
            if target is False:
                return (REFUSED, NO_SUCH_NODE, "Live has no " + path)
            if target is None:
                if path == "song/playing":
                    v = args[1] if len(args) > 1 else None
                    if not isinstance(v, (int, float)):
                        return (REFUSED, BAD_VALUE, "song/playing takes a bool")
                    if v:
                        s.continue_playing()
                    else:
                        s.stop_playing()
                    return (DONE, 0, "done")
                return (REFUSED, READ_ONLY, path + " is not set from outside")
            tag = str(args[0]) if args else ""
            v = args[1] if len(args) > 1 else None
            if isinstance(v, str) and v.startswith(":"):
                v = v[1:]
            if isinstance(v, bool) or not isinstance(v, (int, float)) or v != v:
                return (REFUSED, BAD_VALUE, "not a number: %s" % (v,))
            obj, prop, typ, low, high = target
            if typ == "b":
                if tag not in ("b", "i"):
                    return (REFUSED, BAD_VALUE, path + " takes a bool")
                v = bool(v)
            else:
                if tag not in ("f", "i"):
                    return (REFUSED, BAD_VALUE, path + " takes a number")
                if v < low or v > high:
                    return (REFUSED, BAD_VALUE, "%s takes %s to %s" % (path, _num(low), _num(high)))
                v = int(round(v)) if typ == "i" else float(v)
            setattr(obj, prop, v)
            return (DONE, 0, "done")
        if kind != "call":
            return (REFUSED, OTHER, "neither set nor call: " + kind)
        action = str(args[0]) if args else ""
        if path == "song":
            if action == "start":
                s.current_song_time = 0
                s.start_playing()
            elif action == "stop":
                s.stop_playing()
            elif action == "continue":
                s.continue_playing()
            elif action == "stop_clips":
                s.stop_all_clips()
            else:
                return (REFUSED, NO_SUCH_ACTION, "song takes start, stop, continue and stop_clips")
            return (DONE, 0, "done")
        if seg[0] == "song" and len(seg) == 3 and seg[1] == "locators":
            cues = list(s.cue_points)
            n = _index(seg[2])
            if n is None or n >= len(cues):
                return (REFUSED, NO_SUCH_NODE, "Live has no " + path)
            if action != "jump":
                return (REFUSED, NO_SUCH_ACTION, "a locator takes jump")
            cues[n].jump()
            return (DONE, 0, "done")
        if seg[0] == "scenes" and len(seg) == 2:
            scenes = list(s.scenes)
            j = _index(seg[1])
            if j is None or j >= len(scenes):
                return (REFUSED, NO_SUCH_NODE, "Live has no " + path)
            if action != "launch":
                return (REFUSED, NO_SUCH_ACTION, "a scene takes launch")
            scenes[j].fire()
            return (DONE, 0, "done")
        t = self.track_of(seg)
        if t is False:
            return (REFUSED, NO_SUCH_NODE, "Live has no " + path)
        if t is not None and len(seg) == 2 and t[0] != "master":
            if action != "stop":
                return (REFUSED, NO_SUCH_ACTION, "a track takes stop")
            t[1].stop_all_clips()
            return (DONE, 0, "done")
        if t is not None and t[0] == "tracks" and len(seg) == 4 and seg[2] == "clips":
            slots = list(t[1].clip_slots)
            c = _index(seg[3])
            if c is None or c >= len(slots):
                return (REFUSED, NO_SUCH_NODE, "Live has no " + path)
            if action != "launch" or not slots[c].has_clip:
                return (REFUSED, NO_SUCH_ACTION, "only a slot with a clip takes launch")
            slots[c].fire()
            return (DONE, 0, "done")
        return (REFUSED, NO_SUCH_ACTION, path + " takes no action")


def _index(text):
    return int(text) if text.isdigit() else None


def _num(x):
    return str(int(x)) if float(x) == int(x) else repr(x)
