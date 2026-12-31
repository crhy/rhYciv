#!/usr/bin/env bash
# Builds the Android port (crhy/rhYciv#116): raylib and the native activity
# entry per ABI, the game data into the APK assets, then the APK itself.
#
#   ANDROID_HOME=/home/rhy/android-sdk scripts/build_android.sh [x64|arm64-v8a|both]
#
# The APK lands in RhYciv.Android/bin/Debug/net9.0-android/. Install with:
#   adb install -r <apk>
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

sdk="${ANDROID_HOME:-/home/rhy/android-sdk}"
ndk="$sdk/ndk/27.0.12077973"
toolchain="$ndk/toolchains/llvm/prebuilt/linux-x86_64"
sysroot="$toolchain/sysroot"
native_app_glue="$ndk/sources/android/native_app_glue"
raylib_src="$repo_root/build/raylib-src"

if [[ ! -d "$ndk" ]]; then
    echo "Error: NDK not found at $ndk. Set ANDROID_HOME." >&2
    exit 1
fi

dotnet_cmd="$HOME/.dotnet/dotnet"
if ! "$dotnet_cmd" --version >/dev/null 2>&1; then
    echo "Error: .NET SDK not found at $dotnet_cmd." >&2
    exit 1
fi

# The runtime pack carrying libmonosgen-2.0.so to link the native entry against,
# picked per ABI below.
mono_packs="$HOME/.dotnet/packs"

