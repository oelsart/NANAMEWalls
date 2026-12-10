#!/usr/bin/env bash
set -euo pipefail

if (($# < 4)); then
  echo "Usage: $0 <steamcmd> <workshop-root> <app-id> <mod-id>..." >&2
  exit 2
fi

steamcmd="$1"
workshop_root="$2"
app_id="$3"
shift 3

[[ "$app_id" =~ ^[0-9]+$ ]] || { echo "::error::Invalid app ID"; exit 1; }
mkdir -p "$workshop_root"

for mod_id in "$@"; do
  [[ "$mod_id" =~ ^[0-9]+$ ]] || { echo "::error::Invalid Workshop ID: $mod_id"; exit 1; }
  downloaded=false
  for attempt in 1 2 3; do
    echo "Downloading Workshop item $mod_id (attempt $attempt/3)"
    if output=$("$steamcmd" +login anonymous +workshop_download_item "$app_id" "$mod_id" validate +quit 2>&1); then
      status=0
    else
      status=$?
    fi
    printf '%s\n' "$output"
    if ((status == 0)) && [[ "$output" == *"Success. Downloaded item $mod_id"* ]] &&
       [[ -d "$workshop_root/$mod_id" ]] &&
       find "$workshop_root/$mod_id" -type f -print -quit | grep -q .; then
      downloaded=true
      break
    fi
    if ((attempt < 3)); then
      sleep "$((10 * attempt))"
    fi
  done
  if [[ "$downloaded" != true ]]; then
    echo "::error::Failed to download Workshop item $mod_id"
    exit 1
  fi
done
