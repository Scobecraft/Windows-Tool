#!/bin/bash
# Startet Corenook auf dem Mac. Braucht Mono (mono-project.com) und XQuartz (xquartz.org).
# Alles, was beim Start passiert, steht in ~/Library/Logs/Corenook/start.log.

APP="$(cd "$(dirname "$0")/../.." && pwd)"
DIR="$APP/Contents/Resources/app"
LOGDIR="$HOME/Library/Logs/Corenook"; mkdir -p "$LOGDIR"; LOG="$LOGDIR/start.log"
{ echo "=== Start $(date '+%d.%m.%Y %H:%M:%S')"; echo "macOS $(sw_vers -productVersion 2>/dev/null) · $(uname -m) · App: $APP"; } > "$LOG"

say() { echo "$*" >> "$LOG"; }
# Hinweis mit optionalem Link; $3 = Text des zweiten Knopfs
ask() {
  local b="${3:-Download öffnen}"
  local r; r=$(osascript -e "button returned of (display dialog \"$1\" with title \"Corenook\" buttons {\"Schließen\", \"$b\"} default button 2 with icon caution)" 2>/dev/null)
  [ "$r" = "$b" ] && [ -n "$2" ] && open "$2"
}

# ---- Mono suchen ----
MONO=""
for m in /Library/Frameworks/Mono.framework/Versions/Current/Commands/mono /opt/homebrew/bin/mono /usr/local/bin/mono; do [ -x "$m" ] && MONO="$m" && break; done
[ -z "$MONO" ] && command -v mono >/dev/null 2>&1 && MONO="$(command -v mono)"
if [ -z "$MONO" ]; then
  say "Mono nicht gefunden"
  ask "Corenook braucht Mono, um auf dem Mac zu laufen. Lade das Mono-Paket für macOS herunter, installiere es und starte Corenook erneut." "https://www.mono-project.com/download/stable/#download-mac"
  exit 1
fi
case "$MONO" in
  /Library/Frameworks/Mono.framework/*) MONO_PREFIX=/Library/Frameworks/Mono.framework/Versions/Current ;;
  *) MONO_PREFIX="$(cd "$(dirname "$MONO")/.." 2>/dev/null && pwd)" ;;
esac
say "Mono: $MONO ($("$MONO" --version 2>&1 | head -1))"

# ---- XQuartz suchen ----
X11LIB=""
for d in /opt/X11/lib /usr/X11/lib /opt/homebrew/lib /usr/local/lib; do
  if [ -e "$d/libX11.dylib" ] || [ -e "$d/libX11.6.dylib" ]; then X11LIB="$d"; break; fi
done
if [ -z "$X11LIB" ]; then
  say "libX11 nicht gefunden"
  ask "Corenook braucht XQuartz für die Fensterdarstellung. Installiere XQuartz, melde dich einmal ab und wieder an und starte Corenook erneut." "https://www.xquartz.org"
  exit 1
fi
say "X11: $X11LIB"

# Mono sucht die X11-Bibliothek als „libX11.dylib“. Ohne diesen Pfad findet es die Datei von XQuartz nicht
# und Corenook beendet sich sofort ohne Fenster.
export DYLD_FALLBACK_LIBRARY_PATH="$X11LIB:${MONO_PREFIX:+$MONO_PREFIX/lib:}$HOME/lib:/usr/local/lib:/usr/lib"
export MONO_MWF_MAC_FORCE_X11=1
export PATH="/opt/X11/bin:/usr/sbin:/sbin:$PATH"

# ---- Verbindung zu XQuartz ----
find_display() {
  [ -n "$DISPLAY" ] && return 0
  DISPLAY="$(launchctl getenv DISPLAY 2>/dev/null)"; [ -n "$DISPLAY" ] && return 0
  local s
  for s in /private/tmp/com.apple.launchd.*/org.xquartz:0 /private/tmp/com.apple.launchd.*/org.macosforge.xquartz:0; do
    [ -S "$s" ] && DISPLAY="$s" && return 0
  done
  return 1
}
if ! find_display; then
  say "Kein DISPLAY gefunden – starte XQuartz"
  open -a XQuartz 2>/dev/null
  for i in $(seq 1 20); do sleep 0.5; find_display && break; done
fi
[ -z "$DISPLAY" ] && DISPLAY=":0"
export DISPLAY
say "DISPLAY=$DISPLAY"

# XQuartz einmal anstoßen, damit das Fenster auch beim ersten Start sicher erscheint
if [ -x /opt/X11/bin/xset ]; then /opt/X11/bin/xset q >/dev/null 2>&1 || { open -a XQuartz 2>/dev/null; sleep 3; }; fi

# ---- Starten ----
cd "$DIR" || { say "Programmordner fehlt: $DIR"; ask "Corenook ist unvollständig. Bitte lade Corenook erneut herunter." "https://wintool.scobecraft.pro/#download"; exit 1; }
say "--- Ausgabe von Corenook ---"
T0=$(date +%s)
"$MONO" --debug Corenook.exe "$@" >> "$LOG" 2>&1
RC=$?
RAN=$(( $(date +%s) - T0 ))
say "--- beendet mit Code $RC nach $RAN s"

# Nur melden, wenn Corenook gleich beim Start scheitert (nicht z. B. beim Beenden von XQuartz)
if [ $RC -ne 0 ] && [ $RAN -lt 20 ]; then
  HINT=""
  if grep -q "libX11" "$LOG"; then HINT="Die Fensterdarstellung (XQuartz) konnte nicht geladen werden. Installiere XQuartz neu und melde dich einmal ab und wieder an."
  elif grep -qi "Could not open display\|cannot open display\|XOpenDisplay" "$LOG"; then HINT="Keine Verbindung zu XQuartz. Öffne XQuartz einmal von Hand (Programme → Dienstprogramme) und starte Corenook dann erneut."
  elif grep -qi "Bad CPU type" "$LOG"; then HINT="Dein Mono passt nicht zu diesem Mac. Lade bei mono-project.com das aktuelle Paket für macOS herunter."
  elif grep -qi "gdiplus" "$LOG"; then HINT="Ein Teil von Mono fehlt (libgdiplus). Installiere Mono neu."
  fi
  ask "Corenook konnte nicht gestartet werden (Code $RC). ${HINT} Das Startprotokoll liegt unter ~/Library/Logs/Corenook/start.log – schick es gerne über die Webseite mit." "$LOG" "Protokoll zeigen"
fi
exit $RC
