#!/usr/bin/env python3
"""Target #24 first-push focused ordinary StandIn proof, no timing, no clips."""
import hashlib,json,os,pathlib,re,resource,shlex,shutil,signal,stat,subprocess as sp,sys,time
P=pathlib.Path
BASE='1efc3afec7d6816f86556c7eb1ece07d5632b27a'
BASE_TREE='206a81d22545db99f89c5e3857cea0c5e5ef84c2'
BRANCH='ci/24-global-rename-selected-r2-strict'
HELPER='eng/scratch/global-rename-24'
WORKFLOW='.github/workflows/24-global-rename-selected-r2.yml'
MANIFEST_SHA='da106d6bfc99399054f468be33aa6ca3423d65a6fe7509ebfbc942308e26edf4'
SDKVER='10.0.405';RUNTIME='10.0.16'
ROLES=('stock','fixed')
MEM=5450000;DISK=8*1024**3;CAP=2*1024**3
LOG_MAX=32*1024**2;TRACE_MAX=16*1024**2;MAX_GAP=2.0;INTERVAL=.35;END={'Z','X'}
SDK_PINS={
'dotnet':'288647045e707e5f1bdb1123049f41bbbe676431ecfbcd42fe9ae7a6ec4e9faf',
'host/fxr/10.0.16/libhostfxr.so':'7657ed46d3566133d6f605ab53319750c7ef1fa33e40a14668981bf7fb5a31ae',
'sdk/10.0.405/Microsoft.NETCoreSdk.BundledVersions.props':'666fe1a2d25434baf2a2691c515e0dc52e542ab7f7210f268a77c2bb0bd1e601',
'sdk/10.0.405/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll':'20fffcb0c475a1347ecbf3bcd7bb98e449260699a63ac55d6d2e165bd7e16296',
'sdk/10.0.405/Roslyn/bincore/Microsoft.CodeAnalysis.dll':'6f4b791cc1f841c1dab5984db68fbefe21994f45ecb34595e6645ecda835393f',
'sdk/10.0.405/Roslyn/bincore/csc':'9bf359222c9b7f6476eb691319c6dc4db0d1a9f26bd5652e89d43ef78d7aeffd',
'sdk/10.0.405/Roslyn/bincore/csc.dll':'0136e1d934fb500b2390b3ebf4aaaf0758fcb69fd9ffacd11cabaa3aa16e46b8',
'sdk/10.0.405/Sdks/Microsoft.NET.Sdk/analyzers/Microsoft.CodeAnalysis.CSharp.NetAnalyzers.dll':'37c093619428775afb02af6537a72f169b8113a6ee1abd89c75b6b738fa1ab43',
'sdk/10.0.405/Sdks/Microsoft.NET.Sdk/analyzers/Microsoft.CodeAnalysis.NetAnalyzers.dll':'3cc98ec6f3808ccb89573baf684e6d50dc2f2707c8a5c5fc65338c69b0b69d7c',
'sdk/10.0.405/Sdks/Microsoft.NET.Sdk/targets/Microsoft.NET.Sdk.Analyzers.targets':'d5442ad54dbc954440fb344eceb5ae8b3c61cf76971c1b6943e14befcd00098e',
'shared/Microsoft.NETCore.App/10.0.16/libclrjit.so':'a4c59375c2736304a393746ee05cee5be56e4a06877194afda3f32b487322f70',
'shared/Microsoft.NETCore.App/10.0.16/libcoreclr.so':'c748a894a435e6665ede96cec5e25a4d1ab0be845adf74578ce93cf50c3934a3',
'shared/Microsoft.NETCore.App/10.0.16/libhostpolicy.so':'ea202d4c99f5127574abc728ef96c53260cea5a969ebe3dd93e63c7847cfe41e'}
def check(ok,msg):
    if not ok:raise RuntimeError(str(msg))
def sha(b):return hashlib.sha256(b).hexdigest()
def blob(b):return hashlib.sha1(b'blob '+str(len(b)).encode()+b'\0'+b).hexdigest()
def raw(p,h=None):
    p=P(p);st=p.lstat();check(p.resolve()==p and stat.S_ISREG(st.st_mode) and not p.is_symlink(),'canonical file')
    b=p.read_bytes();post=p.lstat();check((st.st_dev,st.st_ino,st.st_mode,st.st_size,st.st_mtime_ns,st.st_ctime_ns)==(post.st_dev,post.st_ino,post.st_mode,post.st_size,post.st_mtime_ns,post.st_ctime_ns) and len(b)==st.st_size and (h is None or sha(b)==h),'immutable file seal');return b
def digest(p):return sha(raw(p))
def jhash(x):return sha(json.dumps(x,sort_keys=True,separators=(',',':')).encode())
def doc(p,h=None):return json.loads(raw(p,h))
def write(p,x):
    with P(p).open('x',encoding='utf8') as f:
        json.dump(x,f,sort_keys=True,indent=2);f.write('\n');f.flush();os.fsync(f.fileno())
def exclusive(p,b,mode=0o644):
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,mode)
    with os.fdopen(fd,'wb') as f:f.write(b);f.flush();os.fsync(f.fileno())
def absent(p):return not p.exists() and not p.is_symlink()
def folder(p):
    p.mkdir(mode=0o700);check(p.resolve()==p and p.stat().st_uid==os.getuid(),'fresh private directory');return p
def safe_rel(n):
    p=P(n);check(not p.is_absolute() and p.as_posix()==n and all(x not in ('.','..','') for x in p.parts),'safe relative leaf');return p
def git(cwd,*args,binary=False):
    e={'PATH':'/usr/bin:/bin','HOME':str(temp),'LANG':'C.UTF-8','LC_ALL':'C.UTF-8','GIT_CONFIG_NOSYSTEM':'1','GIT_CONFIG_GLOBAL':'/dev/null','GIT_TERMINAL_PROMPT':'0','GIT_OPTIONAL_LOCKS':'0'}
    b=sp.check_output(['/usr/bin/git','-c','core.autocrlf=false','-c','core.hooksPath=/dev/null',*map(str,args)],cwd=cwd,env=e,timeout=60,stderr=sp.PIPE)
    return b if binary else b.decode().strip()
def index(cwd):
    out={}
    for row in git(cwd,'ls-files','-s','-z',binary=True).split(b'\0'):
        if not row:continue
        a,b=row.split(b'\t',1);m,g,s=a.decode().split();n=b.decode()
        check(s=='0' and n not in out,'index stage');safe_rel(n);out[n]=(m,g)
    return out
