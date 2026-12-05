#!/usr/bin/env bash
# Baut Tempy und das Setup: dist/Tempy-Setup-<Version>.exe
#   Server ist fest eingebaut (wintool.scobecraft.pro). Optional: TEMPY_SERVER=https://andere-adresse/tempy ./build.sh
#   TEMPY_VERSION=1.2.0 ./build.sh        – Versionsnummer setzen (sonst die aus Tempy.csproj)
#   Signieren (gegen SmartScreen-Warnungen), wenn ein Code-Signing-Zertifikat vorhanden ist:
#     TEMPY_SIGN_PFX=/pfad/zert.pfx  oder  TEMPY_SIGN_PFX_BASE64=<base64>   plus  TEMPY_SIGN_PASSWORD=…
#     braucht osslsigncode (Linux: apt install osslsigncode)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
if [ -n "${TEMPY_VERSION:-}" ]; then
  [[ "$TEMPY_VERSION" =~ ^[0-9]+\.[0-9]+(\.[0-9]+)?$ ]] || { echo "TEMPY_VERSION muss wie 1.2.0 aussehen"; exit 1; }
  sed -i "s|<Version>[^<]*</Version>|<Version>$TEMPY_VERSION</Version>|" "$ROOT/src/Tempy/Tempy.csproj"
fi
VERSION=$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/src/Tempy/Tempy.csproj")
# Versionsnummer im Programm (AppInfo.Version) immer mit der csproj abgleichen
sed -i "s|public const string Version = \"[^\"]*\";|public const string Version = \"$VERSION\";|" "$ROOT/src/Tempy/Core/Core.cs"

# ---- Signieren ----
SIGN_PFX="${TEMPY_SIGN_PFX:-}"
if [ -z "$SIGN_PFX" ] && [ -n "${TEMPY_SIGN_PFX_BASE64:-}" ]; then
  SIGN_PFX="$(mktemp --suffix=.pfx)"; printf '%s' "$TEMPY_SIGN_PFX_BASE64" | base64 -d > "$SIGN_PFX"
  trap 'rm -f "$SIGN_PFX"' EXIT
fi
sign() {
  [ -n "$SIGN_PFX" ] || return 0
  command -v osslsigncode >/dev/null || { echo "osslsigncode fehlt – kann nicht signieren"; exit 1; }
  local f="$1"
  osslsigncode sign -pkcs12 "$SIGN_PFX" -pass "${TEMPY_SIGN_PASSWORD:-}" -n "Tempy" -i "https://wintool.scobecraft.pro/tempy" \
    -h sha256 -ts "${TEMPY_SIGN_TIMESTAMP:-http://timestamp.digicert.com}" -in "$f" -out "$f.signed" >/dev/null
  mv "$f.signed" "$f"; echo "   signiert: $(basename "$f")"
}
STAGE="$ROOT/build/payload"
DIST="$ROOT/dist"

echo "== Tempy $VERSION bauen"
dotnet build "$ROOT/src/Tempy/Tempy.csproj" -c Release -nologo -v q

echo "== Paket zusammenstellen"
rm -rf "$STAGE" && mkdir -p "$STAGE/driver"
cp -r "$ROOT/src/Tempy/bin/Release/net48/." "$STAGE/"
rm -f "$STAGE/server.txt"   # nur zum Testen gedacht, nie mit ausliefern
sign "$STAGE/Tempy.exe"
if [ -f "$ROOT/third_party/PawnIO_setup.exe" ]; then cp "$ROOT/third_party/PawnIO_setup.exe" "$STAGE/driver/"; else echo "Hinweis: third_party/PawnIO_setup.exe fehlt – Setup ohne Sensortreiber"; fi
mkdir -p "$ROOT/src/TempySetup/payload"
rm -f "$ROOT/src/TempySetup/payload/payload.zip" "$ROOT/src/TempySetup/payload/server.txt"
(cd "$STAGE" && OUT="$ROOT/src/TempySetup/payload/payload.zip" python3 - <<'PY'
import os, zipfile
with zipfile.ZipFile(os.environ.get("OUT", "../../src/TempySetup/payload/payload.zip"), "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for base, _, files in os.walk("."):
        for f in sorted(files):
            p = os.path.join(base, f)
            z.write(p, os.path.relpath(p, ".").replace(os.sep, "/"))
PY
)
if [ -n "${TEMPY_SERVER:-}" ]; then printf '%s\n' "$TEMPY_SERVER" > "$ROOT/src/TempySetup/payload/server.txt"; echo "Update-Server: $TEMPY_SERVER"; fi

echo "== Setup bauen"
sed -i "s|public const string Version = \"[^\"]*\";|public const string Version = \"$VERSION\";|" "$ROOT/src/TempySetup/Installer.cs"
sed -i "s|<Version>[^<]*</Version>|<Version>$VERSION</Version>|" "$ROOT/src/TempySetup/TempySetup.csproj"
dotnet build "$ROOT/src/TempySetup/TempySetup.csproj" -c Release -nologo -v q

mkdir -p "$DIST"
OUTFILE="$DIST/Tempy-Setup-$VERSION.exe"
cp "$ROOT/src/TempySetup/bin/Release/net48/TempySetup.exe" "$OUTFILE"
sign "$OUTFILE"
SHA=$(sha256sum "$OUTFILE" | cut -d' ' -f1)
SIZE=$(stat -c %s "$OUTFILE")
# Vorlage für latest.json (wird normalerweise von admin.php erzeugt)
cat > "$DIST/latest.json" <<JSON
{
  "version": "$VERSION",
  "url": "${TEMPY_SERVER:-https://wintool.scobecraft.pro/tempy}/files/Tempy-Setup-$VERSION.exe",
  "sha256": "$SHA",
  "size": $SIZE,
  "date": "$(date +%F)",
  "notes": "Siehe Änderungsprotokoll in Tempy."
}
JSON
echo "== Fertig: $OUTFILE ($(numfmt --to=iec "$SIZE"), SHA-256 $SHA)"
