"""Hardened isolated development mock backend for Playground Portal QA.
Binds strictly to 127.0.0.1:15225. Never touches C:\\ADMIN production.
"""
import http.server
import json
import pathlib
import tempfile
import threading
import urllib.parse

DEV_ROOT = pathlib.Path(r"C:\ADMIN\_dev\prankshow")
PORTAL_HTML = DEV_ROOT / "portal.html"
TMP_DIR = pathlib.Path(tempfile.mkdtemp(prefix="pg_qa_")).resolve()
(TMP_DIR / "sample.txt").write_text("hello playground qa\n", encoding="utf-8")
(TMP_DIR / "media").mkdir(exist_ok=True)
(TMP_DIR / "media" / "test.mp3").write_bytes(b"ID3")

HOST = "127.0.0.1"
PORT = 15225

STATE_LOCK = threading.Lock()
STATE = {
    "keys": ["W"],
    "mouse": {"left": False},
    "allKeyboard": False,
    "allMouse": False,
    "remaps": [],
    "screenOn": True,
    "volume": 0.5,
    "muted": False,
    "playing": "test.mp3",
}

BLOCKED_PREFIXES = (
    "/api/keylog/start",
    "/api/keylog/stop",
    "/api/keylog/clear",
    "/api/run",
    "/api/quit",
    "/api/action",
    "/api/kill",
    "/api/monlaunch",
)


def _safe_path(raw: str):
    if not raw:
        return TMP_DIR
    candidate = pathlib.Path(raw)
    if not candidate.is_absolute():
        candidate = TMP_DIR / candidate
    resolved = candidate.resolve()
    try:
        resolved.relative_to(TMP_DIR)
    except ValueError:
        return None
    return resolved


class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        pass

    def _json(self, obj, code=200):
        payload = dict(obj)
        payload["mock"] = True
        data = json.dumps(payload).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("X-Playground-Test-Mode", "true")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def _read_json(self):
        n = int(self.headers.get("Content-Length") or "0")
        if not n:
            return {}
        try:
            return json.loads(self.rfile.read(n).decode("utf-8", errors="replace"))
        except Exception:
            return {}

    def _blocked(self, path):
        return self._json(
            {"ok": False, "blocked": True, "error": "blocked_in_qa", "path": path},
            code=403,
        )

    def _not_found(self, path):
        return self._json(
            {"ok": False, "error": "endpoint_not_implemented", "path": path},
            code=404,
        )

    def do_GET(self):
        u = urllib.parse.urlparse(self.path)
        p = u.path
        qs = urllib.parse.parse_qs(u.query)

        if p in ("/", "/index.html", "/portal.html"):
            html = PORTAL_HTML.read_text(encoding="utf-8").replace("__LAN__", f"{HOST}:{PORT}")
            data = html.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("X-Playground-Test-Mode", "true")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return

        if p in BLOCKED_PREFIXES:
            return self._blocked(p)

        if p == "/api/state":
            with STATE_LOCK:
                return self._json({"ok": True, "test_mode": True, **{k: (list(v) if isinstance(v, list) else dict(v) if isinstance(v, dict) else v) for k, v in STATE.items()}})

        if p == "/api/sys":
            with STATE_LOCK:
                return self._json({"ok": True, "screen": "on" if STATE["screenOn"] else "off", "volume": STATE["volume"], "muted": STATE["muted"]})

        if p == "/api/perf":
            return self._json({"ok": True, "cpu": 18, "gpu": 12, "ram": 41, "fps": 60, "source": "simulated"})

        if p == "/api/procs":
            return self._json({"ok": True, "procs": [{"pid": 1001, "name": "mock-browser.exe", "cpu": 4.2, "mem": 256}]})

        if p == "/api/media":
            with STATE_LOCK:
                return self._json({"ok": True, "items": [{"name": "test.mp3", "size": 3, "type": "audio"}], "playing": STATE["playing"]})

        if p == "/api/remaps":
            with STATE_LOCK:
                return self._json({"ok": True, "remaps": list(STATE["remaps"])})

        if p == "/api/fs/roots":
            return self._json({"ok": True, "roots": [str(TMP_DIR)], "drives": [{"path": str(TMP_DIR), "label": "QA Sandbox"}]})

        if p == "/api/fs/list":
            raw = qs.get("path", [str(TMP_DIR)])[0]
            target = _safe_path(raw)
            if target is None:
                return self._json({"ok": False, "error": "path_outside_sandbox"}, code=403)
            if not target.exists() or not target.is_dir():
                return self._json({"ok": False, "error": "not_found"}, code=404)
            items = []
            for entry in sorted(target.iterdir()):
                items.append({
                    "name": entry.name,
                    "dir": entry.is_dir(),
                    "size": 0 if entry.is_dir() else entry.stat().st_size,
                    "ext": entry.suffix,
                })
            return self._json({"ok": True, "path": str(target), "items": items})

        if p == "/api/fs/preview":
            raw = qs.get("path", [""])[0]
            target = _safe_path(raw)
            if target is None:
                return self._json({"ok": False, "error": "path_outside_sandbox"}, code=403)
            if not target.exists() or not target.is_file():
                return self._json({"ok": False, "error": "not_found"}, code=404)
            return self._json({"ok": True, "text": target.read_text(encoding="utf-8", errors="replace")})

        if p == "/api/screen/stream":
            return self._json({"ok": False, "error": "stream_unavailable_in_mock"}, code=503)

        if p == "/api/keylog/live":
            return self._json({"ok": True, "running": False, "lines": []})

        return self._not_found(p)

    def do_POST(self):
        u = urllib.parse.urlparse(self.path)
        p = u.path
        body = self._read_json()

        if p in BLOCKED_PREFIXES:
            return self._blocked(p)

        if p == "/api/releaseall":
            with STATE_LOCK:
                STATE["keys"] = []
                STATE["mouse"] = {}
                STATE["allKeyboard"] = False
                STATE["allMouse"] = False
            return self._json({"ok": True})

        if p == "/api/remap":
            with STATE_LOCK:
                STATE["remaps"].append(body)
                remaps = list(STATE["remaps"])
            return self._json({"ok": True, "remaps": remaps})

        if p == "/api/remapclear":
            with STATE_LOCK:
                STATE["remaps"] = []
            return self._json({"ok": True, "remaps": []})

        if p == "/api/volume":
            with STATE_LOCK:
                if "level" in body:
                    lvl = float(body["level"])
                    STATE["volume"] = max(0.0, min(1.0, lvl / 100.0 if lvl > 1 else lvl))
                if "mute" in body:
                    STATE["muted"] = bool(body["mute"])
                vol, muted = STATE["volume"], STATE["muted"]
            return self._json({"ok": True, "volume": vol, "muted": muted})

        if p == "/api/screen":
            with STATE_LOCK:
                STATE["screenOn"] = bool(body.get("on", True))
                on = STATE["screenOn"]
            return self._json({"ok": True, "screen": "on" if on else "off"})

        if p == "/api/stopmedia":
            with STATE_LOCK:
                STATE["playing"] = None
            return self._json({"ok": True, "playing": None})

        return self._not_found(p)


if __name__ == "__main__":
    print(f"Hardened mock QA server on http://{HOST}:{PORT}/  tmp={TMP_DIR}", flush=True)
    http.server.ThreadingHTTPServer((HOST, PORT), Handler).serve_forever()
