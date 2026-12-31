"""Structural facts for the exact hash-sealed 120 generated files from the failed compile."""
from collections import Counter
import hashlib
import importlib.util
import json
import os
import re
import signal
import subprocess
import sys
import time
from pathlib import Path, PurePosixPath
from xml.parsers import expat

sys.dont_write_bytecode = True
REPO = "IAFahim/tl.target"
PARENT = "fd1af25c417a03d083718a8511de1148194fe18b"
PARENT_TREE = "a80074f6b361353f67fc19890ac9c99207498ba6"
BRANCH = "refs/heads/ci/24-global-name-generated-structure"
WORKFLOW = ".github/workflows/native-global-name-generated-structure.yml"
SCRIPT = "Checks~/native-global-name-generated-structure.py"
EXPECTED = "Checks~/native-global-name-generated-expected.json"
PREVIOUS = "Checks~/native-global-name-source-proof.py"
EXPECTED_SHA = "45db85ce9ae8c92a274215a7dfff552988e09e8356956810dbe8460ea51fdd56"
PREVIOUS_SHA = "2dbbc4f05c8af05adc9135e07243d7e6b3f60b3e4a9c9b2232974e40ea79a79c"
PREVIOUS_BLOB = "0b93f6c7d3473c61be9a5961482d6d2adf49c216"
INVENTORY_SHA = "70889dd81f67893d1676e20453f0bf7e26e9b4e503f62b9476194c03bec287c1"
AFTER_SHA = "07394daf96732cd71c90613035ae2fb029711298060cf1710ed42857613e83d3"
XML_ATTR = re.compile(rb'([A-Za-z_:][A-Za-z0-9_:.-]*)\s*=\s*([\x22\x27])(.*?)\2', re.DOTALL)
REFS = frozenset(("ProjectReference", "Reference", "PackageReference", "Analyzer", "Import", "Compile",
                  "FrameworkReference", "Using", "AdditionalFiles", "EditorConfigFiles"))
FLAGS = frozenset(("AssemblyName", "RootNamespace", "TargetFramework", "TargetFrameworks", "LangVersion",
                   "DefineConstants", "Optimize", "AllowUnsafeBlocks", "CheckForOverflowUnderflow", "Nullable",
                   "PlatformTarget", "TreatWarningsAsErrors", "WarningsAsErrors", "NoWarn",
                   "EnableDefaultCompileItems", "DebugType", "DebugSymbols", "Deterministic", "WarningLevel"))
BOUNDARY = frozenset((b"/", b" ", b"\t", b"\r", b"\n", b";", b'"', b"'"))

class Hold(RuntimeError):
    pass

def require(ok, message):
    if not ok:
        raise Hold(message)

def sha(data):
    return hashlib.sha256(data).hexdigest()

def canonical(value):
    return (json.dumps(value, sort_keys=True, indent=2) + "\n").encode()

def git(*args):
    return subprocess.check_output(["git", *args], stderr=subprocess.DEVNULL, timeout=15).decode().strip()

