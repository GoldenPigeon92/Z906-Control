"""Blocking serial client for the Z906 console port.

One client owns the serial device. All public methods are serialised with a
re-entrant lock, so the FastAPI thread-pool can call them concurrently without
interleaving bytes on the wire.
"""

from __future__ import annotations

import threading
import time

import serial

from . import protocol as p
from .models import Status, StatusFrameError, Z906Error, parse_status


class SerialClient:
    def __init__(self, device: str, timeout: float = p.DEFAULT_TIMEOUT) -> None:
        self.device = device
        self.timeout = timeout
        self._ser: serial.Serial | None = None
        self._lock = threading.RLock()

    # -- lifecycle ---------------------------------------------------------

    def open(self) -> "SerialClient":
        if self._ser is not None and self._ser.is_open:
            return self
        self._ser = serial.Serial(
            port=self.device,
            baudrate=p.BAUD_RATE,
            bytesize=serial.EIGHTBITS,
            parity=serial.PARITY_ODD,
            stopbits=serial.STOPBITS_ONE,
            timeout=self.timeout,
        )
        return self

    def close(self) -> None:
        with self._lock:
            if self._ser is not None and self._ser.is_open:
                self._ser.close()
            self._ser = None

    def __enter__(self) -> "SerialClient":
        return self.open()

    def __exit__(self, *exc_info) -> None:
        self.close()

    def _ensure_open(self) -> serial.Serial:
        if self._ser is None or not self._ser.is_open:
            self.open()
        assert self._ser is not None
        return self._ser

    # -- low level ---------------------------------------------------------

    def _drain(self) -> None:
        ser = self._ensure_open()
        previous = ser.timeout
        ser.timeout = 0.01
        try:
            while ser.read(64):
                pass
        finally:
            ser.timeout = previous

    def _read_exact(self, count: int) -> bytes:
        ser = self._ensure_open()
        buf = bytearray()
        deadline = time.monotonic() + self.timeout + 0.5
        while len(buf) < count:
            if time.monotonic() > deadline:
                raise Z906Error(
                    f"serial read timeout after {len(buf)}/{count} bytes"
                )
            chunk = ser.read(count - len(buf))
            if chunk:
                buf.extend(chunk)
        return bytes(buf)

    def _fetch_status_frame(self) -> bytes:
        ser = self._ensure_open()
        self._drain()
        ser.write(bytes([p.GET_STATUS]))
        header = self._read_exact(p.STATUS_HEADER_LEN)
        if header[p.STATUS_STX] != p.EXP_STX:
            raise StatusFrameError(f"bad STX 0x{header[p.STATUS_STX]:02X}")
        if header[p.STATUS_MODEL] != p.EXP_MODEL_STATUS:
            raise StatusFrameError(f"bad model 0x{header[p.STATUS_MODEL]:02X}")
        payload_len = header[p.STATUS_LENGTH]
        total_len = payload_len + 4
        if total_len > p.STATUS_FRAME_MAX_LEN:
            raise StatusFrameError(
                f"payload length {payload_len} exceeds cap "
                f"{p.STATUS_FRAME_MAX_LEN - 4}"
            )
        rest = self._read_exact(payload_len + 1)  # payload + LRC
        return header + rest

    # -- public protocol operations ---------------------------------------

    def fetch_status(self) -> Status:
        with self._lock:
            frame = self._fetch_status_frame()
            expected = p.lrc(frame)
            if frame[-1] != expected:
                raise StatusFrameError(
                    f"bad LRC 0x{frame[-1]:02X} (want 0x{expected:02X})"
                )
            return parse_status(frame)

    def send_command(self, command: int) -> int:
        """Send a single-byte command, return the single-byte ack."""
        with self._lock:
            ser = self._ensure_open()
            self._drain()
            ser.write(bytes([command]))
            return self._read_exact(1)[0]

    def set_level(self, offset: int, value: int) -> None:
        """Absolute write of one volume channel via a status-frame echo."""
        if not p.STATUS_MAIN_LEVEL <= offset <= p.STATUS_SUB_LEVEL:
            raise Z906Error(f"offset 0x{offset:02X} is not a writable level")
        value = max(0, min(p.MAX_VOLUME, value))
        with self._lock:
            ser = self._ensure_open()
            frame = bytearray(self._fetch_status_frame())
            if offset >= len(frame) - 1:
                raise StatusFrameError(
                    f"offset 0x{offset:02X} outside frame (len {len(frame)})"
                )
            frame[offset] = value
            frame[-1] = p.lrc(frame)
            ser.write(frame)
            self._read_exact(p.ACK_FRAME_LEN)

    def power_on(self, effect: int = p.SELECT_EFFECT_NO) -> None:
        """Full wake sequence: ``11 11 <effect> 39 38 30 39``.

        The single-byte ``0x11`` wakes the logic on some firmwares but leaves
        the DSP without an active effect, so the amp stays silent even though
        the status frame reports it as on. The multi-byte sequence (plus the
        effect byte) restores audio routing; the caller re-asserts the effect
        once the amp answers again.
        """
        with self._lock:
            ser = self._ensure_open()
            self._drain()
            ser.write(
                bytes(
                    [
                        p.PWM_ON,
                        p.PWM_ON,
                        effect,
                        p.MUTE_OFF,
                        p.MUTE_ON,
                        0x30,
                        p.MUTE_OFF,
                    ]
                )
            )
            time.sleep(0.25)
            self._drain()

    def power_off(self) -> None:
        # PWM_OFF (0x10) sets the standby flag on this firmware; the
        # 30 37 36 sequence is a no-op here.
        with self._lock:
            self.send_command(p.PWM_OFF)
            time.sleep(0.3)

    def save_settings(self) -> None:
        with self._lock:
            ser = self._ensure_open()
            self._drain()
            ser.write(bytes([p.EEPROM_SAVE]))
            time.sleep(0.1)
            self._drain()

    def main_temp(self) -> int:
        with self._lock:
            ser = self._ensure_open()
            self._drain()
            ser.write(bytes([p.GET_TEMP]))
            frame = self._read_exact(p.TEMP_FRAME_LEN)
            if frame[0] != p.GET_TEMP:
                raise StatusFrameError(f"temp frame missing echo: 0x{frame[0]:02X}")
            if frame[1] != p.EXP_STX or frame[2] != p.EXP_MODEL_TEMP:
                raise StatusFrameError(
                    f"temp frame bad header 0x{frame[1]:02X} 0x{frame[2]:02X}"
                )
            return frame[7]
