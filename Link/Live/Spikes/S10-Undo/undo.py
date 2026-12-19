"""Spike S10 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.5): does a command add a step to
Live's undo history? Asked of a Remote Script (LinkSpike, TCP 9880) and of a device (candidate A,
TCP 9881), which speak the same JSON lines, on the test set.

For each action: rename track 8 (an undoable sentinel), do the action, undo once. If the action
is reverted and the name is not, the action made a step; if the name is reverted, it made none.

    python3 -I undo.py [9880|9881] [steps]

With "steps", the action is wrapped in song.begin_undo_step and song.end_undo_step.
"""
import json
import socket
import sys
import time

port = int(sys.argv[1]) if len(sys.argv) > 1 else 9880
steps = "steps" in sys.argv[2:]
s = socket.create_connection(("127.0.0.1", port), timeout=10)
f = s.makefile("rb")
n = 0


def req(**r):
    global n
    n += 1
    r["id"] = n
    s.sendall((json.dumps(r) + "\n").encode())
    while True:
        m = json.loads(f.readline())
        if m.get("id") == n:
            if "error" in m:
                raise RuntimeError(m["error"])
            return m.get("result")


def get(p):
    return req(op="get", path=p)


def put(p, v):
    return req(op="set", path=p, value=v)


def call(p, *a):
    return req(op="call", path=p, args=list(a))


def settle():
    time.sleep(0.3)


SENT = "song.tracks.7.name"
ACTIONS = [
    ("mute", "song.tracks.0.mute", lambda: put("song.tracks.0.mute", 1 - int(get("song.tracks.0.mute")))),
    ("volume", "song.tracks.0.mixer_device.volume.value", lambda: put("song.tracks.0.mixer_device.volume.value", 0.5 if get("song.tracks.0.mixer_device.volume.value") != 0.5 else 0.6)),
    ("instrument parameter", "song.tracks.0.devices.0.parameters.4.value", lambda: put("song.tracks.0.devices.0.parameters.4.value", 0.2 if get("song.tracks.0.devices.0.parameters.4.value") != 0.2 else 0.0)),
    ("tempo", "song.tempo", lambda: put("song.tempo", 133.0 if get("song.tempo") != 133.0 else 120.0)),
    ("song time (a jump)", "song.current_song_time", lambda: put("song.current_song_time", 8.0 if get("song.current_song_time") != 8.0 else 4.0)),
    ("clip launch", "song.tracks.1.playing_slot_index", lambda: call("song.tracks.1.clip_slots.0.fire")),
    ("scene launch", "song.tracks.2.playing_slot_index", lambda: call("song.scenes.1.fire")),
    ("stop all clips", "song.tracks.2.playing_slot_index", lambda: call("song.stop_all_clips")),
    ("transport play", "song.is_playing", lambda: call("song.start_playing")),
    ("transport stop", "song.is_playing", lambda: call("song.stop_playing")),
]

print("via port", port, "with begin and end_undo_step" if steps else "")
for i, (name, watch, act) in enumerate(ACTIONS):
    tag = "U%d-%d" % (port, i)
    before_name = get(SENT)
    put(SENT, tag)
    settle()
    before = get(watch)
    if steps:
        call("song.begin_undo_step")
    act()
    if steps:
        call("song.end_undo_step")
    settle()
    after = get(watch)
    call("song.undo")
    settle()
    undone = get(watch)
    name_now = get(SENT)
    if after == before:
        verdict = "the action changed nothing seen (%r)" % (after,)
    elif undone == before and name_now == tag:
        verdict = "a step of its own"
    elif name_now != tag and undone == after:
        verdict = "no step (the undo took the rename back)"
    elif name_now != tag and undone == before:
        verdict = "joined to the step before (both undone at once)"
    else:
        verdict = "unclear: name %r, value %r -> %r -> %r" % (name_now, before, after, undone)
    print("%-22s %r -> %r, after undo %r: %s" % (name, before, after, undone, verdict))
    put(SENT, "T8")
call("song.stop_playing")
call("song.stop_all_clips")
