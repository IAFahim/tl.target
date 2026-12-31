"""Read-only custody and path/hash inventory for one failed validation-owned source root."""
import hashlib
import json
import os
import platform
import re
import signal
import stat
import subprocess
import sys
import time
from pathlib import Path

REPO = "IAFahim/tl.target"
PARENT = "66a040f1f9e5dc9cb4a56d921524ead8508d3eff"
PARENT_TREE = "1ce248723672e68bf429550fa6c224665cbb1755"
BRANCH = "refs/heads/ci/24-global-name-source-proof"
WORKFLOW = ".github/workflows/native-global-name-source-proof.yml"
SCRIPT = "Checks~/native-global-name-source-proof.py"
RUNNER = "tl.target-unity-local-linux"
HOME = Path("/home/i")
ROOT = HOME / ".target24-native-cost-52869326610-1"
LOCK = HOME / ".studio-unity.lock"
OLD_TOKEN = REPO + "/52869326610-1/" + PARENT
ROOT_ID = (1000, 54, 41306741)
HOST_SHA = "92b3e567411855aa12abe104a27fd26eb25b90c2e66a270de7d9a67d9c85c941"
MANIFEST_SHA = "1adf8c0f4fc668159ce67ea42c025a2b0fb109d68f044d68c2b9e14a3fe39b3c"
PREPARE_SHA = "34b7b4da7e56c953ff2e89f6385f2623f17653eacaaea71b3b5f111f499ab541"
COMPILED_SHA = "ccc167c60d3afdabe97ed54b8d4f20548ad2c20ff59249eb118061a5b7364387"
GRAPH = {
    "manifest.json": "f24dcf7b0562291b44e72475224d12140a9b09ca19db81ab16ea48e7fd1a86e7",
    "packages-lock.json": "117c01e97167eb70ac74a62d210b89168361de4ca5471c5acad5eea586ca1799",
}
STATE = {"phase": "compile-stock", "status": "running", "active_seconds": 15.000867328999448}
COUNTS = {"stock": 143, "candidate": 143, "tl": 1038}
OLD_COMPILE_LOG_SHA = "62cdadcda7efbf4ccbecc2b9029ed4b7bff678e0aefea7cad1dfd700ba6f3e60"
OLD_NORMALIZED_LOCK_SHA = "4cca35020473e76751655aa50e54e79022ee015f084f888c2f96938a244ac82b"
MAX_SOURCE_FILES = 6000
MAX_SOURCE_BYTES = 256 * 1024**2
MAX_ASSEMBLY_BYTES = 512 * 1024**2
MAX_SMALL_BYTES = 1024**2
MAX_READ_SECONDS = 180

class Hold(RuntimeError):
    pass

def require(ok, message):
    if not ok:
        raise Hold(message)

def sha(data):
    return hashlib.sha256(data).hexdigest()

def blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()

def canonical_json(value):
    return (json.dumps(value, sort_keys=True, indent=2) + "\n").encode()

def run(*args):
    return subprocess.check_output(args, stderr=subprocess.DEVNULL).decode().strip()

