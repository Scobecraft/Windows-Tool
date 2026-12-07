#!/bin/bash
# Corenook – Mac einrichten
# Baut die Grafikbibliothek libgdiplus mit X11-Unterstützung aus dem offiziellen Quelltext
# (dl.winehq.org) und legt sie nach ~/.corenook/gdiplus. Das libgdiplus aus dem Mono-Paket
# und aus Homebrew kann nicht in XQuartz-Fenster zeichnen, deshalb ist dieser Schritt nötig.
# Braucht Homebrew (brew.sh). Dauert ein paar Minuten.
set -e
VER=6.2
SHA=683adb7d99d03f6ee7985173a206a2243f76632682334ced4cae2fcd20c83bc9
DEST="$HOME/.corenook/gdiplus"

say() { printf '\n\033[1;34m==> %s\033[0m\n' "$*"; }
fail() { printf '\n\033[1;31mFehler: %s\033[0m\n' "$*"; exit 1; }

# Auf Apple-Chips nativ bauen
if [ -z "$CORENOOK_NATIVE" ] && [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ] && [ "$(uname -m)" != "arm64" ]; then
  export CORENOOK_NATIVE=1; exec arch -arm64 /bin/bash "$0" "$@"
fi

BREW=""
if [ "$(uname -m)" = "arm64" ]; then CANDS="/opt/homebrew/bin/brew /usr/local/bin/brew"; else CANDS="/usr/local/bin/brew /opt/homebrew/bin/brew"; fi
for b in $CANDS; do [ -x "$b" ] && BREW="$b" && break; done
[ -z "$BREW" ] && fail "Homebrew wurde nicht gefunden. Installiere es zuerst von https://brew.sh/de/ und starte dieses Skript dann erneut."
eval "$("$BREW" shellenv)"
PREFIX="$("$BREW" --prefix)"

say "Benötigte Pakete installieren (Homebrew) – das kann etwas dauern"
"$BREW" install pkgconf cairo pango libx11 glib fontconfig freetype harfbuzz libpng jpeg-turbo libtiff giflib libexif gettext
# Das Mono-Paket von mono-project.com gibt es nur für Intel. Auf Apple-Chips läuft es über Rosetta und kann die
# native Grafikbibliothek nicht laden – dort nutzt Corenook das native Mono aus Homebrew.
if [ "$(uname -m)" = "arm64" ]; then
  say "Natives Mono für Apple-Chips installieren (Homebrew)"
  "$BREW" install mono
fi

say "Quelltext von libgdiplus $VER herunterladen"
WORK="$(mktemp -d)"; trap 'rm -rf "$WORK"' EXIT
cd "$WORK"
curl -fsSL -o libgdiplus.tar.gz "https://dl.winehq.org/mono/sources/libgdiplus/libgdiplus-$VER.tar.gz" || fail "Download fehlgeschlagen. Bist du mit dem Internet verbunden?"
echo "$SHA  libgdiplus.tar.gz" | shasum -a 256 -c - >/dev/null || fail "Prüfsumme stimmt nicht – Download beschädigt."
tar xzf libgdiplus.tar.gz && cd "libgdiplus-$VER"

say "libgdiplus mit X11-Unterstützung bauen"
export PKG_CONFIG_PATH="$PREFIX/lib/pkgconfig:$PREFIX/share/pkgconfig:$PREFIX/opt/libx11/lib/pkgconfig:$PREFIX/opt/gettext/lib/pkgconfig:${PKG_CONFIG_PATH:-}"
export CPPFLAGS="-I$PREFIX/include -I$PREFIX/opt/gettext/include ${CPPFLAGS:-}"
export LDFLAGS="-L$PREFIX/lib -L$PREFIX/opt/gettext/lib ${LDFLAGS:-}"
# Kein --with-x11 übergeben: libgdiplus schaltet X11 bei jeder --with/--without-x11-Angabe ab
./configure --prefix="$DEST" --disable-silent-rules > configure.log 2>&1 || { tail -30 configure.log; fail "configure ist fehlgeschlagen (siehe oben)."; }
grep -q "X11 = yes" configure.log || { grep -n "X11" configure.log | tail -5; fail "X11 wurde beim Bauen nicht gefunden."; }
make -j"$(sysctl -n hw.ncpu 2>/dev/null || echo 4)" > make.log 2>&1 || { tail -30 make.log; fail "Bauen ist fehlgeschlagen (siehe oben)."; }
rm -rf "$DEST" && make install > install.log 2>&1 || { tail -20 install.log; fail "Installieren ist fehlgeschlagen."; }

LIB="$DEST/lib/libgdiplus.dylib"
[ -f "$LIB" ] && grep -aq GdipCreateFromXDrawable_linux "$LIB" || fail "Die fertige Bibliothek hat keine X11-Unterstützung."
say "Fertig! libgdiplus liegt in $DEST/lib – starte Corenook jetzt erneut."
