# The Link script's session on a fake Live built from each session fixture (Docs/Link/Phase2-
# AbletonLive.md §5.11). Run from Link/Live/Script: `python3 -m unittest discover -s tests`.
import os
import sys
import time
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))

from SonosthesiaLink import osc, session  # noqa: E402
from fake_live import FakeLive, large, read_session, read_tree  # noqa: E402

FIXTURES = ["empty", "small", "group"]
# macOS's largest datagram on the loopback (net.inet.udp.maxdgram).
LARGEST = 9216


class Clock(object):
    def __init__(self):
        self.t = 100.0

    def __call__(self):
        return self.t


class Run(object):
    """A session on a fake Live, its messages decoded as the bridge would read them."""

    def __init__(self, live, name="Live"):
        self.live = live
        self.clock = Clock()
        self.out = []
        self.sizes = []
        self.s = session.Session(live.song, "11.3.22", self.send, name=name, clock=self.clock)

    def send(self, address, args):
        data = osc.encode(address, args)
        self.sizes.append(len(data))
        self.out.append(osc.decode(data))

    def sent(self):
        out, self.out = self.out, []
        return out

    def start(self, interest=("**",)):
        self.s.tick()
        hello = self.sent()
        assert hello == [("/link/hello", [1, "0.1.0", "11.3.22", 47403, "script"])], hello
        self.s.receive("/link/welcome", [1, "Test Hub"])
        self.s.receive("/link/interest", list(interest))
        return self


def started(name, interest=("**",)):
    s = read_session(name)
    return Run(FakeLive(s), name=s["song"]["name"]).start(interest)


def unguard(v):
    assert isinstance(v, str) and v.startswith(":"), "a text after its guard: %r" % (v,)
    return v[1:]


def snapshot_of(messages):
    slices = [m for m in messages if m[0] == "/link/snapshot"]
    assert slices, "no snapshot"
    g = slices[0][1][0]
    records = []
    for i, (_, a) in enumerate(slices):
        assert a[0] == g and a[1] == i and a[2] == (1 if i == len(slices) - 1 else 0), a[:3]
        assert (len(a) - 3) % 3 == 0
        records += [tuple(a[k:k + 3]) for k in range(3, len(a), 3)]
    return g, records, len(slices)


def tree_of(records, nodes=None):
    """Records into a tree as the bridge makes it: ancestors declared when first named, in order."""
    nodes = {} if nodes is None else nodes

    def node(p):
        if p not in nodes:
            i = p.rfind("/")
            if i > 0:
                node(p[:i])
            nodes[p] = {"type": "nothing", "value": None, "actions": []}
        return nodes[p]

    for p, tag, v in records:
        if tag == "x":
            for k in [k for k in nodes if k == p or k.startswith(p + "/")]:
                del nodes[k]
            continue
        n = node(p)
        if tag == "a":
            n["actions"] = [] if v == 0 else [x for x in str(v).split(",") if x]
        elif tag == "n":
            n.update(type="nothing", value=None)
        elif tag == "b":
            n.update(type="bool", value=bool(v))
        elif tag == "i":
            n.update(type="int", value=v)
        elif tag == "f":
            n.update(type="float", value=v)
        elif tag == "s":
            n.update(type="text", value=unguard(v))
        elif tag == "c":
            n.update(type="colour", value=[(v >> 16) & 255, (v >> 8) & 255, v & 255, 255])
        elif tag == "v":
            n.update(type="floats", value=[float(x) for x in unguard(v).split()])
        else:
            raise AssertionError("tag " + tag)
    return nodes


def as_script(fixture):
    """The fixture's tree as the script publishes it: its source is the script's (§3.8)."""
    mine = {
        "source/form": ["text", "script"],
        "source/version": ["text", session.VERSION],
        "source/part": ["text", "all"],
        "source/buffer": ["nothing", None],
        "source/output_offset": ["nothing", None],
    }
    return [[n[0]] + mine[n[0]] if n[0] in mine else n for n in fixture]


