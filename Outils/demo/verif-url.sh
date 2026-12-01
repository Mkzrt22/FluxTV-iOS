#!/bin/bash
# Vérifie une adresse de lecture : en-têtes (curl -sIL), plage d'octets (-r 0-2000), signature du contenu ;
# HLS : liste principale, première variante, premier segment.
# Usage : verif-url.sh URL [URL…]   Sortie : une ligne « OK|ÉCHEC  code  type  détail  URL » par adresse.
UA="Mozilla/5.0 (Windows NT 10.0; Win64; x64) FluxTV-demo-check"
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT

head_info() { # code et type après redirections
  curl -sIL -A "$UA" --max-time 30 "$1" | tr -d '\r' | awk 'BEGIN{IGNORECASE=1} /^HTTP\//{c=$2; t=""} /^content-type:/{sub(/^[^:]*: */,""); t=$0} END{print c" "t}'
}
range_get() { # code de la plage 0-2000, octets dans $TMP/b
  curl -sL -A "$UA" --max-time 40 -r 0-2000 -o "$TMP/b" -w "%{http_code} %{content_type}" "$1"
}
sig() { # signature des premiers octets
  local f="$TMP/b"
  [ -s "$f" ] || { echo vide; return; }
  if head -c 7 "$f" | grep -q "#EXTM3U"; then echo m3u8; return; fi
  local hex; hex=$(head -c 12 "$f" | od -An -tx1 | tr -d ' \n')
  case "$hex" in
    1a45dfa3*) echo mkv ;;
    47*) [ "$(dd if="$f" bs=1 skip=188 count=1 2>/dev/null | od -An -tx1 | tr -d ' ')" = "47" ] && echo ts || echo "inconnu:$hex" ;;
    ????????66747970*) echo "mp4($(head -c 12 "$f" | tail -c 4))" ;;
    ????????6d646174*|????????77696465*|????????6d6f6f76*|????????66726565*) echo "mov($(head -c 8 "$f" | tail -c 4))" ;;
    *) echo "inconnu:$hex" ;;
  esac
}
absolu() { # résout une adresse relative d'une liste HLS
  python3 -I -c 'import sys,urllib.parse;print(urllib.parse.urljoin(sys.argv[1],sys.argv[2]))' "$1" "$2"
}

for url in "$@"; do
  h=$(head_info "$url")
  r=$(range_get "$url")
  s=$(sig)
  detail="$s"
  ok=0
  code=${r%% *}
  if [[ "$code" == "200" || "$code" == "206" ]]; then
    case "$s" in
      m3u8)
        curl -sL -A "$UA" --max-time 30 "$url" -o "$TMP/m"
        variant=$(grep -v '^#' "$TMP/m" | grep -v '^\s*$' | head -1 | tr -d '\r')
        if grep -q '#EXT-X-STREAM-INF' "$TMP/m"; then
          vurl=$(absolu "$url" "$variant")
          curl -sL -A "$UA" --max-time 30 "$vurl" -o "$TMP/v"
          seg=$(grep -v '^#' "$TMP/v" | grep -v '^\s*$' | head -1 | tr -d '\r')
          live=$(grep -q '#EXT-X-ENDLIST' "$TMP/v" && echo vod || echo live)
          surl=$(absolu "$vurl" "$seg")
        else
          live=$(grep -q '#EXT-X-ENDLIST' "$TMP/m" && echo vod || echo live)
          surl=$(absolu "$url" "$variant")
        fi
        sr=$(curl -sL -A "$UA" --max-time 40 -r 0-2000 -o "$TMP/b" -w "%{http_code} %{content_type}" "$surl")
        ss=$(sig)
        detail="m3u8 $live ; segment ${sr} $ss"
        if [[ "${sr%% *}" == "200" || "${sr%% *}" == "206" ]] && [[ "$ss" == ts || "$ss" == mp4* || "$ss" == mov* || "$ss" == inconnu:* ]]; then ok=1; fi
        ;;
      mp4*|mov*|mkv|ts) ok=1 ;;
    esac
  fi
  [ $ok = 1 ] && st=OK || st=ÉCHEC
  echo "$st | HEAD $h | RANGE $r | $detail | $url"
done
