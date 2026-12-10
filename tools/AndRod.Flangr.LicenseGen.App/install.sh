#!/usr/bin/env bash
# Installs the license generator for the current user (Linux): builds it into ~/.local/share/androd-license-gen
# and adds "AndRod License Generator" to the app menu. Run it again to update; --uninstall removes it.
set -euo pipefail

app_dir="${XDG_DATA_HOME:-$HOME/.local/share}/androd-license-gen"
desktop_file="${XDG_DATA_HOME:-$HOME/.local/share}/applications/androd-license-gen.desktop"

if [[ "${1:-}" == "--uninstall" ]]; then
    rm -rf "$app_dir" "$desktop_file"
    echo "Removed the license generator. Your keys and settings were not touched."
    exit 0
fi

project_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
rm -rf "$app_dir"
dotnet publish "$project_dir" -c Release -o "$app_dir" --nologo -v quiet
cp "$project_dir/wwwroot/favicon.svg" "$app_dir/icon.svg"

mkdir -p "$(dirname "$desktop_file")"
cat > "$desktop_file" <<DESKTOP
[Desktop Entry]
Type=Application
Name=AndRod License Generator
Comment=Make license files for Flangr customers
Exec="$app_dir/license-gen-app"
Icon=$app_dir/icon.svg
Terminal=false
Categories=Office;
DESKTOP

echo "Installed. Start \"AndRod License Generator\" from your app menu, or run: $app_dir/license-gen-app"
