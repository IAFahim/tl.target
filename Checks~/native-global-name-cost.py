import hashlib
import importlib.util
import io
import json
import os
import platform
import re
import shutil
import signal
import stat
import statistics
import subprocess
import sys
import tarfile
import time
import xml.etree.ElementTree as ET
from pathlib import Path

BASE = "1efc3afec7d6816f86556c7eb1ece07d5632b27a"
BASE_TREE = "206a81d22545db99f89c5e3857cea0c5e5ef84c2"
CANDIDATE = "d5dd20444e422daaaca1afb11ee7af5192ebb42c"
CANDIDATE_TREE = "b54e00f037fa19b179096afe30ff44fe5d5001a8"
CANDIDATE_PARENT = "5b711601c9a40a34ed71871a5466c301f3174a94"
CANDIDATE_PARENT_TREE = "f39bfb3fce540258d1739c775e8b2a29b17da3c4"
TL = "aa1f748f551f60ab84e795cb447ffc32524ef304"
TL_TREE = "6eb0c30c7729a709af2684b3db595b8671fe680b"
PARENT = "cf6f60b2db1a46976d65437ce11b482a13543e99"
PARENT_TREE = "c5d6754be68ef4471dc13725b2002a16d299447a"
COST_REBIND_PARENT = "bad02f1a9bc4e4fca16267266ce3076b16b2f597"
COST_REBIND_PARENT_TREE = "203f70015829e3975707e4ec6b64aa8264c5a903"
READINESS_PARENT = "e0f98821de66fc7d4c0d23c24269104c07fb6c60"
READINESS_PARENT_TREE = "84c6e954984a8c17292d88dab163cf4f1e56550c"
PREVIOUS_PARENT = "66a040f1f9e5dc9cb4a56d921524ead8508d3eff"
PREVIOUS_PARENT_TREE = "1ce248723672e68bf429550fa6c224665cbb1755"
EARLIER_PARENT = "c246101edd728c43db311775d9cba2b896cadc04"
EARLIER_PARENT_TREE = "c8adee8710aa7b6f1cd945b05b700b1efeb6c93d"
ORIGINAL_PARENT = "f09965c6e23ee465333ec4640844d91512ba73ba"
ORIGINAL_PARENT_TREE = "72e8a2b522571e5144f267025d6895165933ed42"
BRANCH = "refs/heads/ci/24-global-name-native-cost"
WORKFLOW = ".github/workflows/native-global-name-cost.yml"
CONTROLLER = "Checks~/native-global-name-cost.py"
FIXTURE = "Checks~/native-global-name-cost-test.cs"
GENERATED = "Checks~/native-global-name-cost-generated.py"
GENERATED_EXPECTED = "Checks~/native-global-name-cost-generated.json"
GENERATED_SHA = "9ef3aa12469315a1dc2541bbc0eb24d6de15edf0d7893d0a1932ac11858315d7"
GENERATED_EXPECTED_SHA = "450b0ae9bc55450d6237187d9da1cf9ab11f5a83a1fc2b40dfbb7a989b02b10a"
FIXTURE_SHA = "4a97aacb44de3b5c18d0d8322585cf375dace48876d29f2d4f0f738536ca4765"
MENU = "Checks~/native-global-name-cost-menu.py"
MENU_SOURCE = "Checks~/native-global-name-cost-menu.cs"
MENU_SHA = "5b1082bacddaa7f38b8b50ae500e1fadc84799825530b5ac9f36f02a72b128f3"
MENU_SOURCE_SHA = "2aec0afcc2ef5a5ab41689b1fb67f7ec97f019d942648ea7b27986b04d70cdba"
TEST = "Tl.Target.Tests/TlSpawnTests.cs"
PRODUCT = "Tl.Target/TlTargets.cs"
TEST_NAME = "Tl.Targeting.Tests.TlSpawnTests.OrdinaryGlobalNameActivationCost"
NORMAL_LOCK = "4cca35020473e76751655aa50e54e79022ee015f084f888c2f96938a244ac82b"
EDITOR_VERSION = "7000.0.0b2"
EDITOR_BUILD = "7000.0.0b2 (60b2a45256de)"
RUNNER = "tl.target-unity-local-linux"
PHASES = ("prepare", "generate-stock", "compile-stock", "generate-candidate", "compile-candidate",
          "pair1-stock", "pair1-candidate", "pair2-candidate", "pair2-stock",
          "pair3-stock", "pair3-candidate", "pair4-candidate", "pair4-stock",
          "pair5-stock", "pair5-candidate", "finish")
DECLARED = {
    "com.unity.burst": "1.8.25",
    "com.unity.collections": "6.7.0",
    "com.unity.entities": "6.7.0",
    "com.unity.entities.graphics": "7.0.0",
    "com.unity.test-framework": "1.6.0",
    "com.unity.test-framework.performance": "6.7.0",
    "com.unity.sdk.linux-x86_64": "1.1.1",
    "com.unity.toolchain.linux-x86_64-linux": "1.1.1",
}
RESOLVED = {
    "com.unity.burst": ("2.0.0", "builtin"),
    "com.unity.collections": ("7.0.0", "builtin"),
    "com.unity.entities": ("7.0.0", "builtin"),
    "com.unity.entities.graphics": ("7.0.0", "builtin"),
    "com.unity.test-framework": ("1.9.0", "builtin"),
    "com.unity.test-framework.performance": ("7.0.0", "builtin"),
    "com.unity.sdk.linux-x86_64": ("1.1.1", "registry"),
    "com.unity.toolchain.linux-x86_64-linux": ("1.1.1", "registry"),
}
MAX_WALL_SECONDS = 10800
MAX_ACTIVE_SECONDS = 3600
MAX_PHASE_SECONDS = 600
RESERVE_BYTES = 8 * 1024**3
ADMISSION_MEMORY_BYTES = 20 * 1024**3

def require(condition, message):
    if not condition:
        raise RuntimeError(message)

def sh(args, cwd=None):
    return subprocess.check_output(args, cwd=cwd).decode().strip()

def sha(data):
    return hashlib.sha256(data).hexdigest()

def file_sha(path):
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()

def git_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()

def write_json(path, value):
    temporary = path.with_name(path.name + ".new")
    absent(temporary)
    with temporary.open("x") as handle:
        handle.write(json.dumps(value, sort_keys=True, indent=2) + "\n")
    os.replace(temporary, path)

def ordinary_dir(path):
    require(path.is_dir() and not path.is_symlink() and path.resolve(strict=True) == path,
            "Unverified ordinary directory: " + str(path))
    return path

def ordinary_file(path):
    require(path.is_file() and not path.is_symlink() and path.resolve(strict=True) == path,
            "Unverified ordinary file: " + str(path))
    return path

