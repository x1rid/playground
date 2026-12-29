#!/usr/bin/env python3
"""
server.py - LAN remote-control relay + Guacamole RDP gateway (aiohttp).

Architecture: separate logon session.
  * RDPWrap keeps the console session (session 1) alive while an RDP client
    logs the same account into a second session (session 2).
  * guacd speaks RDP to 127.0.0.1:3389. RDP supplies session 2's display and
    input; this server never captures the screen and never injects input.
  * This server serves the operator UI on HTTPS :443 (and HTTP :8080 for the
    portal embed + /health), enforces the 2-operator cap and view-only role,
    and bridges the browser's Guacamole WebSocket tunnel (/guacamole) to guacd.

Session 2 shares the GPU and RAM with session 1.

Endpoints:
  GET  /                         operator UI (index.html)
  GET  /vendor/guacamole-common.min.js
  GET  /health                   JSON status (relay, guacd, rdpwrap, operators)
  POST /api/session              allocate an operator slot/token
  GET  /ws                       control WebSocket (operator hello -> role/status)
  GET  /guacamole?token=<tok>    Guacamole protocol tunnel (subprotocol "guacamole")
"""
from __future__ import annotations

import argparse
import asyncio
import json
import logging
import logging.handlers
import os
import pathlib
import re
import socket
import ssl
import subprocess
import sys
import time
import uuid
from urllib.parse import parse_qs, urlsplit

from aiohttp import WSMsgType, web

ROOT = pathlib.Path(__file__).resolve().parent
CONFIG_PATH = ROOT / "config.json"
LOG_PATH = ROOT.parent / "logs" / "rc-relay.log"
NOTE = "Session 2 shares the GPU and RAM with session 1."
# The portal is served from a different origin/port and probes /health cross-origin.
CORS_HEADERS = {
    "Cache-Control": "no-store",
    "Access-Control-Allow-Origin": "*",
    "Access-Control-Allow-Methods": "GET, POST, OPTIONS",
    "Access-Control-Allow-Headers": "Content-Type",
}

log = logging.getLogger("rc-relay")


def setup_logging() -> None:
    log.setLevel(logging.INFO)
    fmt = logging.Formatter("%(asctime)s %(levelname)s %(message)s")
    sh = logging.StreamHandler()
    sh.setFormatter(fmt)
    log.addHandler(sh)
    try:
        LOG_PATH.parent.mkdir(parents=True, exist_ok=True)
        fh = logging.handlers.RotatingFileHandler(
            LOG_PATH, maxBytes=2 * 1024 * 1024, backupCount=3, encoding="utf-8"
        )
        fh.setFormatter(fmt)
        log.addHandler(fh)
    except OSError:
        pass


DEFAULT_CONFIG = {
    "listen_https": 443,
    "listen_http": 8080,
    "max_operators": 2,
    "view_only_second": True,
    "logoff_on_disconnect": True,
    "cert": "certs/cert.pem",
    "key": "certs/key.pem",
    "guacd": {
        "host": "127.0.0.1",
        "port": 4822,
        "autostart": True,
        "cmd": [],
        "discover": [
            r"C:\Program Files\guacd\guacd.exe",
            r"C:\Program Files\Apache Guacamole\guacd.exe",
            r"C:\guacd\guacd.exe",
            r"C:\guacd\sbin\guacd.exe",
            r"C:\ADMIN\rc\guacd\guacd.exe",
            r"C:\cygwin64\usr\local\sbin\guacd.exe",
            r"C:\cygwin64\usr\sbin\guacd.exe",
            r"C:\cygwin64\bin\guacd.exe",
        ],
    },
    "rdp": {
        "hostname": "127.0.0.1",
        "port": 3389,
        "username": "RID",
        "password": "",
        "password_file": r"C:\ADMIN\rc\rdp_password.txt",
        "domain": "",
        "security": "nla",
        "width": 1600,
        "height": 900,
        "color-depth": 16,
        "disable-audio": "true",
        "ignore-cert": "true",
        "dpi": 96,
        "resize-method": "display-update",
        "server-layout": "en-us-qwerty",
        "timezone": "UTC",
        "disable-copy": "false",
        "disable-paste": "false",
        "disable-download": "true",
        "disable-upload": "true",
        "enable-drive": "false",
        "create-drive-path": "false",
        "enable-printing": "false",
        "enable-wallpaper": "true",
        "enable-theming": "true",
        "enable-font-smoothing": "true",
        "enable-full-window-drag": "true",
        "enable-desktop-composition": "true",
        "enable-menu-animations": "true",
    },
}


