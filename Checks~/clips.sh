#!/bin/bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tl="$(cd "${1:?usage: clips.sh <clone of IAFahim/tl> [test filter]}" && pwd)"
filter="${2:-Tl.Targeting.Clips.Tests}"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
mkdir -p "$out/tl/eng" "$out/target"
cp -r "$tl/eng/unity" "$out/tl/eng/unity"
cp -r "$tl/unity" "$tl/src" "$tl/tools" "$out/tl/"
cp "$tl"/Directory.* "$out/tl/" 2>/dev/null || true
for folder in Tl.Target Tl.Target.Entities Tl.Target.Clips Tl.Target.Clips.Entities Tl.Target.Clips.Tests; do cp -r "$here/../$folder" "$out/target/"; done
rm "$out/target/Tl.Target/TlTargets.cs" "$out/target/Tl.Target/TlSpawn.cs" "$out/target/Tl.Target/TlSpawnsWith.cs"
cp "$here/StandIn/Limit/SpawnsWithLimit.cs" "$out/target/Tl.Target/"
cp -r "$here/Transforms" "$out/target/"
cp "$here/StandIn/BeginSimulation.cs" "$out/tl/eng/unity/standin/src/Unity/"
cp "$here/StandIn/Turning.cs" "$out/tl/eng/unity/standin/src/Unity/"
rm -f "$out/tl/global.json"
cd "$out/tl"
bash eng/unity/standin/src/publish.sh
STANDIN_EXTRA="$out/target" STANDIN_TARGETS=Tl.Target.Clips.Tests bash eng/unity/standin/run.sh unity "$filter" "${@:3}"
