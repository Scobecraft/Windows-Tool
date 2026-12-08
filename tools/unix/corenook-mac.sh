#!/bin/bash
# Startet Corenook auf dem Mac. Braucht Mono (mono-project.com) und XQuartz (xquartz.org).
# Alles, was beim Start passiert, steht in ~/Library/Logs/Corenook/start.log.

# Auf Apple-Silicon-Macs nativ (arm64) laufen, nicht unter Rosetta – sonst passen Mono und die Homebrew-Bibliotheken nicht zusammen
if [ -z "$CORENOOK_NATIVE" ] && [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ] && [ "$(uname -m)" != "arm64" ]; then
  export CORENOOK_NATIVE=1; exec arch -arm64 /bin/bash "$0" "$@"
fi
APP="$(cd "$(dirname "$0")/../.." && pwd)"
DIR="$APP/Contents/Resources/app"
LOGDIR="$HOME/Library/Logs/Corenook"; mkdir -p "$LOGDIR"; LOG="$LOGDIR/start.log"
{ echo "=== Start $(date '+%d.%m.%Y %H:%M:%S')"; echo "macOS $(sw_vers -productVersion 2>/dev/null) · $(uname -m) · App: $APP"; } > "$LOG"

say() { echo "$*" >> "$LOG"; }
case "$(sw_vers -productVersion 2>/dev/null)" in
  26.0*|26.1*|26.2*|26.3*|26.4*) say "Hinweis: macOS 26.0–26.4 zeichnet XQuartz-Fenster nach Größenänderungen nicht neu (in macOS 26.5 behoben). Corenook gleicht das aus; ein macOS-Update auf 26.5 oder neuer behebt es ganz." ;;
esac
# Hinweis mit optionalem Link; $3 = Text des zweiten Knopfs
ask() {
  [ -n "$CORENOOK_NO_DIALOG" ] && return 0
  local b="${3:-Download öffnen}"
  local r; r=$(osascript -e "button returned of (display dialog \"$1\" with title \"Corenook\" buttons {\"Schließen\", \"$b\"} default button 2 with icon caution)" 2>/dev/null)
  [ "$r" = "$b" ] && [ -n "$2" ] && open "$2"
}

setup_dialog() {
  SETUP="$APP/Contents/Resources/mac-setup.sh"
  MSG="Corenook muss auf diesem Mac einmalig eingerichtet werden: Es baut die Grafikbibliothek, die Mono für die Fenster braucht (dauert ein paar Minuten, braucht Homebrew von brew.sh).\n\nKlicke auf „Jetzt einrichten“. Es öffnet sich das Terminal – warte, bis dort „Fertig!“ steht, und starte Corenook dann erneut."
  [ -n "$CORENOOK_NO_DIALOG" ] && return
  r=$(osascript -e "button returned of (display dialog \"$MSG\" with title \"Corenook\" buttons {\"Schließen\", \"Homebrew öffnen\", \"Jetzt einrichten\"} default button 3 with icon caution)" 2>/dev/null)
  if [ "$r" = "Jetzt einrichten" ]; then
    Q="'$(printf '%s' "$SETUP" | sed "s/'/'\\\\''/g")'"
    osascript -e "tell application \"Terminal\" to activate" -e "tell application \"Terminal\" to do script \"/bin/bash $Q\"" >/dev/null 2>&1
  elif [ "$r" = "Homebrew öffnen" ]; then open "https://brew.sh/de/"; fi
}

# ---- Mono suchen ----
MONO=""
# Auf Apple-Chips zuerst das native Mono aus Homebrew (das von mono-project.com gibt es nur für Intel)
if [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ]; then MONOS="/opt/homebrew/bin/mono /Library/Frameworks/Mono.framework/Versions/Current/Commands/mono /usr/local/bin/mono"
else MONOS="/Library/Frameworks/Mono.framework/Versions/Current/Commands/mono /usr/local/bin/mono /opt/homebrew/bin/mono"; fi
[ -n "$CORENOOK_MONO" ] && MONOS="$CORENOOK_MONO $MONOS"
for m in $MONOS; do [ -x "$m" ] && MONO="$m" && break; done
[ -z "$MONO" ] && command -v mono >/dev/null 2>&1 && MONO="$(command -v mono)"
if [ -z "$MONO" ]; then
  say "Mono nicht gefunden"
  # Auf Apple-Chips installiert die Einrichtung das native Mono aus Homebrew
  if [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ]; then setup_dialog; exit 1; fi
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

