#!/bin/bash
# Fabrique PetitClaude.app avec le compilateur Swift d'Apple (Xcode ou « xcode-select --install »).
# Fermer d'abord le petit Claude : clic droit, Au revoir.
set -euo pipefail
cd "$(dirname "$0")"

APP="PetitClaude.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

xcrun swiftc -O -swift-version 5 \
    -target "$(uname -m)-apple-macos14.0" \
    -o "$APP/Contents/MacOS/PetitClaude" \
    Sources/*.swift

cat > "$APP/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Petit Claude</string>
    <key>CFBundleDisplayName</key><string>Petit Claude</string>
    <key>CFBundleIdentifier</key><string>fr.petitclaude.mac</string>
    <key>CFBundleExecutable</key><string>PetitClaude</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>1.0</string>
    <key>CFBundleVersion</key><string>1</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSAppleEventsUsageDescription</key><string>Pour savoir si tu regardes YouTube, Twitch ou Crunchyroll (il se cache pendant ta vidéo), et pour t'emmener dans l'onglet du Terminal ou d'iTerm où Claude Code vient de finir.</string>
</dict>
</plist>
PLIST

# L'adresse du dépôt GitHub, pour la boîte aux lettres des visites entre petits Claude
REMOTE="$(git remote get-url origin 2>/dev/null || true)"
if [ -n "$REMOTE" ]; then
    /usr/libexec/PlistBuddy -c "Add :PetitClaudeDepot string $REMOTE" "$APP/Contents/Info.plist" >/dev/null
fi

# Signature locale (pas besoin de compte développeur)
codesign --force --sign - "$APP" >/dev/null 2>&1 || true
echo "OK : $(pwd)/$APP"