def verify():
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    env = os.environ
    require(env["GITHUB_REPOSITORY"] == REPO and env["GITHUB_ACTOR"] == env["GITHUB_TRIGGERING_ACTOR"] == "IAFahim"
            and env["GITHUB_EVENT_NAME"] == "push" and env["GITHUB_REF"] == BRANCH
            and env["GITHUB_RUN_ATTEMPT"] == "1" and env["GITHUB_WORKFLOW_REF"] == REPO + "/" + WORKFLOW + "@" + BRANCH
            and re.fullmatch(r"[0-9a-f]{40}", env["GITHUB_SHA"]) and re.fullmatch(r"[0-9]+", env["GITHUB_RUN_ID"])
            and event["repository"]["id"] == 1513959439 and event["repository"]["owner"]["login"] == "IAFahim"
            and event["sender"]["login"] == "IAFahim" and event["ref"] == BRANCH
            and event["created"] is True and event["forced"] is False and event["deleted"] is False
            and event["before"] == "0" * 40 and event["after"] == env["GITHUB_SHA"],
            "Owner-only first validation-branch push required.")
    head = env["GITHUB_SHA"]
    require(run("git", "ls-remote", "--exit-code", "--refs", "https://github.com/" + REPO + ".git", BRANCH)
            == head + "\t" + BRANCH and run("git", "rev-parse", "HEAD") == head
            and run("git", "show", "-s", "--format=%P", "HEAD") == PARENT
            and run("git", "rev-parse", PARENT + "^{tree}") == PARENT_TREE
            and sorted(run("git", "diff", "--name-status", PARENT, head).splitlines())
            == sorted("A\t" + path for path in (WORKFLOW, SCRIPT))
            and not run("git", "status", "--porcelain", "--untracked-files=all"),
            "Exact immutable branch parent, live tip, or path scope changed.")
    for name in (SCRIPT, WORKFLOW):
        path = Path(name)
        require(path.is_file() and not path.is_symlink() and
                run("git", "ls-tree", "HEAD", name).split()[0] == "100644" and
                blob(path.read_bytes()) == run("git", "rev-parse", "HEAD:" + name),
                "Validation checkout bytes/modes changed.")

def ordinary_dir(path, owned=False):
    s = path.lstat()
    require(stat.S_ISDIR(s.st_mode) and path.resolve(strict=True) == path, "Noncanonical directory.")
    if owned:
        require(s.st_uid == ROOT_ID[0] and s.st_dev == ROOT_ID[1], "Non-owned source directory.")
    return s

def signature(s):
    return (s.st_dev, s.st_ino, s.st_uid, s.st_mode, s.st_nlink, s.st_size, s.st_mtime_ns, s.st_ctime_ns)

class Reader:
    def __init__(self, maximum, deadline):
        self.maximum = maximum
        self.deadline = deadline
        self.total = 0

    def file(self, path, collect=False):
        require(time.monotonic() < self.deadline, "Read deadline exceeded.")
        ordinary_dir(path.parent, owned=True)
        before = path.lstat()
        require(stat.S_ISREG(before.st_mode) and before.st_uid == ROOT_ID[0] and before.st_dev == ROOT_ID[1]
                and before.st_nlink == 1 and path.resolve(strict=True) == path, "Nonordinary or non-owned source file.")
        require(before.st_size <= self.maximum - self.total
                and (not collect or before.st_size <= MAX_SMALL_BYTES), "Read byte limit exceeded.")
        digest = hashlib.sha256()
        chunks = [] if collect else None
        fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_CLOEXEC | os.O_NONBLOCK)
        with os.fdopen(fd, "rb") as stream:
            require(signature(os.fstat(stream.fileno())) == signature(before), "File identity changed while opening.")
            count = 0
            while True:
                data = stream.read(128 * 1024)
                if not data:
                    break
                count += len(data)
                require(count <= before.st_size and time.monotonic() < self.deadline, "File size/time changed during read.")
                digest.update(data)
                if collect:
                    chunks.append(data)
            require(count == before.st_size and signature(os.fstat(stream.fileno())) == signature(before),
                    "File identity changed during read.")
        require(signature(path.lstat()) == signature(before), "File identity changed after read.")
        self.total += count
        return digest.hexdigest(), count, b"".join(chunks) if collect else None

def exact_json(reader, path, expected_sha):
    digest, _, raw = reader.file(path, collect=True)
    require(digest == expected_sha, "Archived receipt hash changed.")
    return json.loads(raw)

