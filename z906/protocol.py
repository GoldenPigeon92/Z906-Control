"""Logitech Z906 console serial protocol constants.

The Z906 main board exposes a 3.3V TTL-serial interface on its DE-15 console
connector: 57600 baud, 8 data bits, **odd** parity, 1 stop bit (8O1).

Constants and frame layout are ported from the MIT-licensed
Ficik/z906-controller project, which in turn builds on zarpli/Logitech-Z906
and nomis/logitech-z906. Keeping the byte values in one place makes the rest
of the codebase readable.
"""

from __future__ import annotations

# --- Wire settings ---------------------------------------------------------

BAUD_RATE = 57600
DEFAULT_TIMEOUT = 1.0  # seconds
MAX_VOLUME = 43  # every level (main/rear/center/sub) is clamped to 0..43

# --- Frame lengths ---------------------------------------------------------

STATUS_HEADER_LEN = 3  # STX, MODEL, LEN
STATUS_FRAME_MAX_LEN = 0x20
ACK_FRAME_LEN = 0x05
TEMP_FRAME_LEN = 0x0A

# --- Single-byte commands --------------------------------------------------

SELECT_INPUT_1 = 0x02
SELECT_INPUT_2 = 0x05
SELECT_INPUT_3 = 0x03
SELECT_INPUT_4 = 0x04
SELECT_INPUT_5 = 0x06
SELECT_INPUT_AUX = 0x07

LEVEL_MAIN_UP = 0x08
LEVEL_MAIN_DOWN = 0x09
LEVEL_SUB_UP = 0x0A
LEVEL_SUB_DOWN = 0x0B
LEVEL_CENTER_UP = 0x0C
LEVEL_CENTER_DOWN = 0x0D
LEVEL_REAR_UP = 0x0E
LEVEL_REAR_DOWN = 0x0F

PWM_OFF = 0x10
PWM_ON = 0x11

SELECT_EFFECT_3D = 0x14
SELECT_EFFECT_41 = 0x15
SELECT_EFFECT_21 = 0x16
SELECT_EFFECT_NO = 0x35

EEPROM_SAVE = 0x36

MUTE_ON = 0x38
MUTE_OFF = 0x39

BLOCK_INPUTS = 0x22
RESET_PWRUP_TIME = 0x30
NO_BLOCK_INPUTS = 0x33

# --- Status-frame field offsets -------------------------------------------

STATUS_STX = 0x00
STATUS_MODEL = 0x01
STATUS_LENGTH = 0x02
STATUS_MAIN_LEVEL = 0x03
STATUS_REAR_LEVEL = 0x04
STATUS_CENTER_LEVEL = 0x05
STATUS_SUB_LEVEL = 0x06
STATUS_CURRENT_INPUT = 0x07
STATUS_MUTE_FLAG = 0x08
STATUS_FX_INPUT4 = 0x09
STATUS_FX_INPUT5 = 0x0A
STATUS_FX_INPUT2 = 0x0B
STATUS_FX_INPUT_AUX = 0x0C
STATUS_FX_INPUT1 = 0x0D
STATUS_FX_INPUT3 = 0x0E
STATUS_SPDIF_STATUS = 0x0F
STATUS_STANDBY = 0x14
STATUS_AUTO_STANDBY = 0x16

# --- Query commands --------------------------------------------------------

GET_INPUT_GAIN = 0x2F
GET_TEMP = 0x25
GET_PWRUP_TIME = 0x31
GET_STATUS = 0x34

# --- Expected magic bytes --------------------------------------------------

EXP_STX = 0xAA
EXP_MODEL_STATUS = 0x0A
EXP_MODEL_TEMP = 0x0C

# --- Effect IDs as encoded per input in the status frame ------------------

EFFECT_3D = 0x00
EFFECT_21 = 0x01
EFFECT_41 = 0x02
EFFECT_NO = 0x03

# --- Signal-status speaker mask bits --------------------------------------

SPK_NONE = 0x00
SPK_ALL = 0xFF
SPK_FR = 0x01
SPK_FL = 0x10
SPK_RR = 0x02
SPK_RL = 0x08
SPK_CENTER = 0x04
SPK_SUB = 0x20


def lrc(frame: bytes | bytearray) -> int:
    """Longitudinal redundancy check used for status writes.

    Mirrors the Arduino reference implementation: skip the first and last
    byte and subtract the rest (mod 256).
    """
    checksum = 0
    for byte in frame[1:-1]:
        checksum = (checksum - byte) & 0xFF
    return checksum
