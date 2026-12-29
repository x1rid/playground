#!/usr/bin/env python3
"""Phase 0 acceptance test - Playground Portal local screen stream.

Reproducible harness for ROADMAP-DUPLEXSPY.md Phase 0 (local MJPEG stream).
Stdlib sockets only; Pillow optional and used to prove frame CONTENT, not just
frame bytes.

Usage:
    python phase0-stream.py [--host 127.0.0.1] [--port 5225] [--seconds 6]

Tests (each prints PASS/WARN/FAIL with measured numbers):
    T1 stream fps=3   -> multipart frames, JPEG magic, decoded size/content
    T2 stream fps=30  -> server-side clamp behaviour + inter-frame timing
    T3 concurrency    -> /api/state latency while a stream connection is open
    T4 disconnect     -> socket closed mid-stream; next stream request works
    T5 victim mode    -> ?src=victim with no victim connected (+ /api/dsp/victims)
    T6 regression     -> other routes still answer (page, state, perf, media...)

Exit code is 0 when every test ran; per-test results are reported, not fatal.
"""
import socket, sys, time, io, argparse

BOUNDARY = b'--portalframe\r\n'


def ms():
    return time.time() * 1000.0


class Conn:
    """One HTTP connection with an accumulating buffer."""

    def __init__(self, host, port):
        self.sock = socket.create_connection((host, port), timeout=20)
        self.buf = bytearray()
        self.head_end = -1

    def send(self, path):
        req = 'GET %s HTTP/1.1\r\nHost: %s:%d\r\nConnection: close\r\n\r\n' % (path, *self._hp())
        self.sock.sendall(req.encode('ascii'))

    def _hp(self):
        return (self.host, self.port)

    def pump_until(self, deadline_ms):
        while ms() < deadline_ms:
            self.sock.settimeout(0.35)
            try:
                chunk = self.sock.recv(65536)
            except socket.timeout:
                continue
            except OSError:
                break
            if not chunk:
                break
            self.buf.extend(chunk)
        return len(self.buf)

    def pump_all(self, timeout=8.0):
        """Read until the peer closes (used for single-shot responses)."""
        while True:
            self.sock.settimeout(timeout)
            try:
                chunk = self.sock.recv(65536)
            except socket.timeout:
                break
            except OSError:
                break
            if not chunk:
                break
            self.buf.extend(chunk)

    def close(self):
        try:
            self.sock.close()
        except OSError:
            pass


def connect(host, port):
    c = Conn.__new__(Conn)
    c.host, c.port = host, port
    return Conn(host, port), (host, port)


def find_head(c):
    if c.head_end >= 0:
        return True
    idx = bytes(c.buf).find(b'\r\n\r\n')
    if idx < 0:
        return False
    c.head_end = idx + 4
    return True


def parse_headers(c):
    if not find_head(c):
        return '', {}
    txt = bytes(c.buf[:c.head_end]).decode('ascii', 'replace')
    head, _, _ = txt.partition('\r\n\r\n')
    lines = head.split('\r\n')
    status = lines[0]
    hdrs = {}
    for ln in lines[1:]:
        k, _, v = ln.partition(':')
        hdrs[k.strip().lower()] = v.strip()
    return status, hdrs


def parse_frames(buf):
    """Parse multipart frames -> (list of jpeg bytes, consumed offset)."""
    out, off = [], 0
    while True:
        i = buf.find(BOUNDARY, off)
        if i < 0:
            break
        hs = i + len(BOUNDARY)
        he = buf.find(b'\r\n\r\n', hs)
        if he < 0:
            break
        hdr = buf[hs:he].decode('ascii', 'replace')
        cl = None
        for ln in hdr.split('\r\n'):
            if ln.lower().startswith('content-length:'):
                try:
                    cl = int(ln.split(':', 1)[1].strip())
                except ValueError:
                    cl = None
        ds = he + 4
        if cl is None or len(buf) < ds + cl:
            break
        out.append(bytes(buf[ds:ds + cl]))
        off = ds + cl
    return out, off


