#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$repo_root"
stockly_rid="${1:-osx-arm64}"
case "$stockly_rid" in osx-arm64|osx-x64) ;; *) echo "Use osx-arm64 or osx-x64" >&2; exit 1 ;; esac
stockly_dotnet="${STOCKLY_DOTNET:-dotnet}"
stockly_output="$repo_root/artifacts/$stockly_rid"
stockly_bundle="$stockly_output/Stockly.app"
rm -rf "$stockly_bundle"
mkdir -p "$stockly_bundle/Contents/MacOS" "$stockly_bundle/Contents/Resources"
"$stockly_dotnet" publish src/Stockly.Desktop -m:1 -c Release -r "$stockly_rid" --self-contained true -o "$stockly_bundle/Contents/MacOS" -p:PublishTrimmed=false
cp packaging/macos/Info.plist "$stockly_bundle/Contents/Info.plist"
cp packaging/NOTICE.txt "$stockly_bundle/Contents/Resources/NOTICE.txt"
chmod +x "$stockly_bundle/Contents/MacOS/Stockly.Desktop"
if [[ "$(uname -s)" == Darwin ]]; then
  codesign --force --deep --sign - "$stockly_bundle"
  hdiutil create -volname Stockly -srcfolder "$stockly_bundle" -ov -format UDZO "$stockly_output/Stockly-$stockly_rid.dmg"
fi