def deep_merge(base: dict, extra: dict) -> dict:
    out = dict(base)
    for k, v in (extra or {}).items():
        if isinstance(v, dict) and isinstance(out.get(k), dict):
            out[k] = deep_merge(out[k], v)
        else:
            out[k] = v
    return out


def load_config() -> dict:
    raw = {}
    try:
        raw = json.loads(CONFIG_PATH.read_text(encoding="utf-8"))
    except FileNotFoundError:
        pass
    except Exception as exc:  # malformed config must not crash the relay silently
        log.error("config.json unreadable, using defaults: %s", exc)
    return deep_merge(DEFAULT_CONFIG, raw)


STATE: dict = {}


def cfg() -> dict:
    return STATE["cfg"]


def rdp_password() -> str:
    rdp = cfg()["rdp"]
    pw = rdp.get("password") or ""
    if pw:
        return str(pw)
    pf = rdp.get("password_file")
    if pf:
        try:
            return pathlib.Path(pf).read_text(encoding="utf-8").strip()
        except OSError:
            return ""
    return ""


# --------------------------------------------------------------------------
# Guacamole protocol helpers
# --------------------------------------------------------------------------

def guac_instr(opcode: str, *args) -> str:
    """Encode one Guacamole protocol instruction (lengths are code points)."""
    out = "%d.%s" % (len(opcode), opcode)
    for arg in args:
        s = "" if arg is None else str(arg)
        out += ",%d.%s" % (len(s), s)
    return out + ";"


def parse_guac_instruction(text: str):
    """Parse one complete instruction (used to inspect browser->guacd traffic)."""
    try:
        dot = text.index(".")
        op_len = int(text[:dot])
        op = text[dot + 1:dot + 1 + op_len]
        i = dot + 1 + op_len
        args = []
        while i < len(text) and text[i] == ",":
            i += 1
            dot = text.index(".", i)
            n = int(text[i:dot])
            i = dot + 1
            args.append(text[i:i + n])
            i += n
        if i >= len(text) or text[i] != ";":
            return None
        return op, args
    except (ValueError, IndexError):
        return None


class GuacStreamReader:
    """Buffered character reader for the short guacd handshake."""

    def __init__(self, reader: asyncio.StreamReader):
        self.reader = reader
        self.buf = bytearray()
        self.pos = 0

    async def _need(self, n: int) -> None:
        while len(self.buf) - self.pos < n:
            chunk = await self.reader.read(65536)
            if not chunk:
                raise EOFError("guacd closed during handshake")
            if self.pos > 0:
                del self.buf[:self.pos]
                self.pos = 0
            self.buf.extend(chunk)

    async def _byte(self) -> int:
        await self._need(1)
        b = self.buf[self.pos]
        self.pos += 1
        return b

    async def _take(self, n: int) -> bytes:
        await self._need(n)
        data = bytes(self.buf[self.pos:self.pos + n])
        self.pos += n
        return data

    async def read_instruction(self):
        digits = bytearray()
        while True:
            b = await self._byte()
            if b == 0x2E:  # '.'
                break
            if 0x30 <= b <= 0x39:
                digits.append(b)
            else:
                raise ValueError("bad instruction length prefix")
        op = (await self._take(int(digits))).decode("utf-8")
        args = []
        while True:
            b = await self._byte()
            if b == 0x3B:  # ';'
                break
            if b != 0x2C:  # ','
                raise ValueError("bad instruction separator")
            digits = bytearray()
            while True:
                b = await self._byte()
                if b == 0x2E:
                    break
                if 0x30 <= b <= 0x39:
                    digits.append(b)
                else:
                    raise ValueError("bad argument length")
            args.append((await self._take(int(digits))).decode("utf-8"))
        return op, args

    def leftover(self) -> bytes:
        rest = bytes(self.buf[self.pos:])
        self.buf.clear()
        self.pos = 0
        return rest


def rdp_arg_value(name: str, view_only: bool) -> str:
    rdp = cfg()["rdp"]
    if name == "password":
        return rdp_password()
    if name == "read-only":
        return "true" if view_only else str(rdp.get("read-only", "false"))
    if name in rdp:
        return str(rdp[name])
    return ""


