"""Strict immutable-source and observed Unity7000 generated-project comparison for cost validation."""
import hashlib
import json
import os
import re
import stat
from pathlib import Path, PurePosixPath
from xml.parsers import expat

EXPECTED_SHA = "450b0ae9bc55450d6237187d9da1cf9ab11f5a83a1fc2b40dfbb7a989b02b10a"
OBSERVED_SHA = "d587fe98d7dd3e485b7525dad14d5630714f8fec4762a33229dd9a65d44145fb"
ARMS = ("stock", "candidate")
SIDES = ("target", "tl")
COUNTS = {"stock":143, "candidate":143, "stock-tl":1038, "candidate-tl":1038}
TOKENS = {"target":b"__TARGET24_PACKAGE_ROOT__", "tl":b"__TARGET24_TL_SOURCE_ROOT__"}
BOUNDARY = frozenset((b"/",b" ",b"\t",b"\r",b"\n",b";",b'"',b"'"))
ATTR = re.compile(rb'([A-Za-z_:][A-Za-z0-9_:.-]*)\s*=\s*([\x22\x27])(.*?)\2', re.DOTALL)
MAX_SOURCE_BYTES = 512*1024**2
MAX_GENERATED_BYTES = 2*1024**2

def require(ok,message):
    if not ok:raise RuntimeError(message)

def digest(raw):return hashlib.sha256(raw).hexdigest()
def canonical(value):return (json.dumps(value,sort_keys=True,indent=2)+"\n").encode()

def ordinary(path,directory=False):
    s=path.lstat()
    require((stat.S_ISDIR(s.st_mode) if directory else stat.S_ISREG(s.st_mode) and s.st_nlink==1)
            and s.st_uid==os.geteuid() and path.resolve(strict=True)==path,"Nonordinary/foreign source entry.")
    return s

def signature(s):return (s.st_dev,s.st_ino,s.st_uid,s.st_mode,s.st_nlink,s.st_size,s.st_mtime_ns,s.st_ctime_ns)

def safe_name(rel):
    return all(part not in (".","..") and re.fullmatch(r"[A-Za-z0-9_.~+() -]+",part)
               and not re.search(r"(?i)(secret|password|credential|token|private[_. -]?key|\.env(?:$|\.)|^\.git$|^\.ssh$|^id_rsa)",part)
               for part in rel.split("/"))

def file(path,limit,collect=False):
    ordinary(path.parent,True)
    s=ordinary(path)
    require(s.st_size<=limit,"Source read byte bound exceeded.")
    fd=os.open(path,os.O_RDONLY|os.O_NOFOLLOW|os.O_CLOEXEC|os.O_NONBLOCK)
    h=hashlib.sha256();blocks=[];n=0
    with os.fdopen(fd,"rb") as f:
        require(signature(os.fstat(f.fileno()))==signature(s),"Source read identity changed.")
        while True:
            chunk=f.read(128*1024)
            if not chunk:break
            n+=len(chunk);require(n<=s.st_size,"Source file size changed.")
            h.update(chunk)
            if collect:blocks.append(chunk)
        require(n==s.st_size and signature(os.fstat(f.fileno()))==signature(s),"Source read bytes changed.")
    require(signature(path.lstat())==signature(s),"Source identity changed after read.")
    return {"sha256":h.hexdigest(),"mode":stat.S_IMODE(s.st_mode),"bytes":n}, b"".join(blocks) if collect else None

def load_expected(path):
    info,raw=file(path,1024**2,True)
    require(info["sha256"]==EXPECTED_SHA,"Observed generated path/context manifest changed.")
    expected=json.loads(raw)
    require(expected["observed_structure_sha256"]==OBSERVED_SHA and set(expected["files"])==set(SIDES),
            "Wrong sealed actual structural evidence.")
    specs=expected["files"]
    for side,count in (("target",27),("tl",93)):
        require(len(specs[side])==count,"Wrong exact generated path count.")
        for rel,row in specs[side].items():
            path=PurePosixPath(rel); definition=PurePosixPath(row["asmdef"])
            require(str(path)==rel and not path.is_absolute() and safe_name(rel) and safe_name(row["asmdef"])
                    and path.parent==definition.parent and definition.suffix==".asmdef"
                    and re.fullmatch(r"[0-9a-f]{64}",row["asmdef_sha256"]),"Unsafe or unbound observed generated path.")
            suffix=".gen.csproj" if row["kind"]=="project" else ".Analyzers.gen.props"
            require(row["kind"] in ("project","analyzers") and path.name==row["assembly"]+suffix
                    and row["context"] in (("target-comment" if side=="target" else "tl-comment",) if row["kind"]=="project" else ("tl-analyzer","zero")),
                    "Wrong observed generated kind/context.")
    require(sum(row["kind"]=="project" for spec in specs.values() for row in spec.values())==63
            and sum(row["context"]=="tl-analyzer" for spec in specs.values() for row in spec.values())==53
            and sum(row["context"]=="zero" for spec in specs.values() for row in spec.values())==4,
            "Wrong exact observed XML context counts.")
    return specs

