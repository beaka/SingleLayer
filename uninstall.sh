#!/usr/bin/env bash
set -euo pipefail

BIN_NAME="singlelayer"
APP_ID="io.github.singlelayer"

rm -rf "$HOME/.local/share/$BIN_NAME"
rm -f "$HOME/.local/bin/$BIN_NAME"
rm -f "$HOME/.local/share/applications/$APP_ID.desktop"
rm -f "$HOME/.local/share/icons/hicolor/scalable/apps/$APP_ID.svg"

update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
echo "✔ SingleLayer removed (your custom parts in ~/diypcb/parts were kept intact)."
