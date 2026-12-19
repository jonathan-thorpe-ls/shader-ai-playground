# What a request does. Reloaded by the request {"op": "reload"}, so that it can change while
# Live runs. Paths name Live objects from the song or the application, as dotted names with
# indices: "song.tracks.0.mixer_device.volume.value".
from __future__ import absolute_import
import time

import Live


def root(surface, name):
    if name == "song":
        return surface.song()
    if name == "app":
        return Live.Application.get_application()
    raise ValueError("unknown root %s" % name)


def resolve(surface, path):
    parts = path.split(".")
    obj = root(surface, parts[0])
    for p in parts[1:]:
        if p.isdigit():
            obj = list(obj)[int(p)]
        else:
            obj = getattr(obj, p)
    return obj


def plain(v, depth=0):
    if v is None or isinstance(v, (bool, int, float, str)):
        return v
    if hasattr(v, "name"):
        try:
            return {"name": str(v.name)}
        except Exception:
            pass
    if depth < 2 and not isinstance(v, (bytes, dict)):
        try:
            return [plain(x, depth + 1) for x in v]  # lists, tuples and Live's vectors
        except TypeError:
            pass
    return str(v)


def forget(surface, client):
    for subject, prop, fn in client.listeners:
        try:
            getattr(subject, "remove_%s_listener" % prop)(fn)
        except Exception:
            pass
    client.listeners = []


def find_place(app, names):
    """An item of the browser's Places, by its folder's name and the names below it."""
    for place in app.browser.user_folders:
        if str(place.name) == names[0]:
            item = place
            for n in names[1:]:
                item = next(x for x in item.children if str(x.name) == n)
            return item
    raise ValueError("no place %s" % names[0])


