#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "$0")/.."

dotnet_bin=$(command -v dotnet || true)
if [[ -z "$dotnet_bin" && -x "$HOME/.dotnet/dotnet" ]]; then
    dotnet_bin="$HOME/.dotnet/dotnet"
fi
if [[ -z "$dotnet_bin" ]]; then
    echo 'Exam Center requires the .NET 10 SDK.' >&2
    exit 1
fi

port=${EXAMCENTER_PORT:-5074}
if [[ ! "$port" =~ ^[1-9][0-9]{0,4}$ ]] || (( port > 65535 )); then
    echo 'EXAMCENTER_PORT must be between 1 and 65535.' >&2
    exit 1
fi

url="http://127.0.0.1:$port"
if (exec 3<>"/dev/tcp/127.0.0.1/$port") 2>/dev/null; then
    if [[ -z "${EXAMCENTER_STATE_DIR:-}" ]] && command -v curl >/dev/null &&
        preview=$(curl --noproxy '*' -fsS --max-time 2 "$url/preview/local-preview.html") &&
        [[ "$preview" == *'<title>Exam Center - Local Preview</title>'* ]]; then
        printf 'Exam Center is already running. Open %s\n' "$url"
        exit 0
    fi
    printf 'Port %s is already in use. Choose another port with EXAMCENTER_PORT (for example, EXAMCENTER_PORT=5075 ./scripts/run-local.sh).\n' "$port" >&2
    exit 1
fi

umask 077
state_dir=${EXAMCENTER_STATE_DIR:-${XDG_STATE_HOME:-$HOME/.local/state}/exam-center}
mkdir -p -- "$state_dir"
state_dir=$(cd -- "$state_dir" && pwd -P)

printf 'Exam Center local preview: %s\n' "$url"
exec "$dotnet_bin" run --project src/ExamCenter.Api --no-launch-profile -- \
    --seed-demo \
    --Database:Provider=Sqlite \
    "--ConnectionStrings:ExamCenter=Data Source=\"$state_dir/exam-center.db\"" \
    "--ExamCenter:EvidenceRoot=$state_dir/evidence" \
    "--Kestrel:Endpoints:Https:Url=$url" \
    '--AllowedHosts=127.0.0.1;localhost' \
    "--LocalPreviewRoot=$PWD/docs/spec"
