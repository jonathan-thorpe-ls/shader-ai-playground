# A fake of the part of Live's Python API that the Link script uses, built from a session fixture
# of Link/Specs/Fixtures/session (LiveSession.md §8), as tests/fake_max.js of the device does for
# Max. Objects have attributes, listeners (add_X_listener, remove_X_listener, X_has_listener) and
# a few calls, which are recorded. Listeners are called when a value is changed through `change`.
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURES = os.path.join(HERE, "..", "..", "..", "Specs", "Fixtures", "session")


def read_session(name):
    with open(os.path.join(FIXTURES, name + ".session.json")) as f:
        return json.load(f)


def read_tree(name):
    with open(os.path.join(FIXTURES, name + ".tree.json")) as f:
        return json.load(f)["nodes"]


def rgb(c):
    return (c[0] << 16) | (c[1] << 8) | c[2]


class Live(object):
    """The objects' registry: counts listeners and records calls."""

    def __init__(self):
        self.calls = []
        self.next = 1000

    def listeners(self):
        return sum(len(l) for o in self.objects for l in o._listeners.values())


class Obj(object):
    def __init__(self, live, ptr=None, calls=(), **values):
        d = self.__dict__
        d["_live"] = live
        d["_values"] = dict(values)
        d["_listeners"] = {}
        d["_calls"] = set(calls)
        if ptr is None:
            ptr = live.next
            live.next += 1
        d["_live_ptr"] = ptr
        live.objects.append(self)

    def __getattr__(self, name):
        v = self.__dict__["_values"]
        if name in v:
            return v[name]
        if name.startswith("add_") and name.endswith("_listener"):
            prop = name[4:-9]
            self._check(prop)
            return lambda f: self._listeners.setdefault(prop, []).append(f)
        if name.startswith("remove_") and name.endswith("_listener"):
            prop = name[7:-9]
            return lambda f: self._listeners[prop].remove(f)
        if name.endswith("_has_listener"):
            prop = name[:-13]
            return lambda f: f in self._listeners.get(prop, [])
        if name in self._calls:
            return lambda *a: self._live.calls.append((self, name) + a)
        raise AttributeError(name)

    def _check(self, prop):
        # Live has no listener on a clip's length, a device's class or a parameter's range.
        if prop not in self._values or prop in ("length", "class_name", "min", "max", "is_quantized", "group_track", "is_foldable", "has_midi_input", "can_be_armed", "launch_quantization", "mixer_device", "clip", "is_midi_clip"):
            raise AttributeError("add_%s_listener" % prop)

    def __setattr__(self, name, value):
        # A set from the script (a command): Live tells the listeners.
        self.change(name, value)

    def change(self, prop, value):
        self._values[prop] = value
        for f in list(self._listeners.get(prop, [])):
            f()


class Note(object):
    def __init__(self, n):
        self.pitch, self.start_time, self.duration, self.velocity, self.mute = int(n[0]), float(n[1]), float(n[2]), float(n[3]), bool(n[4])


class Clip(Obj):
    """A clip; a MIDI clip has notes, which Live 11 gives through get_notes_extended."""

    def get_notes_extended(self, from_pitch, pitch_span, from_time, time_span):
        self._live.calls.append((self, "get_notes_extended"))
        return tuple(Note(n) for n in self._values["notes"] if from_pitch <= n[0] < from_pitch + pitch_span and from_time <= n[1] < from_time + time_span)


class Parameter(Obj):
    def __init__(self, live, name, value, low, high, quantized=False, display=None):
        Obj.__init__(self, live, name=name, value=value, min=low, max=high, is_quantized=quantized)
        self.__dict__["_shown"] = {value: display if display is not None else _num(value)}

    def str_for_value(self, v):
        return self._shown.get(v, _num(v))


def _num(v):
    """A number as Max's js shows it: 1 for 1.0, 0.25 for 0.25."""
    return str(int(v)) if float(v).is_integer() else repr(float(v))


