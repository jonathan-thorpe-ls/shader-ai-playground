"""The Link device (Link/Specs/LiveSession.md; Docs/Link/Done/Phase2-AbletonLive.md §5.6, D10, D25):
generates Link.amxd, a Max for Live audio effect for the master track. Audio passes through.

- link.js, in the js object, speaks to the hub's Live bridge over OSC: udpsend to
  127.0.0.1:47401, udpreceive on 47402.
- Musical time does not pass through link.js: metro 1 polls plugsync~ on Max's scheduler and
  /link/time goes straight to udpsend (candidate B2 of Design §18.4), through a gate that
  link.js opens once the bridge has welcomed the device.
- adstatus gives link.js the audio buffer and the sample rate (source/buffer, the offset to
  Live's output).

    python3 make_device.py               # writes Link.amxd beside this file
    python3 make_device.py --out <path>  # writes it there (the tests compare the two)
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
BRIDGE_PORT = 47401
DEVICE_PORT = 47402

# Max's own template's project block, whole: a device without it crashes Live (Design §18.1).
PROJECT = {
    "version": 1, "creationdate": 3590052786, "modificationdate": 3590052786,
    "viewrect": [0.0, 0.0, 300.0, 500.0], "autoorganize": 1, "hideprojectwindow": 1,
    "showdependencies": 1, "autolocalize": 0, "contents": {"patchers": {}}, "layout": {},
    "searchpath": {}, "detailsvisible": 0, "amxdtype": 1633771873, "readonly": 0,
    "devpathtype": 0, "devpath": ".", "sortmode": 0, "viewmode": 0,
}


def box(id, text, ins=1, outs=0, outlettype=None, rect=(0, 0, 120, 22), **extra):
    b = {"id": id, "maxclass": "newobj", "text": text, "numinlets": ins, "numoutlets": outs, "patching_rect": list(rect)}
    if outlettype is not None:
        b["outlettype"] = outlettype
    b.update(extra)
    return {"box": b}


def message(id, text, rect, presentation_rect=None):
    b = {"id": id, "maxclass": "message", "text": text, "numinlets": 2, "numoutlets": 1, "outlettype": [""], "patching_rect": list(rect)}
    if presentation_rect:
        b["presentation"] = 1
        b["presentation_rect"] = list(presentation_rect)
    return {"box": b}


def comment(id, text, rect, presentation_rect):
    return {"box": {"id": id, "maxclass": "comment", "text": text, "numinlets": 1, "numoutlets": 0,
                    "patching_rect": list(rect), "presentation": 1, "presentation_rect": list(presentation_rect)}}


def line(src, so, dst, di):
    return {"patchline": {"source": [src, so], "destination": [dst, di]}}


boxes = [
    # Audio through.
    box("in", "plugin~ 2", ins=2, outs=2, outlettype=["signal", "signal"], rect=(20, 20, 70, 22)),
    box("out", "plugout~ 2", ins=2, outs=0, rect=(20, 400, 70, 22)),
    # Ready: the Live API may be used.
    box("ready", "live.thisdevice", outs=3, outlettype=["bang", "int", "int"], rect=(120, 20, 100, 22)),
    box("trig", "t b b b", ins=1, outs=3, outlettype=["bang", "bang", "bang"], rect=(120, 50, 60, 22)),
    message("readymsg", "ready", rect=(120, 80, 45, 22)),
    # The audio buffer and the sample rate.
    box("iovs", "adstatus iovs", ins=2, outs=2, outlettype=["int", "int"], rect=(240, 80, 90, 22)),
    box("prepbuf", "prepend buffer", ins=1, outs=1, outlettype=[""], rect=(240, 110, 90, 22)),
    box("sr", "adstatus sr", ins=2, outs=2, outlettype=["int", "int"], rect=(340, 80, 80, 22)),
    box("prepsr", "prepend samplerate", ins=1, outs=1, outlettype=[""], rect=(340, 110, 110, 22)),
    # The bridge.
    box("udpin", "udpreceive %d" % DEVICE_PORT, ins=1, outs=1, outlettype=[""], rect=(460, 20, 110, 22)),
    box("js", "js link.js", ins=1, outs=3, outlettype=["", "", ""], rect=(120, 160, 120, 22),
        saved_object_attributes={"filename": "link.js", "parameter_enable": 0}),
    box("udpout", "udpsend 127.0.0.1 %d" % BRIDGE_PORT, ins=1, outs=0, rect=(120, 360, 150, 22)),
    # Musical time: plugsync~ polled each millisecond of the scheduler (B2).
    box("metro", "metro 1 @active 1", ins=2, outs=1, outlettype=["bang"], rect=(300, 160, 110, 22)),
    box("sync", "plugsync~", ins=1, outs=9, outlettype=["int", "int", "int", "float", "list", "float", "float", "int", "int"], rect=(300, 190, 180, 22)),
    box("sig_unpack", "unpack 0 0", ins=1, outs=2, outlettype=["int", "int"], rect=(380, 220, 70, 22)),
    # Outlets fire right to left: the state, in the left (hot) inlet, comes last.
    box("pack", "pack 0 0. 0. 0 0 0", ins=6, outs=1, outlettype=[""], rect=(300, 250, 150, 22)),
    box("gate", "gate 1 0", ins=2, outs=1, outlettype=[""], rect=(300, 280, 60, 22)),
    box("preptime", "prepend /link/time", ins=1, outs=1, outlettype=[""], rect=(300, 310, 110, 22)),
    # What the device shows.
    message("status", "looking for the hub", rect=(120, 230, 160, 22), presentation_rect=(8, 30, 200, 22)),
    comment("title", "Link", rect=(20, 300, 60, 20), presentation_rect=(8, 6, 120, 20)),
]
lines = [
    line("in", 0, "out", 0),
    line("in", 1, "out", 1),
    line("ready", 0, "trig", 0),
    line("trig", 2, "iovs", 0),
    line("trig", 1, "sr", 0),
    line("trig", 0, "readymsg", 0),
    line("iovs", 0, "prepbuf", 0),
    line("prepbuf", 0, "js", 0),
    line("sr", 0, "prepsr", 0),
    line("prepsr", 0, "js", 0),
    line("readymsg", 0, "js", 0),
    line("udpin", 0, "js", 0),
    line("js", 0, "udpout", 0),
    line("js", 1, "status", 0),
    line("js", 2, "gate", 0),
    line("metro", 0, "sync", 0),
    line("sync", 0, "pack", 0),
    line("sync", 6, "pack", 1),
    line("sync", 5, "pack", 2),
    line("sync", 4, "sig_unpack", 0),
    line("sig_unpack", 0, "pack", 3),
    line("sig_unpack", 1, "pack", 4),
    line("sync", 7, "pack", 5),
    line("pack", 0, "gate", 1),
    line("gate", 0, "preptime", 0),
    line("preptime", 0, "udpout", 0),
]

patcher = {"patcher": {
    "fileversion": 1,
    "appversion": {"major": 8, "minor": 5, "revision": 6, "architecture": "x64", "modernui": 1},
    "classnamespace": "box", "rect": [100.0, 100.0, 700.0, 460.0], "openrect": [0.0, 0.0, 0.0, 169.0],
    "openinpresentation": 1, "default_fontsize": 10.0, "default_fontname": "Arial Bold", "devicewidth": 220.0,
    "description": "Link: the set to the Link hub (Sonosthesia)", "title": "Link",
    "boxes": boxes, "lines": lines, "dependency_cache": [{"name": "link.js", "bootpath": ".", "type": "TEXT", "implicit": 1}],
    "latency": 0, "project": PROJECT, "autosave": 0,
}}


def device_bytes():
    body = json.dumps(patcher, indent="\t").encode() + b"\n\0"
    head = b"ampf" + struct.pack("<I", 4) + b"aaaa" + b"meta" + struct.pack("<I", 4) + struct.pack("<I", 0) + b"ptch" + struct.pack("<I", len(body))
    return head + body


if __name__ == "__main__":
    out = os.path.join(HERE, "Link.amxd")
    if len(sys.argv) == 3 and sys.argv[1] == "--out":
        out = sys.argv[2]
    data = device_bytes()
    with open(out, "wb") as f:
        f.write(data)
    print(os.path.basename(out), len(data), "bytes")
