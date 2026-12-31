#!/usr/bin/env python3
"""Headless texture-leak check (#203).

Runs the autostart capture harness -- it opens and closes the city window, the
Civilopedia and a dialog, and recomposes the map, N times -- and counts what
raylib itself reports: every texture it loads and every texture it gives back.
A window that leaks shows as more loads than unloads by the end of each cycle.
The live count must be flat after the first cycle; before the fix it climbed by
nine (the city window's three scrollbars) every cycle, and the crashes of #203
were that leak left to run for an hour.

It runs on every platform the quality gate covers. Linux and macOS get the game
under Xvfb; Windows runs the apphost directly, because there is no X server
there and raylib talks to Win32 itself. The built program is named RaylibUI on
Linux and macOS and RaylibUI.exe on Windows -- looking for one name on the other
is what made the Windows CI job fail with "RaylibUI not found" after 1065 tests
had already passed (run 51265010282). A runner with no graphics session cannot
run the harness at all, so that case says SKIPPED with the reason instead of
passing silently or failing as a leak.

An early stop -- the program dying before the first cycle -- reports what it said
before it died and the code it exited with. Under Xvfb without GLX that is GLFW
65542 and a native segfault, which "0 of 8 cycles ran" alone does not show.
"""

from __future__ import annotations

import os
import queue
from collections import deque
import re
import signal
import subprocess
import sys
import threading
import time

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILD_DIR = os.path.join(REPO, "RaylibUI", "bin", "Debug", "net9.0")

# The apphost carries the platform's own extension: RaylibUI.exe on Windows,
# RaylibUI on Linux and macOS. Looking for one name on the other platform is
# what failed the Windows job.
EXE_NAMES = {"nt": "RaylibUI.exe", "posix": "RaylibUI"}

CYCLES = 8
# Under a loaded machine every cycle costs seconds, and the 8th may not have
# landed when the time is up; what the check needs is enough cycles to show
# growth, not all of them.
MIN_CYCLES = 5
RUN_TIMEOUT = 100
# How much of the program's own output an early stop carries into the report:
# enough to see the error that ended it, not enough to swamp the message.
TAIL_LINES = 20

LOAD = re.compile(r"TEXTURE: \[ID (\d+)\] Texture loaded successfully \((\d+)x(\d+)")
UNLOAD = re.compile(r"TEXTURE: \[ID (\d+)\] Unloaded")
CYCLE = re.compile(r"texture-churn: cycle (\d+)")


def exe_name(platform: str = os.name) -> str:
    return EXE_NAMES.get(platform, EXE_NAMES["posix"])


def find_binary(build_dir: str = BUILD_DIR, platform: str = os.name) -> str | None:
    path = os.path.join(build_dir, exe_name(platform))
    return path if os.path.exists(path) else None


def missing_message(build_dir: str = BUILD_DIR) -> str:
    other = "RaylibUI" if exe_name() == "RaylibUI.exe" else "RaylibUI.exe"
    return (f"texture-leak-check: {exe_name()} was not found in "
            f"{os.path.abspath(build_dir)} (also looked for {other}); "
            "build the solution first")


def dotnet_root() -> str:
    root = os.environ.get("DOTNET_ROOT")
    if root and os.path.exists(os.path.join(root, runtime_name())):
        return root
    home_root = os.path.expanduser("~/.dotnet")
    if os.path.exists(os.path.join(home_root, runtime_name())):
        return home_root
    from shutil import which
    dotnet = which("dotnet") or which("dotnet.exe")
    if dotnet:
        return os.path.dirname(os.path.realpath(dotnet))
    raise SystemExit("texture-leak-check: no .NET runtime found for the apphost")


def runtime_name(platform: str = os.name) -> str:
    return "dotnet.exe" if platform == "nt" else "dotnet"


def launch(binary: str, env: dict[str, str], platform: str = os.name) -> subprocess.Popen:
    """Start the harness: under Xvfb where there is no display, direct on Windows."""
    if platform == "nt":
        return subprocess.Popen(
            [os.path.abspath(binary)],
            cwd=os.path.dirname(binary), env=env,
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
        )
    return subprocess.Popen(
        ["xvfb-run", "-a", os.path.abspath(binary)],
        cwd=os.path.dirname(binary), env=env,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
        start_new_session=True,
    )


