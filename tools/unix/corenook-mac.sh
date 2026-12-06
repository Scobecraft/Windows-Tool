#!/bin/bash
# Startet Corenook auf dem Mac. Braucht Mono (mono-project.com) und XQuartz (xquartz.org).
DIR="$(cd "$(dirname "$0")/../Resources/app" && pwd)"
MONO=""
for m in /Library/Frameworks/Mono.framework/Versions/Current/Commands/mono /opt/homebrew/bin/mono /usr/local/bin/mono; do [ -x "$m" ] && MONO="$m" && break; done
[ -z "$MONO" ] && command -v mono >/dev/null 2>&1 && MONO="$(command -v mono)"
ask() { osascript -e "display dialog \"$1\" with title \"Corenook\" buttons {\"Abbrechen\", \"Download öffnen\"} default button 2" >/dev/null 2>&1 && open "$2"; }
if [ -z "$MONO" ]; then ask "Corenook braucht Mono, um auf dem Mac zu laufen. Lade das Mono-Paket (macOS, Universal) herunter, installiere es und starte Corenook erneut." "https://www.mono-project.com/download/stable/#download-mac"; exit 1; fi
if [ ! -d /opt/X11 ] && [ ! -d /Applications/Utilities/XQuartz.app ]; then ask "Corenook braucht XQuartz für die Fensterdarstellung. Installiere XQuartz, melde dich einmal ab und wieder an und starte Corenook erneut." "https://www.xquartz.org"; exit 1; fi
export MONO_MWF_MAC_FORCE_X11=1
export DISPLAY="${DISPLAY:-:0}"
export PATH="/opt/X11/bin:$PATH"
cd "$DIR" && exec "$MONO" Corenook.exe "$@"
