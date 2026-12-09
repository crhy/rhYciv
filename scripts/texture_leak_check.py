#!/usr/bin/env python3
"""Headless texture-leak check (#203).

Runs the autostart capture harness under Xvfb -- it opens and closes the city
window, the Civilopedia and a dialog, and recomposes the map, N times -- and
counts what raylib itself reports: every texture it loads and every texture it
gives back. A window that leaks shows as more loads than unloads by the end of
each cycle. The live count must be flat after the first cycle; before the fix
it climbed by nine (the city window's three scrollbars) every cycle, and the
crashes of #203 were that leak left to run for an hour.
"""

import os
import re
import select
import signal
import subprocess
import sys
import time

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BINARY = os.path.join(REPO, "RaylibUI", "bin", "Debug", "net9.0", "RaylibUI")

CYCLES = 8
# Under a loaded machine every cycle costs seconds, and the 8th may not have
# landed when the time is up; what the check needs is enough cycles to show
# growth, not all of them.
MIN_CYCLES = 5
RUN_TIMEOUT = 100

LOAD = re.compile(r"TEXTURE: \[ID (\d+)\] Texture loaded successfully \((\d+)x(\d+)")
UNLOAD = re.compile(r"TEXTURE: \[ID (\d+)\] Unloaded")
CYCLE = re.compile(r"texture-churn: cycle (\d+)")


def dotnet_root() -> str:
    root = os.environ.get("DOTNET_ROOT")
    if root and os.path.exists(os.path.join(root, "dotnet")):
        return root
    home_root = os.path.expanduser("~/.dotnet")
    if os.path.exists(os.path.join(home_root, "dotnet")):
        return home_root
    from shutil import which
    dotnet = which("dotnet")
    if dotnet:
        return os.path.dirname(os.path.realpath(dotnet))
    raise SystemExit("texture-leak-check: no .NET runtime found for the apphost")


def main() -> int:
    if not os.path.exists(BINARY):
        print(f"texture-leak-check: {BINARY} not found; build the solution first",
              file=sys.stderr)
        return 1

    env = os.environ.copy()
    env["DOTNET_ROOT"] = dotnet_root()
    env["RHYCIV_AUTOSTART"] = "1"
    env["RHYCIV_AUTOSTART_SEED"] = "42"
    env["RHYCIV_TEST_CITY"] = "1"
    env["RHYCIV_TEST_TEXTURE_CHURN"] = str(CYCLES)

    try:
        proc = subprocess.Popen(
            ["xvfb-run", "-a", os.path.abspath(BINARY)],
            cwd=os.path.dirname(BINARY), env=env,
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
            start_new_session=True,
        )
    except FileNotFoundError:
        print("texture-leak-check: xvfb-run not found; cannot run headless",
              file=sys.stderr)
        return 1

    last_size: dict[int, str] = {}
    live = 0
    by_cycle: list[int] = []
    idle_since_last_cycle = 0.0
    deadline = time.time() + RUN_TIMEOUT
    try:
        while time.time() < deadline:
            if not select.select([proc.stdout], [], [], 0.5)[0]:
                # An idle game prints nothing; after the last cycle the check
                # still has to be able to finish.
                if (len(by_cycle) >= CYCLES
                        and time.time() - idle_since_last_cycle > 2.0):
                    break
                continue
            line = proc.stdout.readline()
            if not line:
                break
            if m := LOAD.search(line):
                last_size[int(m.group(1))] = f"{m.group(2)}x{m.group(3)}"
                live += 1
            elif m := UNLOAD.search(line):
                last_size.pop(int(m.group(1)), None)
                live -= 1
            elif m := CYCLE.search(line):
                by_cycle.append(live)
                idle_since_last_cycle = time.time()
            # Read on for two idle seconds past the last cycle, so a texture
            # made per frame -- loaded again next frame, never unloaded --
            # shows up in the final count too.
            if (len(by_cycle) >= CYCLES
                    and time.time() - idle_since_last_cycle > 2.0):
                break
        else:
            if len(by_cycle) < MIN_CYCLES:
                print(f"texture-leak-check: timed out running the harness after "
                      f"{RUN_TIMEOUT}s with {len(by_cycle)} cycles done "
                      f"(live so far: {live})", file=sys.stderr)
                return 1
    finally:
        try:
            # The game runs under xvfb-run, which does not kill its Xvfb or the
            # game with it; take the whole group down or they chew the machine.
            os.killpg(os.getpgid(proc.pid), signal.SIGKILL)
        except (ProcessLookupError, PermissionError):
            proc.kill()
        # Drain what is left so the pipe closes and stdout is not truncated.
        try:
            proc.stdout.close()
        except Exception:
            pass

    if len(by_cycle) < MIN_CYCLES:
        print(f"texture-leak-check: only {len(by_cycle)} of {CYCLES} churn cycles ran",
              file=sys.stderr)
        return 1

    print("texture-leak-check: live textures after each cycle: "
          + " ".join(str(c) for c in by_cycle))

    baseline = by_cycle[0]
    grew = [i for i, c in enumerate(by_cycle[1:], start=2) if c > baseline]
    if grew:
        print(f"texture-leak-check: live textures grew from {baseline} to {live} "
              f"over {CYCLES} cycles (first growth after cycle {grew[0]}): "
              "a window opens without giving its textures back",
              file=sys.stderr)
        return 1

    print(f"texture-leak-check: live textures stayed flat at {baseline} through "
          f"{len(by_cycle)} cycles of open/close and redraw.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