def regular_tree(p):
    check(p.resolve()==p and p.is_dir() and not p.is_symlink(),'owned canonical tree')
    result={}
    for x in p.rglob('*'):
        st=x.lstat();check(not x.is_symlink() and st.st_uid==os.getuid() and st.st_dev==p.stat().st_dev,'owned tree leaf')
        if stat.S_ISDIR(st.st_mode):continue
        check(stat.S_ISREG(st.st_mode) and st.st_nlink==1,'private file');result[x.relative_to(p).as_posix()]=digest(x)
    return result
def process_info(pid):
    try:s=(P('/proc')/str(pid)/'stat').read_text()
    except (FileNotFoundError,ProcessLookupError):return None
    i=s.rfind(')');j=s.index('(');a=s[i+2:].split();check(i>j and len(a)>19,'proc stat')
    return a[0],int(a[1]),int(a[2]),int(a[3]),int(a[19])
def owned(i,pid,start):
    return i is not None and start is not None and pid>1 and pid not in (os.getpgrp(),os.getsid(0)) and i[1]==os.getpid() and i[2]==i[3]==pid and i[4]==start
def live_session(pid,known):
    group=[];other=[]
    for p in P('/proc').iterdir():
        if not p.name.isdecimal():continue
        n=int(p.name);i=process_info(n)
        if i is None or i[0] in END or i[3]!=pid:continue
        if i[2]!=pid:other.append(n);continue
        check(known.get(n,i[4])==i[4],'owned process reused');known[n]=i[4];group.append(n)
    return sorted(group),sorted(other)
def ipc_allowed(p,st,pid,known):
    if p.parent!=tmp or pid is None:return False
    match=re.fullmatch(r'dotnet-diagnostic-(\d+)-(\d+)-socket',p.name) if stat.S_ISSOCK(st.st_mode) else re.fullmatch(r'clr-debug-pipe-(\d+)-(\d+)-(?:in|out)',p.name) if stat.S_ISFIFO(st.st_mode) else None
    if not match:return False
    n,start=map(int,match.groups());i=process_info(n)
    if i is not None and i[0] not in END:
        if i[2]!=pid or i[3]!=pid or i[4]!=start or known.get(n,start)!=start:return False
        known[n]=start
    return known.get(n)==start
def stage_size(pid=None,known=None):
    known={} if known is None else known
    size=0;uid=os.getuid();dev=work.stat().st_dev
    for rootdir in (work,out):
        def onerror(e):
            if not isinstance(e,FileNotFoundError):raise e
        for d,dirs,files in os.walk(rootdir,followlinks=False,onerror=onerror):
            for name in dirs+files:
                p=P(d)/name
                try:st=p.lstat()
                except FileNotFoundError:continue
                check(st.st_dev==dev and st.st_uid==uid,'foreign stage entry')
                check(not stat.S_ISLNK(st.st_mode),'unexpected stage symlink')
                if not (stat.S_ISREG(st.st_mode) or stat.S_ISDIR(st.st_mode) or ipc_allowed(p,st,pid,known)):
                    try:p.lstat()
                    except FileNotFoundError:continue
                    raise RuntimeError('unowned or residual stage special file')
                size+=st.st_blocks*512
    return size
def cgroup_headroom():
    entries=[s[3:] for s in P('/proc/self/cgroup').read_text().splitlines() if s.startswith('0::')]
    check(len(entries)==1,'hosted cgroup v2 ownership')
    path=P('/sys/fs/cgroup')/entries[0].lstrip('/')
    check(path.resolve()==path and path.is_dir() and path.is_relative_to(P('/sys/fs/cgroup')),'actual cgroup path')
    current=path;values=[]
    while current.is_relative_to(P('/sys/fs/cgroup')):
        limit=current/'memory.max';usage=current/'memory.current'
        if limit.is_file() or usage.is_file():
            check(limit.is_file() and usage.is_file(),'cgroup memory pair')
            ceiling=limit.read_text().strip();used=int(usage.read_text())
            if ceiling!='max':values.append(int(ceiling)-used)
        if current==P('/sys/fs/cgroup'):break
        current=current.parent
    return min(values)//1024 if values else None
def no_foreign_private_process(pid):
    for d in P('/proc').iterdir():
        if not d.name.isdecimal():continue
        n=int(d.name)
        if n==os.getpid():continue
        i=process_info(n)
        if i is None or i[0] in END or (pid is not None and i[2]==i[3]==pid):continue
        for name in ('exe','cwd'):
            try:p=P(os.readlink(d/name))
            except (FileNotFoundError,ProcessLookupError,PermissionError):continue
            check(not (p.is_absolute() and (p.is_relative_to(work) or p.is_relative_to(sdk))),'unowned process in private comparison stage')
def resources(pid=None,known=None):
    mem=re.search(r'^MemAvailable:\s+(\d+) kB$',P('/proc/meminfo').read_text(),re.M)
    check(mem is not None,'memory availability')
    v=os.statvfs(temp);available=v.f_bavail*v.f_frsize
    n=stage_size(pid,known);headroom=cgroup_headroom();no_foreign_private_process(pid)
    check(sorted(os.sched_getaffinity(0))==affinity and all(p.is_dir() and p.resolve()==p and (p.stat().st_dev,p.stat().st_ino,p.stat().st_uid)==v for p,v in stage_id.items()),'stable machine and private stage identity')
    check(int(mem[1])>=MEM and (headroom is None or headroom>=MEM) and 0<=n<=CAP and available>=DISK and shutil.disk_usage(workspace).free>=DISK,'resource floor or private-stage cap')
    return {'memoryKiB':int(mem[1]),'cgroupHeadroomKiB':headroom,'freeBytes':available,'stageBytes':n}
def finish_session(p,start,known,before_reap=None):
    for k in range(2):
        a=process_info(p.pid);check(owned(a,p.pid,start),'unproven held child')
        group,other=live_session(p.pid,known)
        b=process_info(p.pid);check(owned(b,p.pid,start),'leader changed during census')
        if a[0] not in END or b[0] not in END or group or other:return False
        if k==0 and before_reap is not None:before_reap()
    p.wait(timeout=1);return True