async def guacd_handshake(
    reader: asyncio.StreamReader,
    writer: asyncio.StreamWriter,
    gs: GuacStreamReader,
    view_only: bool,
):
    """Perform select/args/connect with guacd. Returns leftover stream bytes."""
    writer.write(guac_instr("select", "rdp").encode("utf-8"))
    await writer.drain()

    op, args = await gs.read_instruction()
    if op == "error":
        reason = args[1] if len(args) > 1 else "guacd refused connection"
        raise RuntimeError("guacd error: %s" % reason)
    if op != "args":
        raise RuntimeError("expected args from guacd, got %r" % op)
    # guacd sends: args,<protocol-version>,<param-name>,... -> skip the version
    expected = list(args[1:])

    rdp = cfg()["rdp"]
    width = int(rdp.get("width", 1600))
    height = int(rdp.get("height", 900))

    for instr in (
        guac_instr("size", width, height),
        guac_instr("audio", "audio/L16;rate=48000,audio/L8;rate=8000"),
        guac_instr("video"),
        guac_instr("image", "image/png,image/jpeg,image/webp"),
        guac_instr("timezone", rdp.get("timezone", "UTC")),
        guac_instr("name", "LanRC"),
    ):
        writer.write(instr.encode("utf-8"))
    connect_args = ["1.5.5"] + [rdp_arg_value(n, view_only) for n in expected]
    writer.write(guac_instr("connect", *connect_args).encode("utf-8"))
    await writer.drain()

    op, args = await gs.read_instruction()
    if op == "error":
        reason = args[1] if len(args) > 1 else "guacd connection failed"
        raise RuntimeError("guacd error: %s" % reason)
    if op not in ("ready",):
        raise RuntimeError("expected ready from guacd, got %r" % op)
    # Relay the ready instruction to the browser, then everything that follows.
    return guac_instr("ready", *args).encode("utf-8"), gs.leftover()


# --------------------------------------------------------------------------
# Operator slots
# --------------------------------------------------------------------------

class Operator:
    def __init__(self, token: str, ip: str):
        self.token = token
        self.ip = ip
        self.view_only = False
        self.ws = None
        self.tunnel = False
        self.created = time.time()


OPS: dict[str, Operator] = {}


def operators_payload() -> dict:
    max_ops = int(cfg().get("max_operators", 2))
    return {
        "operators": len(OPS),
        "max_operators": max_ops,
        "controller": any(not o.view_only for o in OPS.values()),
    }


def allocate_operator(ip: str):
    max_ops = int(cfg().get("max_operators", 2))
    if len(OPS) >= max_ops:
        return None
    tok = uuid.uuid4().hex
    op = Operator(tok, ip)
    op.view_only = bool(cfg().get("view_only_second", True)) and any(
        not o.view_only for o in OPS.values()
    )
    OPS[tok] = op
    return op


def promote_next() -> None:
    if not any(not o.view_only for o in OPS.values()):
        for op in OPS.values():
            if op.view_only:
                op.view_only = False
                break


async def broadcast_roles() -> None:
    payload = {"type": "roles", **operators_payload()}
    for op in list(OPS.values()):
        ws = op.ws
        if ws is not None and not ws.closed:
            try:
                await ws.send_json({**payload, "token": op.token, "view_only": op.view_only})
            except Exception:
                pass


