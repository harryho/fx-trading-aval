#!/usr/bin/env bash
# Runs the five machine gates in config order. VSTEST_CONNECTION_TIMEOUT
# keeps vstest's testhost connect timeout from misreporting this slow
# host as a product failure. The last build is the clean-build
# evidence for the zero-warning criterion - it is not a sixth gate.
source "$(dirname "$0")/env.sh"
fx_heavy_slot
trap fx_heavy_done EXIT
set -u
export VSTEST_CONNECTION_TIMEOUT=300

# The sandbox's default NuGet cache is read-only; point the restore at the
# writable one (override by exporting the variables before the call).
export NUGET_PACKAGES="${NUGET_PACKAGES:-$FX_ROOT/.nuget-cache/packages}"
export NUGET_HTTP_CACHE_PATH="${NUGET_HTTP_CACHE_PATH:-$FX_ROOT/.nuget-cache/http}"

cd "$(dirname "$0")/.."
dotnet build Fxpa.sln || exit 1
dotnet test tests/fxpa.tests/fxpa.tests.csproj || exit 1
dotnet test tests/fxpa.tests/fxpa.tests.csproj --filter FullyQualifiedName~CorePurityTests || exit 1
dotnet test tests/fxpa.tests/fxpa.tests.csproj --filter FullyQualifiedName~HeadlessChartSmokeTests || exit 1
bash tools/run-avalonia-smoke.sh || exit 1
dotnet build Fxpa.sln --no-incremental || exit 1
