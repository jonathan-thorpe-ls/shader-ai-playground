# The control surface: a UDP socket on 127.0.0.1:47403, read without blocking at each display
# tick (about every 100 ms). The session sends at once, from Live's thread, whether in a
# listener or at the tick, so that a change in Live reaches the hub without waiting for a tick.
from __future__ import absolute_import

import errno
import importlib
import socket
import time

try:
    import select
except ImportError:  # not in every build of Live's Python
    select = None

import Live
from _Framework.ControlSurface import ControlSurface

from . import osc
from . import session

BRIDGE = ("127.0.0.1", session.BRIDGE_PORT)


class SonosthesiaLink(ControlSurface):
    def __init__(self, c_instance):
        ControlSurface.__init__(self, c_instance)
        self._sock = None
        self._session = None
        self._dropped = 0
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 1 << 22)
            s.bind(("127.0.0.1", session.PORT))
            s.setblocking(False)
            self._sock = s
        except Exception as e:
            self.log_message("Link: no socket on 127.0.0.1:%d: %s" % (session.PORT, e))
            return
        self._start()
        self.log_message("Link: script %s on 127.0.0.1:%d" % (session.VERSION, session.PORT))

    def _start(self):
        app = Live.Application.get_application()
        version = "%d.%d.%d" % (app.get_major_version(), app.get_minor_version(), app.get_bugfix_version())
        self._session = session.Session(self.song(), version, self._send, self.log_message)
        self._session.tick()

    def _send(self, address, args):
        data = osc.encode(address, args)
        for _ in range(20):
            try:
                self._sock.sendto(data, BRIDGE)
                return
            except (BlockingIOError, InterruptedError):
                self._wait()
            except OSError as e:
                if e.errno != errno.ENOBUFS:
                    # No bridge listening (ECONNREFUSED on some systems): the hello goes again.
                    return
                self._wait()
        self._dropped += 1

    def _wait(self):
        """Until the socket can send again, at most 10 ms."""
        if select is not None:
            select.select([], [self._sock], [], 0.01)
        else:
            time.sleep(0.002)

    def update_display(self):
        ControlSurface.update_display(self)
        if self._sock is None:
            return
        while True:
            try:
                data, _ = self._sock.recvfrom(65536)
            except (BlockingIOError, InterruptedError):
                break
            except OSError:
                # A datagram of ours refused earlier (Windows reports it here).
                continue
            m = osc.decode(data)
            if m is None:
                continue
            if m[0] == "/link/reload":
                self._reload()
                continue
            try:
                self._session.receive(m[0], m[1])
            except Exception as e:
                self._session.error(e)
        try:
            self._session.tick()
        except Exception as e:
            self._session.error(e)

    def _reload(self):
        """While the script is worked on: its modules again, from disk, without restarting Live."""
        global osc, session
        self._session.release("")
        osc = importlib.reload(osc)
        session = importlib.reload(session)
        self._start()
        self.log_message("Link: reloaded, script %s" % session.VERSION)

    def disconnect(self):
        if self._session is not None:
            try:
                self._session.bye()
            except Exception:
                pass
        if self._sock is not None:
            self._sock.close()
        ControlSurface.disconnect(self)
