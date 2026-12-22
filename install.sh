#!/usr/bin/env bash
set -euo pipefail

APP_NAME="SingleLayer"
BIN_NAME="singlelayer"
APP_ID="io.github.singlelayer"

INSTALL_DIR="$HOME/.local/share/$BIN_NAME"
BIN_DIR="$HOME/.local/bin"
DESKTOP_DIR="$HOME/.local/share/applications"
ICON_DIR="$HOME/.local/share/icons/hicolor/scalable/apps"

echo "==> Publishing $APP_NAME (Release)..."
dotnet publish SingleLayer.Gtk/SingleLayer.Gtk.csproj \
    -c Release \
    -o "$INSTALL_DIR" \
    --nologo

# Copy bundled starter parts if a parts/ directory exists in the repo
if [ -d "parts" ]; then
    mkdir -p "$INSTALL_DIR/parts"
    cp -rn parts/*.xml "$INSTALL_DIR/parts/" 2>/dev/null || true
fi

# Ensure user custom parts directory exists
mkdir -p "$HOME/diypcb/parts"

# Create ~/.local/bin symlink so 'singlelayer' works from any terminal
mkdir -p "$BIN_DIR"
ln -sf "$INSTALL_DIR/SingleLayer.Gtk" "$BIN_DIR/$BIN_NAME"
chmod +x "$INSTALL_DIR/SingleLayer.Gtk"

# Install a clean vector SVG icon (copper pad + trace motif)
mkdir -p "$ICON_DIR"
cat << 'EOF' > "$ICON_DIR/$APP_ID.svg"
<svg xmlns="http://w3.org" viewBox="0 0 128 128">
  <rect x="12" y="12" width="104" height="104" rx="22" fill="#1c4729"/>
  <path d="M36 88 L64 60 L92 60" stroke="#d98c40" stroke-width="14" stroke-linecap="round" stroke-linejoin="round" fill="none"/>
  <circle cx="36" cy="88" r="15" fill="#d98c40"/>
  <circle cx="36" cy="88" r="6" fill="#141f17"/>
  <circle cx="92" cy="60" r="15" fill="#d98c40"/>
  <circle cx="92" cy="60" r="6" fill="#141f17"/>
  <circle cx="92" cy="36" r="11" fill="#d98c40"/>
  <circle cx="92" cy="36" r="4.5" fill="#141f17"/>
</svg>
EOF

# Create the GNOME .desktop launcher
mkdir -p "$DESKTOP_DIR"
cat << EOF > "$DESKTOP_DIR/$APP_ID.desktop"
[Desktop Entry]
Type=Application
Name=$APP_NAME
GenericName=Single-Sided PCB & Stripboard Editor
Comment=Design single-sided etched PCBs and stripboard layouts
Exec=$BIN_DIR/$BIN_NAME
Icon=$APP_ID
Terminal=false
Categories=Development;Electronics;Engineering;
Keywords=PCB;Circuit;Stripboard;Veroboard;Electronics;Etch;
StartupWMClass=$APP_ID
EOF

# Refresh GNOME desktop & icon caches if available
update-desktop-database "$DESKTOP_DIR" 2>/dev/null || true
gtk-update-icon-cache -f -t "$HOME/.local/share/icons/hicolor" 2>/dev/null || true

echo ""
echo "✔ $APP_NAME installed successfully!"
echo "  • Launch from your GNOME application menu (search for '$APP_NAME')"
echo "  • Or run '$BIN_NAME' from any terminal"