def runner_identity():
    env = os.environ
    require(env["RUNNER_NAME"] == RUNNER and env["RUNNER_OS"] == "Linux" and env["RUNNER_ARCH"] == "X64"
            and env.get("ACTIONS_RUNNER_HOOK_JOB_STARTED") == "/home/i/actions-runners/hooks/job-started.sh"
            and env.get("ACTIONS_RUNNER_HOOK_JOB_COMPLETED") == "/home/i/actions-runners/hooks/job-completed.sh"
            and Path(env["HOME"]) == HOME and os.geteuid() == ROOT_ID[0], "Wrong existing runner/hook route.")
    ordinary_dir(HOME, owned=True)
    cpu = sorted(set(line.split(":", 1)[1].strip() for line in Path("/proc/cpuinfo").read_text().splitlines()
                     if line.startswith("model name") and ":" in line))
    require(bool(cpu), "Host CPU identity unavailable.")
    return {"runner": RUNNER, "uid": os.geteuid(), "boot": sha(Path("/proc/sys/kernel/random/boot_id").read_bytes()),
            "cpu": cpu, "count": os.cpu_count(), "kernel": platform.release(), "machine": platform.machine()}

def idle():
    for entry in os.scandir("/proc"):
        if not entry.name.isdecimal():
            continue
        proc = Path(entry.path)
        try:
            comm = (proc / "comm").read_text(errors="replace").strip()
        except OSError:
            comm = None
        try:
            image = os.readlink(proc / "exe")
            if image.endswith(" (deleted)"):
                image = image[:-10]
            executable = os.path.basename(image)
        except OSError:
            executable = None
        if not proc.exists():
            continue
        require(executable not in ("Unity", "Unity.exe") and comm != "Unity" and
                not (comm and comm.startswith(("Unity Main", "Unity Editor"))), "Actual Unity Editor active.")
        require(not (executable is None and comm and comm.startswith("Unity")), "Relevant process uninspectable.")
        if executable is None and comm is None:
            try:
                owner = proc.stat().st_uid
            except FileNotFoundError:
                continue
            require(owner != os.geteuid(), "Runner-owned process uninspectable.")

def authenticate(deadline):
    s = ordinary_dir(ROOT, owned=True)
    require((s.st_uid, s.st_dev, s.st_ino) == ROOT_ID, "Original owned root identity changed.")
    read = Reader(4 * MAX_SMALL_BYTES, deadline)
    identity = exact_json(read, ROOT / "identity.json", HOST_SHA)
    require(identity["token"] == OLD_TOKEN and tuple(identity["root"]) == ROOT_ID
            and identity["host"] == runner_identity() and identity["lock"] == str(LOCK)
            and identity["source_sha256"] == MANIFEST_SHA
            and identity["controller_sha256"] == "743bdece6f746c2f23fb0d62afe3e39bb600d096873ef2558b6cb9f9e0bb7f7f"
            and identity["fixture_sha256"] == "4a97aacb44de3b5c18d0d8322585cf375dace48876d29f2d4f0f738536ca4765",
            "Original run/host/boot/fixture provenance changed.")
    original = exact_json(read, ROOT / "source-manifests.json", MANIFEST_SHA)
    require(set(original) == set(COUNTS) and all(len(original[arm]) == COUNTS[arm] for arm in COUNTS),
            "Original source manifest counts changed.")
    prepare = exact_json(read, ROOT / "receipts/prepare/phase.json", PREPARE_SHA)
    require(prepare["token"] == OLD_TOKEN and prepare["phase"] == "prepare" and prepare["source_sha256"] == MANIFEST_SHA,
            "Original prepare receipt changed.")
    _, _, raw_state = read.file(ROOT / "state.json", collect=True)
    require(raw_state == canonical_json(STATE), "Original failed compile state changed.")
    completed = ROOT / "receipts/compile-stock"
    require(not completed.exists() and not completed.is_symlink(), "Unexpected completed stock compile receipt.")
    return original