def root_name(arm,side):return arm if side=="target" else arm+"-tl"

def source_path(root,arm,side):return root/arm/side

def scan(root):
    output={}; used=0; entries=0
    for name in COUNTS:
        arm,side=(name[:-3],"tl") if name.endswith("-tl") else (name,"target")
        start=source_path(root,arm,side); stack=[(start,0)]; rows={}
        while stack:
            folder,depth=stack.pop()
            ordinary(folder,True);require(depth<=32,"Source directory depth exceeded.")
            for entry in os.scandir(folder):
                entries+=1;require(entries<=16000,"Source entry count exceeded.")
                path=Path(entry.path);rel=path.relative_to(start).as_posix()
                require(len(rel)<=1024 and safe_name(rel),"Unapproved source path; stopped before read.")
                kind=entry.stat(follow_symlinks=False).st_mode
                if stat.S_ISDIR(kind):stack.append((path,depth+1));continue
                require(stat.S_ISREG(kind),"Nonordinary source entry.")
                info,_=file(path,MAX_SOURCE_BYTES-used)
                used+=info["bytes"];rows[rel]=info
        output[name]=rows
    return output

def validate_baseline(root,baseline,specs):
    require(set(baseline)==set(COUNTS) and all(len(baseline[k])==COUNTS[k] for k in COUNTS),
            "Unexpected immutable tracked source counts.")
    require(baseline["stock-tl"]==baseline["candidate-tl"],"Separate TL archives differ before compile.")
    for arm in ARMS:
        for side in SIDES:
            initial=baseline[root_name(arm,side)]
            defs={}
            for rel,row in specs[side].items():
                require(rel not in initial and row["asmdef"] in initial and initial[row["asmdef"]]["sha256"]==row["asmdef_sha256"],
                        "Generated path or original exact definition mismatch.")
                prior=defs.setdefault(row["asmdef"],row["assembly"])
                require(prior==row["assembly"],"Conflicting declared assembly identity.")
            for rel,name in defs.items():
                info,raw=file(source_path(root,arm,side)/rel,1024**2,True)
                require(info==initial[rel] and json.loads(raw)["name"]==name,"Actual original assembly definition name/hash/mode changed.")

