"""Spike S9 of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.5): what of Live the Python
interface of Remote Scripts names and the Live Object Model of Max for Live does not, and the
reverse. The LOM's names are read from its reference in Live's Max; the Python names from Live
itself, through LinkSpike's "dir" request (9880). Listener methods (add_x_listener and the like)
are folded into their property.

    python3 -I compare.py
"""
import json
import re
import socket

LOM = ("/Applications/Ableton Live 11 Suite.app/Contents/App-Resources/Max/Max.app/Contents/Resources/C74/docs/"
       "vignettes/core/live_object_model.maxvig.xml")
t = open(LOM, encoding="utf-8", errors="replace").read()
lom = {}
for chunk in re.split(r"<liveapi_object name='", t)[1:]:
    name = chunk[:chunk.index("'")]
    lom[name] = set(re.findall(r"<liveapi_(?:property|function|child|children)[^>]*name='([^']+)'", chunk))


def python_class(name):
    parts = name.split(".")
    head = parts[0]
    special = {"CuePoint": "Song.CuePoint", "Chain": "Chain.Chain", "Groove": "Groove.Groove"}
    base = special.get(head, "%s.%s" % (head, head))
    return ".".join([base] + parts[1:])


s = socket.create_connection(("127.0.0.1", 9880), timeout=20)
f = s.makefile("rb")
classes = {n: python_class(n) for n in lom}
s.sendall((json.dumps({"id": 1, "op": "dir", "classes": sorted(set(classes.values()))}) + "\n").encode())
while True:
    m = json.loads(f.readline())
    if m.get("id") == 1:
        py = m["result"]
        break

LISTENER = re.compile(r"^(add|remove)_(.+)_listener$|^(.+)_has_listener$")
for name in sorted(lom):
    names = py.get(classes[name])
    if not isinstance(names, list):
        print("%-28s Python: %s" % (name, names))
        continue
    props = set()
    for n in names:
        m2 = LISTENER.match(n)
        props.add(m2.group(2) or m2.group(3) if m2 else n)
    only_py = sorted(props - lom[name])
    only_lom = sorted(lom[name] - props)
    print("%-28s (%s) only in Python: %s" % (name, classes[name], ", ".join(only_py) or "-"))
    if only_lom:
        print("%-28s only in the LOM: %s" % ("", ", ".join(only_lom)))