def handle(surface, client, req):
    op = req.get("op")
    if op == "ping":
        return {"counts": dict(surface.counts)}
    if op == "clock":
        # Python's perf_counter and CLOCK_UPTIME_RAW read together, where Live's Python has it:
        # the bench's offset to Live's clock without a round trip (Phase 2, M8).
        # CLOCK_UPTIME_RAW is 8 on macOS; Live's Python 3.7 does not name it.
        how = None
        a = time.perf_counter()
        try:
            raw = time.clock_gettime(8)
            how = "clock_gettime"
        except Exception:
            try:
                import ctypes

                lib = ctypes.CDLL(None)
                lib.mach_absolute_time.restype = ctypes.c_uint64

                class Timebase(ctypes.Structure):
                    _fields_ = [("numer", ctypes.c_uint32), ("denom", ctypes.c_uint32)]

                tb = Timebase()
                lib.mach_timebase_info(ctypes.byref(tb))
                raw = lib.mach_absolute_time() * tb.numer / tb.denom / 1e9
                how = "mach_absolute_time"
            except Exception as e:
                raw = None
                how = str(e)
        b = time.perf_counter()
        return {"perf": (a + b) / 2, "raw": raw, "spread": b - a, "how": how}
    if op == "get":
        return plain(resolve(surface, req["path"]))
    if op == "set":
        head, _, prop = req["path"].rpartition(".")
        setattr(resolve(surface, head), prop, req["value"])
        return None
    if op == "call":
        args = req.get("args", [])
        if req.get("tuples"):
            # Live's older calls (set_notes) take tuples, which JSON cannot give.
            def tup(v):
                return tuple(tup(x) for x in v) if isinstance(v, list) else v
            args = [tup(a) for a in args]
        return plain(resolve(surface, req["path"])(*args))
    if op == "many":
        # Several gets in one request: [path, ...].
        return [plain(resolve(surface, p)) for p in req["paths"]]
    if op == "observe":
        head, _, prop = req["path"].rpartition(".")
        subject = resolve(surface, head)
        path = req["path"]

        def changed():
            client.send({"event": path, "value": plain(getattr(subject, prop)), "t": time.perf_counter()})

        getattr(subject, "add_%s_listener" % prop)(changed)
        client.listeners.append((subject, prop, changed))
        return plain(getattr(subject, prop))
    if op == "walk":
        return walk(surface, client, req.get("observe", False), req.get("send", False), req.get("meters", False))
    if op == "instruments":
        # Operator on every track that has no instrument yet (spike S8, meters).
        app = Live.Application.get_application()
        song = surface.song()
        n = 0
        for track in song.tracks:
            if not any(d.type == 1 for d in track.devices):
                song.view.selected_track = track
                app.browser.load_item(find_browser(app.browser.instruments, ["Operator"]))
                n += 1
        return n
    if op == "meters":
        # A listener on every track's output meter, counted, with "send" sent (spike S8).
        song = surface.song()
        EVENTS[0] = 0
        tracks = [t for t in list(song.tracks) + list(song.return_tracks) + [song.master_track] if t.has_audio_output]
        for t in tracks:
            def changed(t=t):
                EVENTS[0] += 1
                if req.get("send"):
                    client.send({"event": "meter", "value": t.output_meter_level, "t": time.perf_counter()})
            t.add_output_meter_level_listener(changed)
            client.listeners.append((t, "output_meter_level", changed))
        return len(tracks)
    if op == "stats":
        app = Live.Application.get_application()
        return {"events": EVENTS[0], "listeners": len(client.listeners), "update": surface.counts["update"],
                "cpu": app.average_process_usage, "peak": app.peak_process_usage}
    if op == "dir":
        # The public names of classes of Live's Python interface (spike S9): {"classes": ["Clip.Clip", ...]}.
        out = {}
        for name in req["classes"]:
            obj = Live
            try:
                for part in name.split("."):
                    obj = getattr(obj, part)
                out[name] = sorted(n for n in dir(obj) if not n.startswith("_"))
            except AttributeError as e:
                out[name] = "missing: %s" % e
        return out
    if op == "route_out":
        # A track's output, by the name Live shows: {"track": i, "name": "Link Hub"}.
        track = list(surface.song().tracks)[req["track"]]
        names = [str(t.display_name) for t in track.available_output_routing_types]
        for t in track.available_output_routing_types:
            if str(t.display_name) == req["name"]:
                track.output_routing_type = t
                if "channel" in req:
                    # Its channel by the name Live shows, as "Ch. 16".
                    channels = [str(c.display_name) for c in track.available_output_routing_channels]
                    for c in track.available_output_routing_channels:
                        if str(c.display_name) == req["channel"]:
                            track.output_routing_channel = c
                            break
                    else:
                        raise ValueError("no channel %s among %s" % (req["channel"], channels))
                return [str(track.output_routing_type.display_name), str(track.output_routing_channel.display_name)]
        raise ValueError("no output %s among %s" % (req["name"], names))
    if op == "route_in":
        # A track's input, by the name Live shows, and its monitoring (0 In, 1 Auto, 2 Off):
        # {"track": i, "name": "Link Hub", "monitor": 0}.
        track = list(surface.song().tracks)[req["track"]]
        names = [str(t.display_name) for t in track.available_input_routing_types]
        for t in track.available_input_routing_types:
            if str(t.display_name) == req["name"]:
                track.input_routing_type = t
                if "monitor" in req:
                    track.current_monitoring_state = req["monitor"]
                return [str(track.input_routing_type.display_name), int(track.current_monitoring_state)]
        raise ValueError("no input %s among %s" % (req["name"], names))
    if op == "places":
        app = Live.Application.get_application()
        return [str(p.name) for p in app.browser.user_folders]
    if op == "list_place":
        app = Live.Application.get_application()
        item = find_place(app, req["names"])
        return [{"name": str(x.name), "loadable": bool(x.is_loadable), "folder": bool(x.is_folder)} for x in item.children]
    if op == "load":
        # Loads an item of Places onto a track: {"names": [place, folder..., file], "track": i or "master"}.
        app = Live.Application.get_application()
        item = find_place(app, req["names"])
        song = surface.song()
        song.view.selected_track = song.master_track if req["track"] == "master" else list(song.tracks)[req["track"]]
        app.browser.load_item(item)
        return str(item.name)
    raise ValueError("unknown op %s" % op)


# ---------------------------------------------------------------------------- spike S8
# The walk of the set, the same values as candidate A's (a.js): each track's name, mute, solo,
# volume, panning and sends; every parameter of its devices; each slot's has_clip, and each clip's
# name and color; each scene's name. With "observe", a listener on each; events are counted and,
# with "send", sent.
EVENTS = [0]