def decode_info(jpg):
    try:
        from PIL import Image
    except ImportError:
        return {'error': 'PIL not installed'}
    try:
        im = Image.open(io.BytesIO(jpg))
        im.load()
        g = im.convert('L').resize((64, 36))
        px = list(g.getdata())
        mean = sum(px) / float(len(px))
        var = sum((p - mean) ** 2 for p in px) / float(len(px))
        return {'size': im.size, 'mode': im.mode, 'mean_luma': round(mean, 1),
                'luma_var': round(var, 1), 'uniq_luma_64x36': len(set(px))}
    except Exception as e:
        return {'error': str(e)[:90]}


def stream_frames(host, port, path, window_ms):
    """Open a stream, collect frames for window_ms. Returns (frames, status, headers)."""
    c = Conn(host, port)
    c.host, c.port = host, port
    c.send(path)
    c.pump_until(ms() + window_ms)
    st, hd = parse_headers(c)
    fr, _ = parse_frames(bytes(c.buf))
    return fr, st, hd, c


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--host', default='127.0.0.1')
    ap.add_argument('--port', type=int, default=5225)
    ap.add_argument('--seconds', type=float, default=6.0)
    a = ap.parse_args()
    H, P = a.host, a.port
    results = []

    def rep(name, ok, detail):
        tag = 'PASS' if ok is True else ('WARN' if ok == 'warn' else 'FAIL')
        print('  %-24s %s   %s' % (tag, name, detail))
        results.append((name, tag))

    # ---------------- T1 -------------------------------------------------
    print('=== T1  stream fps=3 (%.1fs window) ===' % a.seconds)
    frames, st, hd, c = stream_frames(H, P, '/api/screen/stream.jpg?fps=3', a.seconds * 1000)
    status_line = st
    print('   status : %s' % status_line)
    for k in sorted(hd):
        print('   hdr    : %s: %s' % (k, hd[k][:95]))
    total = len(c.buf)
    c.close()
    sizes = [len(f) for f in frames]
    d8 = sum(1 for f in frames if f[:2] == b'\xff\xd8')
    d9 = sum(1 for f in frames if f[-2:] == b'\xff\xd9')
    print('   bytes  : %d (%.1f KB)' % (total, total / 1024.0))
    print('   frames : %d' % len(frames))
    if sizes:
        print('   frame bytes min/avg/max: %d / %d / %d' % (min(sizes), sum(sizes) // len(sizes), max(sizes)))
    print('   magic  : FFD8 %d/%d  FFD9 %d/%d' % (d8, len(frames), d9, len(frames)))
    if frames:
        print('   decode first: %s' % decode_info(frames[0]))
        print('   decode last : %s' % decode_info(frames[-1]))
    rep('T1 stream fps=3', len(frames) >= 3 and d8 == len(frames),
        'frames=%d FFD8=%d/%d bytes=%.0fKB firstframe=%sB' % (len(frames), d8, len(frames), total / 1024.0, sizes[0] if sizes else '-'))

    # ---------------- T2 -------------------------------------------------
    print('\n=== T2  stream fps=30 (clamp + timing) ===')
    arrival = []
    cc = Conn(H, P); cc.host, cc.port = H, P
    cc.send('/api/screen/stream.jpg?fps=30')
    seen = 0
    deadline = ms() + 4000.0
    while ms() < deadline:
        cc.sock.settimeout(0.3)
        try:
            chunk = cc.sock.recv(65536)
        except socket.timeout:
            continue
        except OSError:
            break
        if not chunk:
            break
        cc.buf.extend(chunk)
        fr, _ = parse_frames(bytes(cc.buf))
        if len(fr) > seen:
            arrival.append(ms())
            seen = len(fr)
    cc.close()
    print('   frames in 4s: %d' % seen)
    if len(arrival) > 1:
        d = [arrival[i + 1] - arrival[i] for i in range(len(arrival) - 1)]
        print('   inter-frame ms: min=%.0f avg=%.0f max=%.0f' % (min(d), sum(d) / len(d), max(d)))
    rep('T2 fps=30 clamp', seen >= 2, 'frames=%d/4s; Portal.cs clamps fps>10 to 10 (L3261)' % seen)

    # ---------------- T3 -------------------------------------------------
    print('\n=== T3  concurrency: /api/state while stream open ===')
    sc = Conn(H, P); sc.host, sc.port = H, P
    sc.send('/api/screen/stream.jpg?fps=3')
    lat = []
    for i in range(5):
        t0 = ms()
        try:
            q = Conn(H, P); q.host, q.port = H, P
            q.send('/api/state')
            q.pump_all(timeout=6)
            bodylen = len(q.buf)
            q.close()
            lat.append((ms() - t0, bodylen))
        except OSError as e:
            print('   state err', e)
    before = len(parse_frames(bytes(sc.buf))[0])
    sc.pump_until(ms() + 2500.0)
    after = len(parse_frames(bytes(sc.buf))[0])
    sc.close()
    print('   /api/state latency ms: %s' % [round(x[0], 1) for x in lat])
    print('   stream frames during probes: %d -> %d (+%d)' % (before, after, after - before))
    lats = [x[0] for x in lat]
    rep('T3 no pool starvation', len(lat) == 5 and max(lats) < 2000 and after > before,
        'lat=[%s]ms frames_during_probe=+%d' % (','.join(str(round(x)) for x in lats), after - before))

    # ---------------- T4 -------------------------------------------------
    print('\n=== T4  client disconnect mid-stream ===')
    dc = Conn(H, P); dc.host, dc.port = H, P
    dc.send('/api/screen/stream.jpg?fps=3')
    dc.pump_until(ms() + 1500.0)
    n1 = len(parse_frames(bytes(dc.buf))[0])
    dc.close()
    print('   frames before close: %d ; socket closed' % n1)
    time.sleep(1.0)
    ok2, detail = False, 'no frames after reconnect (3 attempts)'
    for attempt in range(3):
        try:
            fr, stx, _, rc = stream_frames(H, P, '/api/screen/stream.jpg?fps=3', 2000.0)
            if len(fr) >= 1:
                ok2 = True
                detail = 'attempt %d -> %d frames after reconnect' % (attempt + 1, len(fr))
            rc.close()
            if ok2:
                break
        except OSError as e:
            print('   reopen err:', e)
        time.sleep(0.5)
    rep('T4 disconnect recovery', ok2, detail)

    # ---------------- T5 -------------------------------------------------
    print('\n=== T5  victim mode (?src=victim) ===')
    frv, stx, hdv, cv = stream_frames(H, P, '/api/screen/stream.jpg?src=victim&fps=3', 2500.0)
    print('   status : %s' % stx)
    for k in sorted(hdv):
        print('   hdr    : %s: %s' % (k, hdv[k][:95]))
    print('   frames : %d (expect 0 while no victim connected)' % len(frv))
    cv.close()
    rep('T5 victim stream', stx.startswith('HTTP/1.1 200'), '%s ; frames=%d' % (stx, len(frv)))

    # ---------------- T6 -------------------------------------------------
    print('\n=== T6  regression sweep ===')
    for rt in ['/', '/api/state', '/api/perf', '/api/media', '/api/procs',
               '/api/remaps', '/api/keylog/state', '/api/dsp/victims']:
        t0 = ms()
        try:
            q = Conn(H, P); q.host, q.port = H, P
            q.send(rt)
            q.pump_all(timeout=6)
            body = bytes(q.buf)
            stl, _ = parse_headers(q)
            q.close()
            code = stl.split(' ')[1] if len(stl.split(' ')) > 1 else '?'
            txt = body.decode('utf-8', 'replace')
            idx = txt.find('\r\n\r\n')
            head = (txt[idx + 4:idx + 74] if idx >= 0 else txt[:70]).replace('\n', ' ')
            print('   %-20s %s %7d B %6.1f ms | %s' % (rt, code, len(body), ms() - t0, head.strip()[:58]))
        except OSError as e:
            print('   %-20s ERROR %s' % (rt, e))

    print('\n=== SUMMARY ===')
    for n, t in results:
        print('   %-24s %s' % (n, t))


if __name__ == '__main__':
    main()
