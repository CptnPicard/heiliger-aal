#!/usr/bin/env python3
"""Heiliger Aal: serves the browser build and runs the lobby.

One process, standard library only (runs as is on Render or locally):
  * GET /...   the WebGL build (index.html, Build/...), gzip files sent as such
  * GET /ws    a WebSocket: the lobby, then the relay between two players

Lobby protocol (JSON text frames):
  client -> {"t":"name","name":"Arthur"}      set or change one's name
            {"t":"host"} / {"t":"unhost"}      open or withdraw a game
            {"t":"join","id":7}                take on the player who opened game 7
            {"t":"leave"}                      leave a match, back to the lobby
  server -> {"t":"lobby","games":[{"id":7,"name":"Arthur"}],"me":3}
            {"t":"start","role":"host"|"guest","side":"en"|"fr","foe":"Lancelot"}
            {"t":"gone"}                       the other player left the match
Every frame that does not start with "{" is game traffic and goes unchanged to
the other player of the match.

  python3 server/server.py [--port 8080] [--root Builds/Web]
"""
import argparse
import asyncio
import base64
import hashlib
import json
import mimetypes
import os
import random
import struct

GUID = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"
HERE = os.path.dirname(os.path.abspath(__file__))

MIME = {
    ".html": "text/html; charset=utf-8",
    ".js": "application/javascript",
    ".wasm": "application/wasm",
    ".data": "application/octet-stream",
    ".json": "application/json",
    ".png": "image/png",
    ".ico": "image/x-icon",
    ".css": "text/css",
}


class Client:
    next_id = 1

    def __init__(self, writer):
        self.id = Client.next_id
        Client.next_id += 1
        self.writer = writer
        self.name = "Ritter %d" % self.id
        self.hosting = False
        self.foe = None  # the other Client while in a match
        self.lock = asyncio.Lock()

    async def send(self, text):
        data = text.encode("utf-8")
        n = len(data)
        if n < 126:
            head = struct.pack("!BB", 0x81, n)
        elif n < 65536:
            head = struct.pack("!BBH", 0x81, 126, n)
        else:
            head = struct.pack("!BBQ", 0x81, 127, n)
        async with self.lock:
            try:
                self.writer.write(head + data)
                await self.writer.drain()
            except (ConnectionError, RuntimeError):
                pass

    async def send_json(self, obj):
        await self.send(json.dumps(obj, ensure_ascii=False))


clients = set()


def open_games():
    return [{"id": c.id, "name": c.name} for c in clients if c.hosting and c.foe is None]


async def broadcast_lobby():
    games = open_games()
    for c in list(clients):
        if c.foe is None:
            await c.send_json({"t": "lobby", "games": games, "me": c.id})


async def end_match(c):
    foe = c.foe
    c.foe = None
    if foe is not None and foe.foe is c:
        foe.foe = None
        await foe.send_json({"t": "gone"})


async def on_text(c, text):
    if not text.startswith("{"):
        if c.foe is not None:
            await c.foe.send(text)
        return
    try:
        msg = json.loads(text)
    except ValueError:
        return
    t = msg.get("t")
    if t == "name":
        name = str(msg.get("name", "")).strip()[:20]
        if name:
            c.name = name
        await broadcast_lobby()
    elif t == "host":
        c.hosting = True
        await broadcast_lobby()
    elif t == "unhost":
        c.hosting = False
        await broadcast_lobby()
    elif t == "join":
        host = next((h for h in clients if h.id == msg.get("id")), None)
        if host is None or host is c or not host.hosting or host.foe is not None or c.foe is not None:
            await c.send_json({"t": "err", "msg": "Das Spiel ist nicht mehr offen"})
            await broadcast_lobby()
            return
        host.hosting = c.hosting = False
        host.foe, c.foe = c, host
        print("Partie: %s gegen %s" % (host.name, c.name), flush=True)
        side = random.choice(["en", "fr"])  # who plays the English, who the French
        other = "fr" if side == "en" else "en"
        await host.send_json({"t": "start", "role": "host", "side": side, "foe": c.name})
        await c.send_json({"t": "start", "role": "guest", "side": other, "foe": host.name})
        await broadcast_lobby()
    elif t == "leave":
        await end_match(c)
        c.hosting = False
        await broadcast_lobby()


async def read_frame(reader):
    """One whole message: (opcode, payload bytes). Joins fragments."""
    message, first_op = b"", None
    while True:
        b1, b2 = await reader.readexactly(2)
        fin, op = b1 & 0x80, b1 & 0x0F
        n = b2 & 0x7F
        if n == 126:
            n = struct.unpack("!H", await reader.readexactly(2))[0]
        elif n == 127:
            n = struct.unpack("!Q", await reader.readexactly(8))[0]
        mask = await reader.readexactly(4) if b2 & 0x80 else None
        data = await reader.readexactly(n)
        if mask:
            data = bytes(b ^ mask[i & 3] for i, b in enumerate(data))
        if op >= 0x8:  # control frames come between fragments
            return op, data
        if first_op is None:
            first_op = op
        message += data
        if fin:
            return first_op, message


