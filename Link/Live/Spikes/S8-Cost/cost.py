"""Spike S8 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.5): the cost of observing.

For each set size: build it (LinkSpike), load device A on its last track, walk it from the Remote
Script (LinkSpike, 9880) and from the device (A, 9881), then for each form observe every walked
value and drive changes of the tracks' volumes, pannings and sends at 0, 10, 100 and 1000 a second for 5 s each.
The driver is AbletonOSC (UDP 11000), a third party, the same for both forms (rule 10). A second
connection to LinkSpike samples Live's CPU (average_process_usage, in percent, the meter of Live's window) and
counts LinkSpike's display ticks, whose rate shows the main thread's load (10 a second when idle).

    python3 -I cost.py [8x8 32x16 64x32]
"""
import json
import socket
import struct
import sys
import time


class Conn:
    def __init__(self, port):
        self.s = socket.create_connection(("127.0.0.1", port), timeout=120)
        self.f = self.s.makefile("rb")
        self.n = 0

    def req(self, **r):
        self.n += 1
        r["id"] = self.n
        self.s.sendall((json.dumps(r) + "\n").encode())
        while True:
            m = json.loads(self.f.readline())
            if m.get("id") == self.n:
                if "error" in m:
                    raise RuntimeError(m["error"])
                return m.get("result")

    def close(self):
        self.s.close()


def osc(addr, *args):
    def pad(b):
        return b + b"\0" * (4 - len(b) % 4)
    tags = "," + "".join("i" if isinstance(a, int) else "f" for a in args)
    body = b"".join(struct.pack(">i", a) if isinstance(a, int) else struct.pack(">f", a) for a in args)
    return pad(addr.encode()) + pad(tags.encode()) + body


udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)


def drive(rate, seconds, tracks, monitor):
    """Sets volumes at `rate` a second; samples the monitor each second."""
    samples = []
    u0 = monitor.req(op="stats")
    t0 = time.perf_counter()
    k = 0
    next_sample = t0 + 1.0
    while True:
        now = time.perf_counter()
        if now - t0 >= seconds:
            break
        if rate and now >= t0 + k / rate:
            # Over every track's volume, panning and two sends, each set the other of two values.
            # AbletonOSC applies what came at its tick, and Live tells a value once a tick.
            track, which = k % tracks, (k // tracks) % 4
            v = 0.3 + 0.4 * ((k // (tracks * 4)) % 2)
            if which == 0:
                m = osc("/live/track/set/volume", track, v)
            elif which == 1:
                m = osc("/live/track/set/panning", track, v - 0.5)
            else:
                m = osc("/live/track/set/send", track, which - 2, v)
            udp.sendto(m, ("127.0.0.1", 11000))
            k += 1
            continue
        if now >= next_sample:
            samples.append(monitor.req(op="stats"))
            next_sample += 1.0
            continue
        time.sleep(0.0002)
    u1 = monitor.req(op="stats")
    elapsed = time.perf_counter() - t0
    ticks = (u1["update"] - u0["update"]) / elapsed
    cpu = sum(x["cpu"] for x in samples) / max(1, len(samples))
    peak = max([x["peak"] for x in samples] or [0])
    return k, ticks, cpu, peak


def main():
    sizes = sys.argv[1:] or ["8x8", "32x16", "64x32"]
    for size in sizes:
        tracks, scenes = (int(x) for x in size.split("x"))
        sp = Conn(9880)
        t = time.perf_counter()
        built = sp.req(op="build_test_set", tracks=tracks, scenes=scenes)
        print("\n== %s: built in %.1f s %s" % (size, time.perf_counter() - t, built.get("errors")))
        sp.req(op="load", names=["Live", "Spikes", "A-Device", "A"], track=tracks - 1)
        time.sleep(4)
        w = sp.req(op="walk")
        print("walk, script: %(values)d values in %(ms).1f ms (in Live)" % w)
        a = Conn(9881)
        t = time.perf_counter()
        w = a.req(op="walk")
        print("walk, device: %d values in %d ms (in Live); %.0f ms seen from here" % (w["values"], w["ms"], (time.perf_counter() - t) * 1000))
        a.close()
        sp.close()
        monitor = Conn(9880)
        for form, port in (("script", 9880), ("device", 9881)):
            c = Conn(port)
            t = time.perf_counter()
            w = c.req(op="walk", observe=True)
            print("observe all, %s: %d listeners in %.0f ms (in Live)" % (form, w["listeners"], w["ms"]))
            for rate in (0, 10, 100, 1000):
                e0 = c.req(op="stats")["events"]
                sent, ticks, cpu, peak = drive(rate, 5.0, tracks, monitor)
                time.sleep(0.3)
                e1 = c.req(op="stats")["events"]
                print("  %4d a second: %5d sets, %5d changes told to the %s; display ticks %.1f a second; Live's CPU %.1f %% (peak %.1f %%)"
                      % (rate, sent, e1 - e0, form, ticks, cpu, peak))
            if form == "device":
                c.req(op="forget")
            c.close()
            time.sleep(0.5)
        monitor.close()


if __name__ == "__main__":
    main()
