#!/usr/bin/env bash
# Випуск: ./tools/publish.sh 0.1.0  → /srv/shared/Програми/Заряд_пристроїв/ЗарядПристроїв.exe
set -euo pipefail
VERSION="${1:?вкажіть версію}"
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
DEST="/srv/shared/Програми/Заряд_пристроїв"
BUILD="$(mktemp -d)"; trap 'rm -rf "$BUILD"' EXIT
dotnet test tests/BatteryHud.Core.Tests -c Release --nologo -v q
dotnet publish src/BatteryHud.App -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:PublishReadyToRun=false -p:EnableCompressionInSingleFile=true -p:Version="$VERSION" -p:DebugType=none -o "$BUILD/pub" --nologo -v q
mkdir -p "$DEST/Версії/$VERSION"
cp "$BUILD/pub/ЗарядПристроїв.exe" "$DEST/ЗарядПристроїв.exe"
cp "$BUILD/pub/ЗарядПристроїв.exe" "$DEST/Версії/$VERSION/"
cp tools/Прочитай.txt "$DEST/Прочитай.txt"
ls -la "$DEST"