def differences(nodes, fixture):
    out = []
    got = list(nodes.items())
    if len(got) != len(fixture):
        out.append("%d nodes, the fixture %d" % (len(got), len(fixture)))
    for (p, n), f in zip(got, fixture):
        fp, ft, fv = f[0], f[1], f[2]
        fa = f[3] if len(f) > 3 else []
        if p != fp:
            out.append("%s where the fixture has %s" % (p, fp))
            break
        close = lambda a, b: abs(a - b) < 1e-6  # noqa: E731
        if ft == "float":
            same = n["type"] == ft and close(n["value"], fv)
        elif ft == "floats":
            same = n["type"] == ft and len(n["value"]) == len(fv) and all(close(a, b) for a, b in zip(n["value"], fv))
        else:
            same = n["type"] == ft and n["value"] == fv
        if not same:
            out.append("%s: %s %r, the fixture %s %r" % (p, n["type"], n["value"], ft, fv))
        if n["actions"] != fa:
            out.append("%s: actions %s, the fixture %s" % (p, n["actions"], fa))
    return out


def changes_of(messages):
    """The steps of changes, slices joined, in order, texts unguarded."""
    steps = []
    cur = None
    for m in messages:
        if m[0] != "/link/changes":
            continue
        g, step, k, last = m[1][:4]
        if k == 0:
            assert cur is None, "a step begins while another is open"
            cur = {"step": step, "records": []}
        assert cur and cur["step"] == step
        a = m[1][4:]
        for i in range(0, len(a), 3):
            v = a[i + 2]
            cur["records"].append((a[i], a[i + 1], unguard(v) if a[i + 1] in ("s", "v") else v))
        if last:
            if steps:
                assert step == steps[-1]["step"] + 1, "steps in order"
            steps.append(cur)
            cur = None
    assert cur is None, "a step left open"
    return [s["records"] for s in steps]


def raw_records(messages):
    out = []
    for m in messages:
        if m[0] == "/link/changes":
            a = m[1][4:]
            out += [tuple(a[i:i + 3]) for i in range(0, len(a), 3)]
    return out


def result(run, *command):
    run.s.receive("/link/command", list(command))
    sent = run.sent()
    # What else was sent stays to be read.
    run.out = [m for m in sent if m[0] != "/link/result"] + run.out
    r = [m for m in sent if m[0] == "/link/result"]
    assert len(r) == 1, r
    a = r[0][1]
    return a[:3] + [unguard(a[3])]


class Fixtures(unittest.TestCase):
    def test_each_snapshot_is_the_fixtures_tree(self):
        for name in FIXTURES:
            with self.subTest(name=name):
                run = started(name)
                g, records, _ = snapshot_of(run.sent())
                self.assertEqual(g, 1)
                diff = differences(tree_of(records), as_script(read_tree(name)))
                self.assertEqual(diff, [], "\n".join(diff))


LINE = "45 0 1 100 0 48 1 0.5 90 0 52 2 1 100 1"


