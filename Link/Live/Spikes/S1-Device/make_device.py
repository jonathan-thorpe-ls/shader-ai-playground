"""Spike S1 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.2): writes S1.amxd, a Max for
Live MIDI effect, from the description below, never opened in the Max editor.

The file is a 32-byte header (`ampf`, 4, the type `mmmm`, `meta`, 4, 0, `ptch`, the length) and
the patcher as JSON, ended by a line end and a zero byte, both counted in the length.

    python3 make_device.py        # writes S1.amxd beside this file
"""
import json
import os
import struct

HERE = os.path.dirname(os.path.abspath(__file__))


def box(id, text=None, maxclass="newobj", ins=1, outs=0, outlettype=None, rect=(0, 0, 100, 22), **extra):
    b = {"id": id, "maxclass": maxclass, "numinlets": ins, "numoutlets": outs, "patching_rect": list(rect)}
    if text is not None:
        b["text"] = text
    if outlettype is not None:
        b["outlettype"] = outlettype
    b.update(extra)
    return {"box": b}


def line(src, so, dst, di):
    return {"patchline": {"source": [src, so], "destination": [dst, di]}}


boxes = [
    box("midiin", "midiin", outs=1, outlettype=["int"], rect=(20, 20, 50, 22)),
    box("midiout", "midiout", rect=(20, 200, 55, 22)),
    box("ready", "live.thisdevice", outs=3, outlettype=["bang", "int", "int"], rect=(120, 20, 100, 22)),
    box("trig", "t b b", ins=1, outs=2, outlettype=["bang", "bang"], rect=(120, 55, 40, 22)),
    box("js", "js s1.js", ins=1, outs=1, outlettype=[""], rect=(120, 90, 80, 22), saved_object_attributes={"filename": "s1.js", "parameter_enable": 0}),
    box("node", "node.script s1node.js @autostart 1 @watch 1", ins=1, outs=2, outlettype=["", ""], rect=(230, 90, 260, 22), saved_object_attributes={"autostart": 1, "defer": 0, "watch": 1}),
    box("prepend", "prepend /s1/js", ins=1, outs=1, outlettype=[""], rect=(120, 125, 90, 22)),
    box("udp", "udpsend 127.0.0.1 9990", ins=1, outs=0, rect=(120, 160, 140, 22)),
    box("dial", maxclass="live.dial", ins=1, outs=2, outlettype=["", "float"], rect=(300, 150, 44, 48),
        parameter_enable=1, presentation=1, presentation_rect=[10, 10, 44, 48], varname="Amount",
        saved_attribute_attributes={"valueof": {"parameter_longname": "Amount", "parameter_shortname": "Amount", "parameter_type": 0, "parameter_mmax": 1.0, "parameter_unitstyle": 1}}),
    box("label", maxclass="live.comment", ins=1, outs=0, rect=(300, 120, 120, 18), text="S1 generated", presentation=1, presentation_rect=[60, 20, 90, 18]),
]
lines = [
    line("midiin", 0, "midiout", 0),
    line("ready", 0, "trig", 0),
    line("trig", 1, "js", 0),
    line("js", 0, "prepend", 0),
    line("prepend", 0, "udp", 0),
]

patcher = {
    "patcher": {
        "fileversion": 1,
        "appversion": {"major": 8, "minor": 5, "revision": 6, "architecture": "x64", "modernui": 1},
        "classnamespace": "box",
        "rect": [100.0, 100.0, 640.0, 320.0],
        "openrect": [0.0, 0.0, 0.0, 169.0],
        "openinpresentation": 1,
        "default_fontsize": 10.0,
        "default_fontname": "Arial Bold",
        "devicewidth": 0.0,
        "description": "Spike S1 of Link Phase 2: a generated device",
        "title": "S1",
        "boxes": boxes,
        "lines": lines,
        "dependency_cache": [],
        "latency": 0,
        # The project block whole, as Max for Live's own template has it: Max reads its
        # "searchpath", "layout" and "contents" without checking, and a device without them
        # crashes Live as it loads (S1, 2026-12-18: EXC_BAD_ACCESS in project_deserialize_searchpath).
        "project": {
            "version": 1,
            "creationdate": 3590052786,
            "modificationdate": 3590052786,
            "viewrect": [0.0, 0.0, 300.0, 500.0],
            "autoorganize": 1,
            "hideprojectwindow": 1,
            "showdependencies": 1,
            "autolocalize": 0,
            "contents": {"patchers": {}},
            "layout": {},
            "searchpath": {},
            "detailsvisible": 0,
            "amxdtype": 1835887981,
            "readonly": 0,
            "devpathtype": 0,
            "devpath": ".",
            "sortmode": 0,
            "viewmode": 0,
        },
        "autosave": 0,
    }
}


def write(path, kind=b"mmmm"):
    body = json.dumps(patcher, indent="\t").encode() + b"\n\0"
    head = b"ampf" + struct.pack("<I", 4) + kind + b"meta" + struct.pack("<I", 4) + struct.pack("<I", 0) + b"ptch" + struct.pack("<I", len(body))
    with open(path, "wb") as f:
        f.write(head + body)
    return len(head) + len(body)


if __name__ == "__main__":
    print("S1.amxd", write(os.path.join(HERE, "S1.amxd")), "bytes")
