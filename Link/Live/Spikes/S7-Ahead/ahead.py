"""Spike S7 of Link Phase 2, part 2: how long before it happens does Live tell a change? While the
test set plays, scene 4 (its own tempo, 100, and signature 3/4) is fired, then scene 1 (no tempo
of its own), then a jump to the third locator. LinkSpike's listeners (9880) tell each change with
Live's time.perf_counter, which is not mach_absolute_time (the clock of candidate B, 9884): the
offset is taken from the shortest of 40 requests, whose answers carry Live's clock at start and
done. B's pairs give the beat at any time. Each event is placed on the beat, and set beside the beat at which the
change is heard in B's transport.

    python3 -I ahead.py
"""
import json
import socket
import struct
import threading
import time

pairs = []          # (stamp, beats, tempo, state)
stop = threading.Event()


def b_listener():
    u = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    u.bind(("127.0.0.1", 9884))
    u.settimeout(0.2)
    last = 0.0
    while not stop.is_set():
        try:
            d = u.recv(128)
        except socket.timeout:
            continue
        t, ticks, tempo, state = struct.unpack_from("<dddi", d)
        if t - last > 0.0002:  # the first read of each audio buffer
            pairs.append((t, ticks / 480.0, tempo, state))
        last = t


s = socket.create_connection(("127.0.0.1", 9880), timeout=10)
f = s.makefile("rb")
events = []
answers = {}
cv = threading.Condition()


def reader():
    for line in f:
        m = json.loads(line)
        if "event" in m:
            events.append((m["t"], m["event"], m["value"]))
        else:
            with cv:
                answers[m["id"]] = m
                cv.notify_all()


n = [0]


def req(full=False, **r):
    n[0] += 1
    i = r["id"] = n[0]
    s.sendall((json.dumps(r) + "\n").encode())
    with cv:
        cv.wait_for(lambda: i in answers, timeout=10)
    m = answers.pop(i)
    if "error" in m:
        raise RuntimeError(m["error"])
    return m if full else m.get("result")


def offset():
    """mach seconds minus Live's perf_counter, from the shortest round trip; and that trip."""
    best = None
    for _ in range(40):
        a = time.perf_counter()
        m = req(full=True, op="ping")
        b = time.perf_counter()
        if best is None or b - a < best[0]:
            best = (b - a, (a + b) / 2 - (m["start"] + m["done"]) / 2)
        time.sleep(0.013)
    return best


threading.Thread(target=b_listener, daemon=True).start()
threading.Thread(target=reader, daemon=True).start()
trip, off = offset()
print("Live's clock + %.4f s = mach clock (shortest round trip %.2f ms)" % (off, trip * 1000))
req(op="call", path="song.stop_playing")
req(op="call", path="song.stop_all_clips")
req(op="set", path="song.scenes.3.time_signature_numerator", value=3)
req(op="set", path="song.scenes.3.time_signature_denominator", value=4)
req(op="set", path="song.tempo", value=120.0)
req(op="set", path="song.signature_numerator", value=4)
req(op="set", path="song.current_song_time", value=0.0)
for p in ["song.tempo", "song.signature_numerator", "song.scenes.3.is_triggered", "song.scenes.0.is_triggered",
          "song.tracks.0.fired_slot_index", "song.tracks.0.playing_slot_index", "song.is_playing"]:
    req(op="observe", path=p)
time.sleep(0.5)
marks = []


def mark(what, **r):
    marks.append((time.perf_counter(), what))
    req(**r)


mark("fire scene 1", op="call", path="song.scenes.0.fire")
time.sleep(2.5)
mark("fire scene 4 (100, 3/4)", op="call", path="song.scenes.3.fire")
time.sleep(4.0)
mark("fire scene 1", op="call", path="song.scenes.0.fire")
time.sleep(3.0)
mark("jump to locator 3", op="call", path="song.cue_points.2.jump")
time.sleep(3.0)
req(op="call", path="song.stop_playing")
req(op="call", path="song.stop_all_clips")
time.sleep(0.3)
stop.set()


def beat_at(t):
    best = None
    for p in pairs:
        if p[0] <= t:
            best = p
        else:
            break
    if best is None or best[3] != 1:
        return float("nan")
    return best[1] + (t - best[0]) * best[2] / 60.0


print("%d pairs from B" % len(pairs))
for t, what in marks:
    print("%10.4f  beat %7.3f  COMMAND %s" % (t, beat_at(t), what))
for t, path, value in sorted(events):
    print("%10.4f  beat %7.3f  told    %s = %s" % (t + off, beat_at(t + off), path, value))
# What B hears: tempo changes and jumps in the beat.
prev = None
for p in pairs:
    if prev and p[3] == 1 and prev[3] == 1:
        expect = prev[1] + (p[0] - prev[0]) * prev[2] / 60.0
        if abs(p[2] - prev[2]) > 0.01:
            print("%10.4f  beat %7.3f  HEARD   tempo %.2f -> %.2f" % (p[0], p[1], prev[2], p[2]))
        if abs(p[1] - expect) > 0.05:
            print("%10.4f  beat %7.3f  HEARD   jump from beat %.3f" % (p[0], p[1], expect))
    if prev and p[3] != prev[3]:
        print("%10.4f  beat %7.3f  HEARD   state %d -> %d" % (p[0], p[1], prev[3], p[3]))
    prev = p