def absent(path):
    require(not path.exists() and not path.is_symlink(), "Path is not new: " + str(path))

def git(cwd, *args):
    return sh(["git", "-C", str(cwd), *args])

def verify(control):
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    require(os.environ["GITHUB_REPOSITORY"] == "IAFahim/tl.target"
            and os.environ["GITHUB_ACTOR"] == os.environ["GITHUB_TRIGGERING_ACTOR"] == "IAFahim"
            and os.environ["GITHUB_EVENT_NAME"] == "push"
            and os.environ["GITHUB_REF"] == BRANCH
            and os.environ["GITHUB_RUN_ATTEMPT"] == "1"
            and os.environ["GITHUB_WORKFLOW_REF"] == "IAFahim/tl.target/" + WORKFLOW + "@" + BRANCH
            and re.fullmatch(r"[0-9a-f]{40}", os.environ["GITHUB_SHA"])
            and re.fullmatch(r"[0-9]+", os.environ["GITHUB_RUN_ID"])
            and event["repository"]["id"] == 1513959439
            and event["repository"]["owner"]["login"] == event["sender"]["login"] == "IAFahim"
            and event["ref"] == BRANCH and event["created"] is False
            and event["forced"] is False and event["deleted"] is False
            and event["before"] == PARENT and event["after"] == os.environ["GITHUB_SHA"],
            "Only the exact owner nonforce child of the measured resource-admission hold may run.")
    tip = sh(["git", "ls-remote", "--exit-code", "--refs", "https://github.com/IAFahim/tl.target.git", BRANCH])
    head = os.environ["GITHUB_SHA"]
    require(tip == head + "\t" + BRANCH and git(control, "rev-parse", "HEAD") == head
            and git(control, "show", "-s", "--format=%P", "HEAD") == PARENT
            and git(control, "rev-parse", PARENT + "^{tree}") == PARENT_TREE
            and git(control, "show", "-s", "--format=%P", PARENT) == COST_REBIND_PARENT
            and git(control, "rev-parse", COST_REBIND_PARENT + "^{tree}") == COST_REBIND_PARENT_TREE
            and git(control, "show", "-s", "--format=%P", COST_REBIND_PARENT) == READINESS_PARENT
            and git(control, "rev-parse", READINESS_PARENT + "^{tree}") == READINESS_PARENT_TREE
            and git(control, "show", "-s", "--format=%P", READINESS_PARENT) == PREVIOUS_PARENT
            and git(control, "rev-parse", PREVIOUS_PARENT + "^{tree}") == PREVIOUS_PARENT_TREE
            and git(control, "show", "-s", "--format=%P", PREVIOUS_PARENT) == EARLIER_PARENT
            and git(control, "rev-parse", EARLIER_PARENT + "^{tree}") == EARLIER_PARENT_TREE
            and git(control, "show", "-s", "--format=%P", EARLIER_PARENT) == ORIGINAL_PARENT
            and git(control, "rev-parse", ORIGINAL_PARENT + "^{tree}") == ORIGINAL_PARENT_TREE
            and sorted(git(control, "diff", "--name-status", PARENT, head).splitlines())
            == sorted("M\t" + name for name in (CONTROLLER, WORKFLOW))
            and sorted(git(control, "diff", "--name-status", ORIGINAL_PARENT, head).splitlines())
            == sorted("A\t" + name for name in (CONTROLLER, FIXTURE, WORKFLOW, GENERATED, GENERATED_EXPECTED, MENU, MENU_SOURCE)),
            "Unexpected live tip, resource-held parent, original ancestry, or exact validation-only paths.")
    for name in (CONTROLLER, FIXTURE, WORKFLOW, GENERATED, GENERATED_EXPECTED, MENU, MENU_SOURCE):
        require(git(control, "ls-tree", "HEAD", name).split()[0] == "100644"
                and git_blob(ordinary_file(control / name).read_bytes()) == git(control, "rev-parse", "HEAD:" + name),
                "Changed validation file identity: " + name)
    require(file_sha(control / FIXTURE) == FIXTURE_SHA and file_sha(control / GENERATED) == GENERATED_SHA
            and file_sha(control / GENERATED_EXPECTED) == GENERATED_EXPECTED_SHA
            and file_sha(control / MENU) == MENU_SHA and file_sha(control / MENU_SOURCE) == MENU_SOURCE_SHA, "Exact fixture/generated/menu validation sources changed.")
    print("TARGET24_COST_VALIDATED", head, BASE, CANDIDATE, TL, flush=True)

