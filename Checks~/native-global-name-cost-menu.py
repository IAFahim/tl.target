"""Untimed exact TL menu-generation/fresh-ready receipts and drift gates."""
import json
import os
import re
import stat
from pathlib import Path

HELPER = "Assets/Target24MenuProbe/Editor/Target24MenuProbe.cs"
HELPER_SHA = "2aec0afcc2ef5a5ab41689b1fb67f7ec97f019d942648ea7b27986b04d70cdba"
ASSETS = "Assets/Tl Generated"
MENU = ASSETS + "/Editor/TlMenus"
DEFINITION = "Tl.Generated.Menus.Editor.asmdef"
DLL = "Tl.Generated.Menus.Editor.dll"
ARMS = ("stock","candidate")
SOURCE_NAME = re.compile(r"[A-Za-z0-9_]+_Tl(?:Marker)?Menu\.cs")

def require(ok,message):
    if not ok:raise RuntimeError(message)

def project(root,arm):return root/arm/"project"

def install(gen,project_path,source):
    dest=project_path/HELPER
    require(not (project_path/ASSETS).exists() and not (project_path/ASSETS).is_symlink()
            and not (project_path/(ASSETS+".meta")).exists() and not (project_path/(ASSETS+".meta")).is_symlink()
            and not (project_path/"Assets/Target24MenuProbe").exists() and not (project_path/"Assets/Target24MenuProbe").is_symlink(),
            "Expected fresh owned probe project before menu template.")
    data,raw=gen.file(source,1024**2,True)
    require(data["sha256"]==HELPER_SHA,"Exact approved menu helper changed.")
    dest.parent.mkdir(parents=True)
    with dest.open("xb") as stream:stream.write(raw)
    check_helper(gen,project_path)

def check_helper(gen,project_path):
    data,_=gen.file(project_path/HELPER,1024**2)
    require(data["sha256"]==HELPER_SHA,"Exact owned menu helper changed.")

def sources(gen,project_path,wanted,definition):
    base=project_path/MENU
    gen.ordinary(base,True)
    require(bool(wanted) and set(x.name for x in os.scandir(base) if x.name.endswith(".cs"))==set(wanted),
            "Actual physical generated menu source set differs.")
    result={}
    for name,(sha,size) in sorted(wanted.items()):
        require(SOURCE_NAME.fullmatch(name) and gen.safe_name(name),"Invalid generated menu source name.")
        info,_=gen.file(base/name,1024**2)
        require((info["sha256"],info["bytes"])==(sha,size),"Generated menu source bytes differ from probe.")
        result[name]=info
    info,raw=gen.file(base/DEFINITION,1024**2,True)
    require((info["sha256"],info["bytes"])==tuple(definition),"Generated menu asmdef bytes differ from probe.")
    require(json.loads(raw)=={"name":"Tl.Generated.Menus.Editor","references":["Tl.Unity","Tl.Unity.Tracks","Tl.Unity.Tracks.Editor","Unity.Timeline"],
            "includePlatforms":["Editor"],"autoReferenced":False,
            "versionDefines":[{"name":"com.tl.unity","expression":"","define":"TL_MENU_HOST"}],
            "defineConstraints":["TL_MENU_HOST"]}, "Generated menu asmdef differs from exact pinned TL definition.")
    return {"sources":result,"asmdef":info}

