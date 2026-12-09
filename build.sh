#!/usr/bin/env bash
# Baut Corenook und das Setup: dist/Corenook-Setup-<Version>.exe
#   Server ist fest eingebaut (wintool.scobecraft.pro). Optional: CORENOOK_SERVER=https://andere-adresse/corenook ./build.sh
#   CORENOOK_VERSION=1.2.0 ./build.sh        – Versionsnummer setzen (sonst die aus Corenook.csproj)
#   Signieren (gegen SmartScreen-Warnungen), wenn ein Code-Signing-Zertifikat vorhanden ist:
#     CORENOOK_SIGN_PFX=/pfad/zert.pfx  oder  CORENOOK_SIGN_PFX_BASE64=<base64>   plus  CORENOOK_SIGN_PASSWORD=…
#     braucht osslsigncode (Linux: apt install osslsigncode)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
if [ -n "${CORENOOK_VERSION:-}" ]; then
  [[ "$CORENOOK_VERSION" =~ ^[0-9]+\.[0-9]+(\.[0-9]+)?$ ]] || { echo "CORENOOK_VERSION muss wie 1.2.0 aussehen"; exit 1; }
  sed -i "s|<Version>[^<]*</Version>|<Version>$CORENOOK_VERSION</Version>|" "$ROOT/src/Corenook/Corenook.csproj"
fi
VERSION=$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/src/Corenook/Corenook.csproj")
# Versionsnummer im Programm (AppInfo.Version) immer mit der csproj abgleichen
sed -i "s|public const string Version = \"[^\"]*\";|public const string Version = \"$VERSION\";|" "$ROOT/src/Corenook/Core/Core.cs"

# ---- Signieren ----
SIGN_PFX="${CORENOOK_SIGN_PFX:-}"
if [ -z "$SIGN_PFX" ] && [ -n "${CORENOOK_SIGN_PFX_BASE64:-}" ]; then
  SIGN_PFX="$(mktemp --suffix=.pfx)"; printf '%s' "$CORENOOK_SIGN_PFX_BASE64" | base64 -d > "$SIGN_PFX"
  trap 'rm -f "$SIGN_PFX"' EXIT
fi
sign() {
  [ -n "$SIGN_PFX" ] || return 0
  command -v osslsigncode >/dev/null || { echo "osslsigncode fehlt – kann nicht signieren"; exit 1; }
  local f="$1"
  osslsigncode sign -pkcs12 "$SIGN_PFX" -pass "${CORENOOK_SIGN_PASSWORD:-}" -n "Corenook" -i "https://wintool.scobecraft.pro/corenook" \
    -h sha256 -ts "${CORENOOK_SIGN_TIMESTAMP:-http://timestamp.digicert.com}" -in "$f" -out "$f.signed" >/dev/null
  mv "$f.signed" "$f"; echo "   signiert: $(basename "$f")"
}
STAGE="$ROOT/build/payload"
DIST="$ROOT/dist"

echo "== Corenook $VERSION bauen"
dotnet build "$ROOT/src/Corenook/Corenook.csproj" -c Release -nologo -v q

