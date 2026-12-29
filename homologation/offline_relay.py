#!/usr/bin/env python3
"""Disposable TCP pass-through to the Edge. TLS terminates only at the Edge."""
import select
import socket
import socketserver

class Relay(socketserver.BaseRequestHandler):
    def handle(self):
        try:
            with socket.create_connection(("offline-edge-private", 7445), timeout=5) as upstream:
                upstream.settimeout(None)
                sockets = (self.request, upstream)
                while True:
                    readable, _, _ = select.select(sockets, [], [], 60)
                    if not readable:
                        return
                    for source in readable:
                        data = source.recv(65536)
                        if not data:
                            return
                        (upstream if source is self.request else self.request).sendall(data)
        except OSError:
            return

class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

if __name__ == "__main__":
    with Server(("0.0.0.0", 7445), Relay) as server:
        server.serve_forever()