def strict_xml(raw,assembly,rule,root,arm,side):
    require(len(raw)<=1024**2 and all(token not in raw for token in TOKENS.values()),"Unexpected generated XML size/token.")
    parser=expat.ParserCreate(namespace_separator="|")
    stack=[];roots=[];names=[];spans=[]
    def reject(*_):raise RuntimeError("DTD/entity declarations forbidden in generated XML.")
    def start(name,attrs):
        parent=stack[-1][0] if stack else ""
        if not stack:roots.append(name)
        stack.append([name,[]])
        if name=="Analyzer" and parent=="ItemGroup" and "Include" in attrs:
            p=parser.CurrentByteIndex;e=p;quote=None
            while e<len(raw):
                c=raw[e]
                if quote is not None:
                    if c==quote:quote=None
                elif c in (34,39):quote=c
                elif c==62:break
                e+=1
            require(e<len(raw),"Invalid generated Analyzer tag.")
            includes=[m for m in ATTR.finditer(raw[p:e+1]) if m[1]==b"Include"]
            require(len(includes)==1,"Ambiguous exact Analyzer Include value.")
            m=includes[0];spans.append((p+m.start(3),p+m.end(3),"tl-analyzer"))
    def text(value):
        if stack:stack[-1][1].append(value)
    def end(_):
        name,parts=stack.pop()
        if name=="AssemblyName":names.append("".join(parts).strip())
    def comment(_):
        if not stack:
            p=parser.CurrentByteIndex;e=raw.find(b"-->",p+4)
            require(raw[p:p+4]==b"<!--" and e>=0,"Invalid generated top-level comment.")
            spans.append((p+4,e,"top-comment"))
    parser.StartDoctypeDeclHandler=reject;parser.ExternalEntityRefHandler=reject;parser.EntityDeclHandler=reject
    parser.StartElementHandler=start;parser.EndElementHandler=end;parser.CharacterDataHandler=text;parser.CommentHandler=comment
    parser.Parse(raw,True)
    require(roots==["Project"] and not stack,"Unexpected exact generated XML root.")
    require(names==[assembly] if rule.endswith("comment") else names==[],"Unexpected generated AssemblyName element.")
    root_prefix=str(root).encode(); count=raw.count(root_prefix)
    if rule=="zero":
        require(count==0,"Unexpected owned-root occurrence in exact zero-context generated file.")
        return raw
    require(count==1,"Unexpected owned-root occurrence count in generated XML.")
    if rule=="target-comment":
        require(side=="target","Wrong expected target comment scope.");prefix=str(source_path(root,arm,"target")).encode();context="top-comment";token=TOKENS["target"]
    else:
        require(rule in ("tl-comment","tl-analyzer"),"Unknown observed generated context.")
        prefix=str(source_path(root,arm,"tl")).encode();context="top-comment" if rule=="tl-comment" else "tl-analyzer";token=TOKENS["tl"]
    found=raw.find(root_prefix);after=found+len(prefix)
    require(raw.startswith(prefix,found) and raw.count(prefix)==1,"Unexpected exact arm-owned prefix.")
    matches=[(a,b) for a,b,k in spans if k==context and a<=found and after<=b]
    require(len(matches)==1,"Generated prefix not entirely inside one observed parser context.")
    a,b=matches[0]
    require((found==a or raw[found-1:found] in BOUNDARY or raw[a:found]==b"file://")
            and (after==b or raw[after:after+1] in BOUNDARY),"Generated prefix boundary differs.")
    normalized=raw[:found]+token+raw[after:]
    require(len(normalized)==len(raw)-len(prefix)+len(token) and normalized.count(token)==1,"Single prefix replacement identity differs.")
    return normalized

def read_json(path):
    info,raw=file(path,4*1024**2,True)
    return json.loads(raw),info["sha256"]

def write_json(path,value):
    require(not path.exists() and not path.is_symlink(),"Generated receipt already exists.")
    with path.open("xb") as f:f.write(canonical(value))

def raw_part(receipt):
    return {side:{path:row["raw"] for path,row in receipt["files"][side].items()} for side in SIDES}

def snapshots(root,baseline,specs,completed,fresh=None,report=None):
    actual=scan(root);extras={};errors=[]
    for arm in ARMS:
        extras[arm]={}
        for side in SIDES:
            name=root_name(arm,side);old=baseline[name];now=actual[name];new={k:v for k,v in now.items() if k not in old}
            extras[arm][side]=new
            for k,v in old.items():
                if now.get(k)!=v:errors.append({"arm":arm,"side":side,"path":k,"reason":"tracked-changed-or-missing","before":v,"after":now.get(k)})
            required=set(specs[side]) if arm in completed or arm==fresh else set()
            for k in sorted(set(new)-required):errors.append({"arm":arm,"side":side,"path":k,"reason":"unexpected-addition","after":new[k]})
            for k in sorted(required-set(new)):errors.append({"arm":arm,"side":side,"path":k,"reason":"expected-generated-missing"})
        if arm in completed:
            saved,_=read_json(root/(arm+"-generated.json"))
            require(saved["arm"]==arm and saved["expected_sha256"]==EXPECTED_SHA,"Generated phase raw receipt identity changed.")
            previous=raw_part(saved)
            require(set(previous)==set(SIDES) and all(set(previous[side])==set(specs[side]) for side in SIDES),
                    "Generated raw receipt path set changed.")
            for side in SIDES:
                for k in sorted(set(previous[side])|set(extras[arm][side])):
                    if previous[side].get(k)!=extras[arm][side].get(k):
                        errors.append({"arm":arm,"side":side,"path":k,"reason":"generated-byte-mode-drift","before":previous[side].get(k),"after":extras[arm][side].get(k)})
    if errors:
        if report is not None:write_json(report/"source-integrity-failure.json",{"errors":errors,"scope":"safe path/hash/mode only"})
        raise RuntimeError("Exact tracked/generated source state changed; see scoped receipt.")
    return extras