def parse(gen,project_path,log,phase,compiled=None):
    require(log.stat().st_size<=8*1024**2,"Menu readiness log bound exceeded.")
    files={};types={};definition=loaded=marker=None
    for line in log.read_text(errors="replace").splitlines():
        line=line.strip()
        if line.startswith("TARGET24_MENU_FILE|"):
            _,name,sha,size=line.split("|");require(SOURCE_NAME.fullmatch(name) and name not in files and re.fullmatch(r"[0-9a-f]{64}",sha),"Invalid generated menu source marker.")
            size=int(size);require(0<size<=1024**2,"Invalid generated menu source size.");files[name]=(sha,size)
        elif line.startswith("TARGET24_MENU_ASMDEF|"):
            _,sha,size=line.split("|");require(definition is None and re.fullmatch(r"[0-9a-f]{64}",sha),"Invalid generated menu asmdef marker.")
            size=int(size);require(0<size<=1024**2,"Invalid generated menu asmdef size.");definition=(sha,size)
        elif line.startswith("TARGET24_MENU_TYPE|"):
            _,name,kind=line.split("|");require(name not in types and kind in ("marker","track"),"Invalid generated menu type marker.");types[name]=kind
        elif line.startswith("TARGET24_MENU_ASSEMBLY|"):
            _,name,sha,path=line.split("|");require(loaded is None and name=="Tl.Generated.Menus.Editor" and re.fullmatch(r"[0-9a-f]{64}",sha),"Invalid generated menu loaded assembly marker.")
            expected=project_path/"Library/ScriptAssemblies"/DLL
            require(Path(path).resolve(strict=True)==expected,"Actual loaded menu assembly path differs.")
            info,_=gen.file(expected,256*1024**2);require(info["sha256"]==sha,"Actual loaded menu DLL hash differs.")
            loaded=sha
        elif line.startswith("TARGET24_MENU_PHASE|"):
            _,name,count=line.split("|");require(marker is None and name==phase,"Unexpected readiness phase marker.")
            marker=int(count)
    require(marker is not None and marker==len(files) and 0<marker<=1024 and definition is not None,"Missing exact generated menu phase/source receipt.")
    value=sources(gen,project_path,files,definition)
    if phase=="generated":
        require(not types and loaded is None and compiled is None,"Unexpected loaded types during Generate receipt.")
    else:
        require(phase=="ready" and compiled is not None and loaded==compiled.get(DLL),"Actual ready menu DLL not in final full compiled map.")
        expected={"Tl.Generated."+name.removesuffix(".cs"):"marker" if name.endswith("_TlMarkerMenu.cs") else "track" for name in files}
        require(types==expected,"Exact ready types differ from wanted menu source names/kinds.")
    return {"phase":phase,**value,"types":types,"loaded_menu_sha256":loaded}

def actual_assets(gen,project_path,source_receipt):
    result={};total=0;count=0
    for top in (ASSETS,"Assets/Target24MenuProbe"):
        base=project_path/top; stack=[base]
        while stack:
            folder=stack.pop();gen.ordinary(folder,True)
            for entry in os.scandir(folder):
                path=Path(entry.path);rel=path.relative_to(project_path).as_posix()
                require(gen.safe_name(rel) and len(rel)<=1024,"Unapproved project menu/helper path; stopped before read.")
                count+=1;require(count<=8000,"Owned menu asset bound exceeded.")
                mode=entry.stat(follow_symlinks=False).st_mode
                if stat.S_ISDIR(mode):stack.append(path);continue
                require(stat.S_ISREG(mode),"Nonordinary menu project asset.")
                data,_=gen.file(path,8*1024**2-total);total+=data["bytes"];result[rel]=data
        sibling=project_path/(top+".meta")
        if sibling.exists() or sibling.is_symlink():
            data,_=gen.file(sibling,8*1024**2-total);total+=data["bytes"];result[top+".meta"]=data
    wanted={MENU+"/"+name for name in source_receipt["sources"]}
    require(set(rel for rel in result if rel.endswith(".cs"))==wanted|{HELPER}
            and set(rel for rel in result if rel.endswith(".asmdef"))=={MENU+"/"+DEFINITION},
            "Unexpected owned generated menu/helper C# or assembly definition path.")
    require(result[HELPER]["sha256"]==HELPER_SHA,"Owned menu helper source changed.")
    return result

def source_identity(receipt):
    return {"sources":receipt["sources"],"asmdef":receipt["asmdef"]}

def check_sources(gen,project_path,receipt):
    wanted={name:(info["sha256"],info["bytes"]) for name,info in receipt["sources"].items()}
    asmdef=receipt["asmdef"]
    require(sources(gen,project_path,wanted,(asmdef["sha256"],asmdef["bytes"]))==source_identity(receipt),
            "Owned generated menu source/asmdef raw receipt changed.")
    check_helper(gen,project_path)

def generation(gen,root,arm,report,log):
    value=parse(gen,project(root,arm),log,"generated")
    check_helper(gen,project(root,arm))
    gen.write_json(root/(arm+"-menu-generated.json"),value)
    gen.write_json(report/"menu-generated.json",value)