def compiled_proof(deadline):
    reader = Reader(MAX_ASSEMBLY_BYTES, deadline)
    manifest = exact_json(reader, ROOT / "stock-compiled.json", COMPILED_SHA)
    require(len(manifest) == 72 and all(re.fullmatch(r"[A-Za-z0-9_.-]+\.dll", name) for name in manifest),
            "Original compiled receipt assembly set changed.")
    base = ROOT / "stock-project/Library/ScriptAssemblies"
    ordinary_dir(base, owned=True)
    actual_names = {e.name for e in os.scandir(base) if e.name.endswith(".dll")}
    require(actual_names == set(manifest), "Actual compiled assembly set changed.")
    for name, expected in manifest.items():
        digest, _, _ = reader.file(base / name)
        require(digest == expected, "Actual compiled assembly bytes changed.")
    for name, expected in GRAPH.items():
        digest, _, _ = reader.file(ROOT / "stock-project/Packages" / name)
        require(digest == expected, "Original actual package graph bytes changed.")
    return {"compiled_receipt_sha256": COMPILED_SHA, "assemblies": len(manifest),
            "raw_graph_sha256": GRAPH, "archived_normalized_lock_sha256": OLD_NORMALIZED_LOCK_SHA,
            "archived_compile_log_sha256": OLD_COMPILE_LOG_SHA}

def snapshot(deadline):
    reader = Reader(MAX_SOURCE_BYTES, deadline)
    result = {}
    entries = 0
    for arm in COUNTS:
        base = ROOT / arm
        stack = [(base, 0)]
        files = {}
        while stack:
            directory, depth = stack.pop()
            ordinary_dir(directory, owned=True)
            require(depth <= 32, "Source directory depth limit exceeded.")
            for entry in os.scandir(directory):
                entries += 1
                require(entries <= 2 * MAX_SOURCE_FILES and time.monotonic() < deadline, "Source entry/time limit exceeded.")
                path = Path(entry.path)
                relative = path.relative_to(base).as_posix()
                require(len(relative) <= 1024, "Source path bound exceeded.")
                require(safe_name(relative), "Unapproved or sensitive source path; inventory stopped before read.")
                mode = entry.stat(follow_symlinks=False).st_mode
                if stat.S_ISDIR(mode):
                    stack.append((path, depth + 1))
                else:
                    require(stat.S_ISREG(mode), "Nonordinary source entry.")
                    digest, size, _ = reader.file(path)
                    files[relative] = [digest, size]
                    require(sum(len(v) for v in result.values()) + len(files) <= MAX_SOURCE_FILES, "Source file limit exceeded.")
        result[arm] = files
    return result

def safe_name(path):
    parts = path.split("/")
    return all(part not in (".", "..") and re.fullmatch(r"[A-Za-z0-9_.~+() -]+", part)
               and not re.search(r"(?i)(secret|password|credential|token|private[_. -]?key|\.env(?:$|\.)|^\.git$|^\.ssh$|^id_rsa)",
                                 part) for part in parts)

def differences(original, actual):
    arms = {}
    for arm in COUNTS:
        before, after = original[arm], actual[arm]
        categories = {"added": set(after) - set(before), "removed": set(before) - set(after),
                      "modified": {path for path in set(before) & set(after) if before[path] != after[path][0]}}
        report = {"before_files": len(before), "after_files": len(after)}
        for name, paths in categories.items():
            visible = []
            for path in sorted(paths):
                if safe_name(path):
                    visible.append({"path": path, "before_sha256": before.get(path),
                                    "after_sha256": after[path][0] if path in after else None,
                                    "after_bytes": after[path][1] if path in after else None})
            report[name] = {"count": len(paths), "redacted_name_count": len(paths) - len(visible), "paths": visible}
        arms[arm] = report
    return arms