async def websocket(reader, writer, headers):
    key = headers.get("sec-websocket-key", "")
    accept = base64.b64encode(hashlib.sha1((key + GUID).encode()).digest()).decode()
    writer.write(("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                  "Sec-WebSocket-Accept: %s\r\n\r\n" % accept).encode())
    await writer.drain()
    c = Client(writer)
    clients.add(c)
    print("verbunden: %s (%d im Spiel)" % (headers.get("user-agent", "?")[:40], len(clients)), flush=True)
    await broadcast_lobby()

    async def keepalive():  # hosting platforms drop idle connections
        while True:
            await asyncio.sleep(25)
            async with c.lock:
                try:
                    writer.write(b"\x89\x00")
                    await writer.drain()
                except (ConnectionError, RuntimeError):
                    return

    pinger = asyncio.ensure_future(keepalive())
    try:
        while True:
            op, data = await read_frame(reader)
            if op == 0x8:
                break
            if op == 0x9:
                async with c.lock:
                    writer.write(struct.pack("!BB", 0x8A, len(data)) + data)
            elif op == 0x1:
                await on_text(c, data.decode("utf-8", "replace"))
    except (asyncio.IncompleteReadError, ConnectionError):
        pass
    finally:
        pinger.cancel()
        clients.discard(c)
        print("getrennt: %s (%d im Spiel)" % (c.name, len(clients)), flush=True)
        await end_match(c)
        await broadcast_lobby()


async def static(writer, root, path, head_only):
    path = path.split("?", 1)[0]
    if path.endswith("/"):
        path += "index.html"
    full = os.path.realpath(os.path.join(root, path.lstrip("/")))
    if not full.startswith(os.path.realpath(root)) or not os.path.isfile(full):
        writer.write(b"HTTP/1.1 404 Not Found\r\nContent-Length: 9\r\nConnection: close\r\n\r\nNot found")
        return
    name = full[:-len(".unityweb")] if full.endswith(".unityweb") else full
    name = name[:-3] if name.endswith(".gz") else name
    ext = os.path.splitext(name)[1]
    ctype = MIME.get(ext) or mimetypes.guess_type(name)[0] or "application/octet-stream"
    with open(full, "rb") as f:
        body = f.read()
    extra = ""
    if body[:2] == b"\x1f\x8b" and full != name:  # a gzipped build file
        extra = "Content-Encoding: gzip\r\n"
    cache = "no-cache" if ext == ".html" else "public, max-age=300"
    writer.write(("HTTP/1.1 200 OK\r\nContent-Type: %s\r\nContent-Length: %d\r\n%sCache-Control: %s\r\nConnection: close\r\n\r\n"
                  % (ctype, len(body), extra, cache)).encode())
    if not head_only:
        writer.write(body)


async def handle(reader, writer, root):
    try:
        line = (await reader.readline()).decode("latin-1").strip()
        if not line:
            return
        method, path = (line.split(" ") + ["", ""])[:2]
        headers = {}
        while True:
            h = (await reader.readline()).decode("latin-1").strip()
            if not h:
                break
            k, _, v = h.partition(":")
            headers[k.strip().lower()] = v.strip()
        if path.split("?")[0] == "/ws" and headers.get("upgrade", "").lower() == "websocket":
            await websocket(reader, writer, headers)
        elif path.split("?")[0] == "/healthz":
            writer.write(b"HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok")
        elif method in ("GET", "HEAD"):
            await static(writer, root, path, method == "HEAD")
        await writer.drain()
    except (asyncio.IncompleteReadError, ConnectionError):
        pass
    finally:
        try:
            writer.close()
        except RuntimeError:
            pass


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=int(os.environ.get("PORT", 8080)))
    ap.add_argument("--host", default=os.environ.get("HOST", "0.0.0.0"))
    default_root = os.path.join(HERE, "public")
    if not os.path.isdir(default_root):
        default_root = os.path.join(HERE, "..", "Builds", "Web")
    ap.add_argument("--root", default=os.environ.get("WEB_ROOT", default_root))
    a = ap.parse_args()
    root = os.path.abspath(a.root)

    async def run():
        server = await asyncio.start_server(lambda r, w: handle(r, w, root), a.host, a.port, limit=1 << 20)
        print("Heiliger Aal: http://%s:%d  (Spiel aus %s)" % (a.host, a.port, root), flush=True)
        async with server:
            await server.serve_forever()

    asyncio.run(run())


if __name__ == "__main__":
    main()
