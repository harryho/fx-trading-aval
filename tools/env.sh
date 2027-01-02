# Source before any dotnet command: keeps caches and temp files inside the fx
# folder (the repos' common parent), derived from this file's own location.
FX_ROOT="${FX_ROOT:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd -P)}"
export NUGET_PACKAGES="$FX_ROOT/.nuget-cache/packages"
export NUGET_HTTP_CACHE_PATH="$FX_ROOT/.nuget-cache/http"
export VSTEST_CONNECTION_TIMEOUT=300
export TMPDIR="$FX_ROOT/.scratch/tmp"
mkdir -p "$TMPDIR"
# The .NET runtime and MSBuild put their IPC sockets in /tmp whatever TMPDIR says; these stop the ones a build or test run does not need.
export DOTNET_EnableDiagnostics=0
export MSBUILDDISABLENODEREUSE=1
export DOTNET_CLI_USE_MSBUILD_SERVER=0

# On macOS, .NET's default TLS backend (Secure Transport) can fail every
# connection with "bad certificate format" when the keychain's Module
# Directory Service is broken (seen on macOS 26). Network.framework, .NET 10's
# other macOS TLS stack, does not read the keychain and works. Client-side
# only, which is all NuGet and vstest need.
case "$(uname -s)" in
  Darwin) export DOTNET_SYSTEM_NET_SECURITY_USENETWORKFRAMEWORK="${DOTNET_SYSTEM_NET_SECURITY_USENETWORKFRAMEWORK:-1}" ;;
esac

# At most two heavy runs (a suite, a probe lane, the gates) share this machine; a third waits for a slot instead of slowing all of them.
fx_heavy_slot() {
  local lockdir="$FX_ROOT/.scratch/locks" n lock pid
  mkdir -p "$lockdir"
  while :; do
    for n in 1 2; do
      lock="$lockdir/heavy-$n.lock"
      if mkdir "$lock" 2>/dev/null; then
        printf '%s\n' "$$" > "$lock/pid"
        FX_HEAVY_LOCK="$lock"
        return 0
      fi
      # mkdir is atomic, so only one waiter wins a slot (flock is absent on
      # macOS). A lock whose owner process is gone is reclaimed; a live
      # owner's is respected, and one younger than a minute is left alone in
      # case its owner has not written the pid file yet.
      pid=""
      if [ -f "$lock/pid" ]; then pid="$(cat "$lock/pid")"; fi
      if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then continue; fi
      if [ -z "$(find "$lock" -maxdepth 0 -mmin +1 2>/dev/null)" ]; then continue; fi
      mv "$lock" "$lock.stale.$$" 2>/dev/null && rm -rf "$lock.stale.$$"
    done
    sleep 15
  done
}
# Build servers left idle hold memory for hours; end them when a heavy run finishes.
fx_heavy_done() {
  if [ -n "${FX_HEAVY_LOCK:-}" ]; then rm -rf "$FX_HEAVY_LOCK"; FX_HEAVY_LOCK=""; fi
  dotnet build-server shutdown >/dev/null 2>&1 || true
}