async def logoff_stale_rdp() -> None:
    """Log off disconnected rdp-tcp#N sessions for the configured RDP user.

    Windows leaves an RDP session in the Disconnected state after the client
    goes away; with RDPWrap and fSingleSessionPerUser=0 those pile up and each
    one holds memory on the shared GPU/RAM. The console session is never
    touched — only ``rdp-tcp#*`` lines that are already disconnected and owned
    by the configured operator account.
    """
    if not cfg().get("logoff_on_disconnect", True):
        return
    user = str(cfg()["rdp"].get("username") or "").strip().lower()
    if not user:
        return
    try:
        proc = await asyncio.create_subprocess_exec(
            "query", "session",
            stdout=asyncio.subprocess.PIPE,
            stderr=asyncio.subprocess.DEVNULL,
        )
        out, _ = await asyncio.wait_for(proc.communicate(), timeout=10)
    except Exception as exc:
        log.debug("query session failed: %s", exc)
        return
    found: list[tuple[str, str, str]] = []
    seen: set[str] = set()
    for line in out.decode("utf-8", "replace").splitlines():
        parts = line.split()
        if len(parts) < 3 or parts[-1] != "Disc":
            continue
        # Layouts: "rdp-tcp#0  RID  2  Disc" and, once the session name is gone,
        # "RID  3  Disc" - the last three columns are always user, id, state.
        who, sid = parts[-3], parts[-2]
        if not sid.isdigit() or sid in seen:
            continue
        seen.add(sid)
        name = parts[-4] if len(parts) >= 4 else ""
        found.append((name, who, sid))
    for name, who, sid in found:
        if who.lower() != user:
            continue
        try:
            logoff = await asyncio.create_subprocess_exec(
                "logoff", sid,
                stdout=asyncio.subprocess.DEVNULL,
                stderr=asyncio.subprocess.DEVNULL,
            )
            await asyncio.wait_for(logoff.wait(), timeout=10)
            log.info("logged off stale RDP session %s (%s, session %s)", name or "rdp", who, sid)
        except Exception as exc:
            log.debug("logoff %s failed: %s", sid, exc)


async def drop_operator(token: str, why: str) -> None:
    op = OPS.pop(token, None)
    if not op:
        return
    log.info("operator %s left (%s); %d remain", token[:8], why, len(OPS))
    promote_next()
    await broadcast_roles()


async def reaper_loop() -> None:
    while True:
        await asyncio.sleep(5)
        for tok, op in list(OPS.items()):
            ws_closed = op.ws is None or op.ws.closed
            if ws_closed and not op.tunnel and time.time() - op.created > 15:
                await drop_operator(tok, "stale")


# --------------------------------------------------------------------------
# guacd process management
# --------------------------------------------------------------------------

def find_guacd_cmd() -> list[str] | None:
    g = cfg().get("guacd", {})
    cmd = g.get("cmd") or []
    if cmd:
        exe = pathlib.Path(cmd[0])
        if exe.is_file():
            return [str(x) for x in cmd]
    for cand in g.get("discover") or []:
        p = pathlib.Path(cand)
        if p.is_file():
            return [str(p), "-f", "-b", g.get("host", "127.0.0.1"), "-l", str(g.get("port", 4822))]
    return None


_GUACD_LOCK: asyncio.Lock | None = None


def guacd_lock() -> asyncio.Lock:
    global _GUACD_LOCK
    if _GUACD_LOCK is None:
        _GUACD_LOCK = asyncio.Lock()
    return _GUACD_LOCK


async def ensure_guacd() -> bool:
    """Probe guacd and start it at most once, even under concurrent tunnels."""
    if await probe_guacd():
        return True
    async with guacd_lock():
        # another request may have started it while we waited for the lock
        if await probe_guacd():
            return True
        if cfg()["guacd"].get("autostart"):
            await launch_guacd()
        return await probe_guacd()


