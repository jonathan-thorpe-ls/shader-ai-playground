"""Candidates A and A2 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.3): one Max for Live
MIDI effect, generated, whose js object reads and changes Live through LiveAPI and answers
requests reaching it two ways:

- A: through a Node process (node.script anode.js), TCP on 127.0.0.1:9881, JSON lines, the
  requests of LinkSpike;
- A2: through Max's own network objects, OSC over UDP: requests to 9882 as /req with the JSON
  as a string, answers and changes to 127.0.0.1:9883 as /a2 rep|ev <json>.

    python3 make_device.py        # writes A.amxd
"""
import json
import os
import struct

HERE = os.path.dirname(os.path.abspath(__file__))

# Max's own template's project block, whole: a device without it crashes Live (Design §18.1).
PROJECT = {
    "version": 1, "creationdate": 3590052786, "modificationdate": 3590052786,
    "viewrect": [0.0, 0.0, 300.0, 500.0], "autoorganize": 1, "hideprojectwindow": 1,
    "showdependencies": 1, "autolocalize": 0, "contents": {"patchers": {}}, "layout": {},
    "searchpath": {}, "detailsvisible": 0, "amxdtype": 1835887981, "readonly": 0,
    "devpathtype": 0, "devpath": ".", "sortmode": 0, "viewmode": 0,
}


def box(id, text, ins=1, outs=0, outlettype=None, rect=(0, 0, 120, 22), **extra):
    b = {"id": id, "maxclass": "newobj", "text": text, "numinlets": ins, "numoutlets": outs, "patching_rect": list(rect)}
    if outlettype is not None:
        b["outlettype"] = outlettype
    b.update(extra)
    return {"box": b}


def line(src, so, dst, di):
    return {"patchline": {"source": [src, so], "destination": [dst, di]}}


boxes = [
    box("midiin", "midiin", outs=1, outlettype=["int"], rect=(20, 20, 50, 22)),
    box("midiout", "midiout", rect=(20, 300, 55, 22)),
    # A: Node.
    box("node", "node.script anode.js @autostart 1 @watch 1", ins=1, outs=2, outlettype=["", ""], rect=(120, 20, 260, 22),
        saved_object_attributes={"autostart": 1, "defer": 0, "watch": 1}),
    # A2: Max's UDP objects.
    box("udpin", "udpreceive 9882", ins=1, outs=1, outlettype=[""], rect=(420, 20, 110, 22)),
    box("route", "route /req", ins=2, outs=2, outlettype=["", ""], rect=(420, 55, 80, 22)),
    box("prepudp", "prepend req udp", ins=1, outs=1, outlettype=[""], rect=(420, 90, 100, 22)),
    # The js object, which waits for the device to be ready before it uses the Live API.
    box("ready", "live.thisdevice", outs=3, outlettype=["bang", "int", "int"], rect=(260, 90, 100, 22)),
    box("prepready", "prepend ready", ins=1, outs=1, outlettype=[""], rect=(260, 120, 90, 22)),
    box("js", "js a.js", ins=1, outs=2, outlettype=["", ""], rect=(120, 160, 80, 22), saved_object_attributes={"filename": "a.js", "parameter_enable": 0}),
    box("prepa2", "prepend /a2", ins=1, outs=1, outlettype=[""], rect=(260, 200, 80, 22)),
    box("udpout", "udpsend 127.0.0.1 9883", ins=1, outs=0, rect=(260, 235, 140, 22)),
]
lines = [
    line("midiin", 0, "midiout", 0),
    line("node", 0, "js", 0),
    line("js", 0, "node", 0),
    line("udpin", 0, "route", 0),
    line("route", 0, "prepudp", 0),
    line("prepudp", 0, "js", 0),
    line("js", 1, "prepa2", 0),
    line("prepa2", 0, "udpout", 0),
    line("ready", 0, "prepready", 0),
    line("prepready", 0, "js", 0),
]

patcher = {"patcher": {
    "fileversion": 1,
    "appversion": {"major": 8, "minor": 5, "revision": 6, "architecture": "x64", "modernui": 1},
    "classnamespace": "box", "rect": [100.0, 100.0, 640.0, 360.0], "openrect": [0.0, 0.0, 0.0, 169.0],
    "openinpresentation": 0, "default_fontsize": 10.0, "default_fontname": "Arial Bold", "devicewidth": 0.0,
    "description": "Candidates A and A2 of Link Phase 2", "title": "A",
    "boxes": boxes, "lines": lines, "dependency_cache": [], "latency": 0, "project": PROJECT, "autosave": 0,
}}


def write(path):
    body = json.dumps(patcher, indent="\t").encode() + b"\n\0"
    head = b"ampf" + struct.pack("<I", 4) + b"mmmm" + b"meta" + struct.pack("<I", 4) + struct.pack("<I", 0) + b"ptch" + struct.pack("<I", len(body))
    with open(path, "wb") as f:
        f.write(head + body)
    return len(head) + len(body)


if __name__ == "__main__":
    print("A.amxd", write(os.path.join(HERE, "A.amxd")), "bytes")
