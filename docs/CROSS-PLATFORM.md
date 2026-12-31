# Cross-platform support

Issue #62 asks for one game on Android, iOS, Windows and macOS. This is the matrix
those targets are held to: what ships today, what a target needs to join it, and
where the player's files go on each one.

| Platform | Status | Built by | Saves, logs and settings live under |
|---|---|---|---|
| Windows x64 | ships in every release | `release.yml`, rid `win-x64` | `%LOCALAPPDATA%\rhYciv` |
| macOS arm64 | ships in every release | `release.yml`, rid `osx-arm64` | `~/Library/Application Support/rhYciv` |
| macOS x64 | ships in every release | `release.yml`, rid `osx-x64` | `~/Library/Application Support/rhYciv` |
| Linux x64 | ships in every release | `release.yml`, rid `linux-x64` | `$XDG_DATA_HOME/rhYciv`, else `~/.local/share/rhYciv` |
| Linux Flatpak | ships in every release | `packaging/flatpak/` | the same, inside the sandbox home |
| Android | planned, not shipped | `scripts/build_android.sh`, on the parked `#116` branch | the app's own sandbox folder |
| iOS | planned, not shipped | needs a Mac (#116) | the app's Documents folder |

`RHYCIV_DATA_DIR` overrides all of those rows: a build that carries its own extracted
data (a mobile APK, a portable install) points the variable at that directory and
`Settings` reads and writes there instead.

## What a target needs to join the matrix

- **A .NET target framework.** The desktop projects are `net9.0`. Android and iOS need
  `net9.0-android` and `net9.0-ios` on the shared projects, which is what the #116 port
  does; the desktop solution stays `net9.0`-only so the gate keeps building it.
- **A native raylib.** `Raylib-CSharp` ships a glibc `linux-x64` and an Android x86_64
  native library. An arm64 Android build and every iOS build need raylib compiled for
  that target.
- **A data path that exists.** A mobile app has no home directory and no shared data
  directory: assets are unpacked from the package into the sandbox on first launch and
  `RHYCIV_DATA_DIR` points at them. `Settings.GetLocalAppDataFolder` resolves the
  sandbox folder for both mobile rows (`PlatformDataFolderTests` walks all five).
- **A UI that fits the screen.** The renderer lays out at a fixed 1600x900 desktop
  logical size. A phone needs a touch pass: tap targets, no hover, dialogs sized to a
  portrait screen. Not started.
- **CI.** `ci.yml` runs the quality gate on ubuntu, windows and macos; `release.yml`
  publishes the four desktop archives and the Flatpak. GitHub has no Android or iOS
  runner, so a mobile build is proven by hand on a device or emulator, and its result
  belongs in the task notes, not in a workflow.

## Remaining slices, in order

1. Land the Android port (#116, on the parked branch
   `parked/xc116-rhyciv-android-and-ios-ports-222921`): the native activity boots to a
   rendered frame, not a splash, then an arm64 device run.
2. The mobile UI pass for a portrait phone.
3. iOS: a `RhYciv.iOS` app project, the same asset unpack, and a Mac to build and test.
4. Signing: the certificates for Windows and macOS are still unbought, so both platforms
   warn on first run (see the README).