def stop_owned(p,start,known):
    if p is None:return True
    for sig in (signal.SIGTERM,signal.SIGKILL):
        if not owned(process_info(p.pid),p.pid,start):return False
        if finish_session(p,start,known):return True
        group,other=live_session(p.pid,known)
        if not group and other:return False
        check(owned(process_info(p.pid),p.pid,start),'identity before signal')
        try:os.killpg(p.pid,sig)
        except ProcessLookupError:pass
        until=time.monotonic()+5
        while time.monotonic()<until:
            if not owned(process_info(p.pid),p.pid,start):return False
            if finish_session(p,start,known):return True
            group,other=live_session(p.pid,known)
            if not group and other:return False
            time.sleep(.1)
    return finish_session(p,start,known)
def limits():resource.setrlimit(resource.RLIMIT_CORE,(0,0))
def run(name,args,cwd,deadline=300,trace=None,expected=(0,),active_required=True):
    check(signal.getsignal(signal.SIGCHLD)==signal.SIG_DFL,'unreaped child disposition')
    check(re.fullmatch(r'[a-zA-Z0-9.-]+',name) and cwd.is_dir() and cwd.resolve()==cwd,'ordinary command identity')
    loc=rawdir/name;folder(loc);log=loc/'stdout.log';err=loc/'stderr.log'
    e=dict(env)
    if trace:
        check(trace.parent==loc and absent(trace),'fresh trace')
        e.update(DOTNET_HOST_TRACE='1',DOTNET_HOST_TRACEFILE=str(trace),DOTNET_HOST_TRACE_VERBOSITY='4')
    begin=time.monotonic();until=min(global_deadline,begin+deadline)
    old={s:signal.getsignal(s) for s in (signal.SIGINT,signal.SIGTERM)};pending=[]
    def defer(n,_):
        if not pending:pending.append(n)
    for s in old:signal.signal(s,defer)
    p=None;start=None;known={};reaped=False;identity=None;metrics=[];active=0;gap=0.;last=begin;status='HOLD'
    def sample():
        nonlocal last,gap
        check(owned(process_info(p.pid),p.pid,start),'leader before sample')
        v=resources(p.pid,known);now=time.monotonic();gap=max(gap,now-last);last=now
        check(owned(process_info(p.pid),p.pid,start),'leader after sample')
        check(gap<=MAX_GAP and now<until and not pending,'resource sampling gap/deadline/interruption')
        check(log.stat().st_size<=LOG_MAX and err.stat().st_size<=LOG_MAX and (not trace or absent(trace) or trace.stat().st_size<=TRACE_MAX),'bounded command evidence')
        metrics.append(v)
    try:
        admission=resources();check(not pending and time.monotonic()<until,'pre-admission')
        with log.open('xb') as f,err.open('xb') as ef:
            last=time.monotonic()
            p=sp.Popen([str(x) for x in args],cwd=cwd,env=e,stdin=sp.DEVNULL,stdout=f,stderr=ef,start_new_session=True,preexec_fn=limits)
            i=process_info(p.pid);check(i is not None,'actual child');start=i[4];check(owned(i,p.pid,start),'direct held session')
            identity={'pid':p.pid,'startTicks':start,'ppid':os.getpid(),'pgid':p.pid,'sid':p.pid}
            write(loc/'started.json',{'identity':identity,'admission':admission})
            while True:
                check(owned(process_info(p.pid),p.pid,start),'actual held leader')
                group,other=live_session(p.pid,known);check(not other,'foreign subgroup in held session')
                sample()
                after,other=live_session(p.pid,known);check(not other,'foreign subgroup after sample')
                active+=bool(set(group)&set(after))
                if finish_session(p,start,known,sample):
                    reaped=True;break
                time.sleep(INTERVAL)
        final=resources();now=time.monotonic();gap=max(gap,now-last)
        check(gap<=MAX_GAP and not pending and now<until and len(metrics)>=2 and (active>0 or not active_required) and p.returncode in expected,'complete expected process and final resource sample')
        status='OK';row={'status':status,'identity':identity,'exit':p.returncode,'terminal':True,'emptySessionScans':2,'samples':len(metrics),'activeSamples':active,'maxSampleGap':gap,'minMemoryKiB':min(x['memoryKiB'] for x in metrics),'minCgroupHeadroomKiB':min((x['cgroupHeadroomKiB'] for x in metrics if x['cgroupHeadroomKiB'] is not None),default=None),'minFreeBytes':min(x['freeBytes'] for x in metrics),'peakStageBytes':max(x['stageBytes'] for x in metrics),'final':final,'stdoutSHA256':digest(log),'stderrSHA256':digest(err)}
        if trace:row['hosttraceSHA256']=digest(trace)
        write(loc/'terminal.json',row)
        return row,log,err
    except BaseException:
        if p is not None and not reaped:
            try:reaped=stop_owned(p,start,known)
            except BaseException:reaped=False
        try:write(loc/'HOLD.json',{'status':'HOLD','identity':identity,'leaderReaped':reaped,'noRetry':True,'signal':pending})
        except BaseException:pass
        raise
    finally:
        if p is not None and not reaped:
            try:write(out/'unresolved-HOLD.json',{'status':'HOLD','identity':identity,'retainSession':True,'noRetry':True})
            except BaseException:pass
            try:print('TARGET24_HOLD_UNRESOLVED_OWNED_SESSION',flush=True)
            finally:os._exit(79)
        for s,v in old.items():signal.signal(s,v)


BUILD_BARRIERS={
    'Directory.Build.props':b'<Project />\n',
    'Directory.Build.targets':b'<Project />\n',
    'Directory.Packages.props':b'<Project />\n',
    '.editorconfig':b'root = true\n',
    'NuGet.Config':b'<?xml version="1.0" encoding="utf-8"?>\n<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n',
    'global.json':b'{"sdk":{"version":"10.0.405","rollForward":"disable","allowPrerelease":false}}\n'}
PROPS=['-p:ImportUserLocationsByWildcardBeforeMicrosoftCommonProps=false','-p:ImportUserLocationsByWildcardAfterMicrosoftCommonProps=false',
       '-p:ImportUserLocationsByWildcardBeforeMicrosoftCommonTargets=false','-p:ImportUserLocationsByWildcardAfterMicrosoftCommonTargets=false']
