#!/usr/bin/env bash
# Launch the FXPA trader's window (macOS: Avalonia's native backend; Linux and
# WSL: X11 through WSLg; not the Windows acceptance run).
#   bash tools/run-app.sh            build if needed, then run
#   bash tools/run-app.sh --clean    full rebuild first (use after building from Windows)
#   bash tools/run-app.sh --no-build run the last build as is
set -euo pipefail
cd "$(dirname "$0")/.."

# The default NuGet cache outside the fx folder is read-only in the sandbox;
# point the restore at the one inside it (override by exporting the variables).
FX_ROOT="${FX_ROOT:-$(cd .. && pwd -P)}"
export NUGET_PACKAGES="$FX_ROOT/.nuget-cache/packages"
export NUGET_HTTP_CACHE_PATH="$FX_ROOT/.nuget-cache/http"
case "$(uname -s)" in
  Linux) export DISPLAY="${DISPLAY:-:0}" ;;  # WSLg/X11; macOS runs the native backend
esac
# The restore behind the build needs a working TLS stack (see env.sh).
case "$(uname -s)" in
  Darwin) export DOTNET_SYSTEM_NET_SECURITY_USENETWORKFRAMEWORK="${DOTNET_SYSTEM_NET_SECURITY_USENETWORKFRAMEWORK:-1}" ;;
esac

echo "commit: $(git log -1 --oneline)"
no_build=()
case "${1:-}" in
  --clean) dotnet build Fxpa.sln --no-incremental; no_build=(--no-build) ;;
  --no-build) no_build=(--no-build) ;;
esac
# The odd quoting is the bash-3.2-safe array expansion: set -u makes a bare
# "${no_build[@]}" on an empty array an unbound-variable error there, while
# bash 5 (WSL) tolerates it. This form expands to nothing when empty on both.
exec dotnet run --project src/Fxpa.App "${no_build[@]+"${no_build[@]}"}" -- --interactive
