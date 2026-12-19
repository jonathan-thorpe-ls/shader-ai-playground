"""Candidate B of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.3, spike S6): a Max for Live
MIDI effect, generated, holding the external linkb~ (linkb_tilde/linkb_tilde.c), which stamps
Live's transport as plugsync~ reports it, polled by `metro 1` on Max's scheduler (in the audio
interrupt in Max for Live), and sends it to 127.0.0.1:9884. The same list also goes, as OSC /b2 through Max's
udpsend, to 127.0.0.1:9886 (B2). MIDI passes through.

    cmake -S linkb_tilde -B build -DCMAKE_BUILD_TYPE=Release "-DCMAKE_OSX_ARCHITECTURES=arm64;x86_64"
    cmake --build build && codesign -s - -f linkb~.mxo
    python3 make_device.py        # writes B.amxd

Max finds linkb~.mxo through ~/Documents/Max 8/Packages/LinkSpikes/externals, a link to it.
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("a_device", os.path.join(HERE, "..", "A-Device", "make_device.py"))
a = importlib.util.module_from_spec(spec)
spec.loader.exec_module(a)

a.patcher["patcher"]["boxes"] = [
    a.box("midiin", "midiin", outs=1, outlettype=["int"], rect=(20, 20, 50, 22)),
    a.box("midiout", "midiout", rect=(20, 120, 55, 22)),
    a.box("sig", "sig~ 0", ins=1, outs=1, outlettype=["signal"], rect=(320, 20, 50, 22)),
    a.box("metro", "metro 1 @active 1", ins=2, outs=1, outlettype=["bang"], rect=(120, 20, 110, 22)),
    a.box("sync", "plugsync~", ins=1, outs=9, outlettype=["int", "int", "int", "float", "list", "float", "float", "int", "int"], rect=(120, 55, 180, 22)),
    # Outlets fire right to left: the state, in the left (hot) inlet, comes last.
    a.box("pack", "pack 0 0. 0. 0.", ins=4, outs=1, outlettype=[""], rect=(120, 90, 120, 22)),
    a.box("linkb", "linkb~", ins=1, outs=0, rect=(120, 125, 60, 22)),
    # B2, for a fair comparison: the same list sent by Max's own udpsend, no compiled code.
    a.box("prepb2", "prepend /b2", ins=1, outs=1, outlettype=[""], rect=(260, 125, 80, 22)),
    a.box("udpb2", "udpsend 127.0.0.1 9886", ins=1, outs=0, rect=(260, 160, 140, 22)),
]
a.patcher["patcher"]["lines"] = [
    a.line("midiin", 0, "midiout", 0),
    a.line("sig", 0, "linkb", 0),
    a.line("metro", 0, "sync", 0),
    a.line("sync", 0, "pack", 0),
    a.line("sync", 6, "pack", 1),
    a.line("sync", 5, "pack", 2),
    a.line("sync", 7, "pack", 3),
    a.line("pack", 0, "linkb", 0),
    a.line("pack", 0, "prepb2", 0),
    a.line("prepb2", 0, "udpb2", 0),
]
a.patcher["patcher"]["description"] = "Candidate B of Link Phase 2"
a.patcher["patcher"]["title"] = "B"

if __name__ == "__main__":
    print("B.amxd", a.write(os.path.join(HERE, "B.amxd")), "bytes")
