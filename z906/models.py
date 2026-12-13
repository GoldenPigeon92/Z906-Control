"""Domain models: inputs, effects and the parsed status frame."""

from __future__ import annotations

from dataclasses import asdict, dataclass, field

from . import protocol as p

# Input number (as stored in the status frame, 1..6) -> human name.
INPUT_NAMES: dict[int, str] = {
    1: "trs-5.1",
    2: "rca-2.0",
    3: "optical-1",
    4: "optical-2",
    5: "coaxial",
    6: "aux",
}

INPUT_COMMANDS: dict[int, int] = {
    1: p.SELECT_INPUT_1,
    2: p.SELECT_INPUT_2,
    3: p.SELECT_INPUT_3,
    4: p.SELECT_INPUT_4,
    5: p.SELECT_INPUT_5,
    6: p.SELECT_INPUT_AUX,
}

_INPUT_ALIASES: dict[str, int] = {
    "1": 1, "trs": 1, "trs-5.1": 1,
    "2": 2, "rca": 2, "rca-2.0": 2,
    "3": 3, "optical-1": 3, "opt1": 3,
    "4": 4, "optical-2": 4, "opt2": 4,
    "5": 5, "coaxial": 5, "coax": 5,
    "6": 6, "aux": 6, "trs-2.0": 6,
}

# Effect id (as stored per input in the status frame) -> human name.
EFFECT_NAMES: dict[int, str] = {
    p.EFFECT_3D: "3d",
    p.EFFECT_21: "2.1",
    p.EFFECT_41: "4.1",
    p.EFFECT_NO: "none",
}

EFFECT_ID_BY_NAME: dict[str, int] = {name: effect for effect, name in EFFECT_NAMES.items()}

# Input number -> key used in Status.effects.
EFFECT_KEY_BY_INPUT: dict[int, str] = {
    1: "input_1",
    2: "input_2",
    3: "input_3",
    4: "input_4",
    5: "input_5",
    6: "aux",
}

EFFECT_COMMANDS: dict[int, int] = {
    p.EFFECT_3D: p.SELECT_EFFECT_3D,
    p.EFFECT_21: p.SELECT_EFFECT_21,
    p.EFFECT_41: p.SELECT_EFFECT_41,
    p.EFFECT_NO: p.SELECT_EFFECT_NO,
}

_EFFECT_ALIASES: dict[str, int] = {
    "3d": p.EFFECT_3D,
    "2.1": p.EFFECT_21,
    "4.1": p.EFFECT_41,
    "none": p.EFFECT_NO,
    "off": p.EFFECT_NO,
    "no": p.EFFECT_NO,
}

# Volume channels -> (status-frame offset, up command, down command).
CHANNELS: dict[str, tuple[int, int, int]] = {
    "main": (p.STATUS_MAIN_LEVEL, p.LEVEL_MAIN_UP, p.LEVEL_MAIN_DOWN),
    "rear": (p.STATUS_REAR_LEVEL, p.LEVEL_REAR_UP, p.LEVEL_REAR_DOWN),
    "center": (p.STATUS_CENTER_LEVEL, p.LEVEL_CENTER_UP, p.LEVEL_CENTER_DOWN),
    "sub": (p.STATUS_SUB_LEVEL, p.LEVEL_SUB_UP, p.LEVEL_SUB_DOWN),
}


class Z906Error(Exception):
    """Base error for protocol/transport problems."""


class UnknownValueError(Z906Error):
    """Raised when an input/effect/channel name is not recognised."""


class StatusFrameError(Z906Error):
    """Raised when a status frame is malformed."""


def parse_input(value: str) -> int:
    try:
        return _INPUT_ALIASES[value.strip().lower()]
    except KeyError as exc:
        raise UnknownValueError(f"unknown input {value!r}") from exc


def parse_effect(value: str) -> int:
    try:
        return _EFFECT_ALIASES[value.strip().lower()]
    except KeyError as exc:
        raise UnknownValueError(f"unknown effect {value!r}") from exc


def parse_channel(value: str) -> str:
    name = value.strip().lower()
    if name not in CHANNELS:
        raise UnknownValueError(f"unknown channel {value!r}")
    return name


def effect_name(effect_id: int) -> str:
    return EFFECT_NAMES.get(effect_id, "none")


@dataclass
class Status:
    main_level: int
    rear_level: int
    center_level: int
    sub_level: int
    current_input: int
    current_input_name: str
    mute: bool
    effects: dict[str, str] = field(default_factory=dict)
    signal_status: int = 0
    standby: bool = False
    auto_standby: bool = True
    raw_frame: str = ""

    def to_dict(self) -> dict:
        return asdict(self)


def parse_status(frame: bytes) -> Status:
    """Decode a raw status frame. The caller is expected to have validated
    the LRC already (see SerialClient.fetch_status)."""
    if len(frame) < p.STATUS_AUTO_STANDBY + 2:
        raise StatusFrameError(f"status frame too short ({len(frame)} bytes)")
    if frame[p.STATUS_STX] != p.EXP_STX:
        raise StatusFrameError(f"bad STX 0x{frame[p.STATUS_STX]:02X}")
    if frame[p.STATUS_MODEL] != p.EXP_MODEL_STATUS:
        raise StatusFrameError(f"bad model 0x{frame[p.STATUS_MODEL]:02X}")

    current_input = frame[p.STATUS_CURRENT_INPUT] + 1
    effects = {
        "input_1": effect_name(frame[p.STATUS_FX_INPUT1]),
        "input_2": effect_name(frame[p.STATUS_FX_INPUT2]),
        "input_3": effect_name(frame[p.STATUS_FX_INPUT3]),
        "input_4": effect_name(frame[p.STATUS_FX_INPUT4]),
        "input_5": effect_name(frame[p.STATUS_FX_INPUT5]),
        "aux": effect_name(frame[p.STATUS_FX_INPUT_AUX]),
    }

    return Status(
        main_level=frame[p.STATUS_MAIN_LEVEL],
        rear_level=frame[p.STATUS_REAR_LEVEL],
        center_level=frame[p.STATUS_CENTER_LEVEL],
        sub_level=frame[p.STATUS_SUB_LEVEL],
        current_input=current_input,
        current_input_name=INPUT_NAMES.get(current_input, "unknown"),
        mute=frame[p.STATUS_MUTE_FLAG] != 0,
        effects=effects,
        signal_status=frame[p.STATUS_SPDIF_STATUS],
        standby=frame[p.STATUS_STANDBY] != 0,
        auto_standby=frame[p.STATUS_AUTO_STANDBY] == 0,
        raw_frame=format_hex(frame),
    )


def format_hex(data: bytes) -> str:
    return " ".join(f"{byte:02X}" for byte in data)
