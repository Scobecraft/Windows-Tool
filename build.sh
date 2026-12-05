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
echo "== Fertig: $OUTFILE ($(numfmt --to=iec "$SIZE"), SHA-256 $SHA)"