def barrier_check():
    files={n:sha(raw(work/n,sha(b))) for n,b in BUILD_BARRIERS.items()}
    user=work/'msbuild-user'
    check(user.is_dir() and user.resolve()==user and not user.is_symlink() and not any(user.iterdir()),'isolated MSBuild user extensions')
    nested={work/'common',work/'common/Unity',work/'common/Runner',*(work/r for r in ROLES),*(work/r/'Checks~' for r in ROLES)}
    for d in nested:check(all(absent(d/n) for n in BUILD_BARRIERS),'no nearer unreviewed build/config imports')
    for d in {work,*work.parents,sdk,sdk/'sdk'/SDKVER,*nested}:
        check(all(absent(d/n) for n in ('MSBuild.rsp','MSBuild.dll.rsp','Directory.Build.rsp')),'no unreviewed automatic response file')
    return files
def detached(root):
    check(root.is_dir() and root.resolve()==root and not root.is_symlink() and root.stat().st_uid==os.getuid(),'canonical hosted checkout')
    check(git(root,'rev-parse','--show-toplevel')==str(root),'exact checkout top')
    check(git(root,'rev-parse','--absolute-git-dir')==str(root/'.git') and (root/'.git').is_dir() and not (root/'.git').is_symlink(),'independent checkout gitdir')
    check(git(root,'rev-parse','--abbrev-ref','HEAD')=='HEAD' and not git(root,'clean','-ndx'),'detached checkout without ignored/untracked leaves')
def clean_pin(root,pin,tree=True):
    detached(root);check(git(root,'rev-parse','HEAD')==pin['commit'] and git(root,'rev-parse','HEAD^{tree}')==pin['tree'],'exact checked out commit/tree')
    if tree:check(not git(root,'status','--porcelain=v1','--untracked-files=all'),'clean pinned source')
def helper_check():
    h=workspace/'helper';detached(h)
    check(git(h,'rev-parse','HEAD')==os.environ['GITHUB_SHA'] and git(h,'show','-s','--format=%P','HEAD')==BASE and git(h,'rev-parse','HEAD^1^{tree}')==BASE_TREE,'first helper-only commit parent')
    names=[WORKFLOW,*[HELPER+'/'+n for n in ('fixture.patch','manifest.json','verify.py')]]
    check(set(git(h,'diff-tree','--no-commit-id','--name-status','-r','HEAD').splitlines())=={'A\t'+n for n in names},'helper-only exact additions')
    check(not git(h,'status','--porcelain=v1','--untracked-files=all'),'clean helper')
    fp=manifest['fixture']
    p=raw(helper/'fixture.patch',fp['patchSHA256'])
    check(len(p)==fp['patchBytes'] and blob(p)==fp['patchGit'],'exact test patch')
    raw(helper/'manifest.json',MANIFEST_SHA)
    return {n:digest(h/n) for n in names}
def expected_rows(role,applied):
    rows=[list(x) for x in manifest['roles'][role]['rows']]
    f=manifest['fixture']
    if applied:
        matches=[x for x in rows if x[0]==f['path']]
        check(len(matches)==1 and matches[0][2]==f['baseGit'],'exact single fixture leaf')
        matches[0][2:]=[f['fullGit'],f['fullBytes']]
    return rows
def checkout(role,applied):
    root=workspace/('target-'+role);pin=manifest['roles'][role]
    clean_pin(root,pin,tree=not applied);rows=expected_rows(role,applied);table={n:(m,g) for n,m,g,s in rows}
    check(len(rows)==len(table)==143 and index(root)==table,'complete exact Target index')
    if applied:
        check(git(root,'write-tree')==pin['testTree'] and git(root,'status','--porcelain=v1','--untracked-files=all')=='M  '+manifest['fixture']['path'],'exact test-only index tree')
    result={}
    for n,m,g,s in rows:
        p=root/safe_rel(n);b=raw(p)
        check(m in ('100644','100755') and len(b)==s and blob(b)==g and bool(p.stat().st_mode&stat.S_IXUSR)==(m=='100755'),'exact source blob/mode')
        result[n]=sha(b)
    return root,result
def stage_source(role):
    root,_=checkout(role,False)
    git(root,'apply','--check','--index','--whitespace=error-all',helper/'fixture.patch')
    git(root,'apply','--index','--whitespace=error-all',helper/'fixture.patch')
    root,table=checkout(role,True);source=folder(work/role)
    for n,m,g,s in expected_rows(role,True):
        dst=source/safe_rel(n);dst.parent.mkdir(parents=True,exist_ok=True)
        exclusive(dst,raw(root/n,table[n]),0o755 if m=='100755' else 0o644)
    check(regular_tree(source)==table,'complete copied test-only source')
    return source,table
def tl_inputs():
    root=workspace/'tl';pin=manifest['tl'];clean_pin(root,pin)
    want={n:(m,g,s) for n,m,g,s in pin['rows']}
    actual={n:v for n,v in index(root).items() if n.startswith(('eng/unity/standin/src/Unity/','eng/unity/standin/src/Runner/'))}
    check(len(want)==20 and actual=={n:(m,g) for n,(m,g,s) in want.items()},'exact full StandIn source closure')
    result={}
    for n,(m,g,s) in want.items():
        b=raw(root/safe_rel(n));check(len(b)==s and blob(b)==g,'exact AA1 source')
        result[n]=sha(b)
    return root,result
def prepare_common(sources):
    c=folder(work/'common');root,aa=tl_inputs();expected={}
    prefix='eng/unity/standin/src/'
    for n,h in aa.items():
        rel=n[len(prefix):];dst=c/safe_rel(rel);dst.parent.mkdir(parents=True,exist_ok=True)
        b=raw(root/n,h)
        if rel=='Unity/Engine.cs':
            b,count=re.subn(rb'public class (Component|GameObject) :',rb'public partial class \1 :',b)
            ep=manifest['enginePrepared'];check(count==2 and len(b)==ep['bytes'] and sha(b)==ep['sha256'] and blob(b)==ep['git'],'exact original run.sh partial-class transform')
        exclusive(dst,b);expected[rel]=sha(b)
    adjunct=[n for n,m,g,s in expected_rows('stock',True) if re.fullmatch(r'Checks~/(Unity|StandIn)/[^/]+\.cs',n)]
    check(set(adjunct)=={'Checks~/Unity/Hierarchy.cs','Checks~/StandIn/BeginSimulation.cs','Checks~/StandIn/Turning.cs'},'exact original run.sh adjuncts')
    for n in adjunct:
        b=raw(sources['stock']/n);check(b==raw(sources['fixed']/n),'identical common adjuncts')
        rel='Unity/'+P(n).name;exclusive(c/rel,b);expected[rel]=sha(b)
    check(len(expected)==23 and regular_tree(c)==expected,'actual prepared official common inputs')
    return c,expected,aa
