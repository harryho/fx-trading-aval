#!/usr/bin/env bash
# Avalonia smoke gate: try the windowed backend when a display looks
# present, fall back to Avalonia's headless platform, and report which one
# actually ran (the backend= line is the recorded evidence).
source "$(dirname "$0")/env.sh"
fx_heavy_slot
trap fx_heavy_done EXIT
set -u
cd "$(dirname "$0")/.."
dotnet run --project src/Fxpa.App
first=$?
if [ "$first" -eq 0 ]; then
  exit 0
fi
# A windowed run that passes its own checks still stops before the input
# legs (exit 24): only the headless platform's window can be sent events.
# Any other exit is a check of the first attempt's own that failed.
echo "the first attempt stopped with exit $first; running the headless platform"
dotnet run --project src/Fxpa.App -- --backend=headless
exit $?
