"""In-memory stand-in for SerialClient.

Lets the backend run on a development machine (or CI) without a Raspberry Pi
attached. Implements the same public surface as ``SerialClient`` and emulates
just enough of the protocol to exercise the whole API and WebSocket flow.

Set ``Z906_MOCK=1`` to use it.
"""

from __future__ import annotations

import threading

from . import protocol as p
from .models import (
    CHANNELS,
    EFFECT_COMMANDS,
    INPUT_COMMANDS,
    INPUT_NAMES,
    Status,
    effect_name,
)

_INPUT_BY_COMMAND = {cmd: num for num, cmd in INPUT_COMMANDS.items()}
_EFFECT_BY_COMMAND = {cmd: eid for eid, cmd in EFFECT_COMMANDS.items()}
_CHANNEL_BY_UP = {up: name for name, (_, up, _) in CHANNELS.items()}
_CHANNEL_BY_DOWN = {down: name for name, (_, _, down) in CHANNELS.items()}


class MockClient:
    def __init__(self, device: str = "mock", timeout: float = p.DEFAULT_TIMEOUT) -> None:
        self.device = device
        self.timeout = timeout
        self._lock = threading.RLock()
        self._levels = {"main": 25, "rear": 25, "center": 25, "sub": 20}
        self._current_input = 3  # optical-1
        self._effects = {num: p.EFFECT_NO for num in range(1, 7)}
        self._mute = False
        self._standby = False
        self._temp = 31

    def open(self) -> "MockClient":
        return self

    def close(self) -> None:
        return None

    def __enter__(self) -> "MockClient":
        return self

    def __exit__(self, *exc_info) -> None:
        return None

    def _build_status(self) -> Status:
        effects = {
            "input_1": effect_name(self._effects[1]),
            "input_2": effect_name(self._effects[2]),
            "input_3": effect_name(self._effects[3]),
            "input_4": effect_name(self._effects[4]),
            "input_5": effect_name(self._effects[5]),
            "aux": effect_name(self._effects[6]),
        }
        return Status(
            main_level=self._levels["main"],
            rear_level=self._levels["rear"],
            center_level=self._levels["center"],
            sub_level=self._levels["sub"],
            current_input=self._current_input,
            current_input_name=INPUT_NAMES.get(self._current_input, "unknown"),
            mute=self._mute,
            effects=effects,
            signal_status=0xFF,
            standby=self._standby,
            auto_standby=True,
            raw_frame="MOCK",
        )

    def fetch_status(self) -> Status:
        with self._lock:
            return self._build_status()

    def send_command(self, command: int) -> int:
        with self._lock:
            if command in _INPUT_BY_COMMAND:
                self._current_input = _INPUT_BY_COMMAND[command]
            elif command in _EFFECT_BY_COMMAND:
                self._effects[self._current_input] = _EFFECT_BY_COMMAND[command]
            elif command == p.MUTE_ON:
                self._mute = True
            elif command == p.MUTE_OFF:
                self._mute = False
            elif command in _CHANNEL_BY_UP:
                self._bump(_CHANNEL_BY_UP[command], +1)
            elif command in _CHANNEL_BY_DOWN:
                self._bump(_CHANNEL_BY_DOWN[command], -1)
            elif command == p.PWM_ON:
                self._standby = False
            elif command == p.PWM_OFF:
                self._standby = True
            return command & 0xFF

    def _bump(self, channel: str, delta: int) -> None:
        self._levels[channel] = max(0, min(p.MAX_VOLUME, self._levels[channel] + delta))

    def set_level(self, offset: int, value: int) -> None:
        with self._lock:
            for name, (idx, _, _) in CHANNELS.items():
                if idx == offset:
                    self._levels[name] = max(0, min(p.MAX_VOLUME, value))
                    return

    def power_on(self, effect: int = p.SELECT_EFFECT_NO) -> None:
        with self._lock:
            self._standby = False

    def power_off(self) -> None:
        with self._lock:
            self._standby = True

    def save_settings(self) -> None:
        return None

    def main_temp(self) -> int:
        return self._temp