def common_seal(common,expected):
    actual=regular_tree(common)
    check({n:actual.get(n) for n in expected}==expected and all(n in expected or n.startswith(('Unity/obj/','Unity/bin/','Runner/obj/','Runner/bin/')) for n in actual),'immutable prepared common source')
    return actual
def sdk_seal():
    actual={n:digest(sdk/n) for n in SDK_PINS};check(actual==SDK_PINS,'exact actual previous Linux SDK/runtime binary identity');return actual
def command(name,args,cwd,active_required=True,expected=(0,)):
    rec,log,err=run(name,args,cwd,deadline=240,active_required=active_required,expected=expected)
    check(raw(err)==b'','unexpected command stderr')
    records[name]=rec;return log
def sdk_check():
    outputs={}
    for n,arg in (('version','--version'),('sdks','--list-sdks'),('runtimes','--list-runtimes')):
        outputs[n]=raw(command('sdk-'+n,[dot,arg],work,False)).decode().strip()
    check(outputs['version']==SDKVER and outputs['sdks'].splitlines()==[f'{SDKVER} [{sdk}/sdk]'],'sole exact selected SDK')
    check({line for line in outputs['runtimes'].splitlines() if line.startswith('Microsoft.NETCore.App ')}=={f'Microsoft.NETCore.App {RUNTIME} [{sdk}/shared/Microsoft.NETCore.App]'},'sole actual runtime')
    return sdk_seal()
def normalize(data,replacements):
    if isinstance(data,str):
        for a,b in replacements:data=data.replace(str(a),b)
        return data
    if isinstance(data,list):return [normalize(v,replacements) for v in data]
    if isinstance(data,dict):return {normalize(k,replacements):normalize(v,replacements) for k,v in data.items()}
    return data
def graph(project,objbase,kind,unity=None,replacements=()):
    p=objbase/'project.assets.json';data=doc(p);r=data['project']['restore'];f=data['project']['frameworks']
    expected_ref={} if kind!='runner' else {str(unity):{'projectPath':str(unity)}}
    targets={} if kind!='runner' else {'UnityStandIn/1.0.0':{'type':'project','framework':'.NETCoreApp,Version=v10.0','compile':{'bin/placeholder/UnityStandIn.dll':{}},'runtime':{'bin/placeholder/UnityStandIn.dll':{}}}}
    libs={} if kind!='runner' else {'UnityStandIn/1.0.0':{'type':'project','path':'../Unity/Unity.csproj','msbuildProject':'../Unity/Unity.csproj'}}
    groups=[] if kind!='runner' else ['UnityStandIn >= 1.0.0']
    check(data['targets']=={'net10.0':targets} and data['libraries']==libs and data['projectFileDependencyGroups']=={'net10.0':groups},'exact package-free project graph')
    check(data['packageFolders']=={str(feed)+('/' if str(feed)+'/' in data['packageFolders'] else ''):{}} and set(f)=={'net10.0'} and not f['net10.0'].get('dependencies') and not f['net10.0'].get('downloadDependencies'),'no package downloads/foreign framework')
    check(r['projectPath']==r['projectUniqueName']==str(project) and r['outputPath'].rstrip('/')==str(objbase) and r['packagesPath'].rstrip('/')==str(feed) and not r.get('fallbackFolders') and not r.get('sources') and r['configFilePaths']==[str(config)],'exact isolated restore roots')
    expected_name={'unity':'UnityStandIn','runner':'standin-run','checks':'Tl.Target.Checks'}[kind]
    check(r['projectName']==expected_name and set(r['frameworks'])=={'net10.0'} and r['frameworks']['net10.0']['projectReferences']==expected_ref and f['net10.0']['frameworkReferences']=={'Microsoft.NETCore.App':{'privateAssets':'all'}},'actual project and single framework references')
    check(not any(feed.rglob('*.nupkg')),'no package carrier')
    return {'sha256':digest(p),'normalized':jhash(normalize(data,replacements))}
def csc_commands(log,expected_count,warning_count):
    text=raw(log).decode()
    check(re.findall(r'(?m)^\s*(\d+) Warning\(s\)\s*$',text)==[str(warning_count)] and re.findall(r'(?m)^\s*(\d+) Error\(s\)\s*$',text)==['0'],'exact ordinary diagnostic counts')
    csc=sdk/'sdk'/SDKVER/'Roslyn/bincore/csc';commands=[]
    for line in text.splitlines():
        if line.lstrip().startswith(str(csc)+' '):
            a=shlex.split(line.strip());check(a[0]==str(csc),'exact actual native csc');commands.append(a)
    check(len(commands)==expected_count,'actual compiler command count')
    return commands
