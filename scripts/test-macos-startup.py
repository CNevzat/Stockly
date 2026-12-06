#!/usr/bin/env python3
"""Check native macOS startup with isolated data; requires an active desktop display."""
import argparse
import ctypes
import os
from pathlib import Path
import platform
import subprocess
import sys
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--app", type=Path, help="Path to Stockly.app")
    args = parser.parse_args()
    if sys.platform != "darwin":
        print("This check requires macOS.", file=sys.stderr)
        return 2
    graphics = ctypes.CDLL("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")
    graphics.CGGetActiveDisplayList.argtypes = [ctypes.c_uint32, ctypes.POINTER(ctypes.c_uint32), ctypes.POINTER(ctypes.c_uint32)]
    graphics.CGGetActiveDisplayList.restype = ctypes.c_int32
    count = ctypes.c_uint32()
    result = graphics.CGGetActiveDisplayList(0, None, ctypes.byref(count))
    if result != 0 or count.value == 0:
        print(f"NOT VERIFIED: no active desktop display (CoreGraphics result={result}, displays={count.value}). "
              "Run this check in an unlocked macOS desktop session. Headless UI tests do not verify native startup.", file=sys.stderr)
        return 2
    rid = "osx-arm64" if platform.machine() == "arm64" else "osx-x64"
    root = Path(__file__).resolve().parent.parent
    app = args.app or root / "artifacts" / rid / "Stockly.app"
    executable = app.resolve() / "Contents" / "MacOS" / "Stockly.Desktop"
    if not executable.is_file():
        print(f"Application not found: {executable}. Build the macOS package first.", file=sys.stderr)
        return 2
    with tempfile.TemporaryDirectory(prefix="stockly-startup-") as directory:
        env = os.environ.copy()
        env["STOCKLY_DATA_DIR"] = directory
        with tempfile.TemporaryFile(mode="w+") as log:
            process = subprocess.Popen([str(executable)], env=env, stdout=log, stderr=log)
            try:
                try:
                    code = process.wait(timeout=5)
                    log.seek(0)
                    print(log.read(), file=sys.stderr)
                    print(f"FAILED: application exited before 5 seconds (exit={code}).", file=sys.stderr)
                    return 1
                except subprocess.TimeoutExpired:
                    print("PASSED: native application stayed running for 5 seconds with isolated data. "
                          "This does not test file pickers or user workflows.")
                    return 0
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()


if __name__ == "__main__":
    raise SystemExit(main())