# ABI -> (clang triple, API level, raylib build dir)
build_abi() {
    local abi="$1" triple api out runtime jnidir
    case "$abi" in
        x64) triple="x86_64-linux-android34"; api=34; out="$repo_root/build/raylib-android-x64"; runtime="android-x64"; jnidir="x86_64" ;;
        arm64-v8a) triple="aarch64-linux-android29"; api=29; out="$repo_root/build/raylib-android-arm64"; runtime="android-arm64"; jnidir="arm64-v8a" ;;
        *) echo "Error: unknown ABI $abi" >&2; exit 1 ;;
    esac
    local cc="$toolchain/bin/$triple-clang"
    local mono_pack
    mono_pack="$(ls -d "$mono_packs/Microsoft.NETCore.App.Runtime.Mono.android-${runtime#android-}"/* 2>/dev/null | sort -V | tail -1)"
    if [[ -z "$mono_pack" ]]; then
        echo "Error: no Microsoft.NETCore.App.Runtime.Mono.android-${runtime#android-} pack found." >&2
        exit 1
    fi

    mkdir -p "$out" "$repo_root/RhYciv.Android/jni/$jnidir"

    # raylib, patched build/raylib-src (ALooper_pollAll shim for newer NDKs).
    if [[ ! -f "$out/libraylib.5.0.0.so" ]]; then
        (
            cd "$raylib_src"
            local objs=()
            for src in src/raudio.c src/rcore.c src/rmodels.c src/rshapes.c src/rtext.c src/rtextures.c src/utils.c "$native_app_glue/android_native_app_glue.c"; do
                local obj="${src##*/}" ; obj="${obj%.c}.o"
                "$cc" -c "$src" -Wall -D_GNU_SOURCE -DPLATFORM_ANDROID -DGRAPHICS_API_OPENGL_ES2 \
                    -Wno-missing-braces -Werror=pointer-arith -fno-strict-aliasing -std=c99 -O2 \
                    -ffunction-sections -funwind-tables -fstack-protector-strong -fPIE -fPIC \
                    -D__ANDROID__ -DPLATFORM_ANDROID -D__ANDROID_API__="$api" -DMAL_NO_OSS \
                    -DBUILD_LIBTYPE_SHARED -I. -I"$native_app_glue" -I"$sysroot/usr/include" -I"$sysroot/usr/include/$triple" \
                    -o "$out/$obj"
                objs+=("$out/$obj")
            done
            "$cc" -shared -o "$out/libraylib.5.0.0.so" "${objs[@]}" \
                -Wl,-soname,libraylib.so -Wl,--exclude-libs,libatomic.a \
                -Wl,-z,noexecstack -Wl,-z,relro -Wl,-z,now -u ANativeActivity_onCreate \
                -Lsrc -Wl,-undefined,dynamic_lookup -llog -landroid -lEGL -lGLESv2 -lOpenSLES -lc -lm
        )
    fi
    cp -f "$out/libraylib.5.0.0.so" "$repo_root/RhYciv.Android/jni/$jnidir/libraylib.so"

    # Raylib-CSharp ships only a glibc linux-x64 libraylib.so; overwrite the
    # cached one with the Android (Bionic) build so the APK bundles the right
    # lib instead of the desktop one (which needs libc.so.6/libm.so.6).
    if [[ "$jnidir" == "x86_64" ]]; then
        for rl in "$HOME"/.nuget/packages/raylib-csharp/*/runtimes/linux-x64/native/libraylib.so; do
            [[ -f "$rl" ]] && cp -f "$repo_root/RhYciv.Android/jni/$jnidir/libraylib.so" "$rl"
        done
    fi

    # The native activity entry. It links raylib (for GetAndroidApp and the
    # android_main raylib calls) and the mono runtime (for the embedding API).
    "$cc" -shared -o "$repo_root/RhYciv.Android/jni/$jnidir/librhyciv.so" \
        "$repo_root/RhYciv.Android/jni/rhyciv_main.c" \
        -I"$native_app_glue" -I"$sysroot/usr/include" -I"$sysroot/usr/include/$triple" \
        -L"$repo_root/RhYciv.Android/jni/$jnidir" -l:libraylib.so \
        -L"$mono_pack/runtimes/$runtime/native" -l:libmonosgen-2.0.so \
        -llog -landroid -ldl
}

target="${1:-both}"
[[ "$target" == "both" ]] && target="x64 arm64-v8a"
for abi in $target; do
    build_abi "$abi"
done

# The game data the engine reads beside an executable on the desktop, packed
# into the APK assets and unpacked into the app's data directory on first run.
assets="$repo_root/RhYciv.Android/Assets"
rm -rf "$assets/FOSSart" "$assets/Fonts" "$assets/Shaders"
mkdir -p "$assets"
cp -r RaylibUI/FOSSart "$assets/FOSSart"
cp -r UI.Classic/Fonts "$assets/Fonts"
# Only the shader programs: the .cs files beside them belong to RaylibUI's own
# compile and would be picked up a second time under assets/.
mkdir -p "$assets/Shaders"
cp RaylibUI/Shaders/*.vs RaylibUI/Shaders/*.fs "$assets/Shaders/"

export ANDROID_HOME="$sdk"
export JAVA_HOME="${JAVA_HOME:-/usr/lib/jvm/java-17-openjdk-amd64}"

# The referenced projects target plain net9.0, so each ABI is restored and built
# with its own RID; the APK in bin/ is the last ABI built.
for abi in $target; do
    if [[ "$abi" == "x64" ]]; then runtime="android-x64"; else runtime="android-arm64"; fi
    "$dotnet_cmd" restore RhYciv.Android/RhYciv.Android.csproj -p:RuntimeIdentifier="$runtime" -p:UseAppHost=false
    "$dotnet_cmd" build RhYciv.Android/RhYciv.Android.csproj -c Debug -p:RuntimeIdentifier="$runtime" -p:UseAppHost=false --no-restore
done

# Bundle the managed assemblies into the APK assets. The SDK's bundled assembly
# store (libassemblies.<abi>.blob.so) is not reliably served by monodroid's
# open_from_bundles on this setup, so the native entry extracts them from the
# assets and hands a real path to mono_assembly_open instead. The managed .dll
# are ABI-independent, so the x64 build's copy is used for both.
asm_src="$repo_root/RhYciv.Android/obj/Debug/net9.0-android/android-x64/android/assets/x86_64"
asm_dst="$repo_root/RhYciv.Android/Assets/assemblies"
rm -rf "$asm_dst"
mkdir -p "$asm_dst"
cp "$asm_src"/*.dll "$asm_dst/"

# Repack so the APK picks up the freshly bundled assemblies under assets/.
"$dotnet_cmd" build RhYciv.Android/RhYciv.Android.csproj -c Debug -p:RuntimeIdentifier=android-x64 -p:UseAppHost=false --no-restore

# build_abi above overwrote the cached Raylib-CSharp linux-x64 libraylib.so with
# the Android (Bionic) build so the APK bundles it. The desktop tests load that
# same cached library and need the glibc one, so put it back from the .nupkg once
# the APK is built; otherwise the quality gate fails with a raylib DllNotFoundException.
for nupkg in "$HOME"/.nuget/packages/raylib-csharp/*/*.nupkg; do
    [[ -f "$nupkg" ]] || continue
    pkgdir="$(dirname "$nupkg")"
    restore="$(mktemp -d)"
    unzip -o -q "$nupkg" 'runtimes/linux-x64/native/libraylib.so' -d "$restore"
    if [[ -f "$restore/runtimes/linux-x64/native/libraylib.so" ]]; then
        cp -f "$restore/runtimes/linux-x64/native/libraylib.so" "$pkgdir/runtimes/linux-x64/native/libraylib.so"
    fi
    rm -rf "$restore"
done