class Changes(unittest.TestCase):
    def test_a_value_changed_in_live_is_one_step_of_changes(self):
        run = started("small")
        g, _, _ = snapshot_of(run.sent())
        song = run.live.song
        song.tracks[0].change("mute", True)
        song.tracks[0].devices[0].parameters[1].change("value", 0.25)
        song.change("tempo", 98.5)
        sent = run.sent()
        self.assertTrue(all(m[1][0] == g for m in sent if m[0] == "/link/changes"))
        self.assertEqual(
            changes_of(sent),
            [
                [("tracks/0/mute", "b", 1)],
                [("tracks/0/devices/0/parameters/1/value", "f", 0.25), ("tracks/0/devices/0/parameters/1/display", "s", "0.25")],
                [("song/tempo", "f", 98.5)],
            ],
        )

    def test_a_launch_is_triggered_with_its_start_beat_then_playing(self):
        run = started("small")
        run.sent()
        song = run.live.song
        song.change("current_song_time", 5.5)
        self.assertEqual(result(run, 3, "tracks/0/clips/0", "call", "launch"), [3, 0, 0, "done"])
        self.assertEqual([c[1] for c in run.live.calls], ["fire"])
        t = song.tracks[0]
        t.change("fired_slot_index", 0)
        t.change("playing_slot_index", 0)
        t.change("fired_slot_index", -1)
        self.assertEqual(
            changes_of(run.sent()),
            [
                # 1 Bar in 4/4 after beat 5.5.
                # The notes from the launch on, sorted, five numbers each (LiveSession §3.3).
                [("tracks/0/fired_slot", "i", 0), ("tracks/0/clips/0/triggered", "b", 1), ("tracks/0/clips/0/start_beat", "f", 8.0), ("tracks/0/clips/0/notes", "v", LINE)],
                [("tracks/0/playing_slot", "i", 0), ("tracks/0/clips/0/playing", "b", 1)],
                [("tracks/0/fired_slot", "i", -1), ("tracks/0/clips/0/triggered", "b", 0), ("tracks/0/clips/0/start_beat", "n", 0)],
            ],
        )
        # Notes edited while it plays; then stopped: nothing.
        clip = t.clip_slots[0].clip
        clip.change("notes", [(45, 0.0, 1.0, 100, False)])
        t.change("playing_slot_index", -2)
        self.assertEqual(
            changes_of(run.sent()),
            [
                [("tracks/0/clips/0/notes", "v", "45 0 1 100 0")],
                [("tracks/0/playing_slot", "i", -1), ("tracks/0/clips/0/playing", "b", 0), ("tracks/0/clips/0/notes", "n", 0)],
            ],
        )

    def test_a_clips_loop_tells_its_length_too(self):
        run = started("small")
        run.sent()
        clip = run.live.song.tracks[0].clip_slots[0].clip
        clip.__dict__["_values"]["length"] = 8.0
        clip.change("loop_end", 8.0)
        self.assertEqual(changes_of(run.sent()), [[("tracks/0/clips/0/loop_end", "f", 8.0), ("tracks/0/clips/0/length", "f", 8.0)]])

    def test_a_clip_added_and_removed(self):
        run = started("small")
        run.sent()
        live = run.live
        slot = live.song.tracks[1].clip_slots[0]
        before = live.listeners()
        slot.__dict__["_values"]["clip"] = live.clip({"name": "New", "colour": [1, 2, 3], "length": 2.0, "looping": False, "loop_start": 0.0, "loop_end": 2.0})
        slot.change("has_clip", True)
        steps = changes_of(run.sent())
        self.assertEqual(steps[0][:3], [("tracks/1/clips/0", "a", "launch"), ("tracks/1/clips/0/has_clip", "b", 1), ("tracks/1/clips/0/name", "s", "New")])
        self.assertGreater(live.listeners(), before)
        slot.__dict__["_values"]["clip"] = None
        slot.change("has_clip", False)
        steps = changes_of(run.sent())
        self.assertEqual(steps[0][:2], [("tracks/1/clips/0", "a", 0), ("tracks/1/clips/0/has_clip", "b", 0)])
        self.assertIn(("tracks/1/clips/0/name", "x", 0), steps[0])
        self.assertEqual(live.listeners(), before, "the clip's listeners are removed with it")

    def test_a_tracks_devices_changed_are_one_step(self):
        run = started("small")
        run.sent()
        t = run.live.song.tracks[1]
        t.change("devices", run.live.devices([{"name": "Echo", "class": "Echo", "on": True, "parameters": []}]))
        steps = changes_of(run.sent())
        self.assertEqual(len(steps), 1)
        self.assertEqual(steps[0][:3], [("tracks/1/devices", "x", 0), ("tracks/1/devices", "n", 0), ("tracks/1/devices/0", "n", 0)])


class Structure(unittest.TestCase):
    def check_whole(self, run, nodes):
        """The tree a client holds after the steps equals a fresh snapshot of the same Live."""
        fresh = Run(run.live, name=run.s.name).start()
        _, records, _ = snapshot_of(fresh.sent())
        want = tree_of(records)
        # Fresh's own listeners leave with it.
        fresh.s.release("")
        # A step declares the tracks again after the rest: the order of siblings is the
        # indexes', not the order of declaration.
        self.assertEqual(sorted(nodes), sorted(want))
        for p in want:
            self.assertEqual(nodes[p], want[p], p)

    def test_a_track_inserted_at_the_start_then_deleted(self):
        run = started("small")
        _, records, _ = snapshot_of(run.sent())
        nodes = tree_of(records)
        listeners = run.live.listeners()
        self.assertEqual(listeners, len(run.s.listeners))
        run.live.insert_track(0, "First")
        steps = run.sent()
        self.assertEqual(len(changes_of(steps)), 1, "one step")
        recs = raw_records(steps)
        self.assertEqual(recs[:2], [("tracks/0", "x", 0), ("tracks/1", "x", 0)])
        tree_of(recs, nodes)
        self.assertEqual(nodes["tracks/0/name"]["value"], "First")
        self.assertEqual(nodes["tracks/1/name"]["value"], "Bass")
        self.assertIn("tracks/2", nodes)
        self.check_whole(run, nodes)
        # A value of a moved track is told at its new path.
        run.live.song.tracks[1].change("mute", True)
        self.assertEqual(changes_of(run.sent()), [[("tracks/1/mute", "b", 1)]])
        run.live.delete_track(0)
        recs = raw_records(run.sent())
        tree_of(recs, nodes)
        self.assertNotIn("tracks/2", nodes)
        self.check_whole(run, nodes)
        self.assertEqual(run.live.listeners(), listeners, "no listener left behind")

    def test_a_track_added_at_the_end_costs_only_itself(self):
        run = started("small")
        run.sent()
        run.live.insert_track(2, "Last")
        recs = raw_records(run.sent())
        self.assertEqual(recs[0], ("tracks/2", "a", "stop"))
        self.assertTrue(all(r[0].startswith("tracks/2") for r in recs))

    def test_scenes_changed_are_a_new_snapshot(self):
        run = started("small")
        run.sent()
        song = run.live.song
        song.change("scenes", song.scenes[:1])
        g, _, _ = snapshot_of(run.sent())
        self.assertEqual(g, 2)

    def test_a_second_walk_leaves_as_many_listeners(self):
        run = started("small")
        run.sent()
        n = run.live.listeners()
        run.s.receive("/link/again", [])
        snapshot_of(run.sent())
        self.assertEqual(run.live.listeners(), n)


