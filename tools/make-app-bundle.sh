#!/usr/bin/env bash
# Build a self-contained "AVL Inspector.app" (no .NET install needed to run it).
#
#   tools/make-app-bundle.sh [osx-arm64|osx-x64] [version]
#
# Output: dist/AVL Inspector.app  (and dist/AVL-Inspector-<version>-<rid>.zip when a version is given)
set -euo pipefail

RID="${1:-osx-arm64}"
VERSION="${2:-}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP_NAME="AVL Inspector"
APP="$ROOT/dist/$APP_NAME.app"
PUBLISH="$ROOT/dist/publish/app-$RID"

VERSION_ARGS=()
[[ -n "$VERSION" ]] && VERSION_ARGS=(-p:Version="$VERSION")

echo "==> Publishing GUI for $RID"
dotnet publish "$ROOT/src/AvlInspector.App/AvlInspector.App.csproj" \
  -c Release -r "$RID" --self-contained true -p:UseAppHost=true \
  ${VERSION_ARGS[@]+"${VERSION_ARGS[@]}"} -o "$PUBLISH"

echo "==> Assembling $APP"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUBLISH/." "$APP/Contents/MacOS/"

PLIST_VERSION="${VERSION:-0.0.0-dev}"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$APP_NAME</string>
  <key>CFBundleDisplayName</key><string>$APP_NAME</string>
  <key>CFBundleIdentifier</key><string>io.github.dinokage.avlinspector</string>
  <key>CFBundleVersion</key><string>$PLIST_VERSION</string>
  <key>CFBundleShortVersionString</key><string>$PLIST_VERSION</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleExecutable</key><string>AvlInspector</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

# Ad-hoc signature so Apple Silicon will launch it (not notarized).
codesign --force --deep --sign - "$APP" >/dev/null

if [[ -n "$VERSION" ]]; then
  ZIP="$ROOT/dist/AVL-Inspector-$VERSION-$RID.zip"
  rm -f "$ZIP"
  ditto -c -k --keepParent "$APP" "$ZIP"
  echo "==> $ZIP"
fi

echo "==> Done: $APP"
