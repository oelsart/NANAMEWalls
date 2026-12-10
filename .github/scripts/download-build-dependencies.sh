#!/usr/bin/env bash
set -euo pipefail

: "${GITHUB_ENV:?GITHUB_ENV is required}"
: "${GITHUB_WORKSPACE:?GITHUB_WORKSPACE is required}"
: "${HOME:?HOME is required}"

steam_root="$HOME/Steam"
steamcmd="$steam_root/steamcmd.sh"
mkdir -p "$steam_root"
if [[ ! -x "$steamcmd" ]]; then
  curl --fail --silent --show-error --location \
    "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz" |
    tar -xz -C "$steam_root"
fi

workshop_root="$steam_root/steamapps/workshop/content/294100"
bash "$GITHUB_WORKSPACE/.github/scripts/download-workshop-mods.sh" \
  "$steamcmd" "$workshop_root" 294100 2009463077

test -f "$workshop_root/2009463077/About/About.xml"
test -f "$workshop_root/2009463077/1.7/Assemblies/0Harmony.dll"
printf 'STEAM_WORKSHOP_ROOT=%s\n' "$workshop_root" >> "$GITHUB_ENV"
