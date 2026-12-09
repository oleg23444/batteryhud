#!/usr/bin/env bash
# Випуск: ./tools/publish.sh 1.3.0 [--github]
#  без --github: тести, збірка й установник у $VOLTGLANCE_DEST (за замовчуванням ~/voltglance-releases)
#  з --github: ще й тег, push і реліз на GitHub (потрібен `gh auth login`); опис береться з розділу версії в CHANGELOG.md
set -euo pipefail
VERSION="${1:?вкажіть версію}"
GITHUB="${2:-}"
cd "$(dirname "$0")/.."
ROOT="$PWD"
export PATH="$HOME/.dotnet:$HOME/.local/bin:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
NSIS="$HOME/.local/nsis/root/usr"   # apt-get download nsis nsis-common && dpkg -x, без прав адміністратора
DEST="${VOLTGLANCE_DEST:-$HOME/voltglance-releases}"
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

if [ "$GITHUB" = "--github" ]; then
  NOTES="$BUILD/notes.md"
  { echo "## Що нового"
    awk -v v="## $VERSION" '$0==v{f=1;next} /^## /{f=0} f' CHANGELOG.md
    echo; echo "## Встановлення"
    echo "Завантажте **Voltglance-Setup-$VERSION.exe** нижче й запустіть (права адміністратора не потрібні). Якщо Windows напише «Захистила ваш ПК» — Докладніше → Виконати в будь-якому разі."
    echo; echo "_Зібрано Claude (ШІ)._"; } > "$NOTES"
  git add -A
  git diff --cached --quiet || git commit -m "$VERSION" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
  git push origin HEAD
  gh release create "v$VERSION" "$DEST/Voltglance-Setup-$VERSION.exe" --title "Voltglance $VERSION" --notes-file "$NOTES" --latest
fi