class Interest(unittest.TestCase):
    def test_only_what_clients_ask_beyond_the_song(self):
        run = started("small", ["tracks/0/mute"])
        _, records, _ = snapshot_of(run.sent())
        paths = [r[0] for r in records]
        self.assertIn("tracks/0/mute", paths)
        self.assertNotIn("tracks/1/mute", paths)
        self.assertNotIn("scenes/0/name", paths)
        self.assertIn("song/tempo", paths)
        self.assertIn("source/form", paths)
        # Only what is published is observed.
        run.live.song.tracks[1].change("mute", False)
        self.assertEqual(run.sent(), [])


class Commands(unittest.TestCase):
    def test_sets_calls_and_refusals(self):
        run = started("small")
        run.sent()
        song = run.live.song
        self.assertEqual(result(run, 1, "song/tempo", "set", "f", 100.0), [1, 0, 0, "done"])
        self.assertEqual(song.tempo, 100.0)
        self.assertEqual(result(run, 2, "tracks/1/mute", "set", "b", 0), [2, 0, 0, "done"])
        self.assertIs(song.tracks[1].mute, False)
        self.assertEqual(result(run, 3, "tracks/0/devices/0/parameters/1/value", "set", "f", 0.75), [3, 0, 0, "done"])
        self.assertEqual(result(run, 4, "song/tempo", "set", "f", 5.0)[:3], [4, 1, 6])
        self.assertEqual(result(run, 5, "song/root", "set", "i", 2)[:3], [5, 1, 7])
        self.assertEqual(result(run, 6, "tracks/9/mute", "set", "b", 1)[:3], [6, 1, 3])
        self.assertEqual(result(run, 7, "scenes/0", "call", "jump")[:3], [7, 1, 5])
        self.assertEqual(result(run, 8, "tracks/1/clips/0", "call", "launch")[:3], [8, 1, 5])
        self.assertEqual(result(run, 9, "song/locators/0", "call", "jump"), [9, 0, 0, "done"])
        self.assertEqual(result(run, 10, "song", "call", "start"), [10, 0, 0, "done"])
        self.assertEqual(song.current_song_time, 0)
        self.assertEqual([c[1] for c in run.live.calls], ["jump", "start_playing"])
        # Each set was told as a change, from Live's listener.
        told = [r for step in changes_of(run.sent()) for r in step]
        self.assertIn(("song/tempo", "f", 100.0), told)
        self.assertIn(("tracks/0/devices/0/parameters/1/value", "f", 0.75), told)


class Liveness(unittest.TestCase):
    def test_hello_until_welcomed_and_again_when_the_hub_is_silent(self):
        run = Run(FakeLive(read_session("small")))
        run.s.tick()
        self.assertEqual(len(run.sent()), 1)
        run.clock.t += 0.5
        run.s.tick()
        self.assertEqual(run.sent(), [], "a hello a second")
        run.clock.t += 0.6
        run.s.tick()
        self.assertEqual([m[0] for m in run.sent()], ["/link/hello"])
        run.s.receive("/link/welcome", [1, "Hub"])
        run.clock.t += 0.6
        run.s.tick()
        g, _, _ = snapshot_of(run.sent())
        self.assertEqual(g, 1, "the walk starts half a second after the welcome without interest")
        run.s.receive("/link/ping", [7])
        self.assertEqual(run.sent(), [("/link/pong", [7])])
        for _ in range(25):
            run.clock.t += 0.1
            run.s.tick()
        self.assertEqual([m[0] for m in run.sent()], ["/link/hello"])
        self.assertFalse(run.s.welcomed)
        self.assertEqual(run.live.listeners(), 0)


