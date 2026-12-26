#!/usr/bin/env bash
# Publishes the self-contained linux-x64 release and packs it into a single-file Flatpak bundle.
#
#   flatpak/Build-Flatpak.sh                     # -> flatpak/output/KoduGameLabReborn-<version>-linux-x64.flatpak
#   flatpak/Build-Flatpak.sh --version 1.7.0     # default: AssemblyVersion of the game
#   flatpak/Build-Flatpak.sh --publish-dir DIR   # pack an existing publish folder (CI: published on Windows)
#
# Needs flatpak and flatpak-builder (or the org.flatpak.Builder Flatpak), and what the build needs (CLAUDE.md) unless
# --publish-dir is given. The runtime and SDK are installed for the current user from Flathub if missing.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(dirname "$here")"
id=io.github.czm1k3.KoduGameLabReborn
version=""
publish=""

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version) version="${2?--version needs a value}"; shift 2 ;;
        --publish-dir) publish="$(cd "${2:?--publish-dir needs a folder}" && pwd)"; shift 2 ;;
        *) echo "Unknown option: $1" >&2; exit 1 ;;
    esac
done

if [[ -z "$version" ]]; then
    version="$(tr -d '\r' <"$root/Boku/Properties/AssemblyInfo.cs" | sed -n 's/^\[assembly: AssemblyVersion("\([0-9.]*\)")\].*/\1/p')"
fi
if [[ ! "$version" =~ ^[0-9]+(\.[0-9]+){1,3}$ ]]; then
    echo "Version '$version' is not of the form x.y[.z[.w]]" >&2
    exit 1
fi

if command -v flatpak-builder >/dev/null; then
    builder=(flatpak-builder)
elif flatpak info org.flatpak.Builder >/dev/null 2>&1; then
    builder=(flatpak run org.flatpak.Builder)
else
    echo "flatpak-builder not found. Install it, or: flatpak install flathub org.flatpak.Builder" >&2
    exit 1
fi

if [[ -z "$publish" ]]; then
    # A Git LFS pointer instead of an asset would build a broken game or fail deep in the content build.
    if [[ $(stat -c %s "$root/Boku/Content/Audio/Win/Streaming Wave Bank.xwb") -lt 1000000 ]]; then
        echo 'Game assets are Git LFS pointers. Run "git lfs pull" first.' >&2
        exit 1
    fi
    # Publish from scratch, so files left by an earlier publish don't end up in the package.
    publish="$root/Boku/bin/Release/net9.0/linux-x64/publish"
    rm -rf "$publish"
    (cd "$root/Boku" && dotnet tool restore)
    dotnet publish "$root/Boku/Boku.csproj" -c Release -r linux-x64 --self-contained
fi
for file in Boku BokuSettings Content ContentHiDef libSDL2-2.0.so.0 libcoreclr.so; do
    [[ -e "$publish/$file" ]] || { echo "Publish output lacks $file" >&2; exit 1; }
done

work="$here/build"
stage="$work/stage"
rm -rf "$stage"
mkdir -p "$stage" "$here/output"
cp -r --reflink=auto "$publish" "$stage/publish"
cp "$root/LICENSE.TXT" "$here/$id".{desktop,Settings.desktop,mime.xml,png,Settings.png} "$stage/"
sed -e "s/@VERSION@/$version/" -e "s/@DATE@/$(date -u +%F)/" "$here/$id.metainfo.xml" >"$stage/$id.metainfo.xml"

flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo
"${builder[@]}" --user --install-deps-from=flathub --force-clean --disable-rofiles-fuse \
    --state-dir="$work/state" --repo="$work/repo" "$work/app" "$here/$id.yml"

bundle="$here/output/KoduGameLabReborn-$version-linux-x64.flatpak"
flatpak build-bundle --runtime-repo=https://flathub.org/repo/flathub.flatpakrepo "$work/repo" "$bundle" "$id"
echo "Flatpak: $bundle"
