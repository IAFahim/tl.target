#!/bin/bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tl="$(cd "${1:?usage: run.sh <clone of IAFahim/tl>}" && pwd)"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
cp -r "$tl/eng/unity/standin/src/Unity" "$tl/eng/unity/standin/src/Runner" "$out/"
cp "$here"/Unity/*.cs "$here"/StandIn/*.cs "$out/Unity/"
sed -i -E 's/public class (Component|GameObject) :/public partial class \1 :/' "$out/Unity/Engine.cs"
cd "$out"
dotnet build "$out/Runner" -c Release -v q -nologo -clp:ErrorsOnly -o "$out/runner"
dotnet build "$here/Tl.Target.Checks.csproj" -c Release -v q -nologo -warnaserror \
  -p:StandIn="$out/runner/UnityStandIn.dll" -p:Scratch="$out/obj/" -o "$out/checks"
dotnet "$out/runner/standin-run.dll" lead "$out/checks" Tl.Target.Checks