def menu_comparison(gen,receipts):
    a,b=receipts["stock"],receipts["candidate"]
    return {"ready_receipts_sha256":{arm:gen.digest(gen.canonical(receipts[arm])) for arm in ARMS},
            "source_and_definition_equal":source_identity(a)==source_identity(b),
            "exact_loaded_type_set_equal":a["types"]==b["types"],
            "project_generated_asset_comparison":"per-arm raw manifest frozen; only actual wanted source/asmdef and loaded type identities compared across arms"}

def readiness(gen,root,arm,report,log,compiled):
    generated,gsha=gen.read_json(root/(arm+"-menu-generated.json"))
    value=parse(gen,project(root,arm),log,"ready",compiled)
    require(source_identity(value)==source_identity(generated),"Wanted source/definition drift across Generate and Ready.")
    value.update(generated_receipt_sha256=gsha,project_assets=actual_assets(gen,project(root,arm),value),
                 compiled_receipt_sha256=gen.digest(gen.canonical(compiled)))
    gen.write_json(root/(arm+"-menu-ready.json"),value);gen.write_json(report/"menu-ready.json",value)
    if arm=="candidate":
        stock,_=gen.read_json(root/"stock-menu-ready.json")
        comparison=menu_comparison(gen,{"stock":stock,"candidate":value})
        gen.write_json(report/"menu-equivalence.json",comparison)
        require(comparison["source_and_definition_equal"] and comparison["exact_loaded_type_set_equal"],
                "Stock/candidate actual generated menu sources or loaded types differ.")
        gen.write_json(root/"menu-equivalence.json",comparison)

def verify_state(gen,root,generated_arms,ready_arms,fresh_generated=None,fresh_ready=None):
    generated_hashes={}; ready_hashes={};ready_receipts={}
    for arm in ARMS:
        stage=project(root,arm);check_helper(gen,stage)
        if arm in generated_arms:
            receipt,sha=gen.read_json(root/(arm+"-menu-generated.json"))
            generated_hashes[arm]=sha;check_sources(gen,stage,receipt)
            if arm!=fresh_generated:
                old,_=gen.read_json(root/"receipts"/("generate-"+arm)/"phase.json")
                require(old["menu_generated_receipts"][arm]==sha,"Actual generated menu phase receipt no longer bound.")
        else:
            for rel in (ASSETS,ASSETS+".meta"):
                require(not (stage/rel).exists() and not (stage/rel).is_symlink(),"Unstarted arm already has generated menu assets.")
        if arm in ready_arms:
            ready,sha=gen.read_json(root/(arm+"-menu-ready.json"))
            ready_hashes[arm]=sha;ready_receipts[arm]=ready
            require(ready["generated_receipt_sha256"]==generated_hashes[arm] and ready["project_assets"]==actual_assets(gen,stage,ready),
                    "Actual ready menu/helper asset manifest changed.")
            compiled,dll_receipt=gen.read_json(root/(arm+"-compiled.json"))
            info,_=gen.file(stage/"Library/ScriptAssemblies"/DLL,256*1024**2)
            require(dll_receipt==ready["compiled_receipt_sha256"] and info["sha256"]==ready["loaded_menu_sha256"]==compiled[DLL],
                    "Actual loaded generated menu DLL/compiled identity changed.")
            if arm!=fresh_ready:
                old,_=gen.read_json(root/"receipts"/("compile-"+arm)/"phase.json")
                require(old["menu_ready_receipts"][arm]==sha and old["compiled_sha256"]==dll_receipt,"Final ready/compiled receipt no longer bound.")
    equality=None
    if set(ready_arms)==set(ARMS):
        actual,equality=gen.read_json(root/"menu-equivalence.json")
        require(actual==menu_comparison(gen,ready_receipts) and actual["source_and_definition_equal"] and actual["exact_loaded_type_set_equal"],
                "Exact cross-arm generated menu equivalence receipt changed.")
        if fresh_ready!="candidate":
            old,_=gen.read_json(root/"receipts/compile-candidate/phase.json")
            require(old["menu_equivalence_sha256"]==equality,"Final menu comparison receipt no longer bound.")
    return {"menu_generated_receipts":generated_hashes,"menu_ready_receipts":ready_hashes,"menu_equivalence_sha256":equality}
