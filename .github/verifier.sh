#!/bin/bash
# GitHub : compile une app pour le simulateur et résume les erreurs et les avertissements du code de FluxTV.
# $1 schéma Xcode, $2 plateforme.
set -uo pipefail
cd "$(dirname "$0")/.."
./Preparer.command --ci > /dev/null || { echo "✘ préparation"; exit 1; }

mkdir -p build
log="build/verification.log"
xcodebuild -project FluxTV.xcodeproj -scheme "$1" -configuration Debug -destination "generic/platform=$2" \
  -derivedDataPath build/Verification ARCHS=arm64 CODE_SIGNING_ALLOWED=NO build > "$log" 2>&1
status=$?

echo "::group::Avertissements"
grep -E "/(App|Core)/.*: warning:" "$log" | sed "s|$PWD/||" | sort -u
echo "::endgroup::"
if [ "$status" = 0 ]; then
  echo "✔ $1"
else
  echo "✘ $1"
  grep -E -A4 ": (fatal )?error:|^error:|^ld: |Undefined symbols" "$log" | sed "s|$PWD/||" | awk '!seen[$0]++' | head -200
fi
exit "$status"
