#!/usr/bin/env bash
# Entfernt Corenook (Einstellungen und Messdaten bleiben in ~/.local/share/Corenook erhalten)
D="${XDG_DATA_HOME:-$HOME/.local/share}"
rm -rf "$D/corenook" "$HOME/.local/bin/corenook" "$D/applications/corenook.desktop" "$D/icons/hicolor/256x256/apps/corenook.png"
echo "Corenook wurde entfernt."
