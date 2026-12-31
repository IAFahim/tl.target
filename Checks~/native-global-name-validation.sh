#!/usr/bin/env bash
set -euo pipefail
base=1efc3afec7d6816f86556c7eb1ece07d5632b27a
base_tree=206a81d22545db99f89c5e3857cea0c5e5ef84c2
prior=f09965c6e23ee465333ec4640844d91512ba73ba
prior_tree=72e8a2b522571e5144f267025d6895165933ed42
initial=94781da82451b85845034e9fb6ccad40aa793ebf
initial_tree=415dd77a9cacbce58be9323f16c2c9ab027c250e
candidate_commit=d5dd20444e422daaaca1afb11ee7af5192ebb42c
candidate_tree=b54e00f037fa19b179096afe30ff44fe5d5001a8
candidate_parent=5b711601c9a40a34ed71871a5466c301f3174a94
candidate_parent_tree=f39bfb3fce540258d1739c775e8b2a29b17da3c4
tl_commit=aa1f748f551f60ab84e795cb447ffc32524ef304
tl_tree=6eb0c30c7729a709af2684b3db595b8671fe680b
branch=refs/heads/ci/24-global-name-native-validation
workflow=.github/workflows/native-global-name-validation.yml
script=Checks~/native-global-name-validation.sh
test_file=Tl.Target.Tests/TlSpawnTests.cs
product_file=Tl.Target/TlTargets.cs
named=Tl.Targeting.Tests.TlSpawnTests.ReenabledRenamedGlobalDoesNotReclaimItsPreviousName
die() { printf 'TARGET24: %s\n' "$*" >&2; exit 1; }
idle() {
    python3 -B - <<'PY'
import os
import sys
from pathlib import Path
uid = os.geteuid()
for entry in os.scandir("/proc"):
    if not entry.name.isdecimal():
        continue
    process = Path(entry.path)
    try:
        comm = (process / "comm").read_text(errors="replace").strip()
    except OSError:
        comm = None
    try:
        image = os.readlink(process / "exe")
        if image.endswith(" (deleted)"):
            image = image[:-10]
        executable = os.path.basename(image)
    except OSError:
        executable = None
    if not process.exists():
        continue
    if executable in ("Unity", "Unity.exe") or comm == "Unity" or (
        comm is not None and comm.startswith(("Unity Main", "Unity Editor"))
    ):
        print("TARGET24: active Unity Editor identity at PID", entry.name, file=sys.stderr)
        sys.exit(1)
    if executable is None and comm is not None and comm.startswith("Unity"):
        print("TARGET24: uninspectable relevant Unity process at PID", entry.name, file=sys.stderr)
        sys.exit(1)
    if executable is None and comm is None:
        try:
            owner = process.stat().st_uid
        except FileNotFoundError:
            continue
        except OSError:
            print("TARGET24: ambiguous process identity at PID", entry.name, file=sys.stderr)
            sys.exit(1)
        if owner == uid:
            print("TARGET24: uninspectable runner-owned process at PID", entry.name, file=sys.stderr)
            sys.exit(1)
print("TARGET24: no observable active Editor or ambiguous relevant process.")
PY
}

