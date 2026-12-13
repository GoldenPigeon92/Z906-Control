"""High-level, frontend-facing operations on top of a serial (or mock) client.

The controller keeps a cached status snapshot so HTTP/WebSocket handlers do
not each have to hit the serial port. Composite operations (e.g. relative
volume) hold a lock so they stay atomic across the shared connection.

Mute note: this Z906 firmware ignores the protocol's mute bytes (0x38/0x39),
so mute is implemented in software by stashing the master level and setting it
to 0. Unmuting restores the previous level.
"""

from __future__ import annotations

import threading
import time

from . import protocol as p
from .models import (
    CHANNELS,
    EFFECT_COMMANDS,
    EFFECT_ID_BY_NAME,
    EFFECT_KEY_BY_INPUT,
    INPUT_COMMANDS,
    Status,
    parse_channel,
    parse_effect,
    parse_input,
)

_FALLBACK_MAIN = 25


class Z906Controller:
    def __init__(self, client) -> None:
        self.client = client
        self._lock = threading.RLock()
        self._cached: Status | None = None
        self._muted = False
        self._saved_main: int | None = None

    # -- status ------------------------------------------------------------

    @property
    def last_status(self) -> Status | None:
        return self._cached

    def refresh(self) -> Status:
        with self._lock:
            status = self.client.fetch_status()
            status.mute = self._muted
            self._cached = status
            return status

    def temperature(self) -> int:
        return self.client.main_temp()

    # -- power / mute ------------------------------------------------------

    def _current_effect_command(self, status: Status | None = None) -> int:
        """Effect command byte for the currently selected input."""
        status = status or self._cached or self.client.fetch_status()
        key = EFFECT_KEY_BY_INPUT.get(status.current_input)
        name = status.effects.get(key, "none") if key else "none"
        effect_id = EFFECT_ID_BY_NAME.get(name, p.EFFECT_NO)
        return EFFECT_COMMANDS[effect_id]

    def _refresh_retry(self, attempts: int = 6, delay: float = 0.4) -> Status:
        last: Exception | None = None
        for _ in range(attempts):
            try:
                return self.refresh()
            except Exception as exc:  # amp still waking up
                last = exc
                time.sleep(delay)
        assert last is not None
        raise last

    def ensure_audio(self) -> None:
        """Re-assert the current input's effect so the DSP routes audio.

        Needed after a wake via the single-byte path or after the amp was
        power-cycled: it can be on and unmuted yet silent until an effect is
        selected for the active input.
        """
        with self._lock:
            try:
                command = self._current_effect_command()
                self.client.send_command(command)
            except Exception:
                pass

    def _fade_in_level(self, target: int) -> None:
        """Ramp the master level up in a few steps instead of jumping."""
        if target <= 0:
            return
        step = max(1, target // 3)
        level = 0
        while level < target:
            level = min(target, level + step)
            self.client.set_level(p.STATUS_MAIN_LEVEL, level)
            time.sleep(0.05)

    def set_power(self, on: bool) -> Status:
        with self._lock:
            if on:
                # Soft start: pull the master level to 0 while the amp is still
                # in standby, wake it, let the power stage settle, only then
                # route audio and fade back up to the previous level.
                status = self.client.fetch_status()
                effect = self._current_effect_command(status)
                restore = 0 if self._muted else status.main_level

                if restore > 0:
                    try:
                        self.client.set_level(p.STATUS_MAIN_LEVEL, 0)
                        time.sleep(0.05)
                    except Exception:
                        pass

                self.client.power_on(effect)
                self._refresh_retry()

                if restore > 0:
                    try:
                        self.client.set_level(p.STATUS_MAIN_LEVEL, 0)
                    except Exception:
                        pass

                # Give the end stage a moment to stabilise before unmuting.
                time.sleep(0.35)

                try:
                    self.client.send_command(effect)
                except Exception:
                    pass

                self._fade_in_level(restore)
                return self.refresh()
            self.client.power_off()
            return self.refresh()

    def set_mute(self, on: bool) -> Status:
        with self._lock:
            if on and not self._muted:
                current = self._cached or self.client.fetch_status()
                self._saved_main = current.main_level if current.main_level > 0 else _FALLBACK_MAIN
                self.client.set_level(p.STATUS_MAIN_LEVEL, 0)
                self._muted = True
            elif not on and self._muted:
                restore = self._saved_main if self._saved_main is not None else _FALLBACK_MAIN
                self.client.set_level(p.STATUS_MAIN_LEVEL, restore)
                self._saved_main = None
                self._muted = False
            return self.refresh()

    # -- input / effect ----------------------------------------------------

    def set_input(self, name: str) -> Status:
        command = INPUT_COMMANDS[parse_input(name)]
        with self._lock:
            self.client.send_command(command)
            return self.refresh()

    def set_effect(self, name: str) -> Status:
        command = EFFECT_COMMANDS[parse_effect(name)]
        with self._lock:
            self.client.send_command(command)
            return self.refresh()

    # -- volume ------------------------------------------------------------

    def set_volume(self, channel: str, level: int) -> Status:
        name = parse_channel(channel)
        offset = CHANNELS[name][0]
        with self._lock:
            # Touching the master slider while muted counts as unmuting.
            if name == "main" and self._muted and level > 0:
                self._muted = False
                self._saved_main = None
            self.client.set_level(offset, level)
            return self.refresh()

    def adjust_volume(self, channel: str, delta: int) -> Status:
        name = parse_channel(channel)
        _, up, down = CHANNELS[name]
        command = up if delta > 0 else down
        with self._lock:
            if name == "main" and self._muted and delta > 0:
                self._muted = False
                self._saved_main = None
            for _ in range(abs(delta)):
                self.client.send_command(command)
            return self.refresh()

    # -- shutdown ----------------------------------------------------------

    def shutdown(self) -> None:
        """Restore levels if muted, then persist state to EEPROM."""
        with self._lock:
            if self._muted:
                restore = self._saved_main if self._saved_main is not None else _FALLBACK_MAIN
                try:
                    self.client.set_level(p.STATUS_MAIN_LEVEL, restore)
                except Exception:
                    pass
                self._muted = False
                self._saved_main = None
            try:
                self.client.save_settings()
            except Exception:
                pass
