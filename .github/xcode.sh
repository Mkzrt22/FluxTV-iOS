# À charger avec « . .github/xcode.sh ». L'app envoyée à Apple est construite avec Xcode 26, qui lui donne l'aspect d'iOS 26.
# Sur un Mac de GitHub dont le Xcode par défaut est plus ancien, prend le plus récent dont les simulateurs iPhone et Apple TV
# sont installés : les essais et les captures montrent alors la même app.
case "$(xcodebuild -version 2>/dev/null | head -1)" in
  "Xcode 1"*)
    for x in $(ls -d /Applications/Xcode_26*.app 2>/dev/null | sort -rV); do
      export DEVELOPER_DIR="$x/Contents/Developer"
      installes="$(xcrun simctl list runtimes 2>/dev/null)"
      grep -q "^iOS $(xcrun --sdk iphonesimulator --show-sdk-version 2>/dev/null) " <<< "$installes" \
        && grep -q "^tvOS $(xcrun --sdk appletvsimulator --show-sdk-version 2>/dev/null) " <<< "$installes" && break
      unset DEVELOPER_DIR
    done ;;
esac
