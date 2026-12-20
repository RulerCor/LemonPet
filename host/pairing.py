"""LemonPet v1 pairing and device authorization for aiohttp hosts."""

import asyncio
import base64
import hashlib
import hmac
import ipaddress
import json
import logging
import re
import secrets
import socket
import sqlite3
import time
from urllib.parse import urlsplit

from aiohttp import web


LOCAL = "127.0.0.1"
PRIVATE = tuple(map(ipaddress.IPv4Network, ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10")))
TOKEN = re.compile(r"Bearer ([A-Za-z0-9_-]{43})")
ADMIN_METHODS = {"manage", "invite", "revoke", "disable"}


def _digest(token):
    return hashlib.sha256(token.encode("ascii")).hexdigest()


def _addresses():
    addresses = {ipaddress.IPv4Address(entry[4][0]) for entry in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET)}
    return sorted(str(address) for address in addresses if any(address in subnet for subnet in PRIVATE))


class Pairing:
    def __init__(self, database, admin_token, pin, port, list_addresses=_addresses):
        self.db = sqlite3.connect(database)
        self.db.row_factory = sqlite3.Row
        self.admin = _digest(admin_token)
        self.pin = pin
        self.port = port
        self.list_addresses = list_addresses
        self.ip = ""
        self.remote_site = None
        self.lock = asyncio.Lock()
        self.db.executescript("""
            CREATE TABLE IF NOT EXISTS device (id TEXT PRIMARY KEY, name TEXT NOT NULL,
                hash TEXT UNIQUE NOT NULL, at INTEGER NOT NULL, seen_at INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS invitation (id INTEGER PRIMARY KEY CHECK (id=1),
                hash TEXT NOT NULL, expires INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS listener (id INTEGER PRIMARY KEY CHECK (id=1), ip TEXT NOT NULL);
        """)

    async def attach(self, runner, tls):
        self.runner = runner
        self.tls = tls
        saved = self.db.execute("SELECT ip FROM listener WHERE id=1").fetchone()
        if saved and (saved["ip"] == LOCAL or saved["ip"] in self.list_addresses()):
            try:
                await self._listen(saved["ip"])
            except OSError:
                logging.getLogger(__name__).warning("Saved LemonPet listener could not bind")

    async def _listen(self, ip):
        if self.ip == ip:
            return
        candidate = None
        if ip != LOCAL:
            candidate = web.TCPSite(self.runner, ip, self.port, ssl_context=self.tls)
            try:
                await candidate.start()
            except OSError:
                await candidate.stop()
                raise
        if self.remote_site is not None:
            await self.remote_site.stop()
        self.remote_site, self.ip = candidate, ip

    def authenticate(self, request):
        match = TOKEN.fullmatch(request.headers.get("Authorization", ""))
        if not match:
            raise web.HTTPUnauthorized()
        digest = _digest(match[1])
        if hmac.compare_digest(self.admin, digest):
            if request.remote == LOCAL and request.transport.get_extra_info("sockname")[0] == LOCAL:
                return True
            raise web.HTTPUnauthorized()
        now = int(time.time() * 1000)
        with self.db:
            device = self.db.execute("SELECT id, seen_at FROM device WHERE hash=?", (digest,)).fetchone()
            if not device:
                raise web.HTTPUnauthorized()
            if now - device["seen_at"] >= 60000:
                self.db.execute("UPDATE device SET seen_at=? WHERE id=?", (now, device["id"]))
        return False

    def pair(self, request, body):
        match = TOKEN.fullmatch(request.headers.get("Authorization", ""))
        if not self.ip or not match:
            raise web.HTTPUnauthorized()
        name = body.get("name")
        if not isinstance(name, str) or not name.strip() or len(name) > 48 or not name.isprintable():
            raise web.HTTPBadRequest()
        now = int(time.time() * 1000)
        token = secrets.token_urlsafe(32)
        with self.db:
            used = self.db.execute("DELETE FROM invitation WHERE id=1 AND expires>=? AND hash=?", (now, _digest(match[1])))
            if used.rowcount != 1:
                raise web.HTTPUnauthorized()
            self.db.execute("INSERT INTO device VALUES (?, ?, ?, ?, ?)",
                            (secrets.token_hex(16), name.strip(), _digest(token), now, now))
        return {"token": token}

    async def manage(self, method, body, admin):
        if not admin:
            raise web.HTTPForbidden()
        if method == "manage":
            devices = self.db.execute("SELECT id, name, at, seen_at FROM device ORDER BY at DESC").fetchall()
            return {"addresses": self.list_addresses(), "ip": self.ip, "port": self.port,
                    "devices": [dict(device) for device in devices]}
        if method == "revoke":
            device_id = body.get("id")
            if not isinstance(device_id, str) or not re.fullmatch(r"[0-9a-f]{32}", device_id):
                raise web.HTTPBadRequest()
            with self.db:
                self.db.execute("DELETE FROM device WHERE id=?", (device_id,))
            return {}
        async with self.lock:
            if method == "disable":
                with self.db:
                    self.db.execute("DELETE FROM device")
                    self.db.execute("DELETE FROM invitation")
                    self.db.execute("DELETE FROM listener")
                if self.remote_site is not None:
                    await self.remote_site.stop()
                self.remote_site, self.ip = None, ""
                return {}
            ip, url = body.get("ip"), body.get("url")
            if ip != LOCAL and ip not in self.list_addresses():
                raise web.HTTPBadRequest()
            if not isinstance(url, str) or not re.fullmatch(r"https://[A-Za-z0-9.-]{1,253}:[1-9][0-9]{0,4}", url):
                raise web.HTTPBadRequest()
            try:
                if urlsplit(url).port is None:
                    raise ValueError()
                await self._listen(ip)
            except ValueError:
                raise web.HTTPBadRequest() from None
            except OSError:
                raise web.HTTPConflict(reason="Cannot listen on the selected IP") from None
            token = secrets.token_urlsafe(32)
            expiry = int(time.time() * 1000) + 300000
            with self.db:
                self.db.execute("INSERT OR REPLACE INTO listener VALUES (1, ?)", (ip,))
                self.db.execute("INSERT OR REPLACE INTO invitation VALUES (1, ?, ?)", (_digest(token), expiry))
            payload = json.dumps({"url": url, "pin": self.pin, "token": token}).encode("utf-8")
            return {"code": "lemonpet:" + base64.urlsafe_b64encode(payload).rstrip(b"=").decode("ascii"),
                    "expires_at": expiry}

    def close(self):
        self.db.close()
