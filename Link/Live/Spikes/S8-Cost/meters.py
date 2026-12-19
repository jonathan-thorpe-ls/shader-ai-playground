"""Spike S8, meters: the cost of observing every track's output meter while the set plays, from
the Remote Script (LinkSpike, 9880) and from the device (A, 9881). Operator is loaded on every
track first, so that each makes sound; scene 1 plays. A second LinkSpike connection samples Live's
CPU and its display ticks, as cost.py does.

    python3 meters.py [tracks]       (builds the test set of that many tracks by 8 scenes)
"""
import sys
import time

from cost import Conn

tracks = int(sys.argv[1]) if len(sys.argv) > 1 else 8
sp = Conn(9880)
sp.req(op="build_test_set", tracks=tracks, scenes=8)
t = time.perf_counter()
print("instruments loaded:", sp.req(op="instruments"), "in %.1f s" % (time.perf_counter() - t))
sp.req(op="load", names=["Live", "Spikes", "A-Device", "A"], track=tracks - 1)
time.sleep(4)
monitor = Conn(9880)


def sample(seconds):
    s0 = monitor.req(op="stats")
    cpu = []
    t0 = time.perf_counter()
    while time.perf_counter() - t0 < seconds:
        time.sleep(1.0)
        cpu.append(monitor.req(op="stats")["cpu"])
    s1 = monitor.req(op="stats")
    return (s1["update"] - s0["update"]) / (time.perf_counter() - t0), sum(cpu) / len(cpu), max(cpu)


sp.req(op="call", path="song.scenes.0.fire")
time.sleep(1.0)
ticks, cpu, peak = sample(5)
print("playing, nothing observed: display ticks %.1f a second; Live's CPU %.1f %% (max %.1f %%)" % (ticks, cpu, peak))
for form, port in (("script", 9880), ("device", 9881)):
    c = Conn(port)
    n = c.req(op="meters")
    e0 = c.req(op="stats")["events"]
    t0 = time.perf_counter()
    ticks, cpu, peak = sample(5)
    e1 = c.req(op="stats")["events"]
    print("%s, %d meters observed: %.0f changes told a second (%.1f a meter); display ticks %.1f a second; Live's CPU %.1f %% (max %.1f %%)"
          % (form, n, (e1 - e0) / (time.perf_counter() - t0), (e1 - e0) / (time.perf_counter() - t0) / n, ticks, cpu, peak))
    if form == "device":
        c.req(op="forget")
    c.close()
    time.sleep(0.5)
sp.req(op="call", path="song.stop_playing")
sp.req(op="call", path="song.stop_all_clips")
