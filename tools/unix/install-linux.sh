#!/usr/bin/env bash
# Installiert Corenook für den aktuellen Benutzer (ohne Administratorrechte):
#   Programm nach ~/.local/share/corenook, Startmenü-Eintrag und Befehl „corenook“.
set -e
SRC="$(cd "$(dirname "$0")" && pwd)"
DEST="${XDG_DATA_HOME:-$HOME/.local/share}/corenook"
mkdir -p "$DEST" "$HOME/.local/bin" "${XDG_DATA_HOME:-$HOME/.local/share}/applications" "${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps"
rm -rf "$DEST/app"
cp -r "$SRC/app" "$DEST/"
cp "$SRC/corenook" "$DEST/corenook"; chmod +x "$DEST/corenook"
ln -sf "$DEST/corenook" "$HOME/.local/bin/corenook"
cp "$SRC/corenook.png" "${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps/corenook.png"
cat > "${XDG_DATA_HOME:-$HOME/.local/share}/applications/corenook.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Corenook
Comment=Temperaturen, Benchmark, Laufwerke und Aufräumen
Exec=$DEST/corenook
Icon=corenook
Terminal=false
Categories=System;Monitor;Utility;
DESKTOP
echo "Corenook ist installiert. Du findest es im Startmenü oder startest es mit: corenook"
command -v mono >/dev/null 2>&1 || echo "Hinweis: Mono fehlt noch – z. B. sudo apt install mono-complete"
