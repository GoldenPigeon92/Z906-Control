"""FastAPI backend for the Z906 controller.

Exposes a REST API plus a WebSocket that pushes live status updates. Runs on
the Raspberry Pi against ``/dev/serial0``; set ``Z906_MOCK=1`` to run anywhere
else with an in-memory simulator.
"""

from __future__ import annotations

import asyncio
import json
import logging
import os
from contextlib import asynccontextmanager, suppress
from pathlib import Path
from urllib.parse import urlparse

from fastapi import FastAPI, HTTPException, WebSocket, WebSocketDisconnect
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import RedirectResponse
from fastapi.staticfiles import StaticFiles

from z906 import MockClient, SerialClient, Z906Controller
from z906.models import UnknownValueError, Z906Error

from .schemas import (
    EffectRequest,
    InputRequest,
    MuteRequest,
    PowerRequest,
    ServerUrlRequest,
    VolumeRequest,
)

logging.basicConfig(
    level=os.getenv("Z906_LOG_LEVEL", "INFO").upper(),
    format="%(asctime)s %(levelname)s %(name)s: %(message)s",
)
log = logging.getLogger("z906.server")

POLL_INTERVAL = float(os.getenv("Z906_POLL", "1.0"))
UI_DIR = Path(os.getenv("Z906_UI_DIR", "/home/kevinknickfisch/z906-control/ui"))
CONFIG_FILE = Path(os.getenv("Z906_CONFIG_FILE", Path(__file__).resolve().parent.parent / "config.json"))
VERSION_FILE = Path(__file__).resolve().parent.parent / "VERSION"
APP_VERSION = VERSION_FILE.read_text(encoding="utf-8").strip() if VERSION_FILE.is_file() else "0.0.0"


def _normalize_server_url(value: str) -> str:
    url = (value or "").strip()
    if not url:
        raise HTTPException(status_code=400, detail="server_url must not be empty")
    if "://" not in url:
        url = "http://" + url
    parsed = urlparse(url)
    if parsed.scheme not in {"http", "https"} or not parsed.netloc:
        raise HTTPException(status_code=400, detail="invalid server_url")
    return f"{parsed.scheme}://{parsed.netloc}".rstrip("/")


def _read_server_url() -> str:
    try:
        data = json.loads(CONFIG_FILE.read_text(encoding="utf-8"))
        value = data.get("server_url", "")
        return _normalize_server_url(value) if value else ""
    except (OSError, ValueError, TypeError, AttributeError):
        return ""


def _write_server_url(value: str) -> str:
    url = _normalize_server_url(value)
    CONFIG_FILE.parent.mkdir(parents=True, exist_ok=True)
    CONFIG_FILE.write_text(json.dumps({"server_url": url}, indent=2) + "\n", encoding="utf-8")
    return url


def _build_client():
    if os.getenv("Z906_MOCK", "0").lower() in {"1", "true", "yes", "on"}:
        log.info("using mock client (no hardware)")
        return MockClient()
    device = os.getenv("Z906_DEVICE", "/dev/serial0")
    timeout = float(os.getenv("Z906_TIMEOUT", "1.0"))
    log.info("using serial client on %s", device)
    return SerialClient(device, timeout=timeout)


controller = Z906Controller(_build_client())


class ConnectionManager:
    def __init__(self) -> None:
        self._active: set[WebSocket] = set()
        self._lock = asyncio.Lock()

    async def connect(self, websocket: WebSocket) -> None:
        await websocket.accept()
        async with self._lock:
            self._active.add(websocket)

    async def disconnect(self, websocket: WebSocket) -> None:
        async with self._lock:
            self._active.discard(websocket)

    async def broadcast(self, message: dict) -> None:
        async with self._lock:
            targets = list(self._active)
        for websocket in targets:
            try:
                await websocket.send_json(message)
            except Exception:
                await self.disconnect(websocket)


manager = ConnectionManager()


async def _poll_loop() -> None:
    loop = asyncio.get_running_loop()
    while True:
        try:
            status = await loop.run_in_executor(None, controller.refresh)
            await manager.broadcast({"type": "status", "data": status.to_dict()})
        except asyncio.CancelledError:
            raise
        except Exception as exc:  # keep polling, report the problem
            await manager.broadcast({"type": "error", "message": str(exc)})
        await asyncio.sleep(POLL_INTERVAL)


