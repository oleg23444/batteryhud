#!/usr/bin/env bash
# Випуск: ./tools/publish.sh 1.0.0 → /srv/shared/Програми/Заряд_пристроїв/Voltglance-Setup-1.0.0.exe
set -euo pipefail
VERSION="${1:?вкажіть версію}"
cd "$(dirname "$0")/.."
ROOT="$PWD"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
NSIS="$HOME/.local/nsis/root/usr"   # apt-get download nsis nsis-common && dpkg -x, без прав адміністратора
DEST="/srv/shared/Програми/Заряд_пристроїв"
BUILD="$(mktemp -d)"; trap 'rm -rf "$BUILD"' EXIT
dotnet test tests/BatteryHud.Core.Tests -c Release --nologo -v q
dotnet publish src/BatteryHud.App -c Release -r win-x64 --self-contained \
  -p:PublishReadyToRun=true -p:Version="$VERSION" -p:DebugType=none -o "$BUILD/pub" --nologo -v q
NSISDIR="$NSIS/share/nsis" LANG=C.UTF-8 "$NSIS/bin/makensis" -V2 -INPUTCHARSET UTF8 \
  -DVERSION="$VERSION" -DPAYLOAD="$BUILD/pub" -DICON="$ROOT/src/BatteryHud.App/app.ico" \
  -DOUT="$BUILD/setup.exe" tools/installer.nsi
mkdir -p "$DEST/Версії/$VERSION"
cp "$BUILD/setup.exe" "$DEST/Voltglance-Setup-$VERSION.exe"
cp "$BUILD/setup.exe" "$DEST/Версії/$VERSION/Voltglance-Setup-$VERSION.exe"
cp tools/Прочитай.txt "$DEST/Прочитай.txt"
ls -la "$DEST"