class FakeLive(Live):
    def __init__(self, session):
        Live.__init__(self)
        self.objects = []
        self.song = self.build(session)

    def parameter(self, name, value, low, high, quantized=False, display=None):
        return Parameter(self, name, value, low, high, quantized, display)

    def mixer(self, t):
        sends = tuple(self.parameter("Send %d" % i, v, 0.0, 1.0) for i, v in enumerate(t.get("sends", [])))
        return Obj(self, volume=self.parameter("Volume", t["volume"], 0.0, 1.0), panning=self.parameter("Pan", t["pan"], -1.0, 1.0), sends=sends)

    def devices(self, items):
        return tuple(
            Obj(
                self,
                name=d["name"],
                class_name=d["class"],
                is_active=d["on"],
                parameters=tuple(self.parameter(p["name"], p["value"], p["min"], p["max"], p.get("quantized", False), p.get("display")) for p in d["parameters"]),
            )
            for d in items or []
        )

    def clip(self, c, midi=True):
        return Clip(self, name=c["name"], color=rgb(c["colour"]), length=c["length"], looping=c["looping"], loop_start=c["loop_start"], loop_end=c["loop_end"], launch_quantization=c.get("launch_quantization", 0), is_midi_clip=midi, notes=[tuple(n) for n in c.get("notes", [])])

    def slot(self, c, midi=True):
        return Obj(self, calls=("fire",), has_clip=c is not None, clip=self.clip(c, midi) if c else None)

    def track(self, t, group=None):
        return Obj(
            self,
            ptr=t.get("id"),
            calls=("stop_all_clips",),
            name=t["name"],
            color=rgb(t["colour"]),
            has_midi_input=t.get("type") == "midi",
            is_foldable=t.get("type") == "group",
            group_track=group,
            mute=t["mute"],
            solo=t["solo"],
            arm=bool(t.get("arm")),
            can_be_armed=t.get("arm") is not None,
            playing_slot_index=t.get("playing_slot", -1),
            fired_slot_index=t.get("fired_slot", -1),
            clip_slots=tuple(self.slot(c, t.get("type", "midi") == "midi") for c in t.get("clips", [])),
            devices=self.devices(t.get("devices")),
            mixer_device=self.mixer(t),
        )

    def build(self, s):
        song = s["song"]
        tracks = []
        for t in s["tracks"]:
            g = t.get("group", -1)
            tracks.append(self.track(t, tracks[g] if g is not None and g >= 0 else None))
        scenes = tuple(
            Obj(
                self,
                ptr=c["id"],
                calls=("fire",),
                name=c["name"],
                color=rgb(c["colour"]),
                is_triggered=c["triggered"],
                tempo=c["tempo"] if c["tempo"] is not None else -1.0,
                tempo_enabled=c["tempo"] is not None,
                time_signature_numerator=c["numerator"] or 4,
                time_signature_denominator=c["denominator"] or 4,
                time_signature_enabled=c["numerator"] is not None,
            )
            for c in s["scenes"]
        )
        returns = tuple(
            Obj(self, ptr=r["id"], calls=("stop_all_clips",), name=r["name"], color=rgb(r["colour"]), mute=r["mute"], solo=r["solo"], can_be_armed=False, devices=self.devices(r.get("devices")), mixer_device=self.mixer(r))
            for r in s["returns"]
        )
        master = Obj(self, name="Master", devices=self.devices(s["master"].get("devices")), mixer_device=self.mixer(dict(s["master"], sends=[])))
        cues = tuple(Obj(self, calls=("jump",), name=l["name"], time=l["beat"]) for l in song["locators"])
        return Obj(
            self,
            calls=("start_playing", "stop_playing", "continue_playing", "stop_all_clips"),
            tempo=song["tempo"],
            signature_numerator=song["numerator"],
            signature_denominator=song["denominator"],
            is_playing=song["playing"],
            clip_trigger_quantization=song["quantisation"],
            loop=song["loop"],
            loop_start=song["loop_start"],
            loop_length=song["loop_length"],
            root_note=song["root"],
            scale_name=song["scale"],
            scale_intervals=tuple(song["intervals"]),
            current_song_time=song.get("position", 0.0),
            tracks=tuple(tracks),
            scenes=scenes,
            return_tracks=returns,
            cue_points=cues,
            master_track=master,
        )

    def insert_track(self, index, name="New", ptr=None):
        """A MIDI track added in Live at index, with empty slots, one per scene."""
        song = self.song
        t = self.track(
            {"id": ptr, "name": name, "colour": [1, 2, 3], "type": "midi", "mute": False, "solo": False, "arm": False, "volume": 0.85, "pan": 0.0, "sends": [0.0] * len(song.return_tracks), "clips": [None] * len(song.scenes), "devices": []}
        )
        tracks = list(song.tracks)
        tracks.insert(index, t)
        song.change("tracks", tuple(tracks))
        return t

    def delete_track(self, index):
        tracks = list(self.song.tracks)
        gone = tracks.pop(index)
        # Live drops a deleted object's listeners.
        gone._listeners.clear()
        self.song.change("tracks", tuple(tracks))


def large(tracks, scenes, parameters=8):
    """A set of `tracks` MIDI tracks of `scenes` clips each, with one device of `parameters`
    parameters a track, as the bench's test sets are."""
    s = {
        "song": {"name": "Large", "position": 0.0, "tempo": 120.0, "numerator": 4, "denominator": 4, "playing": False, "quantisation": 4, "loop": False, "loop_start": 0.0, "loop_length": 16.0, "root": 0, "scale": "Major", "intervals": [0, 2, 4, 5, 7, 9, 11], "locators": [{"name": "A", "beat": 0.0}]},
        "tracks": [
            {
                "id": 100 + i, "name": "T%d" % i, "colour": [255, 0, 0], "type": "midi", "group": -1, "mute": False, "solo": False, "arm": False, "volume": 0.85, "pan": 0.0, "sends": [0.0, 0.0],
                "playing_slot": -1, "fired_slot": -1,
                "clips": [{"name": "C%d" % j, "colour": [0, 255, 0], "length": 4.0, "looping": True, "loop_start": 0.0, "loop_end": 4.0} for j in range(scenes)],
                "devices": [{"name": "Dev", "class": "Dev", "on": True, "parameters": [{"name": "P%d" % p, "value": 0.5, "min": 0.0, "max": 1.0} for p in range(parameters)]}],
            }
            for i in range(tracks)
        ],
        "scenes": [{"id": 10000 + j, "name": "S%d" % j, "colour": [1, 1, 1], "triggered": False, "tempo": None, "numerator": None, "denominator": None} for j in range(scenes)],
        "returns": [{"id": 20000 + r, "name": "R%d" % r, "colour": [1, 1, 1], "mute": False, "solo": False, "volume": 0.85, "pan": 0.0, "sends": [0.0, 0.0], "devices": []} for r in range(2)],
        "master": {"volume": 0.85, "pan": 0.0, "devices": []},
        "source": {},
    }
    return FakeLive(s)
