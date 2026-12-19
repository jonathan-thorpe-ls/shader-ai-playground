# OSC 1.0 messages, one a datagram (Link/Specs/LiveSession.md §7.1): what the script sends to
# the hub's Live bridge and reads from it. Python 3.7, as in Live 11; no dependency.
from __future__ import absolute_import

import struct


def _pad(b):
    return b + b"\x00" * (4 - len(b) % 4)


def _text(s):
    return _pad(s.encode("utf-8"))


def encode(address, args):
    """A message: ints as `i` (or `h` beyond 32 bits), floats as `d`, texts as `s`."""
    tags = ","
    data = []
    for a in args:
        if isinstance(a, bool):
            tags += "i"
            data.append(struct.pack(">i", int(a)))
        elif isinstance(a, int):
            if -(1 << 31) <= a < (1 << 31):
                tags += "i"
                data.append(struct.pack(">i", a))
            else:
                tags += "h"
                data.append(struct.pack(">q", a))
        elif isinstance(a, float):
            tags += "d"
            data.append(struct.pack(">d", a))
        else:
            tags += "s"
            data.append(_text(str(a)))
    return _text(address) + _text(tags) + b"".join(data)


def size(arg):
    """The bytes an argument takes in a message, its tag aside."""
    if isinstance(arg, bool):
        return 4
    if isinstance(arg, int):
        return 4 if -(1 << 31) <= arg < (1 << 31) else 8
    if isinstance(arg, float):
        return 8
    return (len(str(arg).encode("utf-8")) // 4 + 1) * 4


def _read_text(b, i):
    end = b.index(b"\x00", i)
    return b[i:end].decode("utf-8", "replace"), (end // 4 + 1) * 4


def decode(b):
    """(address, args), or None when the datagram is not a message this reads."""
    try:
        address, i = _read_text(b, 0)
        if not address.startswith("/"):
            return None
        if i >= len(b):
            return address, []
        tags, i = _read_text(b, i)
        if not tags.startswith(","):
            return None
        args = []
        for t in tags[1:]:
            if t == "i":
                args.append(struct.unpack_from(">i", b, i)[0])
                i += 4
            elif t == "h":
                args.append(struct.unpack_from(">q", b, i)[0])
                i += 8
            elif t == "f":
                args.append(struct.unpack_from(">f", b, i)[0])
                i += 4
            elif t == "d":
                args.append(struct.unpack_from(">d", b, i)[0])
                i += 8
            elif t == "s":
                s, i = _read_text(b, i)
                args.append(s)
            elif t == "T":
                args.append(True)
            elif t == "F":
                args.append(False)
            elif t == "N":
                args.append(None)
            else:
                return None
        return address, args
    except (ValueError, struct.error, IndexError):
        return None
