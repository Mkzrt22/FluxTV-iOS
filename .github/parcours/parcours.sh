#!/bin/bash
# GitHub : parcourt l'app sur un simulateur avec un faux fournisseur, photographie les écrans et note le trajet de la télécommande.
# $1 « Apple TV », « iPhone » ou « iPad » ; $2 facultatif : un seul essai (ex. test4Reglages), après test1Depart
# qui enregistre la source dont les autres ont besoin.
set -uo pipefail
cd "$(dirname "$0")/../.."
out="$PWD/captures"
rm -rf "$out"; mkdir -p "$out" build
. .github/xcode.sh
xcodebuild -version | head -1

./Preparer.command --ci > /dev/null || { echo "✘ préparation"; exit 1; }
export HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_CLEANUP=1
for outil in xcodegen ffmpeg; do command -v $outil > /dev/null || brew install --quiet $outil > "build/$outil.log" 2>&1 || { tail -5 "build/$outil.log"; exit 1; }; done
cp .github/parcours/projet.yml parcours.yml
xcodegen generate --quiet --spec parcours.yml || exit 1

python3 .github/parcours/fournisseur.py build/mires > "$out/fournisseur.txt" 2>&1 &
trap 'kill %1 2>/dev/null' EXIT

case "$1" in "Apple TV") schema=ParcoursTV; systeme=tvOS ;; *) schema=ParcoursMobile; systeme=iOS ;; esac
udid="$(xcrun simctl list devices available -j | python3 -c '
import json, re, sys
prefer = {"iPhone": r"^iPhone \d+ Pro$", "iPad": r"^iPad Pro 11", "Apple TV": r"^Apple TV 4K"}[sys.argv[1]]
found = sorted((bool(re.search(prefer, d["name"])), [int(n) for n in re.findall(r"\d+", r)], d["name"], d["udid"])
               for r, ds in json.load(sys.stdin)["devices"].items() for d in ds if d["name"].startswith(sys.argv[1]))
print(found[-1][3] if found else "")' "$1")"
[ -n "$udid" ] || { echo "✘ aucun simulateur $1"; exit 1; }
xcrun simctl boot "$udid" > /dev/null 2>&1
xcrun simctl bootstatus "$udid" -b > /dev/null 2>&1
for i in $(seq 60); do grep -q "prêt" "$out/fournisseur.txt" && break; sleep 2; done

# Signature locale : sans elle, le trousseau du simulateur refuse de garder la source
xcodebuild test -project FluxTV.xcodeproj -scheme "$schema" -destination "platform=$systeme Simulator,id=$udid" -derivedDataPath build/Parcours \
  -resultBundlePath build/parcours.xcresult -parallel-testing-enabled NO ${2:+-only-testing:"$schema/$schema/test1Depart" -only-testing:"$schema/$schema/$2"} \
  CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY=- CODE_SIGNING_REQUIRED=NO DEVELOPMENT_TEAM= > "$out/xcodebuild.log" 2>&1
fin=$?
grep -E "^▸|: error:|error: |Test Case .*(started|passed|failed)|\*\* TEST" "$out/xcodebuild.log" | tee "$out/trajet.txt"

xcrun xcresulttool export attachments --path build/parcours.xcresult --output-path build/photos > /dev/null
python3 - build/photos "$out" <<'PY'
import json, os, re, shutil, sys
photos, out = sys.argv[1:]
for essai in json.load(open(f"{photos}/manifest.json")):
    for p in essai["attachments"]:
        nom = re.sub(r"_\d+_[0-9A-F-]{36}", "", p.get("suggestedHumanReadableName", p["exportedFileName"]))
        shutil.copy(f"{photos}/{p['exportedFileName']}", f"{out}/{nom}")
PY
for f in "$out"/*.png; do sips -s format jpeg -s formatOptions 80 "$f" --out "${f%.png}.jpg" > /dev/null 2>&1 && rm "$f"; done
find ~/Library/Logs/DiagnosticReports -name "FluxTV*" -exec cp {} "$out/" \; 2>/dev/null
gzip -f "$out/xcodebuild.log"
ls "$out" | wc -l
exit $fin