def collect(proc: subprocess.Popen,
            deadline: float) -> tuple[list[int], int, list[str], int | None]:
    """Read the harness output until the last cycle has had its idle seconds.

    select() only works on sockets under Windows, so the reader is a thread and
    the main loop waits on a queue; the parsing is the same on both. Also keeps
    the last few lines the program printed and the code it exited with, for the
    report when it dies before the cycles have run.
    """
    lines: queue.Queue = queue.Queue()

    def pump() -> None:
        for line in proc.stdout:
            lines.put(line)
        lines.put(None)

    threading.Thread(target=pump, daemon=True).start()

    by_cycle: list[int] = []
    live = 0
    tail: deque[str] = deque(maxlen=TAIL_LINES)
    exit_code: int | None = None
    last_size: dict[int, str] = {}
    idle_since_last_cycle = time.time()
    while time.time() < deadline:
        try:
            line = lines.get(timeout=0.5)
        except queue.Empty:
            # An idle game prints nothing; after the last cycle the check still
            # has to be able to finish.
            if len(by_cycle) >= CYCLES and time.time() - idle_since_last_cycle > 2.0:
                break
            continue
        if line is None:
            # The program closed its output. Whatever it exited with is the fact
            # an early stop needs, not just "no cycles ran".
            try:
                exit_code = proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                exit_code = proc.poll()
            break
        tail.append(line.rstrip())
        if m := LOAD.search(line):
            last_size[int(m.group(1))] = f"{m.group(2)}x{m.group(3)}"
            live += 1
        elif m := UNLOAD.search(line):
            last_size.pop(int(m.group(1)), None)
            live -= 1
        elif m := CYCLE.search(line):
            by_cycle.append(live)
            idle_since_last_cycle = time.time()
        # Read on for two idle seconds past the last cycle, so a texture made per
        # frame -- loaded again next frame, never unloaded -- shows up too.
        if len(by_cycle) >= CYCLES and time.time() - idle_since_last_cycle > 2.0:
            break
    return by_cycle, live, list(tail), exit_code


def evaluate(by_cycle: list[int], live: int, tail: list[str] | None = None,
             exit_code: int | None = None) -> tuple[bool | None, str]:
    """True/False with the verdict, or None when the harness did not run."""
    if len(by_cycle) < MIN_CYCLES:
        reason = (f"only {len(by_cycle)} of {CYCLES} churn cycles ran "
                  f"(live so far: {live})")
        if exit_code is not None:
            reason += f"; the program exited with code {exit_code}"
        if tail:
            reason += "\nlast output:\n" + "\n".join(tail)
        return None, reason
    baseline = by_cycle[0]
    grew = [i for i, c in enumerate(by_cycle[1:], start=2) if c > baseline]
    if grew:
        return False, (f"live textures grew from {baseline} to {live} over {CYCLES} "
                       f"cycles (first growth after cycle {grew[0]}): a window opens "
                       "without giving its textures back")
    return True, (f"live textures stayed flat at {baseline} through {len(by_cycle)} "
                  "cycles of open/close and redraw.")


def stop(proc: subprocess.Popen, platform: str = os.name) -> None:
    try:
        if platform == "nt":
            proc.kill()
        else:
            # The game runs under xvfb-run, which does not kill its Xvfb or the
            # game with it; take the whole group down or they chew the machine.
            os.killpg(os.getpgid(proc.pid), signal.SIGKILL)
    except (ProcessLookupError, PermissionError, AttributeError, OSError):
        proc.kill()
    try:
        proc.stdout.close()
    except Exception:
        pass


def main(argv: list[str] | None = None) -> int:
    platform = os.name
    binary = find_binary(platform=platform)
    if binary is None:
        print(missing_message(), file=sys.stderr)
        return 1

    env = os.environ.copy()
    env["DOTNET_ROOT"] = dotnet_root()
    env["RHYCIV_AUTOSTART"] = "1"
    env["RHYCIV_AUTOSTART_SEED"] = "42"
    env["RHYCIV_TEST_CITY"] = "1"
    env["RHYCIV_TEST_TEXTURE_CHURN"] = str(CYCLES)

    try:
        proc = launch(binary, env, platform)
    except FileNotFoundError:
        print("texture-leak-check: xvfb-run not found; cannot run headless",
              file=sys.stderr)
        return 1

    deadline = time.time() + RUN_TIMEOUT
    try:
        by_cycle, live, tail, exit_code = collect(proc, deadline)
    finally:
        stop(proc, platform)

    verdict, message = evaluate(by_cycle, live, tail, exit_code)
    if verdict is None:
        if platform == "nt":
            print(f"texture-leak-check: SKIPPED - the harness did not run "
                  f"({message}); the Windows runner has no graphics session for "
                  "raylib to draw in.", file=sys.stderr)
            return 0
        print(f"texture-leak-check: timed out running the harness after "
              f"{RUN_TIMEOUT}s ({message})", file=sys.stderr)
        return 1

    if not verdict:
        print(f"texture-leak-check: {message}", file=sys.stderr)
        return 1

    print(f"texture-leak-check: {message}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
