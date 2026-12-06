#!/usr/bin/env bash
# Startet Corenook unter Linux (braucht Mono: sudo apt install mono-complete)
DIR="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
if ! command -v mono >/dev/null 2>&1; then
  MSG="Corenook braucht Mono, um zu laufen.

Ubuntu/Debian/Mint:  sudo apt install mono-complete
Fedora:              sudo dnf install mono-complete
Arch/Manjaro:        sudo pacman -S mono

Danach Corenook erneut starten."
  if command -v zenity >/dev/null 2>&1; then zenity --info --title="Corenook" --text="$MSG" 2>/dev/null
  elif command -v kdialog >/dev/null 2>&1; then kdialog --title "Corenook" --msgbox "$MSG" 2>/dev/null
  else echo "$MSG"; fi
  exit 1
fi
export MONO_WINFORMS_XIM_STYLE=disabled
cd "$DIR/app" && exec mono Corenook.exe "$@"
