#!/usr/bin/env python3
"""Hold one stream connection open for N seconds (load/cost measurement helper)."""
import socket, time, sys

host = sys.argv[1] if len(sys.argv) > 1 else '127.0.0.1'
port = int(sys.argv[2]) if len(sys.argv) > 2 else 5225
secs = float(sys.argv[3]) if len(sys.argv) > 3 else 6.0

s = socket.create_connection((host, port), timeout=20)
s.sendall(('GET /api/screen/stream.jpg?fps=3 HTTP/1.1\r\nHost: %s:%d\r\n\r\n' % (host, port)).encode('ascii'))
t = time.time()
n = 0
while time.time() - t < secs:
    s.settimeout(0.35)
    try:
        c = s.recv(65536)
    except Exception:
        continue
    if not c:
        break
    n += len(c)
print('stream bytes in %.1fs: %d' % (secs, n))
s.close()