echo "== Paket zusammenstellen"
rm -rf "$STAGE" && mkdir -p "$STAGE/driver"
cp -r "$ROOT/src/Corenook/bin/Release/net48/." "$STAGE/"
rm -f "$STAGE/server.txt"   # nur zum Testen gedacht, nie mit ausliefern
mkdir -p "$STAGE/licenses" && cp "$ROOT/licenses/"*.txt "$STAGE/licenses/"   # Lizenztexte der Open-Source-Bestandteile
sign "$STAGE/Corenook.exe"
if [ -f "$ROOT/third_party/PawnIO_setup.exe" ]; then cp "$ROOT/third_party/PawnIO_setup.exe" "$STAGE/driver/"; else echo "Hinweis: third_party/PawnIO_setup.exe fehlt – Setup ohne Sensortreiber"; fi
mkdir -p "$ROOT/src/CorenookSetup/payload"
rm -f "$ROOT/src/CorenookSetup/payload/payload.zip" "$ROOT/src/CorenookSetup/payload/server.txt"
(cd "$STAGE" && OUT="$ROOT/src/CorenookSetup/payload/payload.zip" python3 - <<'PY'
import os, zipfile
with zipfile.ZipFile(os.environ.get("OUT", "../../src/CorenookSetup/payload/payload.zip"), "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for base, _, files in os.walk("."):
        for f in sorted(files):
            p = os.path.join(base, f)
            z.write(p, os.path.relpath(p, ".").replace(os.sep, "/"))
PY
)
if [ -n "${CORENOOK_SERVER:-}" ]; then printf '%s\n' "$CORENOOK_SERVER" > "$ROOT/src/CorenookSetup/payload/server.txt"; echo "Update-Server: $CORENOOK_SERVER"; fi

echo "== Setup bauen"
sed -i "s|public const string Version = \"[^\"]*\";|public const string Version = \"$VERSION\";|" "$ROOT/src/CorenookSetup/Installer.cs"
sed -i "s|<Version>[^<]*</Version>|<Version>$VERSION</Version>|" "$ROOT/src/CorenookSetup/CorenookSetup.csproj"
dotnet build "$ROOT/src/CorenookSetup/CorenookSetup.csproj" -c Release -nologo -v q

mkdir -p "$DIST"
OUTFILE="$DIST/Corenook-Setup-$VERSION.exe"
cp "$ROOT/src/CorenookSetup/bin/Release/net48/CorenookSetup.exe" "$OUTFILE"
sign "$OUTFILE"
SHA=$(sha256sum "$OUTFILE" | cut -d' ' -f1)
SIZE=$(stat -c %s "$OUTFILE")
# Vorlage für latest.json (wird normalerweise von admin.php erzeugt)
cat > "$DIST/latest.json" <<JSON
{
  "version": "$VERSION",
  "url": "${CORENOOK_SERVER:-https://wintool.scobecraft.pro/corenook}/files/Corenook-Setup-$VERSION.exe",
  "sha256": "$SHA",
  "size": $SIZE,
  "date": "$(date +%F)",
  "notes": "Siehe Änderungsprotokoll in Corenook."
}
JSON
# Windows ohne Installation: dieselben Programmdateien als ZIP (ohne Sensortreiber-Setup)
PORT="$ROOT/build/portable"; rm -rf "$PORT" && mkdir -p "$PORT/Corenook"
cp -r "$STAGE/." "$PORT/Corenook/"; rm -rf "$PORT/Corenook/driver" "$PORT/Corenook"/*.pdb
printf 'Corenook %s – Windows ohne Installation\r\n\r\n1. Den Ordner „Corenook“ entpacken (z. B. nach Dokumente).\r\n2. Corenook.exe starten.\r\n\r\nOhne Installation fehlt der Sensortreiber: Prozessor- und Mainboard-Temperaturen\r\nsind dann eventuell nicht lesbar. Dafür das Setup nutzen.\r\n\r\nNutzung auf eigene Verantwortung – siehe Haftungsausschluss in Corenook.\r\n' "$VERSION" > "$PORT/Corenook/LIESMICH.txt"
PORT_OUT="$DIST/Corenook-$VERSION-Windows-Portable.zip"
rm -f "$PORT_OUT"; (cd "$PORT" && zip -qr -9 "$PORT_OUT" Corenook)
echo "== Fertig: $OUTFILE ($(numfmt --to=iec "$SIZE"), SHA-256 $SHA)"
echo "   ohne Installation: $PORT_OUT ($(du -h "$PORT_OUT" | cut -f1))"

# ---- Linux und macOS (Corenook läuft dort über Mono) ----
echo "== Linux- und macOS-Paket"
UNIX="$ROOT/build/unix"; rm -rf "$UNIX" && mkdir -p "$UNIX"
APPSRC="$UNIX/app"; mkdir -p "$APPSRC"
cp -r "$ROOT/src/Corenook/bin/Release/net48/." "$APPSRC/"
rm -rf "$APPSRC/lhm" "$APPSRC/server.txt" "$APPSRC"/*.pdb   # LibreHardwareMonitor und Sensortreiber gibt es nur unter Windows
mkdir -p "$APPSRC/licenses" && cp "$ROOT/licenses/"*.txt "$APPSRC/licenses/"
README_UNIX="Corenook $VERSION für Linux und macOS

Corenook läuft hier mit Mono. Es zeigt Temperaturen, Auslastung, Akku, PC-Info und Laufwerke,
misst mit dem Benchmark, räumt auf und scannt dein Netzwerk. Windows-Funktionen wie Treiber,
Datenschutz oder Lüftersteuerung gibt es hier nicht.

Nutzung auf eigene Verantwortung – siehe Haftungsausschluss in Corenook (Einstellungen)."
# Linux: tar.gz mit Startskript und Installation für den eigenen Benutzer
L="$UNIX/linux/corenook-$VERSION"; mkdir -p "$L"
cp -r "$APPSRC" "$L/app"
cp "$ROOT/tools/unix/corenook-linux.sh" "$L/corenook"; cp "$ROOT/tools/unix/install-linux.sh" "$L/install.sh"; cp "$ROOT/tools/unix/uninstall-linux.sh" "$L/uninstall.sh"
cp "$ROOT/assets/corenook-256.png" "$L/corenook.png"; chmod +x "$L/corenook" "$L/install.sh" "$L/uninstall.sh"
printf '%s\n\nSo geht es:\n1. Mono installieren (falls noch nicht da): sudo apt install mono-complete\n   (Fedora: sudo dnf install mono-complete · Arch: sudo pacman -S mono)\n2. Im entpackten Ordner: ./install.sh   – danach ist Corenook im Startmenü\n   oder ohne Installation direkt starten: ./corenook\n3. Entfernen: ./uninstall.sh\n\nFür SSD-Gesundheitswerte: sudo apt install smartmontools\n' "$README_UNIX" > "$L/LIESMICH.txt"
LINUX_OUT="$DIST/Corenook-$VERSION-Linux.tar.gz"
tar -czf "$LINUX_OUT" -C "$UNIX/linux" "corenook-$VERSION"
# macOS: Corenook.app als ZIP
M="$UNIX/mac/Corenook.app/Contents"; mkdir -p "$M/MacOS" "$M/Resources"
cp -r "$APPSRC" "$M/Resources/app"
cp "$ROOT/tools/unix/corenook-mac.sh" "$M/MacOS/Corenook"; chmod +x "$M/MacOS/Corenook"
cp "$ROOT/tools/unix/mac-setup.sh" "$M/Resources/mac-setup.sh"; chmod +x "$M/Resources/mac-setup.sh"
for s in 128 256 512; do convert "$ROOT/assets/corenook.png" -resize ${s}x${s} "$UNIX/icon$s.png"; done
python3 "$ROOT/tools/unix/make-icns.py" "$M/Resources/Corenook.icns" "$UNIX/icon128.png" "$UNIX/icon256.png" "$UNIX/icon512.png"
cat > "$M/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Corenook</string>
  <key>CFBundleDisplayName</key><string>Corenook</string>
  <key>CFBundleIdentifier</key><string>pro.scobecraft.corenook</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleExecutable</key><string>Corenook</string>
  <key>CFBundleIconFile</key><string>Corenook</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSArchitecturePriority</key><array><string>arm64</string><string>x86_64</string></array>
  <key>LSMinimumSystemVersion</key><string>10.13</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
printf '%s\n\nSo geht es:\n1. Homebrew installieren: https://brew.sh/de/\n2. XQuartz installieren: https://www.xquartz.org – danach einmal ab- und wieder anmelden\n3. Nur bei Intel-Macs: Mono installieren: https://www.mono-project.com/download/stable/\n   (Bei Macs mit Apple-Chip installiert Corenook das passende Mono selbst.)\n4. Corenook.app in den Ordner „Programme“ ziehen und öffnen. Blockiert macOS den Start (die App ist nicht\n   von Apple beglaubigt): Systemeinstellungen → Datenschutz & Sicherheit → ganz unten „Dennoch öffnen“\n   (bis macOS 14 geht auch: Rechtsklick auf Corenook → „Öffnen“ → „Öffnen“)\n5. Beim ersten Start auf „Jetzt einrichten“ klicken: Im Terminal wird einmalig die Grafikbibliothek gebaut\n   (einige Minuten). Steht dort „Fertig!“, Corenook erneut öffnen.\n6. Startet Corenook nicht, zeigt es den Grund an. Protokoll: ~/Library/Logs/Corenook/start.log\n' "$README_UNIX" > "$UNIX/mac/LIESMICH.txt"
MAC_OUT="$DIST/Corenook-$VERSION-macOS.zip"
rm -f "$MAC_OUT"; (cd "$UNIX/mac" && zip -qry -9 "$MAC_OUT" Corenook.app LIESMICH.txt)
echo "== Fertig: $(basename "$LINUX_OUT") ($(numfmt --to=iec "$(stat -c %s "$LINUX_OUT")")), $(basename "$MAC_OUT") ($(numfmt --to=iec "$(stat -c %s "$MAC_OUT")"))"