# ---- Grafikbibliothek (libgdiplus) mit X11-Unterstützung suchen ----
# Das libgdiplus aus dem offiziellen Mono-Paket kann nicht in X11-Fenster zeichnen
# (GdipCreateFromXDrawable_linux fehlt). Das aus Homebrew (mono-libgdiplus) kann es.
has_x11() { [ -f "$1" ] && grep -aq GdipCreateFromXDrawable_linux "$1" 2>/dev/null; }
ARM=0; [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ] && ARM=1
if [ $ARM = 1 ]; then BREWS="/opt/homebrew /usr/local"; ARCH=arm64; else BREWS="/usr/local /opt/homebrew"; ARCH=x86_64; fi
GDIP=""; GDIPDIR=""
for f in "$HOME/.corenook/gdiplus/lib/libgdiplus.dylib" \
         "$APP/Contents/Resources/gdiplus/$ARCH/libgdiplus.dylib" \
         $(for b in $BREWS; do echo "$b/opt/mono-libgdiplus/lib/libgdiplus.dylib $b/lib/libgdiplus.dylib"; done) \
         "$MONO_PREFIX/lib/libgdiplus.dylib"; do
  if has_x11 "$f"; then GDIP="$f"; GDIPDIR="$(dirname "$f")"; break; fi
done
if [ -z "$GDIP" ]; then
  say "Kein libgdiplus mit X11-Unterstützung gefunden"
  setup_dialog
  exit 1
fi
say "libgdiplus: $GDIP"

# Mono eine Konfiguration geben, die auf dieses libgdiplus zeigt
CONF_SRC=""; for c in "$MONO_PREFIX/etc/mono/config" /etc/mono/config; do [ -f "$c" ] && CONF_SRC="$c" && break; done
if [ -n "$CONF_SRC" ] && [ "$GDIP" != "$MONO_PREFIX/lib/libgdiplus.dylib" ]; then
  CONF="$HOME/Library/Application Support/Corenook/mono-config"; mkdir -p "$(dirname "$CONF")"
  sed -E "s|target=\"[^\"]*libgdiplus[^\"]*\"|target=\"$GDIP\"|g" "$CONF_SRC" > "$CONF" && export MONO_CONFIG="$CONF"
  say "MONO_CONFIG=$CONF (aus $CONF_SRC)"
fi

# Mono sucht die X11-Bibliothek als „libX11.dylib“. Ohne diesen Pfad findet es sie nicht und Corenook
# beendet sich sofort. Die Bibliotheken neben libgdiplus kommen zuerst, damit Mono und libgdiplus dieselbe libX11 nutzen.
# libgdiplus aus Homebrew-Paketen nutzt die libX11 von Homebrew – dann soll Mono dieselbe laden
XFIRST="$X11LIB"
for b in $BREWS; do [ -e "$b/lib/libX11.dylib" ] && XFIRST="$b/lib" && break; done
export DYLD_FALLBACK_LIBRARY_PATH="$XFIRST:$GDIPDIR:$X11LIB:${MONO_PREFIX:+$MONO_PREFIX/lib:}$HOME/lib:/usr/local/lib:/usr/lib"
say "DYLD_FALLBACK_LIBRARY_PATH=$DYLD_FALLBACK_LIBRARY_PATH"
say "Mono-Datei: $(file -bL "$MONO" 2>/dev/null | head -c 200)"
say "libgdiplus-Datei: $(file -bL "$GDIP" 2>/dev/null | head -c 200)"
[ -n "$CORENOOK_DEBUG" ] && export MONO_LOG_LEVEL=debug MONO_LOG_MASK=dll
export MONO_MWF_MAC_FORCE_X11=1
# Die X-Eingabemethode (XIM) lässt Mono auf Apple-Chips abstürzen (X11Keyboard.XGetIMValues) und wird nicht gebraucht
export MONO_WINFORMS_XIM_STYLE=disabled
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
# (mit Zeitlimit, damit ein hängendes XQuartz den Start nicht blockiert)
if [ -x /opt/X11/bin/xset ]; then
  /opt/X11/bin/xset q >/dev/null 2>&1 & XP=$!
  ( sleep 5; kill $XP 2>/dev/null ) >/dev/null 2>&1 & KP=$!
  wait $XP 2>/dev/null || { open -a XQuartz 2>/dev/null; sleep 3; }
  kill $KP 2>/dev/null
fi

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
  elif grep -qi "GdipCreateFromXDrawable\|gdiplus" "$LOG"; then HINT="Die Grafikbibliothek (libgdiplus) passt nicht. Lösche den Ordner ~/.corenook und starte Corenook erneut, um sie neu einzurichten."
  elif grep -qi "incompatible architecture\|wrong architecture" "$LOG"; then HINT="Eine Bibliothek passt nicht zu deinem Mac (Intel/Apple Silicon). Installiere Mono und Homebrew-Pakete passend zu deinem Mac neu."
  fi
  ask "Corenook konnte nicht gestartet werden (Code $RC). ${HINT} Das Startprotokoll liegt unter ~/Library/Logs/Corenook/start.log – schick es gerne über die Webseite mit." "$LOG" "Protokoll zeigen"
fi
exit $RC