def verify():
    e = os.environ
    event = json.loads(Path(e["GITHUB_EVENT_PATH"]).read_text())
    require(e["GITHUB_REPOSITORY"] == REPO and e["GITHUB_ACTOR"] == e["GITHUB_TRIGGERING_ACTOR"] == "IAFahim"
            and e["GITHUB_EVENT_NAME"] == "push" and e["GITHUB_REF"] == BRANCH and e["GITHUB_RUN_ATTEMPT"] == "1"
            and e["GITHUB_WORKFLOW_REF"] == REPO + "/" + WORKFLOW + "@" + BRANCH
            and re.fullmatch(r"[0-9a-f]{40}", e["GITHUB_SHA"]) and re.fullmatch(r"[0-9]+", e["GITHUB_RUN_ID"])
            and event["repository"]["id"] == 1513959439 and event["repository"]["owner"]["login"] == "IAFahim"
            and event["sender"]["login"] == "IAFahim" and event["ref"] == BRANCH and event["created"] is True
            and event["forced"] is False and event["deleted"] is False and event["before"] == "0" * 40
            and event["after"] == e["GITHUB_SHA"], "Only exact owner first validation push.")
    head = e["GITHUB_SHA"]
    tip = subprocess.check_output(["git", "ls-remote", "--exit-code", "--refs", "https://github.com/" + REPO + ".git", BRANCH],
                                  stderr=subprocess.DEVNULL, timeout=20).decode().strip()
    require(tip == head + "\t" + BRANCH and git("rev-parse", "HEAD") == head and git("show", "-s", "--format=%P", "HEAD") == PARENT
            and git("rev-parse", PARENT + "^{tree}") == PARENT_TREE
            and sorted(git("diff", "--name-status", PARENT, head).splitlines()) == sorted("A\t" + p for p in (WORKFLOW, SCRIPT, EXPECTED))
            and not git("status", "--porcelain", "--untracked-files=all"), "Immutable parent, live tip or exact scope changed.")
    for path in (WORKFLOW, SCRIPT, EXPECTED, PREVIOUS):
        p = Path(path)
        require(p.is_file() and not p.is_symlink() and git("ls-tree", "HEAD", path).split()[0] == "100644"
                and git("hash-object", path) == git("rev-parse", "HEAD:" + path), "Validation file bytes/mode changed.")
    require(sha(Path(EXPECTED).read_bytes()) == EXPECTED_SHA and sha(Path(PREVIOUS).read_bytes()) == PREVIOUS_SHA
            and git("hash-object", PREVIOUS) == PREVIOUS_BLOB, "Sealed inventory source changed.")

def load_base():
    path = Path(PREVIOUS).resolve(strict=True)
    require(path == Path.cwd() / PREVIOUS and sha(path.read_bytes()) == PREVIOUS_SHA, "Exact prior custody helper changed.")
    spec = importlib.util.spec_from_file_location("sealed_source_proof", path)
    base = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(base)
    return base

def safe_xml_name(value):
    local = value.split("|")[-1]
    return local if re.fullmatch(r"[A-Za-z_][A-Za-z0-9_.-]{0,79}", local) and not re.search(
        r"(?i)(secret|password|credential|token|private[_.-]?key)", local) else "OTHER_XML_NAME"