def compiler(commands,project,objbase,kind,want,extra_ref=None,replacements=()):
    cwd=project.parent;obj=objbase/'Release/net10.0';stem={'unity':'UnityStandIn','runner':'standin-run','checks':'Tl.Target.Checks'}[kind]
    def path(s):return (cwd/P(s)).resolve(strict=True)
    found=[]
    for a in commands:
        outs=[x[5:] for x in a if x.startswith('/out:')]
        if len(outs)==1 and P(outs[0]).name==stem+'.dll':found.append(a)
    check(len(found)==1,'single actual compilation for '+stem);a=found[0]
    check(path(next(x[5:] for x in a if x.startswith('/out:')))==obj/(stem+'.dll'),'exact actual obj assembly')
    defines=set()
    for d in a:
        if d.startswith('/define:'):defines.update(d[8:].split(';'))
    check('/noconfig' in a and '/optimize+' in a and {'RELEASE','NET10_0'}<=defines and not {'UNITY_INCLUDE_TESTS','UNITY_EDITOR'}&defines,'ordinary Release NET10, not native test defines')
    check('/target:'+('exe' if kind=='runner' else 'library') in a,'actual compiler target')
    if kind=='checks':
        print("Target compiler guard:",sorted(x for x in a if x.startswith(('/warnaserror','/langversion:'))),flush=True)
        check(any(x in a for x in ('/warnaserror+','/warnaserror')) and any(x in a for x in ('/langversion:9','/langversion:9.0')),'official product warnings-as-errors and C#9')
    sc=[path(x) for x in a if x.endswith('.cs') and not x.startswith(('/analyzer:','/reference:','/additionalfile:'))]
    check(len(sc)==len(set(sc)),'no duplicate compile source')
    src=set(sc);generated={p for p in src if p.is_relative_to(obj)}
    known={'.NETCoreApp,Version=v10.0.AssemblyAttributes.cs',project.stem+'.AssemblyInfo.cs'}
    if kind=='runner':known.add(project.stem+'.GlobalUsings.g.cs')
    check({p.name for p in generated}==known and all(p.parent==obj for p in generated) and src-generated==set(want),'exact actual complete source and generated inputs')
    refs=[path(x[11:]) for x in a if x.startswith('/reference:')]
    refroot=sdk/'packs/Microsoft.NETCore.App.Ref'/RUNTIME/'ref/net10.0'
    check(refs and len(refs)==len(set(refs)) and all(p.parent==refroot or p==extra_ref for p in refs) and (extra_ref is None or extra_ref in refs),'only exact installed refs and requested StandIn')
    analyzers=[path(x[10:]) for x in a if x.startswith('/analyzer:')]
    check(analyzers and len(analyzers)==len(set(analyzers)) and all(p.is_relative_to(sdk) for p in analyzers),'SDK analyzers only')
    check(not any(x.casefold().startswith(('@','/additionalfile','-additionalfile')) for x in a),'no response/additional compiler inputs')
    configs=[path(x.split(':',1)[1]) for x in a if x.casefold().startswith(('/analyzerconfig:','-analyzerconfig:'))]
    required={obj/(project.stem+'.GeneratedMSBuildEditorConfig.editorconfig'),sdk/'sdk'/SDKVER/'Sdks/Microsoft.NET.Sdk/analyzers/build/config/analysislevel_10_default.globalconfig'}
    check(required<=set(configs)<=required|{work/'.editorconfig'} and len(configs)==len(set(configs)),'exact ordinary analyzer configs')
    return {'assembly':stem,'argvSHA256':jhash(a),'normalizedArgv':jhash(normalize(a,replacements)),'sources':len(want),'generated':len(generated),
            'referenceSHA256':jhash({str(p):digest(p) for p in refs}),'analyzerSHA256':jhash({str(p):digest(p) for p in analyzers}),
            'inputSHA256':jhash({str(p):digest(p) for p in src}),'configSHA256':jhash({str(p):digest(p) for p in configs})}
def restore(name,project,props):
    log=command(name+'-restore',[dot,'restore',project,'--configfile',config,'--disable-parallel','--disable-build-servers','-m:1','-nr:false',*props],project.parent,False)
    check(not re.search(r'(?im)\b(?:warning|error)\s+[A-Z]+\d+\s*:',raw(log).decode()),'clean restore')
def build(name,project,output,props,product):
    return command(name+'-build',[dot,'build',project,'-c','Release','-v:normal','-nologo','--no-restore','--disable-build-servers','-m:1','-nr:false','-p:UseSharedCompilation=false','-o',output,*(['-warnaserror','-p:TreatWarningsAsErrors=true'] if product else []),*props],project.parent)
def retest_seal(name,log):
    check(digest(log)==records[name]['stdoutSHA256'] and digest(log.parent/'stderr.log')==records[name]['stderrSHA256'],'actual log custody')
def judge(text,role,source,exitcode):
    check(role in ROLES and text.endswith('\n') and exitcode==(1 if role=='stock' else 0),'actual focused process exit')
    m=manifest['method'];want=dict(zip(manifest['identities'],manifest['expected'][role]));rows={};failures={}
    lines=text.splitlines();i=0
    while i<len(lines) and (match:=re.fullmatch(r'(pass|FAIL|skip)  (.+)  [0-9]+ ms',lines[i])):
        state,name=match.groups();i+=1
        check(name in want and name not in rows and state==want[name],'exact unique selected case outcome')
        rows[name]=state
        if state=='FAIL':
            expected=['The renamed owner must not revive its former global route.','Expected: False','But was:  True']
            check([v.strip() for v in lines[i:i+3]]==expected,'exact stale-name assertion only')
            i+=3;frames=[]
            while i<len(lines) and lines[i].strip().startswith('at '):frames.append(lines[i].strip());i+=1
            stack=rf'at {re.escape(m)}\((?:System\.)?Boolean replacementFirst, (?:System\.)?Boolean newNameHeld\) in {re.escape(str(source/manifest["fixture"]["path"]))}:line {manifest["fixture"]["staleLine"]}'
            check(len(frames)==1 and re.fullmatch(stack,frames[0]),'exact compiled fixture assertion frame')
            failures[name]={'message':expected,'line':manifest['fixture']['staleLine']}
    check(rows==want and len(rows)==4,'four exact executed rows')
    check(i<len(lines) and lines[i]=='','one exact report separator');i+=1
    passes=2 if role=='stock' else 4;reds=4-passes
    group=m.rsplit('.',1)[0]
    check(i<len(lines) and re.fullmatch(r'  '+re.escape(group)+rf': {passes} passed, {reds} failed, [0-9]+(?:\.[0-9]+)? s',lines[i]),'exact class census');i+=1
    expected_summary=['  failed: '+n for n in sorted(failures)]
    check(lines[i:i+len(expected_summary)]==expected_summary,'exact lower-case failed summaries');i+=len(expected_summary)
    mark='FAIL' if reds else 'PASS'
    check(i+1==len(lines) and re.fullmatch(rf'{mark}: {passes} passed, {reds} failed, 0 skipped of 4 in [0-9]+(?:\.[0-9]+)? s',lines[i]),'exact final terminal, no extra logs/skip')
    return {'rows':rows,'expectedStockFailures':failures,'passed':passes,'failed':reds,'skipped':0,'actualExit':exitcode}

