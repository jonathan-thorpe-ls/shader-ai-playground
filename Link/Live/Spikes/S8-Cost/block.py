"""Spike S8: does a device's walk block Live's main thread? LinkSpike's display ticks (its
update_display, on Live's main thread, 10 a second) are counted while device A walks and observes
the open set. Run after cost.py, on the set it left.

    python3 -I block.py
"""
import threading
import time

from cost import Conn

mon = Conn(9880)
dev = Conn(9881)
samples = []
done = threading.Event()


def watch():
    while not done.is_set():
        samples.append((time.perf_counter(), mon.req(op="stats")["update"]))
        time.sleep(0.05)


th = threading.Thread(target=watch)
th.start()
time.sleep(1.0)
for what, req in (("walk", {"op": "walk"}), ("observe all", {"op": "walk", "observe": True})):
    t0 = time.perf_counter()
    w = dev.req(**req)
    t1 = time.perf_counter()
    inside = [s for s in samples if t0 <= s[0] <= t1]
    ticks = (inside[-1][1] - inside[0][1]) if len(inside) > 1 else 0
    time.sleep(0.5)
    gaps = [b[0] - a[0] for a, b in zip(samples, samples[1:]) if b[0] >= t0 and a[0] <= t1]
    print("%s: %.0f ms; display ticks during it %d (%.1f a second); longest wait for the monitor's answer %.0f ms"
          % (what, (t1 - t0) * 1000, ticks, ticks / max(1e-3, t1 - t0), max(gaps or [0]) * 1000))
    time.sleep(1.0)
dev.req(op="forget")
done.set()
th.join()
