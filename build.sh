#!/usr/bin/env bash
# Baut Tempy und das Setup: dist/Tempy-Setup-<Version>.exe
#   Server ist fest eingebaut (wintool.scobecraft.pro). Optional: TEMPY_SERVER=https://andere-adresse/tempy ./build.sh
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
VERSION=$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/src/Tempy/Tempy.csproj")
STAGE="$ROOT/build/payload"
DIST="$ROOT/dist"

echo "== Tempy $VERSION bauen"
dotnet build "$ROOT/src/Tempy/Tempy.csproj" -c Release -nologo -v q

echo "== Paket zusammenstellen"
rm -rf "$STAGE" && mkdir -p "$STAGE/driver"
cp -r "$ROOT/src/Tempy/bin/Release/net48/." "$STAGE/"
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
