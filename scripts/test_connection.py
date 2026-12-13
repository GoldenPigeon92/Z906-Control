#!/usr/bin/env python3
"""Quick hardware smoke test for the Z906 on a Raspberry Pi.

Run from the project root (or anywhere):

    python scripts/test_connection.py
    python scripts/test_connection.py --device /dev/ttyAMA0

Prints the parsed status frame and the main temperature sensor reading.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from z906 import SerialClient, Z906Error  # noqa: E402
from z906.models import format_hex  # noqa: E402


def main() -> int:
    parser = argparse.ArgumentParser(description="Z906 serial smoke test")
    parser.add_argument("--device", default="/dev/serial0", help="serial device")
    args = parser.parse_args()

    client = SerialClient(args.device)
    try:
        client.open()
        print(f"Opened {args.device}")
        status = client.fetch_status()
        print("Status:")
        print(f"  input        : {status.current_input_name} ({status.current_input})")
        print(f"  volume main  : {status.main_level}")
        print(f"  volume rear  : {status.rear_level}")
        print(f"  volume center: {status.center_level}")
        print(f"  volume sub   : {status.sub_level}")
        print(f"  mute         : {status.mute}")
        print(f"  standby      : {status.standby}")
        print(f"  auto-standby : {status.auto_standby}")
        print(f"  effects      : {status.effects}")
        print(f"  signal       : 0x{status.signal_status:02X}")
        print(f"  raw frame    : {status.raw_frame}")
        try:
            print(f"  temperature  : {client.main_temp()}")
        except Z906Error as exc:
            print(f"  temperature  : unavailable ({exc})")
    except Z906Error as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1
    except Exception as exc:  # noqa: BLE001
        print(f"Serial error: {exc}", file=sys.stderr)
        return 1
    finally:
        client.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
