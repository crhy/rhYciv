#!/usr/bin/env python3
r"""The texture-leak check must find the built program on every platform (#203 CI).

The Windows CI job ran 1065 tests and then failed on
`RaylibUI\bin\Debug\net9.0\RaylibUI not found`, because the apphost is
RaylibUI.exe there. This pins the name selection for both platforms with stub
programs, pins that a missing program is reported with the directory it looked
in, and runs two stubs through the real parser: one that stays flat and one that
grows every cycle.

Stub programs only, no X server and no .NET needed; exits non-zero on failure.
"""

from __future__ import annotations

import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import texture_leak_check as tlc  # noqa: E402

def transcript(unload: bool) -> str:
    lines = []
    for i in range(1, 9):
        lines.append(f"TEXTURE: [ID {i}] Texture loaded successfully (64x64)")
        if unload:
            lines.append(f"TEXTURE: [ID {i}] Unloaded")
        lines.append(f"texture-churn: cycle {i}")
    return "\\n".join(lines)


def make_stub(directory: Path, name: str, transcript: str) -> Path:
    """A program carrying the exact built name, printing the transcript and exiting.

    Python reads it whatever the extension is, so the same stub stands in for
    RaylibUI on Linux and RaylibUI.exe on Windows.
    """
    path = directory / name
    path.write_text("import sys\n"
                    f"sys.stdout.write('{transcript}\\n')\n")
    return path


def run_stub(stub: Path) -> tuple[list[int], int]:
    proc = subprocess.Popen([sys.executable, str(stub)],
                            stdout=subprocess.PIPE, text=True,
                            start_new_session=os.name != "nt")
    try:
        return tlc.collect(proc, time.time() + 30)
    finally:
        tlc.stop(proc, os.name)


def main() -> int:
    failures: list[str] = []

    with tempfile.TemporaryDirectory() as tmp:
        build = Path(tmp) / "RaylibUI" / "bin" / "Debug" / "net9.0"
        build.mkdir(parents=True)

        only_unix = make_stub(build, "RaylibUI", transcript(True))
        if tlc.find_binary(str(build), "posix") != str(only_unix):
            failures.append("posix build did not pick RaylibUI")
        if tlc.find_binary(str(build), "nt") is not None:
            failures.append("nt build reported a program when only RaylibUI exists")
        if "RaylibUI.exe" not in tlc.missing_message(str(build)):
            failures.append("the missing-program message does not name RaylibUI.exe")

        make_stub(build, "RaylibUI.exe", transcript(True))
        if Path(tlc.find_binary(str(build), "nt")).name != "RaylibUI.exe":
            failures.append("nt build did not pick RaylibUI.exe")
        if Path(tlc.find_binary(str(build), "posix")).name != "RaylibUI":
            failures.append("posix build switched to RaylibUI.exe when both exist")

        empty = Path(tmp) / "empty"
        empty.mkdir()
        if tlc.find_binary(str(empty), "nt") is not None:
            failures.append("a missing program was reported as found")
        message = tlc.missing_message(str(empty))
        for wanted in ("RaylibUI.exe", "RaylibUI", str(empty)):
            if wanted not in message:
                failures.append(f"missing-program message omits {wanted}: {message}")

        flat = run_stub(only_unix)
        if tlc.evaluate(*flat)[0] is not True:
            failures.append(f"flat stub was not judged flat: {flat}")

        growing_stub = make_stub(build, "growing", transcript(False))
        growing = run_stub(growing_stub)
        if tlc.evaluate(*growing)[0] is not False:
            failures.append(f"growing stub was not judged a leak: {growing}")

        if tlc.evaluate([], 0)[0] is not None:
            failures.append("no cycles ran should mean the harness did not run")

    if failures:
        for failure in failures:
            print(f"Error: {failure}", file=sys.stderr)
        return 1
    print("texture-leak-check name and verdict check passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())