def load_generated(control):
    path = ordinary_file(control / GENERATED)
    require(file_sha(path) == GENERATED_SHA, "Exact generated validator changed.")
    spec = importlib.util.spec_from_file_location("target24_generated", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module, module.load_expected(control / GENERATED_EXPECTED)

def load_menu(control):
    path = ordinary_file(control / MENU)
    require(file_sha(path) == MENU_SHA and file_sha(control / MENU_SOURCE) == MENU_SOURCE_SHA, "Exact menu readiness validator changed.")
    spec = importlib.util.spec_from_file_location("target24_menu", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    require(module.HELPER_SHA == MENU_SOURCE_SHA, "Menu helper SHA mismatch.")
    return module

def completed_arms(phase, prefix, after=False):
    position = len(PHASES) if phase == "cleanup" else PHASES.index(phase)
    bound = position + int(after)
    return tuple(arm for arm in ("stock", "candidate") if PHASES.index(prefix + arm) < bound)

def generated_arms(phase, after=False):
    return completed_arms(phase, "generate-", after)

def ready_arms(phase, after=False):
    return completed_arms(phase, "compile-", after)

def runner_identity():
    require(os.environ["RUNNER_NAME"] == RUNNER and os.environ["RUNNER_OS"] == "Linux"
            and os.environ["RUNNER_ARCH"] == "X64"
            and os.environ.get("ACTIONS_RUNNER_HOOK_JOB_STARTED") == "/home/i/actions-runners/hooks/job-started.sh"
            and os.environ.get("ACTIONS_RUNNER_HOOK_JOB_COMPLETED") == "/home/i/actions-runners/hooks/job-completed.sh",
            "Wrong native runner or approved existing admin hook route.")
    home = ordinary_dir(Path(os.environ["HOME"]))
    require(home == Path("/home/i") and home.stat().st_uid == os.geteuid(), "Unexpected runner home/owner.")
    cpu = sorted(set(line.split(":", 1)[1].strip()
                     for line in Path("/proc/cpuinfo").read_text().splitlines()
                     if line.startswith("model name") and ":" in line))
    require(bool(cpu), "Could not identify actual host CPU.")
    return {"runner": RUNNER, "uid": os.geteuid(), "boot": sha(Path("/proc/sys/kernel/random/boot_id").read_bytes()),
            "cpu": cpu, "count": os.cpu_count(), "kernel": platform.release(), "machine": platform.machine()}

def idle():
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
            raise RuntimeError("Active Unity Editor identity at PID " + entry.name)
        if executable is None and comm is not None and comm.startswith("Unity"):
            raise RuntimeError("Uninspectable relevant Unity process at PID " + entry.name)
        if executable is None and comm is None:
            try:
                owner = process.stat().st_uid
            except FileNotFoundError:
                continue
            except OSError as failure:
                raise RuntimeError("Ambiguous process identity at PID " + entry.name) from failure
            require(owner != uid, "Uninspectable runner-owned process at PID " + entry.name)
    print("TARGET24_COST_IDLE", flush=True)

def quiet(report):
    def read():
        result = {}
        for line in Path("/proc/stat").read_text().splitlines():
            parts = line.split()
            if not parts:
                continue
            name, *raw = parts
            if re.fullmatch(r"cpu(?:[0-9]+)?", name):
                values = list(map(int, raw[:8]))
                require(len(values) == 8, "Missing actual CPU counters.")
                result[name] = (sum(values), values[3])
        return result
    idle()
    first = read()
    time.sleep(1)
    last = read()
    idle()
    require(first.keys() == last.keys() and "cpu" in first and len(first) > 1,
            "CPU topology changed during quiet sample.")
    fractions = {}
    for name, (total, idle_ticks) in first.items():
        delta = last[name][0] - total
        rest = last[name][1] - idle_ticks
        require(delta > 0 and 0 <= rest <= delta, "Invalid actual CPU idle sample.")
        fractions[name] = rest / delta
    minimum = min(value for name, value in fractions.items() if name != "cpu")
    write_json(report, {"idle_fraction": fractions["cpu"], "min_logical_cpu_idle": minimum,
                        "all_cpu_fractions": fractions, "load_average": os.getloadavg()})
    require(fractions["cpu"] >= 0.95 and minimum >= 0.90,
            "Host was not quiet during the predeclared one-second CPU-idle check.")

def resources(home, reports, workspace):
    fields = [line for line in Path("/proc/meminfo").read_text().splitlines() if line.startswith("MemAvailable:")]
    require(len(fields) == 1 and len(fields[0].split()) == 3 and fields[0].split()[2] == "kB",
            "Missing actual host available-memory receipt.")
    return {"memory": int(fields[0].split()[1]) * 1024,
            "project_disk": shutil.disk_usage(home).free,
            "report_disk": shutil.disk_usage(reports).free,
            "workspace_disk": shutil.disk_usage(workspace).free}

def reserve_ok(sample):
    return all(value >= RESERVE_BYTES for value in sample.values())

def require_admission_memory(sample, phase):
    available = sample["memory"]
    require(available >= ADMISSION_MEMORY_BYTES,
            "Insufficient host MemAvailable for " + phase + " before launch: "
            + str(available) + " B; require " + str(ADMISSION_MEMORY_BYTES)
            + " B. No Editor launched for this phase.")

def root_identity(root):
    st = ordinary_dir(root).stat()
    return [st.st_uid, st.st_dev, st.st_ino]

def binary_stat(editor):
    s = ordinary_file(editor).stat()
    return [s.st_dev, s.st_ino, s.st_size, s.st_mtime_ns]

def tree_manifest(root):
    ordinary_dir(root)
    files = {}
    for path in sorted(root.rglob("*")):
        require(not path.is_symlink(), "Unexpected linked source/assembly file: " + str(path))
        if path.is_file():
            files[path.relative_to(root).as_posix()] = file_sha(path)
        else:
            require(path.is_dir(), "Unexpected nonordinary source/assembly entry: " + str(path))
    return files

def checkout(cwd, commit, tree):
    ordinary_dir(cwd)
    require(git(cwd, "rev-parse", "HEAD") == commit and git(cwd, "rev-parse", "HEAD^{tree}") == tree
            and not git(cwd, "status", "--porcelain", "--untracked-files=all"),
            "Source checkout differs from exact accepted/reviewed bytes: " + str(cwd))

def verify_candidate_revision(cwd):
    require(git(cwd, "show", "-s", "--format=%P", "HEAD") == CANDIDATE_PARENT
            and git(cwd, "rev-parse", CANDIDATE_PARENT + "^{tree}") == CANDIDATE_PARENT_TREE
            and git(cwd, "show", "-s", "--format=%P", CANDIDATE_PARENT) == BASE
            and git(cwd, "rev-parse", BASE + "^{tree}") == BASE_TREE
            and git(cwd, "diff", "--name-status", CANDIDATE_PARENT, "HEAD") == "M\t" + PRODUCT
            and git(cwd, "rev-parse", CANDIDATE_PARENT + ":" + PRODUCT) == "b9e515aac9d8e08d7f91eb121e21352b8249f2d9"
            and git(cwd, "rev-parse", "HEAD:" + PRODUCT) == "7819c0180e392b444f03372d604e8fb6f158b938"
            and git(cwd, "rev-parse", CANDIDATE_PARENT + ":" + TEST) == git(cwd, "rev-parse", "HEAD:" + TEST)
            == "4808431bcb8d824a73eb2c7e8637ea9e3c06c308",
            "Wrong revised candidate parent, exact single product change, or unchanged native test fixture.")

def archive(cwd, destination, selected=()):
    destination.mkdir(mode=0o700)
    args = ["git", "-C", str(cwd), "ls-tree", "-r", "-z", "HEAD", "--", *selected]
    expected = {}
    for item in subprocess.check_output(args).split(b"\0"):
        if item:
            entry, name = item.split(b"\t", 1)
            mode, kind, blob = entry.decode().split()
            require(kind == "blob" and mode in ("100644", "100755"), "Unsupported archived source entry.")
            expected[name.decode()] = (mode, blob)
    raw = subprocess.check_output(["git", "-C", str(cwd), "archive", "--format=tar", "HEAD", *selected])
    with tarfile.open(fileobj=io.BytesIO(raw)) as source:
        for item in source.getmembers():
            path = Path(item.name)
            require(not path.is_absolute() and ".." not in path.parts and (item.isfile() or item.isdir()),
                    "Unverified archived source member.")
        source.extractall(destination, filter="data")
    actual = tree_manifest(destination)
    require(actual.keys() == expected.keys(), "Archived paths differ from immutable Git tree.")
    for name, (mode, blob) in expected.items():
        p = destination / name
        require(git_blob(p.read_bytes()) == blob and bool(p.stat().st_mode & stat.S_IXUSR) == (mode == "100755"),
                "Archived blob/mode differs: " + name)

def choose_editor(root):
    resolver = root / "stock/tl/eng/unity/unity_editor.py"
    require(git_blob(ordinary_file(resolver).read_bytes()) == "17cc190cb1c02f330973ed45c1eb7037f2842147",
            "Pinned installed-Editor resolver changed.")
    spec = importlib.util.spec_from_file_location("pinned_editor", resolver)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    installed = {v: p for v, p in module.installed().items()
                 if re.fullmatch(r"7000\.\d+\.\d+[abfp]\d+(?:c\d+)?", v)}
    require(bool(installed) and max(installed, key=module.order) == EDITOR_VERSION,
            "Newest installed exact b2 is unavailable; no install or fallback.")
    editor = ordinary_file(Path(installed[EDITOR_VERSION]).resolve(strict=True))
    require(editor.name == "Unity" and os.access(editor, os.X_OK), "Unexpected existing Editor executable.")
    return editor, {"path": str(editor), "sha256": file_sha(editor), "stat": binary_stat(editor)}

def target_package(root, arm):
    return root / arm / "target"

def tl_package(root, arm):
    return root / arm / "tl/unity/com.tl.unity"

def arm_project(root, arm):
    return root / arm / "project"

def manifest(project, package, tl):
    path = ordinary_file(project / "Packages" / "manifest.json")
    deps = dict(DECLARED)
    deps.update({"com.tl.target": "file:" + str(package), "com.tl.unity": "file:" + str(tl)})
    path.write_text(json.dumps({"dependencies": deps, "testables": ["com.tl.target"]}, indent=2) + "\n")

def resolved(project, package, tl, receipt):
    receipt.mkdir()
    manifest_path = ordinary_file(project / "Packages" / "manifest.json")
    lock_path = ordinary_file(project / "Packages" / "packages-lock.json")
    for path in (manifest_path, lock_path):
        shutil.copyfile(path, receipt / path.name)
    actual_manifest = json.loads(manifest_path.read_text())
    lock = json.loads(lock_path.read_text())
    local = {"com.tl.target": (package, "0.1.0"), "com.tl.unity": (tl, "0.4.0-preview.1")}
    expected = dict(DECLARED)
    expected.update({name: "file:" + str(path) for name, (path, _) in local.items()})
    require(actual_manifest == {"dependencies": expected, "testables": ["com.tl.target"]},
            "Actual local package manifest differs.")
    deps = lock["dependencies"]
    for name, (path, version) in local.items():
        entry = deps[name]
        v = entry["version"]
        require(v.startswith("file:") and entry["source"] == "local" and entry["depth"] == 0,
                "Not the exact direct local package: " + name)
        actual_path = (project / "Packages" / v[5:]).resolve(strict=True)
        package_identity = json.loads(ordinary_file(actual_path / "package.json").read_text())
        require(actual_path == path and package_identity["name"] == name
                and package_identity["version"] == version, "Wrong local package identity: " + name)
        entry["version"] = "file:<" + name + ">"
    require(set(DECLARED) == set(RESOLVED), "Declared and observed b2 keys differ.")
    for name, (version, source) in RESOLVED.items():
        entry = deps[name]
        require((entry["version"], entry["source"], entry["depth"]) == (version, source, 0),
                "Actual direct resolved b2 package differs: " + name)
    write_json(receipt / "normalized-lock.json", lock)
    require(file_sha(receipt / "normalized-lock.json") == NORMAL_LOCK,
            "Actual complete normalized transitive package graph differs from prior verified b2 native graph.")

def assemblies(project):
    base = ordinary_dir(project / "Library" / "ScriptAssemblies")
    dlls = {path.name: file_sha(ordinary_file(path)) for path in sorted(base.glob("*.dll"))}
    require("Tl.Target.dll" in dlls and "Tl.Target.Tests.dll" in dlls and len(dlls) > 2,
            "Missing actual compiled product/test assemblies.")
    return dlls

def raw_result(xml, project, compiled):
    root = ET.parse(xml).getroot()
    cases = list(root.iter("test-case"))
    require(len(cases) == 1 and cases[0].get("fullname") == TEST_NAME
            and cases[0].get("result") == "Passed" and root.get("total") == root.get("passed") == "1"
            and root.get("failed") == root.get("skipped") == root.get("inconclusive") == "0",
            "The exact actual PlayMode cost test must pass with no skips.")
    output = cases[0].findtext("output") or ""
    rows = []
    loaded = {}
    runtime = digest = None
    for line in output.splitlines():
        line = line.strip()
        if line.startswith("TARGET24_COST_ASSEMBLY|"):
            _, name, binary, path = line.split("|")
            require(name in ("Tl.Target", "Tl.Target.Tests") and name not in loaded
                    and Path(path).resolve(strict=True) == project / "Library/ScriptAssemblies" / (name + ".dll")
                    and binary == compiled[name + ".dll"], "Loaded runtime DLL does not equal precompiled exact file.")
            loaded[name] = binary
        elif line.startswith("TARGET24_COST_RUNTIME|"):
            require(runtime is None, "Duplicate runtime receipt.")
            _, version, description, arch, frequency = line.split("|")
            require(version == "10.0.17" and "10.0.17" in description
                    and arch == "X64" and int(frequency) > 0, "Unexpected actual runtime/frequency.")
            runtime = [version, description, arch, int(frequency)]
        elif line.startswith("TARGET24_COST_DIGEST|"):
            require(digest is None, "Duplicate digest.")
            _, before, after = line.split("|")
            require(before == after and re.fullmatch(r"[0-9A-F]{16}", before), "Changed ordinary output digest.")
            digest = before
        elif line.startswith("TARGET24_COST_ROW|"):
            _, cohort, *values = line.split("|")
            index, count, wall, cpu, allocated, g0, g1, g2 = map(int, values)
            require(cohort in ("named", "unnamed") and index in range(7) and count == 32768
                    and wall > 0 and cpu > 0 and allocated == g0 == g1 == g2 == 0,
                    "Invalid or nonzero-allocation/GC actual row.")
            rows.append([cohort, index, count, wall, cpu, allocated, g0, g1, g2])
    expected_order = [(cohort, i) for i in range(7)
                      for cohort in (("unnamed", "named") if i % 2 == 0 else ("named", "unnamed"))]
    expected_digest = 14695981039346656037
    for i in range(64):
        for value in (i, 32768 + 32100 + i, 1, 0):
            expected_digest = ((expected_digest ^ value) * 1099511628211) & ((1 << 64) - 1)
    require([(x[0], x[1]) for x in rows] == expected_order and len(loaded) == 2
            and runtime is not None and digest == f"{expected_digest:016X}",
            "Missing actual measured rows, identity receipts, or ordinary expected digest.")
    return {"rows": rows, "runtime": runtime, "digest": digest, "loaded": loaded}

def summarize(root):
    identity = json.loads(ordinary_file(root / "identity.json").read_text())
    reports = []
    cumulative = 0.0
    previous_wall = 0.0
    generated_hashes = {arm: file_sha(ordinary_file(root / (arm + "-generated.json"))) for arm in ("stock", "candidate")}
    equality_sha = file_sha(ordinary_file(root / "generated-equivalence.json"))
    menu_generated_hashes = {arm: file_sha(ordinary_file(root / (arm + "-menu-generated.json"))) for arm in ("stock", "candidate")}
    menu_ready_hashes = {arm: file_sha(ordinary_file(root / (arm + "-menu-ready.json"))) for arm in ("stock", "candidate")}
    menu_equality_sha = file_sha(ordinary_file(root / "menu-equivalence.json"))
    for phase in PHASES[:-1]:
        path = ordinary_dir(root / "receipts" / phase)
        receipt = json.loads(ordinary_file(path / "phase.json").read_text())
        require(receipt["token"] == identity["token"] and receipt["phase"] == phase
                and receipt["root"] == identity["root"] and receipt["host"] == identity["host"]
                and receipt["editor"] == identity["editor"]
                and receipt["controller_sha256"] == identity["controller_sha256"]
                and receipt["fixture_sha256"] == identity["fixture_sha256"]
                and receipt["generated_helper_sha256"] == identity["generated_helper_sha256"] == GENERATED_SHA
                and receipt["generated_expected_sha256"] == identity["generated_expected_sha256"] == GENERATED_EXPECTED_SHA
                and receipt["menu_helper_sha256"] == identity["menu_helper_sha256"] == MENU_SHA
                and receipt["menu_source_sha256"] == identity["menu_source_sha256"] == MENU_SOURCE_SHA
                and receipt["menu_generated_receipts"] == {arm: menu_generated_hashes[arm] for arm in generated_arms(phase, True)}
                and receipt["menu_ready_receipts"] == {arm: menu_ready_hashes[arm] for arm in ready_arms(phase, True)}
                and receipt["menu_equivalence_sha256"] == (menu_equality_sha if len(ready_arms(phase, True)) == 2 else None)
                and receipt["generated_receipts"] == {arm: generated_hashes[arm] for arm in generated_arms(phase, True)}
                and receipt["generated_equivalence_sha256"] == (equality_sha if len(generated_arms(phase, True)) == 2 else None)
                and receipt["source_sha256"] == identity["source_sha256"] == file_sha(root / "source-manifests.json")
                and json.loads(ordinary_file(path / "host.json").read_text()) == identity,
                "Missing or changed exact phase/run/host receipt.")
        duration = receipt["phase_active_seconds"]
        cumulative += duration
        wall = receipt["wall_since_prepare_seconds"]
        require(0 < duration <= MAX_PHASE_SECONDS and cumulative == receipt["cumulative_active_seconds"]
                and cumulative <= MAX_ACTIVE_SECONDS and previous_wall <= wall <= MAX_WALL_SECONDS,
                "Actual phase active/wall timing receipt differs or exceeded budget.")
        previous_wall = wall
        if phase.startswith("pair") and phase in PHASES:
            measure = ordinary_file(path / "measure.json")
            arm = phase.split("-")[-1]
            compiled_receipt = ordinary_file(root / "receipts" / ("compile-" + arm) / "compiled.json")
            require(receipt["measure_sha256"] == file_sha(measure)
                    and receipt["compiled_sha256"] == file_sha(ordinary_file(path / "compiled.json"))
                    == file_sha(compiled_receipt),
                    "Actual stored measurement or compiled assembly receipt file changed.")
            reports.append((phase, json.loads(measure.read_text())))
    require(len(reports) == 10 and len({tuple(d["runtime"]) for _, d in reports}) == 1
            and len({d["digest"] for _, d in reports}) == 1, "Different runtime or ordinary outputs across sessions.")
    for arm in ("stock", "candidate"):
        require(len({tuple(sorted(d["loaded"].items())) for p, d in reports if p.endswith(arm)}) == 1,
                "Loaded compiled assembly identities drifted within an arm.")
    require(reports[0][1]["loaded"]["Tl.Target"] != reports[1][1]["loaded"]["Tl.Target"],
            "Actual stock and repaired product DLLs must differ.")
    pairs = []
    for index in range(5):
        pair = dict((phase.split("-")[-1], data) for phase, data in reports[index * 2:index * 2 + 2])
        out = {"pair": index + 1, "order": [p.split("-")[-1] for p, _ in reports[index * 2:index * 2 + 2]]}
        for cohort in ("unnamed", "named"):
            out[cohort] = {}
            for label, column in (("wall", 3), ("process_cpu", 4)):
                a = statistics.median(r[column] for r in pair["stock"]["rows"] if r[0] == cohort)
                b = statistics.median(r[column] for r in pair["candidate"]["rows"] if r[0] == cohort)
                out[cohort][label] = {"stock_ticks": a, "candidate_ticks": b, "change_pct": 100 * (b / a - 1)}
        pairs.append(out)
    return {"order": [p for p, _ in reports], "runtime": reports[0][1]["runtime"],
            "digest": reports[0][1]["digest"], "pairs": pairs,
            "native_active_seconds": cumulative, "wall_seconds_through_last_measurement": previous_wall,
            "generated_receipts": generated_hashes, "generated_equivalence_sha256": equality_sha,
            "menu_generated_receipts": menu_generated_hashes, "menu_ready_receipts": menu_ready_hashes, "menu_equivalence_sha256": menu_equality_sha,
            "assessment": "Actual evidence only. Independent reviewer must assess every paired cost and noise; no automatic speed/merge claim."}

def main():
    control = ordinary_dir(Path.cwd())
    verify(control)
    generated, expected_generated = load_generated(control)
    menu = load_menu(control)
    if len(sys.argv) == 2 and sys.argv[1] == "verify":
        return
    require(len(sys.argv) == 2 and (sys.argv[1] == os.environ["T24C_PHASE"]
            and sys.argv[1] in PHASES or sys.argv[1] == "cleanup" and os.environ["T24C_PHASE"] == "finish"),
            "Unknown reviewed phase.")
    phase = sys.argv[1]
    host = runner_identity()
    home = Path("/home/i")
    suffix = os.environ["GITHUB_RUN_ID"] + "-" + os.environ["GITHUB_RUN_ATTEMPT"]
    workspace = ordinary_dir(Path(os.environ["GITHUB_WORKSPACE"]).resolve(strict=True))
    control_phase = "finish" if phase == "cleanup" else phase
    require(control == workspace / ("target24-cost-control-" + suffix + "-" + control_phase),
            "Unexpected actual run-owned validation checkout path.")
    root = home / (".target24-native-cost-" + suffix)
    report = ordinary_dir(Path(os.environ["RUNNER_TEMP"]).resolve(strict=True)) / ("target24-cost-" + suffix + "-" + phase)
    absent(report)
    report.mkdir(mode=0o700)
    lock = Path(os.environ.get("STUDIO_UNITY_LOCK") or str(home / ".studio-unity.lock"))
    require(lock == home / ".studio-unity.lock" and lock.parent.resolve(strict=True) == home,
            "Unexpected exact demonstrated shared Unity lock path.")
    token = os.environ["GITHUB_REPOSITORY"] + "/" + suffix + "/" + os.environ["GITHUB_SHA"]
    marker = lock / "target24-cost-owner"
    owner = token + "/" + phase
    held = False
    active = False
    interrupted = False
    uncertain = False
    phase_start = time.monotonic()
    cumulative_active = 0.0
    phase_active = 0.0

    def on_signal(signum, _frame):
        nonlocal interrupted
        interrupted = True
        raise SystemExit(128 + signum)
    for sig in (signal.SIGHUP, signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, on_signal)

    def owns_lock():
        return held and lock.is_dir() and not lock.is_symlink() and list(lock.iterdir()) == [marker]             and marker.is_file() and not marker.is_symlink() and marker.read_text() == owner

    def guard():
        nonlocal uncertain
        try:
            require(owns_lock(), "Shared marker changed.")
            idle()
        except BaseException:
            uncertain = True
            raise

    def bound_root(identity):
        nonlocal uncertain
        try:
            require(identity["token"] == token and identity["root"] == root_identity(root)
                    and identity["host"] == runner_identity() and identity["lock"] == str(lock)
                    and identity["controller_sha256"] == file_sha(control / CONTROLLER)
                    and identity["fixture_sha256"] == file_sha(control / FIXTURE)
                    and identity["generated_helper_sha256"] == file_sha(control / GENERATED) == GENERATED_SHA
                    and identity["generated_expected_sha256"] == file_sha(control / GENERATED_EXPECTED) == GENERATED_EXPECTED_SHA
                    and identity["menu_helper_sha256"] == file_sha(control / MENU) == MENU_SHA
                    and identity["menu_source_sha256"] == file_sha(control / MENU_SOURCE) == MENU_SOURCE_SHA
                    and identity["source_sha256"] == file_sha(ordinary_file(root / "source-manifests.json")),
                    "Exact same-run canonical root/host/controller/source identity changed.")
        except BaseException:
            uncertain = True
            raise

    def wall_bound(identity):
        elapsed = time.monotonic() - identity["started_monotonic"]
        require(0 <= elapsed <= MAX_WALL_SECONDS and time.monotonic() - phase_start <= MAX_PHASE_SECONDS,
                "Whole run or individual phase exceeded predeclared wall cap.")

    def native(editor, args, log, measured=False):
        nonlocal active, uncertain, cumulative_active, phase_active
        guard()
        bound_root(identity)
        wall_bound(identity)
        require(0 <= cumulative_active and cumulative_active + MAX_PHASE_SECONDS <= MAX_ACTIVE_SECONDS
                and time.monotonic() - identity["started_monotonic"] + MAX_PHASE_SECONDS <= MAX_WALL_SECONDS,
                "Insufficient remaining finite active/wall budget for another whole Editor phase.")
        require(binary_stat(editor) == identity["editor"]["stat"], "Selected Editor changed before launch.")
        first = resources(home, report.parent, workspace)
        write_json(report / "reserve-before-editor.json", first)
        require(reserve_ok(first), "Insufficient actual memory or own scratch/report disk reserve before launch.")
        if phase in ("generate-stock", "generate-candidate"):
            require_admission_memory(first, phase)
        minimum = dict(first)
        samples = 1
        launcher = log.with_suffix(log.suffix + ".launcher")
        absent(launcher)
        active = True
        active_start = time.monotonic()
        deadline = min(phase_start + MAX_PHASE_SECONDS, active_start + MAX_ACTIVE_SECONDS - cumulative_active,
                       identity["started_monotonic"] + MAX_WALL_SECONDS)
        try:
            with launcher.open("xb") as stream:
                process = subprocess.Popen([str(editor), "-batchmode", "-nographics", *args, "-logFile", str(log)],
                                           stdout=stream, stderr=subprocess.STDOUT)
                while process.poll() is None:
                    sample = resources(home, report.parent, workspace)
                    minimum = {key: min(value, sample[key]) for key, value in minimum.items()}
                    samples += 1
                    if time.monotonic() >= deadline:
                        write_json(report / "reserve-active.json", {"minimum": minimum, "samples": samples, "deadline": True})
                        raise RuntimeError("Actual Editor deadline; retain shared lock and scratch, no kill.")
                    time.sleep(min(5, max(0, deadline - time.monotonic())))
                code = process.returncode
        except BaseException:
            uncertain = True
            raise
        active = False
        phase_active = time.monotonic() - active_start
        cumulative_active += phase_active
        last = resources(home, report.parent, workspace)
        minimum = {key: min(value, last[key]) for key, value in minimum.items()}
        write_json(report / "reserve-active.json", {"minimum": minimum, "samples": samples + 1, "deadline": False, "last": last})
        write_json(report / "active-time.json", {"phase_seconds": phase_active, "cumulative_seconds": cumulative_active})
        guard()
        bound_root(identity)
        wall_bound(identity)
        require(binary_stat(editor) == identity["editor"]["stat"], "Selected Editor changed during launch.")
        require(reserve_ok(minimum), "Actual reserve was breached during Editor lifetime; no qualification.")
        require(0 < phase_active <= MAX_PHASE_SECONDS and cumulative_active <= MAX_ACTIVE_SECONDS,
                "Actual Editor exceeded finite active-time budget.")
        lines = ordinary_file(log).read_text(errors="replace").splitlines()
        headers = [line.split(":", 1)[1].strip() for line in lines if line.startswith("Unity Editor version:")]
        require(bool(headers) and headers[0] == EDITOR_BUILD, "Wrong actual Editor revision.")
        require(code == 0, "Actual Editor process failed.")
        body = "\n".join(lines) + "\n" + ordinary_file(launcher).read_text(errors="replace")
        require(not re.search(r"error (CS|BC)\d+|scripts have compiler errors|aborting batchmode due to failure|no valid unity editor license", body, re.I),
                "Actual compiler/licensing failure.")
        require(not re.search(r"(?:com\.tl\.target|com\.tl\.unity|Tl\.Target|Tl\.Unity|target24-native-cost-|Assets[/\\]).*warning [A-Z]+\d+", body),
                "Own package/test compiler warning.")
        if measured:
            require(not re.search(r"(?im)^\s*Csc\s|\[ScriptCompilation\] Requested script compilation because:", body),
                    "Timed Editor imported or compiled changed actual assemblies; no measurement credit.")

    try:
        absent(lock)
        lock.mkdir(mode=0o700)
        held = True
        marker.write_text(owner)
        guard()
        setup_reserve = resources(home, report.parent, workspace)
        write_json(report / "reserve-before-phase.json", setup_reserve)
        require(reserve_ok(setup_reserve), "Insufficient actual host reserve before setup/phase.")
        if phase == "prepare":
            require_admission_memory(setup_reserve, phase)
            absent(root)
            root.mkdir(mode=0o700)
            identity = {"token": token, "root": root_identity(root), "host": host, "lock": str(lock),
                        "controller_sha256": file_sha(control / CONTROLLER), "fixture_sha256": file_sha(control / FIXTURE),
                        "generated_helper_sha256": GENERATED_SHA, "generated_expected_sha256": GENERATED_EXPECTED_SHA,
                        "menu_helper_sha256": MENU_SHA, "menu_source_sha256": MENU_SOURCE_SHA,
                        "started": time.time(), "started_monotonic": time.monotonic()}
            write_json(root / "identity.json", identity)
            (root / "receipts").mkdir(mode=0o700)
            workspace = ordinary_dir(Path(os.environ["GITHUB_WORKSPACE"]).resolve(strict=True))
            sources = {name: workspace / ("target24-cost-source-" + name + "-" + suffix)
                       for name in ("stock", "candidate", "tl")}
            checkout(sources["stock"], BASE, BASE_TREE)
            checkout(sources["candidate"], CANDIDATE, CANDIDATE_TREE)
            checkout(sources["tl"], TL, TL_TREE)
            verify_candidate_revision(sources["candidate"])
            subprocess.run(["bash", "tools/sync-unity.sh", "--check"], cwd=sources["tl"], check=True)
            checkout(sources["tl"], TL, TL_TREE)
            for arm in ("stock", "candidate"):
                (root / arm).mkdir(mode=0o700)
                archive(sources[arm], target_package(root, arm))
                archive(sources["tl"], root / arm / "tl", ("unity/com.tl.unity", "eng/unity/unity_editor.py"))
            candidate = ordinary_file(target_package(root, "candidate") / TEST).read_bytes()
            require(git_blob(candidate) == "4808431bcb8d824a73eb2c7e8637ea9e3c06c308"
                    and git_blob(ordinary_file(target_package(root, "stock") / TEST).read_bytes()) == "f5af35928f72e0829ab532724004ba1382fa720f"
                    and git_blob(ordinary_file(target_package(root, "stock") / PRODUCT).read_bytes()) == "71dacde42158a520e0b5f8885d89b59fb69c0037"
                    and git_blob(ordinary_file(target_package(root, "candidate") / PRODUCT).read_bytes()) == "7819c0180e392b444f03372d604e8fb6f158b938",
                    "Wrong exact existing source/test blobs.")
            anchor = b"        [TestCase(false)]\n        [TestCase(true)]\n        public void AGlobalGameObjectKeepsItsNameWhileItStillExists"
            require(candidate.count(anchor) == 1, "Wrong unique test insertion point.")
            overlay = candidate.replace(anchor, ordinary_file(control / FIXTURE).read_bytes() + anchor, 1)
            for arm in ("stock", "candidate"):
                (target_package(root, arm) / TEST).write_bytes(overlay)
            baseline = generated.scan(root)
            generated.validate_baseline(root, baseline, expected_generated)
            write_json(root / "source-manifests.json", baseline)
            identity["source_sha256"] = file_sha(root / "source-manifests.json")
            editor, binary = choose_editor(root)
            identity["editor"] = binary
            write_json(root / "identity.json", identity)
            write_json(report / "host.json", identity)
            write_json(root / "state.json", {"phase": phase, "status": "running", "active_seconds": 0.0})
            native(editor, ["-createProject", str(arm_project(root, "stock")), "-quit"], report / "create.log")
            project = ordinary_dir(arm_project(root, "stock"))
            template = arm_project(root, "candidate")
            template.mkdir(mode=0o700)
            for name in ("Assets", "ProjectSettings", "Packages"):
                ordinary_dir(project / name)
                tree_manifest(project / name)
                shutil.copytree(project / name, template / name)
            for arm in ("stock", "candidate"):
                manifest(arm_project(root, arm), target_package(root, arm), tl_package(root, arm))
                menu.install(generated, arm_project(root, arm), control / MENU_SOURCE)
            write_json(report / "source-manifests.json", baseline)
        else:
            identity = json.loads(ordinary_file(root / "identity.json").read_text())
            bound_root(identity)
            wall_bound(identity)
            state = json.loads(ordinary_file(root / "state.json").read_text())
            prior = "finish" if phase == "cleanup" else PHASES[PHASES.index(phase) - 1]
            require(set(state) == {"phase", "status", "active_seconds"} and state["phase"] == prior
                    and state["status"] == "done" and 0 <= state["active_seconds"] <= MAX_ACTIVE_SECONDS,
                    "Previous phase never completed normally or active budget invalid.")
            cumulative_active = state["active_seconds"]
            baseline = json.loads(ordinary_file(root / "source-manifests.json").read_text())
            generated.verify_state(root, baseline, expected_generated, generated_arms(phase), report=report)
            menu.verify_state(generated, root, generated_arms(phase), ready_arms(phase))
            editor, binary = choose_editor(root)
            require(binary == identity["editor"], "Actual existing Editor binary changed across phases.")
            write_json(report / "host.json", identity)
            write_json(root / "state.json", {"phase": phase, "status": "running", "active_seconds": cumulative_active})
            if phase == "cleanup":
                require(ordinary_file(root / "receipts" / "finish" / "summary.json").is_file(),
                        "Missing completed aggregate receipt.")
            elif phase.startswith("generate-"):
                arm = phase.split("-")[-1]
                project = ordinary_dir(arm_project(root, arm))
                native(editor, ["-projectPath", str(project), "-quit", "-executeMethod", "Target24MenuProbe.Generate"], report / "menu-generate.log")
                resolved(project, target_package(root, arm), tl_package(root, arm), report / "graph")
                generated.complete_compile(root, report, baseline, expected_generated, arm, generated_arms(phase))
                menu.generation(generated, root, arm, report, report / "menu-generate.log")
            elif phase.startswith("compile-"):
                arm = phase.split("-")[-1]
                project = ordinary_dir(arm_project(root, arm))
                native(editor, ["-projectPath", str(project), "-quit", "-executeMethod", "Target24MenuProbe.RequireReady"], report / "menu-ready.log")
                resolved(project, target_package(root, arm), tl_package(root, arm), report / "graph")
                compiled = assemblies(project)
                absent(root / (arm + "-compiled.json"))
                write_json(root / (arm + "-compiled.json"), compiled)
                write_json(report / "compiled.json", compiled)
                menu.readiness(generated, root, arm, report, report / "menu-ready.log", compiled)
            elif phase == "finish":
                write_json(report / "summary.json", summarize(root))
                shutil.copyfile(ordinary_file(root / "generated-equivalence.json"), report / "generated-equivalence.json")
                shutil.copyfile(ordinary_file(root / "menu-equivalence.json"), report / "menu-equivalence.json")
            else:
                arm = phase.split("-")[-1]
                project = ordinary_dir(arm_project(root, arm))
                compiled_file = ordinary_file(root / (arm + "-compiled.json"))
                compiled_receipt = ordinary_file(root / "receipts" / ("compile-" + arm) / "compiled.json")
                compile_phase = json.loads(ordinary_file(compiled_receipt.parent / "phase.json").read_text())
                require(file_sha(compiled_file) == file_sha(compiled_receipt) == compile_phase["compiled_sha256"],
                        "Actual compiled receipt drift before timing.")
                compiled = json.loads(compiled_file.read_text())
                require(assemblies(project) == compiled, "Precompiled script assembly drift before timing.")
                resolved(project, target_package(root, arm), tl_package(root, arm), report / "before-graph")
                quiet(report / "quiet-before.json")
                native(editor, ["-projectPath", str(project), "-runTests", "-testPlatform", "PlayMode",
                                "-testFilter", TEST_NAME, "-testResults", str(report / "PlayMode.xml")],
                       report / "PlayMode.log", measured=True)
                quiet(report / "quiet-after.json")
                require(assemblies(project) == compiled, "Actual script assembly drift during timing.")
                resolved(project, target_package(root, arm), tl_package(root, arm), report / "after-graph")
                write_json(report / "measure.json", raw_result(report / "PlayMode.xml", project, compiled))
                write_json(report / "compiled.json", compiled)
        bound_root(identity)
        wall_bound(identity)
        generated_binding = generated.verify_state(root, baseline, expected_generated, generated_arms(phase, True),
                fresh_receipt=phase.split("-")[-1] if phase.startswith("generate-") else None, report=report)
        menu_binding = menu.verify_state(generated, root, generated_arms(phase, True), ready_arms(phase, True),
                fresh_generated=phase.split("-")[-1] if phase.startswith("generate-") else None,
                fresh_ready=phase.split("-")[-1] if phase.startswith("compile-") else None)
        write_json(report / "host.json", identity)
        receipt = {"token": token, "phase": phase, "root": identity["root"], "host": identity["host"],
                   "editor": identity["editor"], "controller_sha256": file_sha(control / CONTROLLER),
                   "fixture_sha256": file_sha(control / FIXTURE), "source_sha256": file_sha(root / "source-manifests.json"),
                   "generated_helper_sha256": GENERATED_SHA, "generated_expected_sha256": GENERATED_EXPECTED_SHA,
                   "menu_helper_sha256": MENU_SHA, "menu_source_sha256": MENU_SOURCE_SHA,
                   **generated_binding, **menu_binding,
                   "phase_active_seconds": phase_active, "cumulative_active_seconds": cumulative_active,
                   "wall_since_prepare_seconds": time.monotonic() - identity["started_monotonic"]}
        if (report / "compiled.json").is_file():
            receipt["compiled_sha256"] = file_sha(report / "compiled.json")
        if (report / "measure.json").is_file():
            receipt["measure_sha256"] = file_sha(report / "measure.json")
            receipt["native_xml_sha256"] = file_sha(report / "PlayMode.xml")
        write_json(report / "phase.json", receipt)
        guard()
        if phase == "cleanup":
            require(shutil.rmtree.avoids_symlink_attacks, "Safe fd-based own-root cleanup unavailable.")
            workspace = ordinary_dir(Path(os.environ["GITHUB_WORKSPACE"]).resolve(strict=True))
            checkouts = []
            for prior_phase in PHASES:
                path = workspace / ("target24-cost-control-" + suffix + "-" + prior_phase)
                if path.exists() or path.is_symlink():
                    ordinary_dir(path)
                    require(git(path, "rev-parse", "HEAD") == os.environ["GITHUB_SHA"]
                            and not git(path, "status", "--porcelain", "--untracked-files=all"),
                            "Unexpected own control checkout; no cleanup: " + str(path))
                    checkouts.append(path)
            for name, commit, tree in (("stock", BASE, BASE_TREE), ("candidate", CANDIDATE, CANDIDATE_TREE), ("tl", TL, TL_TREE)):
                path = workspace / ("target24-cost-source-" + name + "-" + suffix)
                if path.exists() or path.is_symlink():
                    checkout(path, commit, tree)
                    checkouts.append(path)
            for path in checkouts:
                if path != control:
                    ordinary_dir(path)
                    shutil.rmtree(path)
            bound_root(identity)
            guard()
            shutil.rmtree(root)
            ordinary_dir(control)
            shutil.rmtree(control)
        else:
            destination = root / "receipts" / phase
            absent(destination)
            destination.mkdir(mode=0o700)
            for name in ("measure.json", "compiled.json", "host.json", "summary.json", "phase.json", "generated.json", "generated-equivalence.json", "menu-generated.json", "menu-ready.json", "menu-equivalence.json"):
                source = report / name
                if source.is_file():
                    shutil.copyfile(ordinary_file(source), destination / name)
            write_json(root / "state.json", {"phase": phase, "status": "done", "active_seconds": cumulative_active})
        print("TARGET24_COST_PHASE_DONE", phase, flush=True)
    finally:
        failed = sys.exc_info()[0] is not None
        if held:
            try:
                if interrupted or uncertain or active:
                    raise RuntimeError("Interrupt or uncertain native ownership; retaining shared lock and scratch.")
                guard()
                marker.unlink()
                lock.rmdir()
            except BaseException as failure:
                print("TARGET24_COST_RETAIN", str(failure), file=sys.stderr, flush=True)
                if not failed:
                    raise

if __name__ == "__main__":
    main()