def capture(root,arm,specs,extras,report=None):
    receipt={"arm":arm,"expected_sha256":EXPECTED_SHA,"files":{side:{} for side in SIDES}}
    normalized={};total=0
    for side in SIDES:
        normalized[side]={}
        for rel,row in sorted(specs[side].items()):
            path=source_path(root,arm,side)/rel
            info,raw=file(path,MAX_GENERATED_BYTES-total,True);total+=info["bytes"]
            require(info==extras[side][rel] and not info["mode"]&0o111,"Generated file raw identity/mode changed.")
            try:
                value=strict_xml(raw,row["assembly"],row["context"],root,arm,side)
            except (RuntimeError,expat.ExpatError) as error:
                if report is not None:write_json(report/"generated-context-failure.json",{"arm":arm,"side":side,"path":rel,"raw":info,"expected_context":row["context"],"reason":str(error) if isinstance(error,RuntimeError) else "Invalid XML."})
                raise RuntimeError("Actual generated XML context differs; see scoped receipt.") from None
            normalized[side][rel]=value
            receipt["files"][side][rel]={"raw":info,"normalized_sha256":digest(value),"normalized_bytes":len(value),
                                          "context":row["context"],"replacements":0 if row["context"]=="zero" else 1}
    return receipt,normalized

def equivalence_record(root,baseline,specs,receipts):
    pairs={}; errors=[]
    for side in SIDES:
        pairs[side]={}
        for path in sorted(specs[side]):
            a=receipts["stock"]["files"][side][path];b=receipts["candidate"]["files"][side][path]
            fields=("normalized_sha256","normalized_bytes","context","replacements")
            if any(a[k]!=b[k] for k in fields) or a["raw"]["mode"]!=b["raw"]["mode"]:errors.append(side+"/"+path)
            pairs[side][path]={k:a[k] for k in fields}
    return {"expected_sha256":EXPECTED_SHA,"source_sha256":digest(canonical(baseline)),
            "raw_receipt_sha256":{arm:digest(canonical(value)) for arm,value in receipts.items()},
            "normalized_pairs":pairs,"mismatching_paths":errors}

def complete_compile(root,report,baseline,specs,arm,completed):
    extras=snapshots(root,baseline,specs,completed,arm,report)
    # Preserve safe raw manifests on any subsequent XML structure/equality failure.
    write_json(report/"fresh-generated-raw.json",extras[arm])
    receipt,normalized=capture(root,arm,specs,extras[arm],report)
    write_json(root/(arm+"-generated.json"),receipt);write_json(report/"generated.json",receipt)
    if arm=="candidate":
        stock,stock_bytes=capture(root,"stock",specs,extras["stock"],report)
        saved,_=read_json(root/"stock-generated.json")
        require(stock==saved,"Previously captured stock generated receipt changed.")
        values={"stock":stock,"candidate":receipt}
        comparison=equivalence_record(root,baseline,specs,values)
        for side in SIDES:
            for path in sorted(specs[side]):
                if stock_bytes[side][path]!=normalized[side][path] and side+"/"+path not in comparison["mismatching_paths"]:
                    comparison["mismatching_paths"].append(side+"/"+path)
        write_json(report/"generated-equivalence.json",comparison)
        require(not comparison["mismatching_paths"],"Complete generated XML bytes differ beyond exact proven prefixes.")
        write_json(root/"generated-equivalence.json",comparison)

def verify_state(root,baseline,specs,completed,fresh_receipt=None,report=None):
    snapshots(root,baseline,specs,completed,None,report)
    receipts={}; hashes={}
    for arm in completed:
        value,sha=read_json(root/(arm+"-generated.json"));receipts[arm]=value;hashes[arm]=sha
        if arm!=fresh_receipt:
            previous,_=read_json(root/"receipts"/("generate-"+arm)/"phase.json")
            require(previous["generated_receipts"][arm]==sha,"Actual compiled raw generated receipt no longer bound.")
    equality=None
    if set(completed)==set(ARMS):
        actual,equality=read_json(root/"generated-equivalence.json")
        require(actual==equivalence_record(root,baseline,specs,receipts) and not actual["mismatching_paths"],
                "Exact generated equality receipt changed or mismatched.")
        if fresh_receipt!="candidate":
            previous,_=read_json(root/"receipts/generate-candidate/phase.json")
            require(previous["generated_equivalence_sha256"]==equality,"Generated equality receipt no longer bound.")
    return {"generated_receipts":hashes,"generated_equivalence_sha256":equality}