@asynccontextmanager
async def lifespan(_: FastAPI):
    try:
        controller.client.open()
        log.info("serial link ready")
        await asyncio.get_running_loop().run_in_executor(None, controller.ensure_audio)
        log.info("audio routing asserted")
    except Exception as exc:
        log.warning("serial open failed (will retry on demand): %s", exc)
    task = asyncio.create_task(_poll_loop())
    try:
        yield
    finally:
        task.cancel()
        with suppress(asyncio.CancelledError):
            await task
        with suppress(Exception):
            controller.shutdown()
        controller.client.close()


app = FastAPI(title="Z906 Control", version=APP_VERSION, lifespan=lifespan)

_origins = [o.strip() for o in os.getenv("Z906_CORS_ORIGINS", "*").split(",") if o.strip()]
app.add_middleware(
    CORSMiddleware,
    allow_origins=_origins,
    allow_credentials=False,
    allow_methods=["*"],
    allow_headers=["*"],
)

if UI_DIR.is_dir():
    app.mount("/ui", StaticFiles(directory=UI_DIR, html=True), name="ui")


def _run(func, *args):
    try:
        return func(*args)
    except UnknownValueError as exc:
        raise HTTPException(status_code=400, detail=str(exc)) from exc
    except Z906Error as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except Exception as exc:  # noqa: BLE001 - surface as 500 for the client
        raise HTTPException(status_code=500, detail=str(exc)) from exc


@app.get("/", tags=["meta"])
def root() -> object:
    if UI_DIR.is_dir():
        return RedirectResponse(url="/ui/")
    return {"name": "Z906 Control API", "docs": "/docs", "websocket": "/ws/status"}


@app.get("/api/health", tags=["meta"])
def health() -> dict:
    return {"ok": True, "device": controller.client.device}


@app.get("/api/version", tags=["meta"])
def version() -> dict:
    return {"name": "Z906 Control", "version": APP_VERSION}


@app.get("/api/settings", tags=["meta"])
def get_settings() -> dict:
    return {"server_url": _read_server_url()}


@app.post("/api/settings", tags=["meta"])
def set_settings(body: ServerUrlRequest) -> dict:
    return {"server_url": _write_server_url(body.server_url)}


@app.get("/api/status", tags=["status"])
def get_status() -> dict:
    return _run(controller.refresh).to_dict()


@app.post("/api/refresh", tags=["status"])
def refresh() -> dict:
    return _run(controller.refresh).to_dict()


@app.get("/api/temp", tags=["status"])
def get_temp() -> dict:
    return {"temperature": _run(controller.temperature)}


@app.post("/api/power", tags=["control"])
def set_power(body: PowerRequest) -> dict:
    return _run(controller.set_power, body.on).to_dict()


@app.post("/api/mute", tags=["control"])
def set_mute(body: MuteRequest) -> dict:
    return _run(controller.set_mute, body.on).to_dict()


@app.post("/api/input", tags=["control"])
def set_input(body: InputRequest) -> dict:
    return _run(controller.set_input, body.input).to_dict()


@app.post("/api/effect", tags=["control"])
def set_effect(body: EffectRequest) -> dict:
    return _run(controller.set_effect, body.effect).to_dict()


@app.post("/api/volume", tags=["control"])
def set_volume(body: VolumeRequest) -> dict:
    if body.level is not None:
        return _run(controller.set_volume, body.channel, body.level).to_dict()
    return _run(controller.adjust_volume, body.channel, body.delta).to_dict()


@app.websocket("/ws/status")
async def websocket_status(websocket: WebSocket) -> None:
    await manager.connect(websocket)
    try:
        cached = controller.last_status
        if cached is not None:
            await websocket.send_json({"type": "status", "data": cached.to_dict()})
        while True:
            await websocket.receive_text()
    except WebSocketDisconnect:
        await manager.disconnect(websocket)
    except Exception:
        await manager.disconnect(websocket)


if __name__ == "__main__":
    import uvicorn

    uvicorn.run(
        app,
        host=os.getenv("Z906_HOST", "0.0.0.0"),
        port=int(os.getenv("Z906_PORT", "8086")),
    )