verify() {
    [[ "$GITHUB_REPOSITORY" == IAFahim/tl.target && "$T24_REPO_ID" == 1513959439 &&
       "$T24_EVENT_REPO_ID" == 1513959439 && "$T24_OWNER" == IAFahim &&
       "$GITHUB_ACTOR" == IAFahim && "$GITHUB_TRIGGERING_ACTOR" == IAFahim &&
       "$T24_EVENT_SENDER" == IAFahim && "$GITHUB_EVENT_NAME" == push &&
       "$GITHUB_REF" == "$branch" && "$T24_EVENT_CREATED" == false &&
       "$T24_EVENT_BEFORE" == "$prior" &&
       "$T24_EVENT_FORCED" == false && "$T24_EVENT_DELETED" == false &&
       "$T24_EVENT_AFTER" == "$GITHUB_SHA" && "$GITHUB_RUN_ATTEMPT" == 1 &&
       "$T24_WORKFLOW_REF" == "IAFahim/tl.target/$workflow@$branch" &&
       "$GITHUB_SHA" =~ ^[0-9a-f]{40}$ ]] || die "Only the exact reviewed nonforce rebind child may run."
    local tip expected actual
    tip=$(git ls-remote --exit-code --refs https://github.com/IAFahim/tl.target.git "$branch") || die "Cannot verify live branch tip."
    [[ "$tip" == "$GITHUB_SHA"$'\t'"$branch" && "$(git rev-parse HEAD)" == "$GITHUB_SHA" &&
       "$(git show -s --format=%P HEAD)" == "$prior" &&
       "$(git show -s --format=%P "$prior")" == "$initial" &&
       "$(git show -s --format=%P "$initial")" == "$base" &&
       "$(git rev-parse "$initial^{tree}")" == "$initial_tree" &&
       "$(git rev-parse "$prior^{tree}")" == "$prior_tree" &&
       "$(git rev-parse "$base^{tree}")" == "$base_tree" ]] || die "Unexpected validation head or reviewed ancestry."
    expected=$(printf 'A\t%s\n' "$workflow" "$script" | LC_ALL=C sort)
    actual=$(git diff --name-status "$base" HEAD | LC_ALL=C sort)
    [[ "$actual" == "$expected" ]] || die "Validation branch has unexpected changes."
    expected=$(printf 'M\t%s\n' "$workflow" "$script" | LC_ALL=C sort)
    actual=$(git diff --name-status "$prior" HEAD | LC_ALL=C sort)
    [[ "$actual" == "$expected" ]] || die "Correctness rebind changed unexpected paths."
    [[ "$(git ls-tree HEAD "$workflow" | cut -d' ' -f1)" == 100644 &&
       "$(git ls-tree HEAD "$script" | cut -d' ' -f1)" == 100755 ]] || die "Unexpected validation file mode."
    printf 'TARGET24_VALIDATED %s base=%s candidate=%s TL=%s\n' "$GITHUB_SHA" "$base" "$candidate_commit" "$tl_commit"
}
[[ "$#" == 1 ]] || die "Specify verify, run or check-idle."
verify
[[ "$1" == verify ]] && exit 0
[[ "$RUNNER_OS" == Linux && "$RUNNER_ARCH" == X64 ]] || die "Real Linux x64 Editor only."
if [[ "$1" == check-idle ]]; then idle; exit 0; fi
[[ "$1" == run ]] || die "Unexpected validation mode."
[[ "${ACTIONS_RUNNER_HOOK_JOB_STARTED:-}" == /home/i/actions-runners/hooks/job-started.sh &&
   "${ACTIONS_RUNNER_HOOK_JOB_COMPLETED:-}" == /home/i/actions-runners/hooks/job-completed.sh ]] ||
    die "Existing approved shared admin runner hooks are not inherited; no Editor invocation."

workspace=$(cd "$GITHUB_WORKSPACE" && pwd -P)
temp=$(cd "$RUNNER_TEMP" && pwd -P)
suffix="$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
control="$workspace/$T24_CONTROL"
stock="$workspace/$T24_STOCK"
candidate="$workspace/$T24_CANDIDATE"
tl="$workspace/$T24_TL"
reports="$T24_REPORTS"
stock_project="$temp/target24-stock-project-$suffix"
candidate_project="$temp/target24-candidate-project-$suffix"
[[ "$suffix" =~ ^[0-9]+-[0-9]+$ && "$(pwd -P)" == "$control" &&
   "$T24_CONTROL" == "target24-control-$suffix" && "$T24_STOCK" == "target24-stock-$suffix" &&
   "$T24_CANDIDATE" == "target24-candidate-$suffix" && "$T24_TL" == "target24-tl-$suffix" &&
   "$reports" == "$temp/target24-reports-$suffix" ]] || die "Unexpected run scratch paths."
for path in "$control" "$stock" "$candidate" "$tl" "$reports"; do
    [[ -d "$path" && ! -L "$path" && "$(cd "$path" && pwd -P)" == "$path" ]] || die "Unverified checkout or report path."
done
for path in "$stock_project" "$candidate_project"; do [[ ! -e "$path" && ! -L "$path" ]] || die "Project is not new."; done
for cmd in python3 git sha256sum; do command -v "$cmd" >/dev/null || die "Missing required tool: $cmd"; done

check_head() {
    local path=$1 commit=$2 tree=$3
    [[ "$(git -C "$path" rev-parse HEAD)" == "$commit" &&
       "$(git -C "$path" rev-parse 'HEAD^{tree}')" == "$tree" &&
       -z "$(git -C "$path" status --porcelain --untracked-files=all)" ]] || die "Checkout tree is not exact: $path"
}
check_head "$stock" "$base" "$base_tree"
check_head "$candidate" "$candidate_commit" "$candidate_tree"
check_head "$tl" "$tl_commit" "$tl_tree"
[[ "$(git -C "$candidate" show -s --format=%P HEAD)" == "$candidate_parent" &&
   "$(git -C "$candidate" show -s --format=%P "$candidate_parent")" == "$base" &&
   "$(git -C "$candidate" rev-parse "$candidate_parent^{tree}")" == "$candidate_parent_tree" &&
   "$(git -C "$candidate" diff --name-status "$candidate_parent" HEAD | LC_ALL=C sort)" == \
   "$(printf 'M\t%s\n' "$product_file")" &&
   "$(git -C "$candidate" diff --name-status "$base" HEAD | LC_ALL=C sort)" == \
   "$(printf 'M\t%s\n' "$test_file" "$product_file" | LC_ALL=C sort)" &&
   "$(git hash-object "$stock/$test_file")" == f5af35928f72e0829ab532724004ba1382fa720f &&
   "$(git hash-object "$stock/$product_file")" == 71dacde42158a520e0b5f8885d89b59fb69c0037 &&
   "$(git hash-object "$candidate/$test_file")" == 4808431bcb8d824a73eb2c7e8637ea9e3c06c308 &&
   "$(git hash-object "$candidate/$product_file")" == 7819c0180e392b444f03372d604e8fb6f158b938 &&
   "$(git hash-object "$stock/package.json")" == 4aeb7884e5c01485073d299c3cd6cef90d3daba2 &&
   "$(git hash-object "$candidate/package.json")" == 4aeb7884e5c01485073d299c3cd6cef90d3daba2 &&
   "$(git hash-object "$tl/unity/com.tl.unity/package.json")" == 4d25d802fca6d0ce7941ee198a3503d51b7a4578 &&
   "$(git hash-object "$tl/eng/unity/unity_editor.py")" == 17cc190cb1c02f330973ed45c1eb7037f2842147 &&
   "$(git hash-object "$tl/eng/unity/test-com-tl-unity.sh")" == 7cec6a203eab042b44ad8ab4c048af6511f58fa7 ]] ||
    die "Unexpected immutable source graph."
cp "$candidate/$test_file" "$stock/$test_file"
verify_inputs() {
    local stock_status candidate_status tl_status
    stock_status=$(git -C "$stock" status --porcelain --untracked-files=all)
    candidate_status=$(git -C "$candidate" status --porcelain --untracked-files=all)
    tl_status=$(git -C "$tl" status --porcelain --untracked-files=all)
    printf 'Stock:\n%s\nCandidate:\n%s\nTL:\n%s\n' "$stock_status" "$candidate_status" "$tl_status" > "$reports/source-status.txt"
    [[ "$stock_status" == " M $test_file" && -z "$candidate_status" && -z "$tl_status" &&
       "$(git hash-object "$stock/$test_file")" == 4808431bcb8d824a73eb2c7e8637ea9e3c06c308 &&
       "$(git hash-object "$stock/$product_file")" == 71dacde42158a520e0b5f8885d89b59fb69c0037 &&
       "$(git hash-object "$candidate/$test_file")" == 4808431bcb8d824a73eb2c7e8637ea9e3c06c308 &&
       "$(git hash-object "$candidate/$product_file")" == 7819c0180e392b444f03372d604e8fb6f158b938 ]] ||
        die "Only the exact stock test overlay is allowed; native source changed."
}
verify_inputs
(cd "$tl" && bash tools/sync-unity.sh --check) | tee "$reports/tl-mirror.log"
verify_inputs

selection=$(python3 -B - "$tl/eng/unity/unity_editor.py" <<'PY'
import importlib.util
import os
import re
import sys
from pathlib import Path
spec = importlib.util.spec_from_file_location("pinned_unity_editor", sys.argv[1])
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
installed = {v: p for v, p in module.installed().items()
             if re.fullmatch(r"7000\.\d+\.\d+[abfp]\d+(?:c\d+)?", v)}
if not installed:
    raise SystemExit("No installed Unity 7 Editor; no install or fallback.")
version = max(installed, key=module.order)
if version != "7000.0.0b2":
    raise SystemExit("Newest installed Unity differs from the exact observed b2 resolution; no fallback.")
editor = Path(installed[version]).resolve(strict=True)
if not editor.is_file() or not os.access(editor, os.X_OK) or editor.name != "Unity":
    raise SystemExit("Registered Unity 7 path is not an executable Linux Editor.")
if "\n" in str(editor) or "\t" in str(editor):
    raise SystemExit("Ambiguous registered Editor path.")
print(version + "\t" + str(editor))
PY
) || die "Cannot locate an already-installed Unity 7 Editor."
IFS=$'\t' read -r version unity <<< "$selection"
[[ "$version" == 7000.0.0b2 && "$unity" == /* && -f "$unity" && -x "$unity" ]] ||
    die "Unexpected installed Editor receipt."
printf '%s\n' "$selection" > "$reports/editor-selection.txt"
export STUDIO_UNITY_LOCK="${STUDIO_UNITY_LOCK:-$HOME/.studio-unity.lock}"
lock="$STUDIO_UNITY_LOCK"
[[ "$lock" == /* && "$lock" != / && "$lock" != */ &&
   "$(cd "$(dirname "$lock")" && pwd -P)" == "$(dirname "$lock")" ]] || die "Invalid shared lock path."
token="$GITHUB_REPOSITORY/$GITHUB_RUN_ID/$GITHUB_RUN_ATTEMPT/$GITHUB_SHA"
held=0
active=0
interrupted=0
uncertain=0
owns_outer() {
    [[ "$held" == 1 && -d "$lock" && ! -L "$lock" &&
       -f "$lock/target24-owner" && ! -L "$lock/target24-owner" &&
       "$(cat "$lock/target24-owner")" == "$token" &&
       "$(find "$lock" -mindepth 1 -maxdepth 1 -printf '%f\n')" == target24-owner ]]
}
guard_outer() {
    owns_outer || { uncertain=1; die "Shared lock ownership changed."; }
    idle || { uncertain=1; die "Cannot confirm native Editor is idle."; }
}
take_lock() {
    [[ ! -e "$lock" && ! -L "$lock" ]] || die "Shared Unity lock exists; not touching it."
    mkdir -- "$lock" || die "Shared Unity lock unavailable."
    held=1
    printf '%s\n' "$token" > "$lock/target24-owner"
    guard_outer
}
release_lock() {
    [[ "$active" == 0 && "$interrupted" == 0 && "$uncertain" == 0 ]] && owns_outer && idle ||
        { uncertain=1; return 1; }
    rm -- "$lock/target24-owner" || { uncertain=1; return 1; }
    rmdir -- "$lock" || { uncertain=1; return 1; }
    held=0
}
on_signal() {
    interrupted=1
    printf 'TARGET24: interrupted; preserving owned shared lock and scratch.\n' >&2
    exit "$1"
}
on_exit() {
    local result=$?
    trap - EXIT
    if [[ "$held" == 1 ]]; then
        if ! release_lock; then
            printf 'TARGET24: retaining shared lock and scratch after uncertain exit.\n' >&2
            [[ "$result" != 0 ]] || result=1
        fi
    fi
    exit "$result"
}
trap 'on_signal 129' HUP
trap 'on_signal 130' INT
trap 'on_signal 143' TERM
trap on_exit EXIT

take_lock
active=1
version_code=0
"$unity" -version > "$reports/editor-version.txt" 2>&1 || version_code=$?
active=0
guard_outer
[[ "$version_code" == 0 ]] || die "Installed Editor version command failed."
python3 -B - "$version" "$reports/editor-version.txt" <<'PY'
import re, sys
from pathlib import Path
version, path = sys.argv[1:]
pattern = r"^(?:Unity Editor version:\s+)?" + re.escape(version) + r"(?: \([0-9a-f]+\))?\s*$"
if not any(re.fullmatch(pattern, line) for line in Path(path).read_text(errors="replace").splitlines()):
    raise SystemExit("Registered Editor did not report the chosen exact Unity version.")
PY

editor_build=''
native_code=0
native() {
    local output=$1
    shift
    guard_outer
    active=1
    native_code=0
    "$unity" -batchmode -nographics "$@" -logFile "$output" || native_code=$?
    active=0
    guard_outer
    [[ -s "$output" ]] || die "Missing actual Editor log."
    local header
    header=$(sed -n '/^Unity Editor version:[[:space:]]*/{s/^Unity Editor version:[[:space:]]*//;p;q;}' "$output")
    [[ "$header" == "7000.0.0b2 (60b2a45256de)" ]] || die "Actual Unity version/revision differs from the exact observed b2 resolution."
    if [[ -z "$editor_build" ]]; then editor_build="$header"; printf '%s\n' "$header" > "$reports/editor-build.txt"; fi
    [[ "$header" == "$editor_build" ]] || die "Editor version/revision changed across arms."
    if grep -iEq 'error (CS|BC)[0-9]+|scripts have compiler errors|aborting batchmode due to failure|no valid unity editor license' "$output"; then
        die "Compiler or license error in $output."
    fi
    if grep -E '(com\.tl\.target|com\.tl\.unity|Tl\.Target|Tl\.Unity|target24-stock-|target24-candidate-|target24-tl-|Assets[/\\]).*warning [A-Z]+[0-9]+' "$output"; then
        die "Own package compiler warning in $output."
    fi
}

manifest() {
    local project=$1 package=$2
    python3 -B - "$project" "$package" "$tl/unity/com.tl.unity" <<'PY'
import json, sys
from pathlib import Path
project, target, tl = map(Path, sys.argv[1:])
path = project / "Packages" / "manifest.json"
if path.is_symlink() or not path.is_file():
    raise SystemExit("Unity did not generate an ordinary project manifest.")
dependencies = {
    "com.tl.target": "file:" + target.as_posix(),
    "com.tl.unity": "file:" + tl.as_posix(),
    "com.unity.burst": "1.8.25",
    "com.unity.collections": "6.7.0",
    "com.unity.entities": "6.7.0",
    "com.unity.entities.graphics": "7.0.0",
    "com.unity.test-framework": "1.6.0",
    "com.unity.test-framework.performance": "6.7.0",
    "com.unity.sdk.linux-x86_64": "1.1.1",
    "com.unity.toolchain.linux-x86_64-linux": "1.1.1",
}
path.write_text(json.dumps({"dependencies": dependencies, "testables": ["com.tl.target"]}, indent=2) + "\n")
PY
}
resolved() {
    local project=$1 package=$2 receipt=$3
    python3 -B - "$project" "$package" "$tl/unity/com.tl.unity" "$receipt" <<'PY'
import json, sys
from pathlib import Path
project, target, tl, receipt = map(Path, sys.argv[1:])
receipt.mkdir()
manifest, lock = [project / "Packages" / name for name in ("manifest.json", "packages-lock.json")]
for file in (manifest, lock):
    if not file.is_file() or file.is_symlink():
        raise SystemExit("Actual manifest or resolved lock is missing or linked.")
    (receipt / file.name).write_bytes(file.read_bytes())
m = json.loads((receipt / manifest.name).read_text())
l = json.loads((receipt / lock.name).read_text())
local = {"com.tl.target": (target, "0.1.0"), "com.tl.unity": (tl, "0.4.0-preview.1")}
direct = {
    "com.unity.burst": "1.8.25",
    "com.unity.collections": "6.7.0",
    "com.unity.entities": "6.7.0",
    "com.unity.entities.graphics": "7.0.0",
    "com.unity.test-framework": "1.6.0",
    "com.unity.test-framework.performance": "6.7.0",
    "com.unity.sdk.linux-x86_64": "1.1.1",
    "com.unity.toolchain.linux-x86_64-linux": "1.1.1",
}
expected = dict(direct)
expected.update({name: "file:" + path.as_posix() for name, (path, _) in local.items()})
if m != {"dependencies": expected, "testables": ["com.tl.target"]}:
    raise SystemExit("Actual project manifest changed.")
deps = l["dependencies"]
for name, (path, version) in local.items():
    entry = deps[name]
    v = entry["version"]
    if not v.startswith("file:") or entry["source"] != "local" or entry["depth"] != 0:
        raise SystemExit("Resolved package is not the requested local top-level source: " + name)
    resolved = (project / "Packages" / v[5:]).resolve(strict=True)
    if resolved != path.resolve(strict=True):
        raise SystemExit("Resolved local package path differs: " + name)
    package = json.loads((resolved / "package.json").read_text())
    if package["name"] != name or package["version"] != version:
        raise SystemExit("Actual local package identity differs: " + name)
    entry["version"] = "file:<" + name + ">"
observed_b2 = {
    "com.unity.burst": ("2.0.0", "builtin"),
    "com.unity.collections": ("7.0.0", "builtin"),
    "com.unity.entities": ("7.0.0", "builtin"),
    "com.unity.entities.graphics": ("7.0.0", "builtin"),
    "com.unity.test-framework": ("1.9.0", "builtin"),
    "com.unity.test-framework.performance": ("7.0.0", "builtin"),
    "com.unity.sdk.linux-x86_64": ("1.1.1", "registry"),
    "com.unity.toolchain.linux-x86_64-linux": ("1.1.1", "registry"),
}
if set(observed_b2) != set(direct):
    raise SystemExit("Observed direct package expectation differs from the pinned manifest keys.")
for name, (version, source) in observed_b2.items():
    entry = deps[name]
    if entry["version"] != version or entry["depth"] != 0 or entry["source"] != source:
        actual = (entry.get("version"), entry.get("source"), entry.get("depth"))
        raise SystemExit(f"Resolved b2 direct package differs: {name}; actual={actual}, expected={(version, source, 0)}")
(receipt / "normalized-lock.json").write_text(json.dumps(l, sort_keys=True, indent=2) + "\n")
print("TARGET24_RESOLVED", str(receipt))
PY
}

result() {
    local xml=$1 code=$2 mode=$3
    python3 -B - "$xml" "$code" "$mode" "$named" <<'PY'
import re, sys, xml.etree.ElementTree as ET
path, exit_code, mode, named = sys.argv[1:]
root = ET.parse(path).getroot()
cases = list(root.iter("test-case"))
if not cases or len({case.attrib["fullname"] for case in cases}) != len(cases):
    raise SystemExit("Missing or duplicate actual native test cases.")
selected = {}
for case in cases:
    match = re.fullmatch(re.escape(named) + r"\((false|true)\)", case.attrib["fullname"], re.IGNORECASE)
    if match:
        selected[match[1].lower()] = case
def totals():
    values = {result: sum(c.attrib["result"] == result for c in cases)
              for result in ("Passed", "Failed", "Skipped", "Inconclusive")}
    expected = {"total": len(cases), "passed": values["Passed"], "failed": values["Failed"],
                "skipped": values["Skipped"], "inconclusive": values["Inconclusive"]}
    if sum(values.values()) != len(cases) or any(int(root.attrib[k]) != v for k, v in expected.items()):
        raise SystemExit("Unexpected actual NUnit result counts.")
    return values
counts = totals()
if mode == "stock":
    if int(exit_code) == 0 or len(cases) != 2 or set(selected) != {"true", "false"} or counts != {"Passed":0,"Failed":2,"Skipped":0,"Inconclusive":0}:
        raise SystemExit("Stock must execute exactly the two actual expected failing lifecycle cases.")
    for case in selected.values():
        message = case.findtext("./failure/message") or ""
        stack = case.findtext("./failure/stack-trace") or ""
        if not re.search(r"Expected:\s+False", message, re.IGNORECASE) or not re.search(r"But was:\s+True", message, re.IGNORECASE) or named not in stack:
            raise SystemExit("Native stock failed for a different reason, not the previous global-name assertion.")
        print("TARGET24_STOCK_RED", case.attrib["fullname"], message.strip())
else:
    expected = ({
        "Tl.Target.Authoring.Tests", "Tl.Target.Clips.GameObject.Tests", "Tl.Target.Clips.Tests",
        "Tl.Target.Entities.Tests", "Tl.Target.GoesBack.Tests"
    } if mode == "EditMode" else {"Tl.Target.Tests", "Tl.Target.Clips.GameObject.Play.Tests"})
    assemblies = {}
    for suite in root.iter("test-suite"):
        if suite.attrib.get("type") == "Assembly":
            members = list(suite.iter("test-case"))
            if members:
                name = suite.attrib["name"].removesuffix(".dll")
                if name in assemblies:
                    raise SystemExit("Duplicate test assembly: " + name)
                assemblies[name] = members
    if set(assemblies) != expected or sum(map(len, assemblies.values())) != len(cases):
        raise SystemExit(f"Not all applicable Target assemblies executed: {sorted(assemblies)}")
    if any(not any(c.attrib["result"] == "Passed" for c in members) for members in assemblies.values()):
        raise SystemExit("An applicable Target test assembly did not actually pass any case.")
    allowed = "Tl.Targeting.Tests.RouteSpeed.HundredThousandLegsFindTheirPlayersTarget"
    for case in cases:
        if case.attrib["result"] == "Skipped" and not (mode == "EditMode" and case.attrib["fullname"] == allowed and case.attrib.get("runstate") == "Explicit"):
            raise SystemExit("Unexpected skipped case: " + case.attrib["fullname"])
    if int(exit_code) != 0 or counts["Failed"] or counts["Inconclusive"]:
        raise SystemExit("Candidate actual native test gate failed.")
    if mode == "PlayMode" and (set(selected) != {"true", "false"} or any(c.attrib["result"] != "Passed" for c in selected.values())):
        raise SystemExit("Both actual native global-name lifecycle regressions must pass.")
    for name, members in sorted(assemblies.items()):
        print("TARGET24_NATIVE_ASSEMBLY", name, len(members))
    for case in selected.values():
        print("TARGET24_CANDIDATE_PASS", case.attrib["fullname"])
print("TARGET24_NATIVE_RESULT", mode, counts)
PY
}

mkdir "$reports/stock" "$reports/candidate"
native "$reports/stock/create.log" -quit -createProject "$stock_project"
[[ "$native_code" == 0 && -f "$stock_project/ProjectSettings/ProjectVersion.txt" ]] || die "Stock project creation failed."
manifest "$stock_project" "$stock"
native "$reports/stock/compile.log" -quit -projectPath "$stock_project"
[[ "$native_code" == 0 ]] || die "Stock package compilation failed before any test."
resolved "$stock_project" "$stock" "$reports/stock/compile-graph"
verify_inputs
native "$reports/stock/PlayMode.log" -projectPath "$stock_project" -runTests -testPlatform PlayMode -testFilter "$named" -testResults "$reports/stock/PlayMode.xml"
stock_code=$native_code
printf '%s\n' "$stock_code" > "$reports/stock/PlayMode.exit"
resolved "$stock_project" "$stock" "$reports/stock/graph"
cmp "$reports/stock/compile-graph/normalized-lock.json" "$reports/stock/graph/normalized-lock.json" ||
    die "Actual stock resolved dependency graph changed between compilation and tests."
verify_inputs
result "$reports/stock/PlayMode.xml" "$stock_code" stock

native "$reports/candidate/create.log" -quit -createProject "$candidate_project"
[[ "$native_code" == 0 && -f "$candidate_project/ProjectSettings/ProjectVersion.txt" ]] || die "Candidate project creation failed."
manifest "$candidate_project" "$candidate"
native "$reports/candidate/compile.log" -quit -projectPath "$candidate_project"
[[ "$native_code" == 0 ]] || die "Candidate package compilation failed before any test."
resolved "$candidate_project" "$candidate" "$reports/candidate/compile-graph"
verify_inputs
cmp "$reports/stock/graph/normalized-lock.json" "$reports/candidate/compile-graph/normalized-lock.json" ||
    die "Actual candidate and stock resolved dependency graphs differ at compilation."
for mode in EditMode PlayMode; do
    native "$reports/candidate/$mode.log" -projectPath "$candidate_project" -runTests -testPlatform "$mode" -testResults "$reports/candidate/$mode.xml"
    code=$native_code
    printf '%s\n' "$code" > "$reports/candidate/$mode.exit"
    resolved "$candidate_project" "$candidate" "$reports/candidate/$mode-graph"
    verify_inputs
    cmp "$reports/stock/graph/normalized-lock.json" "$reports/candidate/$mode-graph/normalized-lock.json" ||
        die "Actual stock and candidate resolved dependency graphs differ."
    result "$reports/candidate/$mode.xml" "$code" "$mode"
done
guard_outer
release_lock || die "Cannot safely release the owned shared lock."
printf '%s\n' "$token" > "$reports/cleanup-safe"
printf 'TARGET24: actual lifecycle correctness qualification only; matched ordinary native cost is a separate gate.\n'
