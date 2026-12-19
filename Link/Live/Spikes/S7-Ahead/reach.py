"""Spike S7 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.5), part 1: which of the things
Live may know in advance, and of the musical data of D17, can be read and observed, from a Remote
Script (LinkSpike, 9880) and from a device (candidate A, 9881). On the test set.

    python3 -I reach.py
"""
import json
import socket

PATHS = [
    # Triggered and waiting for quantisation
    "song.clip_trigger_quantization", "song.tracks.1.fired_slot_index", "song.tracks.1.clip_slots.0.is_triggered",
    "song.tracks.1.clip_slots.0.clip.launch_quantization", "song.scenes.0.is_triggered",
    # Scenes with a tempo or signature of their own
    "song.scenes.3.tempo", "song.scenes.3.tempo_enabled", "song.scenes.3.time_signature_numerator",
    "song.scenes.3.time_signature_denominator", "song.scenes.3.time_signature_enabled",
    # The Arrangement's loop and locators
    "song.loop", "song.loop_start", "song.loop_length", "song.cue_points", "song.cue_points.1.time", "song.cue_points.1.name",
    # Tempo and signature in the Arrangement
    "song.tempo", "song.signature_numerator", "song.signature_denominator",
    "song.master_track.mixer_device.song_tempo", "song.master_track.mixer_device.song_tempo.automation_state",
    "song.re_enable_automation_enabled", "song.arrangement_overdub",
    # D17: root, scale, notes of a playing clip
    "song.root_note", "song.scale_name", "song.scale_intervals", "song.scale_mode",
    "song.tracks.1.clip_slots.0.clip.length", "song.tracks.1.clip_slots.0.clip.playing_position",
    "song.tracks.1.clip_slots.0.clip.looping", "song.tracks.1.clip_slots.0.clip.loop_end",
    # Live's own latency
    "song.tracks.1.output_routing_type", "app.get_major_version", "app.average_process_usage", "app.peak_process_usage",
]


def ask(port, req):
    s = socket.create_connection(("127.0.0.1", port), timeout=10)
    f = s.makefile("rb")
    req["id"] = 1
    s.sendall((json.dumps(req) + "\n").encode())
    while True:
        m = json.loads(f.readline())
        if m.get("id") == 1:
            s.close()
            return m


for path in PATHS:
    row = []
    for port in (9880, 9881):
        m = ask(port, {"op": "get", "path": path})
        v = m.get("result", "ERR " + str(m.get("error"))[:60])
        row.append(json.dumps(v)[:48])
    print("%-58s | script %-48s | device %s" % (path, row[0], row[1]))