def analyze(data, expected_name, old_root):
    parser = expat.ParserCreate(namespace_separator="|")
    stack, spans, cdata = [], [], []
    elements, attrs, facts = Counter(), Counter(), {}
    names, roots = [], []

    def span(start, end, rank, kind, tag="", attribute="", parent=""):
        require(0 <= start <= end <= len(data), "Invalid XML structural span.")
        spans.append((start, end, rank, kind, safe_xml_name(tag) if tag else "",
                      safe_xml_name(attribute) if attribute else "", safe_xml_name(parent) if parent else ""))

    def reject(*_):
        raise Hold("DTD or entity declarations are not allowed.")

    def start(name, attributes):
        local = name.split("|")[-1]
        parent = stack[-1]["name"] if stack else ""
        if not stack:
            roots.append(name)
        elements[safe_xml_name(name)] += 1
        for key in attributes:
            attrs[safe_xml_name(name) + "@" + safe_xml_name(key)] += 1
        stack.append({"name": name, "local": local, "text": [], "attrs": attributes})
        p = parser.CurrentByteIndex
        end, quote = p, None
        while end < len(data):
            c = data[end]
            if quote is not None:
                if c == quote:
                    quote = None
            elif c in (34, 39):
                quote = c
            elif c == 62:
                break
            end += 1
        require(end < len(data), "Invalid XML start-tag range.")
        span(p, end + 1, 3, "open-tag-nonvalue", name, parent=parent)
        for match in XML_ATTR.finditer(data[p:end+1]):
            attr = match[1].decode("ascii").split(":")[-1]
            span(p+match.start(3), p+match.end(3), 0, "attribute-value", name, attr, parent)

    def end(_name):
        item = stack.pop()
        if item["local"] in FLAGS | REFS:
            value = "".join(item["text"])
            # Attribute values and text are hashed only; no raw XML values leave the process.
            fact = {"text_sha256": sha(value.encode()), "attributes_sha256": sha(canonical(item["attrs"]))}
            facts.setdefault(item["local"], []).append(fact)
            if item["local"] == "AssemblyName":
                names.append(value.strip() == expected_name)

    def text(value):
        if not stack:
            return
        stack[-1]["text"].append(value)
        p = parser.CurrentByteIndex
        raw = value.encode("utf-8")
        name = stack[-1]["name"]
        parent = stack[-2]["name"] if len(stack) > 1 else ""
        if data[p:p+len(raw)] == raw:
            span(p, p+len(raw), 0, "cdata-text" if cdata else "element-text", name, parent=parent)
        elif not cdata and p < len(data) and data[p:p+1] not in (b"<", b"&"):
            ends = [i for i in (data.find(b"<", p), data.find(b"&", p)) if i >= 0]
            span(p, min(ends) if ends else len(data), 1, "element-text-raw", name, parent=parent)

    def comment(_value):
        p = parser.CurrentByteIndex
        e = data.find(b"-->", p+4)
        require(data[p:p+4] == b"<!--" and e >= 0, "Invalid XML comment span.")
        span(p+4, e, 0, "comment-noncontent", stack[-1]["name"] if stack else "")

    def pi(target, _value):
        p = parser.CurrentByteIndex
        e = data.find(b"?>", p+2)
        require(data[p:p+2] == b"<?" and e >= 0, "Invalid XML PI span.")
        span(p+2, e, 0, "processing-instruction", target)

    def cdata_start():
        p = parser.CurrentByteIndex
        require(data[p:p+9] == b"<![CDATA[", "Invalid CDATA start.")
        cdata.append(p+9)

    def cdata_end():
        p = parser.CurrentByteIndex
        require(data[p:p+3] == b"]]>", "Invalid CDATA end.")
        span(cdata.pop(), p, 2, "cdata-raw", stack[-1]["name"] if stack else "")

    parser.StartDoctypeDeclHandler = reject
    parser.ExternalEntityRefHandler = reject
    parser.EntityDeclHandler = reject
    parser.StartElementHandler = start
    parser.EndElementHandler = end
    parser.CharacterDataHandler = text
    parser.CommentHandler = comment
    parser.ProcessingInstructionHandler = pi
    parser.StartCdataSectionHandler = cdata_start
    parser.EndCdataSectionHandler = cdata_end
    parser.Parse(data, True)
    require(not stack and not cdata and roots in (["Project"], ["http://schemas.microsoft.com/developer/msbuild/2003|Project"]),
            "Unexpected generated XML root or structure.")
    prefixes = [(old_root + b"/stock-project", "stock-project"), (old_root + b"/stock", "stock-package"),
                (old_root + b"/tl", "tl-source"), (old_root, "owned-root-unclassified")]
    contexts = Counter()
    position = 0
    occurrences = 0
    while True:
        found = data.find(old_root, position)
        if found < 0:
            break
        position = found + len(old_root)
        occurrences += 1
        require(occurrences <= 1000, "Owned root occurrence limit exceeded.")
        prefix, category = next((prefix, label) for prefix, label in prefixes if data.startswith(prefix, found)
                                and (label == "owned-root-unclassified" or found+len(prefix) == len(data)
                                     or data[found+len(prefix):found+len(prefix)+1] in BOUNDARY))
        after = found + len(prefix)
        matches = sorted((s for s in spans if s[0] <= found and after <= s[1]), key=lambda s: (s[2], s[1]-s[0]))
        if not matches or len(matches) > 1 and (matches[0][2], matches[0][1]-matches[0][0]) == (matches[1][2], matches[1][1]-matches[1][0]):
            kind, tag, attr, parent, left, right = "outside-or-ambiguous", "", "", "", False, False
        else:
            a, b, _, kind, tag, attr, parent = matches[0]
            left = found == a or data[found-1:found] in BOUNDARY or data[a:found] == b"file://"
            right = after == b or data[after:after+1] in BOUNDARY
        contexts[(category, kind, tag, attr, parent, bool(left), bool(right))] += 1
    require(occurrences == data.count(old_root), "Unexpected owned-root occurrence accounting.")
    return {"xml_root": "Project", "msbuild_namespace": "|" in roots[0], "element_counts": dict(elements),
            "attribute_counts": dict(attrs), "reference_and_flag_facts": facts,
            "assembly_name_elements": len(names), "all_explicit_assembly_names_match": all(names) if names else None,
            "owned_root_occurrences": occurrences,
            "contexts": [{"prefix_class": k[0], "kind": k[1], "tag": k[2], "attribute": k[3], "parent": k[4],
                          "left_boundary": k[5], "right_boundary": k[6], "count": v} for k,v in sorted(contexts.items())]}

