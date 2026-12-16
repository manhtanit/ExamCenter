#!/usr/bin/env bash
# Builds the Windows installer: artifacts/installer/ExamCenter-win-Setup.exe
# Works on Linux/macOS (Velopack cross-packs for Windows) and in Git Bash on Windows.
# Requires: .NET 10 SDK, `dotnet tool install -g vpk`.
set -euo pipefail
cd "$(dirname "$0")/.."

VERSION="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)}"
PUBLISH=artifacts/publish
OUT=artifacts/installer

rm -rf "$PUBLISH"
dotnet publish src/ExamCenter.Desktop -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true -p:Version="$VERSION" -o "$PUBLISH"

# Cross-packing directive: "[win]" is needed when not running on Windows.
DIRECTIVE=""
case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) ;; *) DIRECTIVE="[win]" ;; esac

vpk $DIRECTIVE pack \
  --packId ExamCenter \
  --runtime win-x64 \
  --framework webview2 \
  --packVersion "$VERSION" \
  --packDir "$PUBLISH" \
  --mainExe ExamCenter.exe \
  --packTitle "Exam Center" \
  --packAuthors "Exam Center" \
  --icon src/ExamCenter.Desktop/Assets/app.ico \
  --shortcuts Desktop,StartMenuRoot \
  --outputDir "$OUT" \
  ${SIGN_TEMPLATE:+--signTemplate "$SIGN_TEMPLATE"}

ls -lh "$OUT"
