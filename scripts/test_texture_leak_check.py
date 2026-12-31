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


def make_crashing_stub(directory: Path, name: str) -> Path:
    """A program that says what it said before it died, and the code it died with.

    This is the shape #206 reports under Xvfb without GLX: GLFW complains, then
    the process segfaults before any churn cycle has run.
    """
    path = directory / name
    path.write_text("import sys\n"
                    "sys.stdout.write('TEXTURE: [ID 7] Texture loaded successfully (64x64)\\n')\n"
                    "sys.stdout.write('GLFW Error 65542: GLX unsupported\\n')\n"
                    "sys.stdout.flush()\n"
                    "sys.exit(139)\n")
    return path


def run_stub(stub: Path) -> tuple[list[int], int, list[str], int | None]:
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

        # A program that dies before the first cycle: the report has to carry the
        # code it exited with and what it printed, which is the only way to tell
        # "no GLX" from "the harness is simply slow" (#206).
        crashing = run_stub(make_crashing_stub(build, "crashing"))
        by_cycle, live, tail, exit_code = crashing
        verdict, message = tlc.evaluate(by_cycle, live, tail, exit_code)
        if verdict is not None:
            failures.append(f"a program that died early was judged as having run: {crashing}")
        if exit_code != 139:
            failures.append(f"the crash's exit code was not carried through: {exit_code}")
        if not tail or "GLX" not in "\n".join(tail):
            failures.append(f"the crash's output was not kept as a tail: {tail}")
        if "code 139" not in message:
            failures.append(f"the early-stop message does not carry the exit code: {message}")
        if "GLX" not in message:
            failures.append(f"the early-stop message does not carry the program's own output: {message}")

    if failures:
        for failure in failures:
            print(f"Error: {failure}", file=sys.stderr)
        return 1
    print("texture-leak-check name and verdict check passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())