async def launch_guacd(wait_seconds: float = 5.0) -> bool:
    """Start guacd from config and wait until it accepts connections."""
    cmd = find_guacd_cmd()
    if not cmd:
        return False
    out = subprocess.DEVNULL
    try:
        log_path = ROOT.parent / "logs" / "guacd.log"
        log_path.parent.mkdir(parents=True, exist_ok=True)
        out = open(log_path, "ab", buffering=0)
        subprocess.Popen(
            cmd,
            stdout=out,
            stderr=subprocess.STDOUT,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
    except Exception as exc:
        log.warning("guacd launch failed: %s", exc)
        return False
    finally:
        if out is not subprocess.DEVNULL:
            try:
                out.close()
            except Exception:
                pass
    deadline = time.time() + wait_seconds
    while time.time() < deadline:
        if await probe_guacd():
            log.info("guacd started: %s", " ".join(cmd[-1:]))
            return True
        await asyncio.sleep(0.2)
    return False


async def probe_guacd(timeout: float = 0.35) -> bool:
    g = cfg().get("guacd", {})
    try:
        r, w = await asyncio.wait_for(
            asyncio.open_connection(g.get("host", "127.0.0.1"), int(g.get("port", 4822))),
            timeout=timeout,
        )
        w.close()
        try:
            await w.wait_closed()
        except Exception:
            pass
        return True
    except Exception:
        return False


def rdpwrap_state() -> dict:
    info = {"rdpwrap_installed": False, "service_dll": "", "rdp_port": None}
    try:
        import winreg  # type: ignore

        with winreg.OpenKey(
            winreg.HKEY_LOCAL_MACHINE,
            r"SYSTEM\CurrentControlSet\Services\TermService\Parameters",
        ) as k:
            val, _ = winreg.QueryValueEx(k, "ServiceDll")
            info["service_dll"] = str(val)
            info["rdpwrap_installed"] = "rdpwrap" in str(val).lower()
    except Exception:
        pass
    rdp = cfg()["rdp"]
    try:
        with socket.create_connection((rdp.get("hostname", "127.0.0.1"), int(rdp.get("port", 3389))), timeout=0.3):
            info["rdp_port"] = True
    except OSError:
        info["rdp_port"] = False
    return info


def ensure_firewall() -> None:
    """Best effort: open the relay + RDP ports for private LAN profiles."""
    if os.name != "nt":
        return
    ps = (
        "$ErrorActionPreference='SilentlyContinue';"
        "foreach($n in 'LanRC-relay-443','LanRC-relay-8080'){"
        "  if(-not (Get-NetFirewallRule -DisplayName $n)){"
        "    New-NetFirewallRule -DisplayName $n -Direction Inbound -Action Allow "
        "-Protocol TCP -LocalPort ($(if($n -match '443'){443}else{8080})) -Profile Private | Out-Null"
        "  }"
        "}"
    )
    try:
        subprocess.run(
            ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=12, check=False,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
    except Exception:
        pass


# --------------------------------------------------------------------------
# HTTP handlers
# --------------------------------------------------------------------------

def client_ip(request: web.Request) -> str:
    peer = request.transport.get_extra_info("peername") if request.transport else None
    return peer[0] if peer else "?"


async def index_handler(request: web.Request) -> web.StreamResponse:
    resp = web.FileResponse(ROOT / "index.html")
    resp.headers["Cache-Control"] = "no-store"
    return resp


async def vendor_handler(request: web.Request) -> web.StreamResponse:
    resp = web.FileResponse(ROOT / "vendor" / "guacamole-common.min.js")
    resp.headers["Cache-Control"] = "public, max-age=86400"
    return resp


async def health_handler(request: web.Request) -> web.Response:
    r = cfg()["rdp"]
    rdpw = rdpwrap_state()
    payload = {
        "ok": True,
        "architecture": "rdpwrap+guacamole",
        "note": NOTE,
        "agents": 0,
        "guacd": await probe_guacd(),
        "guacd_binary": bool(find_guacd_cmd()),
        "rdp_password_set": bool(rdp_password()),
        "rdp_username": r.get("username", ""),
        "rdp": {
            "width": r.get("width"),
            "height": r.get("height"),
            "color-depth": r.get("color-depth"),
            "disable-audio": r.get("disable-audio", "true"),
            "security": r.get("security"),
        },
        **rdpw,
        **operators_payload(),
    }
    return web.json_response(payload, headers=CORS_HEADERS)


async def rdp_password_handler(request: web.Request) -> web.Response:
    try:
        body = await request.json()
    except Exception:
        return web.json_response({"ok": False, "error": "invalid json"}, status=400, headers=CORS_HEADERS)
    pw = str(body.get("password") or "")
    pf = cfg()["rdp"].get("password_file") or str(ROOT / "rdp_password.txt")
    try:
        pathlib.Path(pf).write_text(pw, encoding="utf-8")
    except OSError as exc:
        return web.json_response({"ok": False, "error": str(exc)}, status=500, headers=CORS_HEADERS)
    log.info("RDP password updated via /api/rdp-password (%d chars)", len(pw))
    return web.json_response({"ok": True}, headers=CORS_HEADERS)


async def rdp_preset_handler(request: web.Request) -> web.Response:
    try:
        body = await request.json()
    except Exception:
        return web.json_response({"ok": False, "error": "invalid json"}, status=400, headers=CORS_HEADERS)
    mode = str(body.get("mode") or "readability").lower()
    c = cfg()
    r = c["rdp"]
    if mode == "gaming":
        r["color-depth"] = 16
        r["enable-font-smoothing"] = "false"
        r["enable-desktop-composition"] = "false"
        r["enable-menu-animations"] = "false"
        r["enable-full-window-drag"] = "false"
    else:
        r["color-depth"] = 32
        r["enable-font-smoothing"] = "true"
        r["enable-desktop-composition"] = "true"
        r["enable-menu-animations"] = "true"
        r["enable-full-window-drag"] = "true"
    try:
        (ROOT / "config.json").write_text(json.dumps(c, indent=2), encoding="utf-8")
    except OSError as exc:
        return web.json_response({"ok": False, "error": str(exc)}, status=500, headers=CORS_HEADERS)
    log.info("RDP preset switched to %s", mode)
    return web.json_response({"ok": True, "mode": mode}, headers=CORS_HEADERS)


async def session_handler(request: web.Request) -> web.Response:
    op = allocate_operator(client_ip(request))
    if op is None:
        return web.json_response(
            {"ok": False, "error": "operator limit reached"},
            status=429,
            headers=CORS_HEADERS,
        )
    log.info("operator %s allocated from %s view_only=%s", op.token[:8], op.ip, op.view_only)
    rdp = cfg()["rdp"]
    await broadcast_roles()
    return web.json_response(
        {
            "ok": True,
            "token": op.token,
            "view_only": op.view_only,
            "note": NOTE,
            "ws": "/ws",
            "guacamole": "/guacamole",
            "rdp": {
                "width": rdp.get("width"),
                "height": rdp.get("height"),
                "color-depth": rdp.get("color-depth"),
                "disable-audio": rdp.get("disable-audio", "true"),
                "security": rdp.get("security"),
            },
            **operators_payload(),
        },
        headers=CORS_HEADERS,
    )


async def options_handler(request: web.Request) -> web.Response:
    return web.Response(status=204, headers=CORS_HEADERS)


async def ws_handler(request: web.Request) -> web.WebSocketResponse:
    ws = web.WebSocketResponse(heartbeat=20, max_msg_size=0)
    await ws.prepare(request)
    token = None
    try:
        first = await asyncio.wait_for(ws.receive(), timeout=10)
    except asyncio.TimeoutError:
        await ws.close()
        return ws
    if first.type != WSMsgType.TEXT:
        await ws.close()
        return ws
    try:
        hello = json.loads(first.data)
    except Exception:
        hello = {}
    role = hello.get("role")
    if role != "operator":
        await ws.send_json({
            "type": "error",
            "reason": "agent capture is retired; operators connect through the Guacamole RDP tunnel",
        })
        await ws.close()
        return ws

    tok = hello.get("token")
    op = OPS.get(tok) if tok else None
    if op is None:
        await ws.send_json({"type": "error", "reason": "missing or invalid operator token; POST /api/session first"})
        await ws.close()
        return ws
    token = op.token
    if op.ws is not None and not op.ws.closed:
        try:
            await op.ws.close()
        except Exception:
            pass
    op.ws = ws
    await ws.send_json(
        {
            "type": "welcome",
            "role": "operator",
            "token": token,
            "view_only": op.view_only,
            "note": NOTE,
            **operators_payload(),
        }
    )
    await broadcast_roles()

    try:
        async for msg in ws:
            if msg.type != WSMsgType.TEXT:
                continue
            try:
                m = json.loads(msg.data)
            except Exception:
                continue
            mtype = m.get("type")
            if mtype == "release":
                # Ack the release; the page itself calls releaseAll() locally.
                await ws.send_json({"type": "released", "token": token})
            elif mtype == "release_control":
                if not op.view_only:
                    op.view_only = True
                    promote_next()
                    await broadcast_roles()
            elif mtype == "take_control":
                op.view_only = False
                for other in OPS.values():
                    if other is not op:
                        other.view_only = True
                await broadcast_roles()
    finally:
        if op.ws is ws:
            op.ws = None
        if not op.tunnel:
            await drop_operator(token, "ws closed")
        elif op.ws is None:
            # keep slot while a tunnel is still alive; tunnel close will drop it
            pass
    return ws


async def guacamole_handler(request: web.Request) -> web.StreamResponse:
    if request.headers.get("Upgrade", "").lower() != "websocket":
        return web.Response(status=400, text="websocket required")
    qs = parse_qs(urlsplit(request.path_qs).query)
    token = (qs.get("token") or [""])[0]
    op = OPS.get(token)
    ws = web.WebSocketResponse(protocols=("guacamole",), heartbeat=30, max_msg_size=0)
    await ws.prepare(request)
    if op is None:
        await ws.send_str(guac_instr("error", "519", "invalid operator token"))
        await ws.close()
        return ws
    if op.tunnel:
        await ws.send_str(guac_instr("error", "519", "operator already has an active tunnel"))
        await ws.close()
        return ws

    g = cfg()["guacd"]
    if not await ensure_guacd():
        log.warning("guacd not reachable at %s:%s", g.get("host"), g.get("port"))
        await ws.send_str(guac_instr("error", "513", "guacd is not running"))
        await ws.close()
        return ws

    op.tunnel = True
    reader = writer = None
    pressed_keys: set[str] = set()
    last_mouse = [0, 0, 0]
    try:
        reader, writer = await asyncio.open_connection(g.get("host", "127.0.0.1"), int(g.get("port", 4822)))
        gs = GuacStreamReader(reader)
        ready_bytes, leftover = await guacd_handshake(reader, writer, gs, op.view_only)
        await ws.send_str(ready_bytes.decode("utf-8"))
        if leftover:
            await ws.send_str(leftover.decode("utf-8", "replace"))

        async def ws_to_guacd() -> None:
            async for msg in ws:
                if msg.type == WSMsgType.TEXT:
                    text = msg.data
                    parsed = parse_guac_instruction(text)
                    if parsed:
                        opcode, args = parsed
                        if opcode == "key" and len(args) >= 2:
                            if args[1] == "1":
                                pressed_keys.add(args[0])
                            else:
                                pressed_keys.discard(args[0])
                        elif opcode == "mouse" and len(args) >= 3:
                            try:
                                last_mouse[0], last_mouse[1], last_mouse[2] = int(args[0]), int(args[1]), int(args[2])
                            except ValueError:
                                pass
                        if op.view_only and opcode in (
                            "key", "mouse", "touch", "clipboard", "file", "pipe", "argv",
                            "put", "get", "ack", "blob", "end",
                        ):
                            continue
                    writer.write(text.encode("utf-8"))
                    await writer.drain()
                elif msg.type == WSMsgType.BINARY:
                    writer.write(msg.data)
                    await writer.drain()

        async def guacd_to_ws() -> None:
            import codecs
            dec = codecs.getincrementaldecoder("utf-8")(errors="replace")
            while True:
                chunk = await reader.read(65536)
                if not chunk:
                    break
                text = dec.decode(chunk)
                if text:
                    await ws.send_str(text)

        tasks = [asyncio.create_task(ws_to_guacd()), asyncio.create_task(guacd_to_ws())]
        done, pending = await asyncio.wait(tasks, return_when=asyncio.FIRST_COMPLETED)
        for t in pending:
            t.cancel()
        for t in done:
            try:
                t.result()
            except asyncio.CancelledError:
                pass
            except Exception as exc:
                log.info("tunnel %s ended: %s", token[:8], exc)
    except Exception as exc:
        log.warning("guacamole tunnel %s failed: %s", token[:8], exc)
        try:
            if not ws.closed:
                await ws.send_str(guac_instr("error", "513", str(exc)[:160]))
        except Exception:
            pass
    finally:
        # Server-side release-all: never leave a key or mouse button held when
        # the operator disconnects, even if the browser vanished.
        if writer is not None:
            try:
                for ks in list(pressed_keys):
                    writer.write(guac_instr("key", ks, 0).encode("utf-8"))
                if last_mouse[2] != 0:
                    writer.write(guac_instr("mouse", last_mouse[0], last_mouse[1], 0).encode("utf-8"))
                writer.write(guac_instr("disconnect").encode("utf-8"))
                await writer.drain()
            except Exception:
                pass
            try:
                writer.close()
                await writer.wait_closed()
            except Exception:
                pass
        if not ws.closed:
            await ws.close()
        op.tunnel = False
        if op.ws is None or op.ws.closed:
            await drop_operator(token, "tunnel closed")
        await logoff_stale_rdp()
    return ws


async def on_shutdown(app: web.Application) -> None:
    for op in list(OPS.values()):
        if op.ws is not None and not op.ws.closed:
            try:
                await op.ws.close()
            except Exception:
                pass
    OPS.clear()


def make_app() -> web.Application:
    app = web.Application(client_max_size=16 * 1024 * 1024)
    app.router.add_get("/", index_handler)
    app.router.add_get("/vendor/guacamole-common.min.js", vendor_handler)
    app.router.add_get("/health", health_handler)
    app.router.add_options("/health", options_handler)
    app.router.add_post("/api/session", session_handler)
    app.router.add_post("/api/rdp-password", rdp_password_handler)
    app.router.add_post("/api/rdp-preset", rdp_preset_handler)
    app.router.add_options("/api/session", options_handler)
    app.router.add_get("/ws", ws_handler)
    app.router.add_get("/guacamole", guacamole_handler)
    app.on_shutdown.append(on_shutdown)
    return app


def lan_addresses() -> list[str]:
    addrs = set()
    try:
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        try:
            s.connect(("192.168.1.1", 1))
            addrs.add(s.getsockname()[0])
        finally:
            s.close()
    except OSError:
        pass
    try:
        for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET):
            ip = info[4][0]
            if not ip.startswith("127."):
                addrs.add(ip)
    except OSError:
        pass
    return sorted(addrs)


def ssl_context() -> ssl.SSLContext | None:
    cert = ROOT / cfg().get("cert", "certs/cert.pem")
    key = ROOT / cfg().get("key", "certs/key.pem")
    if not cert.is_file() or not key.is_file():
        log.warning("TLS cert/key missing (%s, %s); HTTPS listener disabled", cert, key)
        return None
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(str(cert), str(key))
    return ctx


async def main_async(args) -> None:
    global CONFIG_PATH
    if args.config:
        CONFIG_PATH = pathlib.Path(args.config).resolve()
    STATE["cfg"] = load_config()
    c = cfg()
    app = make_app()
    runner = web.AppRunner(app, access_log=None)
    await runner.setup()

    http_port = int(c.get("listen_http", 8080))
    site_http = web.TCPSite(runner, "0.0.0.0", http_port)
    try:
        await site_http.start()
    except OSError as exc:
        # One relay per machine: an autostart (portal-start.ps1), a desktop
        # shortcut and a manual start can race. The first one keeps the ports.
        log.info("HTTP :%d already in use (%s) - relay already running; exiting", http_port, exc)
        await runner.cleanup()
        return
    log.info("HTTP  listening on :%d", http_port)

    ctx = ssl_context()
    if ctx is not None:
        https_port = int(c.get("listen_https", 443))
        try:
            site_https = web.TCPSite(runner, "0.0.0.0", https_port, ssl_context=ctx)
            await site_https.start()
            log.info("HTTPS listening on :%d", https_port)
        except OSError as exc:
            log.info("HTTPS :%d already in use (%s) - relay already running; exiting", https_port, exc)
            await runner.cleanup()
            return

    if not args.no_firewall:
        ensure_firewall()

    rdp = c["rdp"]
    log.info(
        "architecture=rdpwrap+guacamole guacd=%s:%s rdp=%s:%s %sx%s depth=%s audio=%s security=%s",
        c["guacd"].get("host"), c["guacd"].get("port"),
        rdp.get("hostname"), rdp.get("port"), rdp.get("width"), rdp.get("height"),
        rdp.get("color-depth"), rdp.get("disable-audio", "true"), rdp.get("security"),
    )
    log.info(NOTE)
    log.info("URLs: %s", ", ".join("https://%s/" % a for a in lan_addresses()) or "http://127.0.0.1/")
    if not await probe_guacd():
        if c["guacd"].get("autostart") and find_guacd_cmd():
            if not await ensure_guacd():
                log.warning("guacd did not start; tunnels will fail until it is running")
        elif not find_guacd_cmd():
            log.warning("guacd not found locally; /guacamole tunnels will fail until guacd is installed or configured")

    reaper = asyncio.create_task(reaper_loop())
    # A relay restart (or a crash) can leave disconnected RDP sessions behind.
    asyncio.create_task(logoff_stale_rdp())
    try:
        await asyncio.Event().wait()
    finally:
        reaper.cancel()
        await runner.cleanup()


def main() -> None:
    setup_logging()
    ap = argparse.ArgumentParser(description="LAN RC relay + Guacamole RDP gateway")
    ap.add_argument("--config", default="")
    ap.add_argument("--no-firewall", action="store_true")
    args = ap.parse_args()
    try:
        asyncio.run(main_async(args))
    except KeyboardInterrupt:
        pass
    except Exception:
        log.exception("fatal")
        raise


if __name__ == "__main__":
    main()
