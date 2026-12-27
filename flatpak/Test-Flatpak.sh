#!/usr/bin/env bash
# Smoke test of a bundle made by Build-Flatpak.sh: installs it for the current user, checks the exported files and the
# native libraries, starts the game without a display (at least as far as opening the window), and uninstalls it.
#
#   flatpak/Test-Flatpak.sh flatpak/output/KoduGameLabReborn-<version>-linux-x64.flatpak
set -euo pipefail

bundle="$(realpath "${1:?usage: Test-Flatpak.sh <bundle>}")"
id=io.github.czm1k3.KoduGameLabReborn
fail() { echo "FAILED: $1" >&2; exit 1; }

if flatpak info "$id" >/dev/null 2>&1; then
    fail "$id is already installed; uninstall it first, this test would replace and remove it"
fi

flatpak install --user -y --noninteractive "$bundle"
trap 'flatpak uninstall --user -y --noninteractive "$id" >/dev/null' EXIT

exports="${FLATPAK_USER_DIR:-$HOME/.local/share/flatpak}/exports/share"
for file in "applications/$id.desktop" "applications/$id.Settings.desktop" "mime/packages/$id.xml" \
    "icons/hicolor/256x256/apps/$id.png" "icons/hicolor/256x256/apps/$id.Settings.png"; do
    [[ -e "$exports/$file" ]] || fail "not exported: $file"
done
grep -q '^Exec=.*--file-forwarding.*@@ %f @@' "$exports/applications/$id.desktop" || fail "opening .Kodu2 files is not set up"

# LTTng tracing (libcoreclrtraceptprovider) is optional and its library is not in the runtime.
missing="$(flatpak run --command=sh "$id" -c 'for f in /app/lib/kodu/*.so* /app/lib/kodu/Boku; do ldd "$f"; done' 2>/dev/null |
    grep 'not found' | grep -v lttng || true)"
[[ -z "$missing" ]] || fail "missing libraries: $missing"

# The user folder goes to the sandbox's private /tmp. SDL falls back to its offscreen driver, so with working GL
# (Mesa has a software renderer) the game even gets to the title screen; only the start of the window is required.
log="$(flatpak run --nosocket=wayland --nosocket=x11 --nosocket=pulseaudio --command=sh "$id" -c '
    export XDG_DATA_HOME=/tmp/test
    log=$XDG_DATA_HOME/Kodu/Log.txt
    kodu >/dev/null 2>&1 &
    for i in $(seq 45); do
        sleep 1
        if ! kill -0 $! 2>/dev/null || grep -q "Input mode:" $log; then break; fi
    done
    kill -9 $! 2>/dev/null   # the sandbox stays up as long as the game runs
    cat $log' || true)"
echo "$log"
grep -q 'Starting KoduGame' <<<"$log" || fail "the game did not start (log above)"

echo "Flatpak test passed"