def collect():
    base = load_base()
    env = os.environ
    suffix = env["GITHUB_RUN_ID"] + "-" + env["GITHUB_RUN_ATTEMPT"]
    workspace = Path(env["GITHUB_WORKSPACE"])
    base.ordinary_dir(workspace)
    require(Path.cwd() == workspace / ("target24-generated-structure-control-" + suffix), "Wrong isolated checkout.")
    report_parent = Path(env["RUNNER_TEMP"])
    base.ordinary_dir(report_parent)
    report_dir = report_parent / ("target24-generated-structure-" + suffix)
    require(not report_dir.exists() and not report_dir.is_symlink(), "Existing report path.")
    require(Path(env.get("STUDIO_UNITY_LOCK") or str(base.LOCK)) == base.LOCK and base.LOCK.parent.resolve(strict=True) == base.HOME,
            "Wrong demonstrated shared lock route.")
    expected_raw = Path(EXPECTED).read_bytes()
    require(sha(expected_raw) == EXPECTED_SHA, "Sealed expected path list changed.")
    expected = json.loads(expected_raw)
    require(expected["source_inventory_sha256"] == INVENTORY_SHA and expected["after_manifest_sha256"] == AFTER_SHA
            and expected["baseline_sha256"] == base.MANIFEST_SHA and len(expected["files"]) == 120
            and len(expected["asmdefs"]) == 63 and sum(row["bytes"] for row in expected["files"]) == 299150,
            "Exact actual source inventory identity changed.")
    deadline = time.monotonic() + 120
    original = base.authenticate(deadline)
    base.idle()
    require(not base.LOCK.exists() and not base.LOCK.is_symlink(), "Existing shared lock; no acquisition.")
    marker = base.LOCK / "target24-generated-structure-owner"
    token = REPO + "/" + suffix + "/" + env["GITHUB_SHA"] + "/generated-structure"
    held = uncertain = interrupted = False

    def on_signal(signum, _frame):
        nonlocal interrupted
        interrupted = True
        raise SystemExit(128+signum)
    for sig in (signal.SIGHUP, signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, on_signal)

    def guard():
        nonlocal uncertain
        try:
            require(held and base.LOCK.is_dir() and not base.LOCK.is_symlink() and base.LOCK.resolve(strict=True) == base.LOCK
                    and list(base.LOCK.iterdir()) == [marker] and marker.is_file() and not marker.is_symlink()
                    and marker.read_text() == token, "Shared owner marker changed.")
            base.idle()
        except BaseException:
            uncertain = True
            raise

    def current_original():
        nonlocal uncertain
        try:
            require(base.authenticate(deadline) == original, "Original source receipt changed.")
        except BaseException:
            uncertain = True
            raise

    def exact_path(row):
        arm, rel = row["arm"], row["path"]
        path = PurePosixPath(rel)
        require(arm in ("stock", "tl") and str(path) == rel and not path.is_absolute() and ".." not in path.parts
                and base.safe_name(rel), "Unexpected sealed path identity.")
        return base.ROOT / arm / rel

    def read_inputs():
        reader = base.Reader(2 * 1024**2, deadline)
        definitions = {}
        for row in expected["asmdefs"]:
            arm, path, name = row["arm"], row["path"], row["name"]
            require(path.endswith(".asmdef") and original[arm].get(path) == row["sha256"], "Definition absent from exact original source.")
            digest, size, raw = reader.file(exact_path(row), collect=True)
            require(digest == row["sha256"] and json.loads(raw)["name"] == name and (arm,path) not in definitions,
                    "Actual archived assembly definition hash/name mismatch.")
            definitions[arm,path] = (name, digest)
        rows = []
        seen = set()
        for row in expected["files"]:
            arm, path = row["arm"], row["path"]
            require((arm,path) not in seen and path not in original[arm] and
                    definitions[arm,row["asmdef"]][0] == row["assembly"], "Unexpected generated/definition path relation.")
            seen.add((arm,path))
            name, definition_sha = definitions[arm,row["asmdef"]]
            suffix = ".gen.csproj" if row["kind"] == "project" else ".Analyzers.gen.props"
            require(row["kind"] in ("project","analyzers") and Path(path).name == name+suffix and
                    PurePosixPath(path).parent == PurePosixPath(row["asmdef"]).parent, "Not exact defined generated sibling.")
            digest, size, raw = reader.file(exact_path(row), collect=True)
            require((digest,size) == (row["sha256"],row["bytes"]), "Sealed generated file hash/size changed.")
            record = {"arm":arm,"path":path,"kind":row["kind"],"raw_sha256":digest,"raw_bytes":size,
                      "assembly":name,"asmdef_sha256":definition_sha}
            try:
                record["xml"] = analyze(raw, name, str(base.ROOT).encode())
            except (Hold,expat.ExpatError) as error:
                record["hold"] = str(error) if isinstance(error,Hold) else "Invalid XML."
            rows.append(record)
        return rows

    try:
        base.LOCK.mkdir(mode=0o700)
        held=True
        with marker.open("x") as f:
            f.write(token)
        guard()
        current_original()
        first=read_inputs()
        second=read_inputs()
        require(first == second, "Exact sealed structural observation changed during reads.")
        current_original()
        guard()
        valid=sum("xml" in row for row in first)
        matching=sum(row.get("xml",{}).get("all_explicit_assembly_names_match") is True for row in first)
        absent=sum(row.get("xml",{}).get("assembly_name_elements") == 0 for row in first)
        mismatched=sum(row.get("xml",{}).get("all_explicit_assembly_names_match") is False for row in first)
        report={"scope":"Exact retained 120 generated files and 63 original asmdef names/hashes; structural observations only, no raw values, normalization, Editor, or performance claim.",
                "status":"STRUCTURES_RECORDED" if valid==120 else "HOLD",
                "source_inventory_sha256":INVENTORY_SHA,"original_root_identity_sha256":base.HOST_SHA,
                "expected_sha256":EXPECTED_SHA,"stable_recheck":True,"raw_files_verified":len(first),
                "raw_bytes_verified":sum(row["raw_bytes"] for row in first),"asmdefs_verified":63,
                "well_formed_project_roots":valid,"explicit_assembly_name_match_files":matching,
                "assembly_name_element_absent_files":absent,"explicit_assembly_name_mismatch_files":mismatched,"files":first}
    finally:
        failed=sys.exc_info()[0] is not None
        if held:
            try:
                require(not interrupted and not uncertain,"Interrupted or uncertain lock; retain it.")
                guard()
                marker.unlink()
                base.LOCK.rmdir()
            except BaseException:
                print("GENERATED_STRUCTURE_LOCK_RETAINED",file=sys.stderr,flush=True)
                if not failed:
                    raise
    report_dir.mkdir(mode=0o700)
    with (report_dir/"proof.json").open("xb") as f:
        f.write(canonical(report))
    with Path(env["GITHUB_OUTPUT"]).open("a") as f:
        f.write("report_ready=true\n")
    print("GENERATED_STRUCTURE",valid,"of 120 well-formed",flush=True)
    require(valid==120,"One or more exact sealed generated XML files invalid.")

def main():
    verify()
    if sys.argv[1:]==["verify"]:
        return
    require(sys.argv[1:]==["collect"],"Unsupported validation mode.")
    collect()

if __name__=="__main__":
    try:
        main()
    except Hold as failure:
        print("HOLD:",str(failure),file=sys.stderr)
        raise SystemExit(1)
    except Exception as failure:
        print("HOLD: unexpected read-only structural failure:",type(failure).__name__,file=sys.stderr)
        raise SystemExit(1)