def walk(surface, client, observe, send, meters):
    song = surface.song()
    t0 = time.perf_counter()
    count = [0]
    EVENTS[0] = 0

    def visit(obj, prop):
        getattr(obj, prop)
        count[0] += 1
        if observe:
            def changed(obj=obj, prop=prop):
                EVENTS[0] += 1
                if send:
                    client.send({"event": prop, "value": plain(getattr(obj, prop)), "t": time.perf_counter()})
            getattr(obj, "add_%s_listener" % prop)(changed)
            client.listeners.append((obj, prop, changed))

    for track in song.tracks:
        for prop in ("name", "mute", "solo"):
            visit(track, prop)
        mixer = track.mixer_device
        visit(mixer.volume, "value")
        visit(mixer.panning, "value")
        for send_ in mixer.sends:
            visit(send_, "value")
        for device in track.devices:
            for parameter in device.parameters:
                visit(parameter, "value")
        for slot in track.clip_slots:
            visit(slot, "has_clip")
            if slot.has_clip:
                visit(slot.clip, "name")
                visit(slot.clip, "color")
        if meters and track.has_audio_output:
            visit(track, "output_meter_level")
    for scene in song.scenes:
        visit(scene, "name")
    return {"values": count[0], "listeners": len(client.listeners), "ms": (time.perf_counter() - t0) * 1000.0}


# ---------------------------------------------------------------------------- the test set
# The test set of Phase 2 (plan §5.2, D19 as changed on 2026-12-18): built on whatever set is
# open, usually Live's default set, at each run, instead of kept as a file.

def find_browser(root, names):
    item = root
    for n in names:
        item = next(x for x in item.children if str(x.name) == n)
    return item


def build_test_set(surface, tracks=8, scenes=8):
    song = surface.song()
    app = Live.Application.get_application()
    song.is_playing = False
    old = len(list(song.tracks))
    for i in range(tracks):
        song.create_midi_track(-1)
    for i in range(old):
        song.delete_track(0)
    while len(list(song.return_tracks)) < 2:
        song.create_return_track()
    while len(list(song.scenes)) < scenes:
        song.create_scene(-1)
    while len(list(song.scenes)) > scenes:
        song.delete_scene(len(list(song.scenes)) - 1)
    song.tempo = 120.0
    song.signature_numerator = 4
    song.signature_denominator = 4
    for i, track in enumerate(song.tracks):
        track.name = "T%d" % (i + 1)
        for j, slot in enumerate(track.clip_slots):
            if slot.has_clip:
                slot.delete_clip()
            slot.create_clip(4.0)
            clip = slot.clip
            clip.name = "C%d.%d" % (i + 1, j + 1)
            notes = tuple(
                Live.Clip.MidiNoteSpecification(pitch=48 + i, start_time=float(k), duration=0.25, velocity=100)
                for k in range(4)
            )
            clip.add_new_notes(notes)
    for j, scene in enumerate(song.scenes):
        scene.name = "S%d" % (j + 1)
    # A scene with a tempo and a signature of its own.
    special = list(song.scenes)[3]
    errors = []
    for prop, value in (("tempo", 100.0), ("time_signature_numerator", 3), ("time_signature_denominator", 4)):
        try:
            setattr(special, prop, value)
        except Exception as e:
            errors.append("scene %s: %s" % (prop, e))
    # Locators are left to the bench: set_or_delete_cue toggles, and the song's position
    # takes effect only after this call (link-bench testset).
    song.is_playing = False
    song.current_song_time = 0.0
    song.loop_start = 0.0
    song.loop_length = 16.0
    song.loop = False
    # An instrument on the first track.
    try:
        song.view.selected_track = list(song.tracks)[0]
        app.browser.load_item(find_browser(app.browser.instruments, ["Operator"]))
    except Exception as e:
        errors.append("instrument: %s" % e)
    return {
        "tracks": len(list(song.tracks)),
        "returns": len(list(song.return_tracks)),
        "scenes": len(list(song.scenes)),
        "errors": errors,
    }


_handle = handle


def handle(surface, client, req):  # noqa: F811 - extends the one above
    if req.get("op") == "build_test_set":
        return build_test_set(surface, req.get("tracks", 8), req.get("scenes", 8))
    return _handle(surface, client, req)