def main():
    global workspace,temp,helper,manifest,sdk,dot,work,out,home,rawdir,feed,tmp,config,env,affinity,stage_id,global_deadline,records,stage_owned
    check(__debug__ and len(sys.argv)==1 and sys.platform=='linux' and os.uname().machine=='x86_64' and os.getuid()!=0,'hosted ordinary Linux x64')
    workspace=P(os.environ['GITHUB_WORKSPACE']);temp=P(os.environ['RUNNER_TEMP']);helper=workspace/'helper'/HELPER
    check(workspace.resolve()==workspace and temp.resolve()==temp and helper==P(__file__).absolute().parent and helper.resolve()==helper,'canonical hosted roots')
    check(workspace.stat().st_uid==temp.stat().st_uid==os.getuid() and workspace.stat().st_dev==temp.stat().st_dev,'same-volume ownership')
    check(os.environ.get('GITHUB_REPOSITORY','').casefold()=='iafahim/tl.target' and os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1' and os.environ.get('GITHUB_REF')=='refs/heads/'+BRANCH,'exact first-push identity')
    event=json.loads(P(os.environ['GITHUB_EVENT_PATH']).read_text());head=os.environ['GITHUB_SHA'];runid=os.environ['GITHUB_RUN_ID']
    check(re.fullmatch(r'[0-9a-f]{40}',head) and re.fullmatch(r'[1-9]\d*',runid) and event['created'] is True and event['deleted'] is False and event['forced'] is False and event['before']=='0'*40 and event['after']==head and event['ref']==os.environ['GITHUB_REF'],'first created branch only')
    manifest=doc(helper/'manifest.json',MANIFEST_SHA)
    check(manifest['scope']=='focused-global-to-global-inactive-name-portable-only' and manifest['sdk']==SDKVER and manifest['runtime']==RUNTIME,'exact manifest')
    h=helper_check();check(manifest['roles']['stock']['commit']==BASE and manifest['roles']['stock']['tree']==BASE_TREE,'stock identity')
    sdk=temp/'target24-selected-sdk';dot=sdk/'dotnet'
    check(sdk.resolve()==sdk and sdk.is_dir() and sdk.stat().st_uid==os.getuid() and P(os.environ['DOTNET_ROOT']).resolve()==sdk and P(shutil.which('dotnet')).resolve()==dot,'isolated SDK actual command selection')
    work=temp/'target24-selected-work';out=temp/'target24-selected-proof'
    check(absent(work) and absent(out),'fresh stage only')
    folder(work);folder(out);stage_owned=True;stage_id={p:(p.stat().st_dev,p.stat().st_ino,p.stat().st_uid) for p in (temp,work,out)}
    owner={'schema':1,'head':head,'parent':BASE,'runId':runid,'attempt':1,'workInode':stage_id[work][1],'outInode':stage_id[out][1],'device':stage_id[out][0],'uid':os.getuid()}
    write(out/'owner.json',owner);owner_hash=digest(out/'owner.json')
    home=folder(work/'home');rawdir=folder(work/'raw');feed=folder(work/'packages');tmp=folder(work/'tmp')
    for n in ('cli-home','http-cache','scratch','plugins','msbuild-user'):folder(work/n)
    config=work/'NuGet.Config'
    for n,data in BUILD_BARRIERS.items():exclusive(work/n,data)
    props=['-p:MSBuildUserExtensionsPath='+str(work/'msbuild-user'),*PROPS]
    env={'PATH':str(sdk)+':/usr/bin:/bin','DOTNET_ROOT':str(sdk),'DOTNET_ROOT_X64':str(sdk),'DOTNET_HOST_PATH':str(dot),'DOTNET_MULTILEVEL_LOOKUP':'0','HOME':str(home),'DOTNET_CLI_HOME':str(work/'cli-home'),'TMPDIR':str(tmp),'NUGET_PACKAGES':str(feed),'NUGET_HTTP_CACHE_PATH':str(work/'http-cache'),'NUGET_SCRATCH':str(work/'scratch'),'NUGET_PLUGINS_CACHE_PATH':str(work/'plugins'),'DOTNET_CLI_TELEMETRY_OPTOUT':'1','DOTNET_NOLOGO':'1','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE':'true','DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER':'1','MSBUILDDISABLENODEREUSE':'1','UseSharedCompilation':'false','DOTNET_CLI_UI_LANGUAGE':'en-US','LANG':'C.UTF-8','LC_ALL':'C.UTF-8'}
    affinity=sorted(os.sched_getaffinity(0));global_deadline=time.monotonic()+7*60;records={};resources();pins=sdk_check()
    sources={};source_tables={}
    for role in ROLES:sources[role],source_tables[role]=stage_source(role)
    common,prepared,aa=prepare_common(sources);barriers=barrier_check()
    up=common/'Unity/Unity.csproj';rp=common/'Runner/Runner.csproj';uobj=up.parent/'obj';robj=rp.parent/'obj';runner=folder(work/'runner-image')
    check(absent(uobj) and absent(robj),'fresh official common build')
    restore('common',rp,props)
    ug=graph(up,uobj,'unity');rg=graph(rp,robj,'runner',up)
    check(barrier_check()==barriers,'common prebuild import seal')
    commonlog=build('common',rp,runner,props,False)
    check(graph(up,uobj,'unity')==ug and graph(rp,robj,'runner',up)==rg and barrier_check()==barriers,'common restore and import readback')
    commands=csc_commands(commonlog,2,48)
    uwant={common/n for n in prepared if n.startswith('Unity/') and n.endswith('.cs')}
    rwant={common/n for n in prepared if n.startswith('Runner/') and n.endswith('.cs')}
    check(len(uwant)==18 and len(rwant)==1,'official prepared compiler census')
    uc=compiler(commands,up,uobj,'unity',uwant)
    rc=compiler(commands,rp,robj,'runner',rwant,uobj/'Release/net10.0/ref/UnityStandIn.dll')
    actual_common=common_seal(common,prepared);image=regular_tree(runner)
    check({n for n in image if n.endswith('.dll')}=={'standin-run.dll','UnityStandIn.dll'} and all(n in image for n in ('standin-run.runtimeconfig.json','standin-run.deps.json','needs-burst.txt')),'exact actual common runnable image')
    check(image['standin-run.dll']==digest(robj/'Release/net10.0/standin-run.dll') and image['UnityStandIn.dll']==digest(uobj/'Release/net10.0/UnityStandIn.dll'),'actual output assemblies match compiler outputs')
    check(image['needs-burst.txt']==prepared['Runner/needs-burst.txt'],'unchanged native-only exclusions')
    config_runtime=doc(runner/'standin-run.runtimeconfig.json')['runtimeOptions']
    check(config_runtime['tfm']=='net10.0' and config_runtime['framework']=={'name':'Microsoft.NETCore.App','version':'10.0.0'} and config_runtime.get('configProperties',{}).get('System.GC.Concurrent') is False and config_runtime.get('configProperties',{}).get('System.Globalization.Invariant') is True,'unchanged actual ordinary Runner runtime configuration')
    check(b'.NETCoreApp,Version=v10.0' in raw(runner/'standin-run.dll') and b'.NETCoreApp,Version=v10.0' in raw(runner/'UnityStandIn.dll'),'actual NET10 common binaries')
    graphs={};compilers={};outputs={};images={};buildlogs={}
    for role in ROLES:
        source=sources[role];project=source/'Checks~/Tl.Target.Checks.csproj';objbase=folder(work/(role+'-obj'));host=folder(work/(role+'-checks'))
        rp2=props+['-p:StandIn='+str(runner/'UnityStandIn.dll'),'-p:Scratch='+str(objbase)+'/']
        replacements=[(source,'<SOURCE>'),(objbase,'<OBJ>'),(host,'<OUT>')]
        restore(role,project,rp2)
        g=graph(project,objbase,'checks',replacements=replacements)
        log=build(role,project,host,rp2,True)
        check(graph(project,objbase,'checks',replacements=replacements)==g and barrier_check()==barriers,'actual product graph and build imports unchanged')
        c=compiler(csc_commands(log,1,0),project,objbase,'checks',{source/n for n in manifest['compiledTarget']},runner/'UnityStandIn.dll',replacements)
        check(len(manifest['compiledTarget'])==14 and regular_tree(source)==source_tables[role],'actual complete Target source closure')
        output=regular_tree(host)
        check({n for n in output if n.endswith('.dll')}=={'Tl.Target.Checks.dll','UnityStandIn.dll'} and output['UnityStandIn.dll']==image['UnityStandIn.dll'],'exact actual copied common reference and product image')
        check(output['Tl.Target.Checks.dll']==digest(objbase/'Release/net10.0/Tl.Target.Checks.dll') and 'Tl.Target.Checks.pdb' in output and b'.NETCoreApp,Version=v10.0' in raw(host/'Tl.Target.Checks.dll'),'actual NET10 product compiler output and PDB')
        graphs[role]=g;compilers[role]=c;outputs[role]=host;images[role]=output;buildlogs[role]=log
    check(graphs['stock']['normalized']==graphs['fixed']['normalized'] and compilers['stock']['normalizedArgv']==compilers['fixed']['normalizedArgv'] and compilers['stock']['referenceSHA256']==compilers['fixed']['referenceSHA256'] and compilers['stock']['analyzerSHA256']==compilers['fixed']['analyzerSHA256'] and images['stock']['Tl.Target.Checks.dll']!=images['fixed']['Tl.Target.Checks.dll'],'same actual graph/profile/reference, distinct compiled product')
    selector='/^'+re.escape(manifest['method'])+r'\((False|True),(False|True)\)$/'
    records_log={};verdicts={}
    for role in ROLES:
        host=outputs[role];source=sources[role]
        check(regular_tree(runner)==image and regular_tree(host)==images[role] and regular_tree(source)==source_tables[role],'immutable selected carriers before launch')
        args=[dot,runner/'standin-run.dll','lead',host,'Tl.Target.Checks',selector]
        listing=command(role+'-list',[*args,'--list'],host,False)
        ll=raw(listing).decode()
        check(ll.endswith('\n') and len(ll.splitlines())==4 and sorted(ll.splitlines())==sorted(manifest['identities']),'exact actual filter discovery, no other cases')
        test=command(role+'-tests',args,host,False,expected=(1,) if role=='stock' else (0,))
        verdicts[role]=judge(raw(test).decode(),role,source,records[role+'-tests']['exit'])
        records_log[role]=(listing,test)
        check(regular_tree(runner)==image and regular_tree(host)==images[role] and regular_tree(source)==source_tables[role],'immutable selected carriers after launch')
    check(helper_check()==h and sdk_seal()==pins and tl_inputs()[1]==aa and barrier_check()==barriers and common_seal(common,prepared)==actual_common and regular_tree(runner)==image,'terminal immutable source and runner')
    for role in ROLES:
        check(checkout(role,True)[1]==source_tables[role] and regular_tree(sources[role])==source_tables[role] and regular_tree(outputs[role])==images[role],'terminal all source, index and actual output')
        listing,test=records_log[role]
        retest_seal(role+'-list',listing);retest_seal(role+'-tests',test);retest_seal(role+'-build',buildlogs[role])
        check(judge(raw(test).decode(),role,sources[role],records[role+'-tests']['exit'])==verdicts[role],'terminal reparse of actual focused test')
        exclusive(out/(role+'-list.log'),raw(listing))
        exclusive(out/(role+'-tests.log'),raw(test))
        exclusive(out/(role+'-build.log'),raw(buildlogs[role]))
    retest_seal('common-build',commonlog);exclusive(out/'common-build.log',raw(commonlog))
    final=resources();check(digest(out/'owner.json')==owner_hash,'terminal exact proof ownership')
    receipt={'status':'FOCUSED_EXPECTED_RED_GREEN','scope':manifest['scope'],'head':head,'runId':runid,'ownerSHA256':owner_hash,
             'sourceTrees':{role:{'source':manifest['roles'][role]['commit'],'testTree':manifest['roles'][role]['testTree']} for role in ROLES},
             'aa1':manifest['tl']['commit'],'sdk':pins,'commonGraph':{'unity':ug,'runner':rg},'commonCompilers':{'unity':uc,'runner':rc},
             'commonSourceSHA256':jhash(prepared),'commonImage':image,'graphs':graphs,'targetCompilers':compilers,'targetImages':images,'verdicts':verdicts,
             'records':records,'finalResource':final,'artifactLogs':{p.name:digest(p) for p in out.glob('*.log')},'timing':False,'native':False,'fullSuite':False,'clips':False}
    write(out/'terminal.json',receipt)
    print('TARGET24_FOCUSED_EXPECTED_RED_GREEN stock=2/2 intended-red fixed=4/0 no-skips; ordinary StandIn only; no timing, native, clips or full-suite credit',flush=True)
if __name__=='__main__':
    stage_owned=False
    try:main()
    except BaseException as e:
        if stage_owned and absent(out/'HOLD.json') and absent(out/'terminal.json'):
            try:write(out/'HOLD.json',{'status':'HOLD','noRetry':True,'reason':str(e)[:400]})
            except BaseException:pass
        print('TARGET24_HOLD '+str(e)[:400],flush=True)
        sys.exit(1)
