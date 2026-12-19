# The control surface: a TCP server on 127.0.0.1:9880 (JSON, one object a line, both ways),
# read on threads of its own; every request is carried out on Live's own thread, when Live
# calls the script: at its display tick (about every 100 ms), or at once when a system
# exclusive message F0 7D 4C 4B ... F7 arrives on the script's MIDI input (the "wake").
from __future__ import absolute_import
import collections
import importlib
import json
import socket
import threading
import time

from _Framework.ControlSurface import ControlSurface

from . import handlers

PORT = 9880
WAKE = (0xF0, 0x7D, 0x4C, 0x4B)


class Client(object):
    def __init__(self, conn):
        self.conn = conn
        self.lock = threading.Lock()
        self.listeners = []  # (subject, property name, function)

    def send(self, obj):
        data = (json.dumps(obj) + "\n").encode()
        with self.lock:
            try:
                self.conn.sendall(data)
            except Exception:
                pass


class LinkSpike(ControlSurface):
    def __init__(self, c_instance):
        ControlSurface.__init__(self, c_instance)
        self._queue = collections.deque()
        self._clients = []
        self._running = True
        self.counts = {"update": 0, "midi": 0, "requests": 0}
        self._server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self._server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self._server.bind(("127.0.0.1", PORT))
        self._server.listen(4)
        t = threading.Thread(target=self._accept)
        t.daemon = True
        t.start()
        self.log_message("LinkSpike listening on 127.0.0.1:%d" % PORT)

    # ---- threads of our own: they only queue
    def _accept(self):
        while self._running:
            try:
                conn, _ = self._server.accept()
            except Exception:
                return
            conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            c = Client(conn)
            self._clients.append(c)
            t = threading.Thread(target=self._read, args=(c,))
            t.daemon = True
            t.start()

    def _read(self, c):
        buf = b""
        while self._running:
            try:
                d = c.conn.recv(65536)
            except Exception:
                d = b""
            if not d:
                self._queue.append((c, None, time.perf_counter()))
                return
            buf += d
            while b"\n" in buf:
                line, buf = buf.split(b"\n", 1)
                self._queue.append((c, line, time.perf_counter()))

    # ---- Live's thread
    def update_display(self):
        ControlSurface.update_display(self)
        self.counts["update"] += 1
        self._drain("update")

    def receive_midi(self, midi_bytes):
        if tuple(midi_bytes[:4]) == WAKE:
            self.counts["midi"] += 1
            # F0 7D 4C 4B 'R' <JSON in ASCII> F7: a request carried in the message itself, answered
            # to the latest client over TCP (Phase 2, candidate C without a socket thread).
            if len(midi_bytes) > 6 and midi_bytes[4] == 0x52 and self._clients:
                self._queue.append((self._clients[-1], bytes(midi_bytes[5:-1]), time.perf_counter()))
            self._drain("midi")
            return
        ControlSurface.receive_midi(self, midi_bytes)

    def _drain(self, why):
        global handlers
        while self._queue:
            c, line, queued = self._queue.popleft()
            if line is None:
                handlers.forget(self, c)
                if c in self._clients:
                    self._clients.remove(c)
                continue
            start = time.perf_counter()
            try:
                req = json.loads(line.decode())
            except Exception as e:
                c.send({"error": "bad json: %s" % e})
                continue
            self.counts["requests"] += 1
            reply = {"id": req.get("id"), "via": why, "queued": queued, "start": start}
            try:
                if req.get("op") == "reload":
                    for x in list(self._clients):
                        handlers.forget(self, x)
                    handlers = importlib.reload(handlers)
                    reply["result"] = "reloaded"
                else:
                    reply["result"] = handlers.handle(self, c, req)
            except Exception as e:
                reply["error"] = "%s: %s" % (type(e).__name__, e)
            reply["done"] = time.perf_counter()
            c.send(reply)

    def disconnect(self):
        self._running = False
        for c in list(self._clients):
            try:
                handlers.forget(self, c)
                c.conn.close()
            except Exception:
                pass
        try:
            self._server.close()
        except Exception:
            pass
        ControlSurface.disconnect(self)