class Large(unittest.TestCase):
    def until_walked(self, run):
        """Ticks until the walk in progress ends; the longest stretch in Live, in seconds."""
        longest = 0.0
        ticks = 0
        while run.s.walk is not None:
            run.clock.t += 0.1
            t0 = time.perf_counter()
            run.s.tick()
            longest = max(longest, time.perf_counter() - t0)
            ticks += 1
            self.assertLess(ticks, 1000)
        return longest, ticks

    def test_a_long_clips_notes_are_cut_to_256_and_every_slice_fits_a_datagram(self):
        live = large(4, 4)
        # Every track plays its first clip, of 1,000 notes, and the next is triggered.
        for t in live.song.tracks:
            for c in t.clip_slots[:2]:
                c.clip.__dict__["_values"]["notes"] = [(36 + k % 48, k * 0.125, 0.125, 100, False) for k in range(1000)]
            t.__dict__["_values"]["playing_slot_index"] = 0
            t.__dict__["_values"]["fired_slot_index"] = 1
        run = Run(live)
        run.start()
        self.until_walked(run)
        g, records, slices = snapshot_of(run.sent())
        nodes = tree_of(records)
        notes = nodes["tracks/0/clips/0/notes"]
        self.assertEqual(len(notes["value"]), 5 * session.MAX_NOTES)
        self.assertLessEqual(max(run.sizes), 8000, "each slice under the bridge's 8,000 bytes")
        print("\n4 x 4 of 1,000-note clips: notes of %d bytes, largest slice %d bytes, %d slices" % (len(" ".join("%g" % x for x in notes["value"])), max(run.sizes), slices))

    def test_a_64_by_32_set_a_budget_at_a_time_in_slices_under_the_largest_datagram(self):
        live = large(64, 32)
        run = Run(live)
        t0 = time.perf_counter()
        run.start()
        first = time.perf_counter() - t0
        longest, ticks = self.until_walked(run)
        g, records, slices = snapshot_of(run.sent())
        self.assertGreater(ticks, 0, "the walk took more than one stretch")
        self.assertLess(max(first, longest), 0.080, "each stretch near the budget")
        self.assertGreater(slices, 50)
        self.assertLessEqual(max(run.sizes), LARGEST)
        nodes = tree_of(records)
        self.assertGreater(len(nodes), 25000)
        print("\n64 x 32 on the fake: %d nodes, %d slices, largest %d bytes, %d ticks, longest stretch %.0f ms, %d listeners" % (len(nodes), slices, max(run.sizes), ticks + 1, max(first, longest) * 1000, live.listeners()))
        # A track at the start: one step, in slices, every later track again; the tree is whole.
        live.insert_track(0, "First")
        self.until_walked(run)
        sent = run.sent()
        self.assertEqual(len(changes_of(sent)), 1)
        self.assertLessEqual(max(run.sizes), LARGEST)
        tree_of(raw_records(sent), nodes)
        self.assertEqual(nodes["tracks/0/name"]["value"], "First")
        self.assertEqual(nodes["tracks/64/name"]["value"], "T63")

    def test_changes_during_a_long_walk_come_after_its_snapshot_and_a_track_added_walks_again(self):
        live = large(64, 32)
        run = Run(live).start()
        self.assertIsNotNone(run.s.walk)
        # Tracks walked already are observed: their change is a step of this generation, which
        # the bridge holds until the snapshot is whole.
        live.song.tracks[0].change("mute", True)
        live.song.change("tempo", 99.0)
        steps = changes_of([m for m in run.out if m[0] == "/link/changes"])
        self.assertEqual(steps, [[("tracks/0/mute", "b", 1)], [("song/tempo", "f", 99.0)]])
        self.assertTrue(all(m[1][0] == 1 for m in run.out if m[0] == "/link/changes"))
        # A track added while the walk goes on: the whole tree again, as a new generation.
        live.insert_track(0, "First")
        self.until_walked(run)
        snaps = [m for m in run.sent() if m[0] == "/link/snapshot"]
        self.assertEqual(snaps[-1][1][0], 2)
        g2 = [m for m in snaps if m[1][0] == 2]
        _, records, _ = snapshot_of(g2)
        self.assertEqual(tree_of(records)["tracks/0/name"]["value"], "First")
        self.assertEqual(live.listeners(), len(run.s.listeners))


if __name__ == "__main__":
    unittest.main()