def collect():
    env = os.environ
    home = Path(env["HOME"])
    require(home == HOME and Path(env.get("STUDIO_UNITY_LOCK") or str(LOCK)) == LOCK
            and LOCK.parent.resolve(strict=True) == HOME, "Wrong demonstrated shared lock route.")
    workspace = Path(env["GITHUB_WORKSPACE"])
    ordinary_dir(workspace)
    suffix = env["GITHUB_RUN_ID"] + "-" + env["GITHUB_RUN_ATTEMPT"]
    require(Path.cwd() == workspace / ("target24-source-proof-control-" + suffix), "Wrong new isolated checkout.")
    report_parent = Path(env["RUNNER_TEMP"])
    ordinary_dir(report_parent)
    report_dir = report_parent / ("target24-source-proof-" + suffix)
    require(not report_dir.exists() and not report_dir.is_symlink(), "Report path already exists.")
    deadline = time.monotonic() + MAX_READ_SECONDS
    original = authenticate(deadline)
    idle()
    require(not LOCK.exists() and not LOCK.is_symlink(), "Existing shared lock; no acquisition.")
    marker = LOCK / "target24-source-proof-owner"
    token = REPO + "/" + suffix + "/" + env["GITHUB_SHA"] + "/source-proof"
    held = False
    uncertain = False
    interrupted = False

    def on_signal(signum, _frame):
        nonlocal interrupted
        interrupted = True
        raise SystemExit(128 + signum)
    for sig in (signal.SIGHUP, signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, on_signal)

    def guard():
        nonlocal uncertain
        try:
            require(held and LOCK.is_dir() and not LOCK.is_symlink() and LOCK.resolve(strict=True) == LOCK
                    and list(LOCK.iterdir()) == [marker] and marker.is_file() and not marker.is_symlink()
                    and marker.read_text() == token, "Shared owner marker changed.")
            idle()
        except BaseException:
            uncertain = True
            raise

    def current_original():
        nonlocal uncertain
        try:
            value = authenticate(deadline)
            require(value == original, "Original retained source receipt changed.")
            return value
        except BaseException:
            uncertain = True
            raise

    try:
        LOCK.mkdir(mode=0o700)
        held = True
        with marker.open("x") as stream:
            stream.write(token)
        guard()
        current_original()
        compile_before = compiled_proof(deadline)
        first = snapshot(deadline)
        second = snapshot(deadline)
        require(first == second, "Actual source manifest changed during read-only collection.")
        require(compiled_proof(deadline) == compile_before, "Retained compiled/graph receipt changed during collection.")
        current_original()
        guard()
        arms = differences(original, first)
        total = sum(arm[category]["count"] for arm in arms.values() for category in ("added", "removed", "modified"))
        report = {"scope": "Current retained owned root only; no Editor, product test, native cost, or cause qualification.",
                  "original_run": 52869326610, "original_commit": PARENT, "original_root_identity_sha256": HOST_SHA,
                  "original_source_manifest_sha256": MANIFEST_SHA, "original_prepare_receipt_sha256": PREPARE_SHA,
                  "original_failed_phase": "compile-stock/running", "stable_recheck": True,
                  "current_source_hash_manifest_sha256": sha(canonical_json({arm: {path: value[0] for path, value in files.items()}
                                                                            for arm, files in first.items()})),
                  "retained_compile": compile_before, "changed_path_count": total, "arms": arms,
                  "assessment": "Exact current difference inventory; do not infer generation, causation, or performance." if total else
                                "HOLD: no current difference despite earlier observed failure."}
    finally:
        failed = sys.exc_info()[0] is not None
        if held:
            try:
                require(not interrupted and not uncertain, "Interrupted or uncertain lock; retain it.")
                guard()
                marker.unlink()
                LOCK.rmdir()
            except BaseException:
                print("SOURCE_PROOF_LOCK_RETAINED", file=sys.stderr, flush=True)
                if not failed:
                    raise

    report_dir.mkdir(mode=0o700)
    with (report_dir / "proof.json").open("xb") as stream:
        stream.write(canonical_json(report))
    with Path(env["GITHUB_OUTPUT"]).open("a") as stream:
        stream.write("report_ready=true\n")
    print("SOURCE_PROOF_INVENTORY", total, flush=True)
    require(total > 0, "No current changed path; original cause remains unknown.")

def main():
    verify()
    if sys.argv[1:] == ["verify"]:
        return
    require(sys.argv[1:] == ["collect"], "Unsupported validation mode.")
    collect()

if __name__ == "__main__":
    try:
        main()
    except Hold as failure:
        print("HOLD:", str(failure), file=sys.stderr)
        raise SystemExit(1)
    except Exception as failure:
        # Unknown filesystem/process exceptions may contain unexpected file names; do not emit them.
        print("HOLD: unexpected read-only diagnostic failure:", type(failure).__name__, file=sys.stderr)
        raise SystemExit(1)
