#!/usr/bin/env python3
"""Target #26 exact ac233 one-test portable proof with live 18-cache/16-selected graph observation, no timing/native/release."""
import base64,hashlib,json,os,pathlib,re,resource,shlex,shutil,signal,stat,subprocess as sp,sys,time
P=pathlib.Path
BASE='ac233717d65e5faade49100205583a6e6bdc6a0c'
BASE_TREE='e6c3b912ec91cfa68ed84acce49a8ed0bb30d9d2'
BRANCH='ci/26-highword-rewind-observed-r3'
HELPER='eng/scratch/highword-rewind-observed-26'
WORKFLOW='.github/workflows/26-highword-rewind-observed-r3.yml'
MANIFEST_SHA='523cc230e09701216a4fdfff4300f012644eba714cdb24d257b555105ff23d9e'
SDKVER='10.0.405';RUNTIME='10.0.16'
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
                if stat.S_ISLNK(st.st_mode):
                    try:
                        check(legacy_link(p,pid),'unexpected stage symlink')
                    except FileNotFoundError:
                        continue
                    size+=st.st_blocks*512
                    continue
                if not (stat.S_ISREG(st.st_mode) or stat.S_ISDIR(st.st_mode) or ipc_allowed(p,st,pid,known)):
                    try:p.lstat()
                    except FileNotFoundError:continue
                    raise RuntimeError('unowned or residual stage special file')
                size+=st.st_blocks*512
    return size+legacy_log_bytes(pid)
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
def run(name,args,cwd,deadline=300,trace=None,expected=(0,),active_required=True,passive=None):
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
        v=resources(p.pid,known)
        if passive is not None:passive(p.pid,start,log)
        now=time.monotonic();gap=max(gap,now-last);last=now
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
            try:print('TARGET26_HOLD_UNRESOLVED_OWNED_SESSION',flush=True)
            finally:os._exit(79)
        for s,v in old.items():signal.signal(s,v)



BUILD_BARRIERS={
    'Directory.Build.props':b'<Project />\n',
    'Directory.Build.targets':b'<Project />\n',
    'Directory.Packages.props':b'<Project />\n',
    '.editorconfig':b'root = true\n',
    'global.json':b'{"sdk":{"version":"10.0.405","rollForward":"disable","allowPrerelease":false}}\n'}
LEGACY=P('/tmp/standin-publish.log')
def legacy_link(p,pid):
    if not legacy_enabled or pid is None or not p.is_relative_to(tmp):return False
    parts=p.relative_to(tmp).parts
    if not parts or not re.fullmatch(r'tmp\.[A-Za-z0-9]{10}',parts[0]):return False
    copied=tmp/parts[0]/'tl'
    root=copied/'unity'
    output=copied/'eng/unity/standin/out'/str(root).replace('/','_').replace(' ','_')
    if p!=output/'project/Packages/com.tl.unity':return False
    return os.readlink(p)==str(root/'com.tl.unity')
def legacy_log_bytes(pid):
    global legacy_identity
    try:st=LEGACY.lstat()
    except FileNotFoundError:
        check(legacy_identity is None,'owned publish log disappeared');return 0
    check(legacy_enabled and stat.S_ISREG(st.st_mode) and not LEGACY.is_symlink() and LEGACY.resolve()==LEGACY and st.st_uid==os.getuid() and st.st_nlink==1 and st.st_size<=LOG_MAX,'unexpected fixed legacy publish log')
    ident=(st.st_dev,st.st_ino,st.st_uid)
    if legacy_identity is None:
        check(pid is not None,'legacy publish log created outside held wrapper')
        legacy_identity=ident
    check(ident==legacy_identity,'legacy publish log inode changed')
    return st.st_blocks*512
def detached(root):
    check(root.is_dir() and root.resolve()==root and not root.is_symlink() and root.stat().st_uid==os.getuid(),'canonical hosted checkout')
    check(git(root,'rev-parse','--show-toplevel')==str(root),'exact checkout top')
    check(git(root,'rev-parse','--absolute-git-dir')==str(root/'.git') and (root/'.git').is_dir() and not (root/'.git').is_symlink(),'independent checkout gitdir')
    check(git(root,'rev-parse','--abbrev-ref','HEAD')=='HEAD' and not git(root,'clean','-ndx'),'detached checkout without ignored/untracked leaves')
def committed(root,ref):
    rows={}
    for row in git(root,'ls-tree','-r','-z',ref,binary=True).split(b'\0'):
        if not row:continue
        a,b=row.split(b'\t',1);m,t,g=a.decode().split();n=b.decode()
        check(n not in rows and t in ('blob','commit'),'exact tree leaf');safe_rel(n);rows[n]=(m,g)
    return rows
def pin_root(root,pin):
    detached(root);check(git(root,'rev-parse','HEAD')==pin['commit'] and git(root,'rev-parse','HEAD^{tree}')==pin['tree'],'exact committed checkout')
def helper_check():
    h=workspace/'helper';detached(h)
    check(git(h,'rev-parse','HEAD')==os.environ['GITHUB_SHA'] and git(h,'show','-s','--format=%P','HEAD')==BASE and git(h,'rev-parse','HEAD^1^{tree}')==BASE_TREE,'first helper-only exact parent')
    names=[WORKFLOW,*[HELPER+'/'+n for n in ('fixture.patch','manifest.json','verify.py','dependency-observer.py','dependency-observer.json')]]
    check(set(git(h,'diff-tree','--no-commit-id','--name-status','-r','HEAD').splitlines())=={'A\t'+n for n in names},'helper-only exact additions')
    check(not git(h,'status','--porcelain=v1','--untracked-files=all'),'clean helper')
    f=manifest['target'];p=raw(helper/'fixture.patch',f['patchSHA'])
    check(len(p)==f['patchBytes'] and blob(p)==f['patchGit'],'exact additive fixture patch')
    raw(helper/'manifest.json',MANIFEST_SHA)
    p=manifest['observer']
    ob=raw(helper/'dependency-observer.py',p['moduleSHA256']);me=raw(helper/'dependency-observer.json',p['manifestSHA256'])
    check(blob(ob)==p['moduleGit'] and blob(me)==p['manifestGit'],'exact observer fragments')
    return {n:digest(h/n) for n in names}
def verify_files(root,table):
    result={}
    for n,(m,g) in table.items():
        q=root/safe_rel(n);b=raw(q)
        check(m in ('100644','100755') and blob(b)==g and bool(q.stat().st_mode&stat.S_IXUSR)==(m=='100755'),'actual public source blob and mode')
        result[n]=sha(b)
    return result
def target_checkout(applied):
    root=workspace/'target';pin=manifest['target'];pin_root(root,pin)
    table=committed(root,pin['commit']);f=pin['fixture']
    check(len(table)==pin['leaves']==143 and table[f]==('100644',pin['baseGit']),'exact fixture base in full Target tree')
    if applied:table[f]=('100644',pin['newGit'])
    check(index(root)==table,'actual exact source/test index')
    if applied:
        check(git(root,'write-tree')==pin['testTree'] and git(root,'status','--porcelain=v1','--untracked-files=all')=='M  '+f,'exact new test-only tree')
        # Actual historical insertion plus guard additions and terminal marker source.
        check(len(raw(root/f,pin['newSHA']))==pin['newBytes'],'exact extended fixture')
    else:
        check(not git(root,'status','--porcelain=v1','--untracked-files=all'),'clean exact Target base')
        raw(root/f,pin['baseSHA'])
    check(blob(raw(root/'Checks~/clips.sh'))==manifest['tl']['clipsBuild'],'actual original clips wrapper')
    return root,verify_files(root,table)
def tl_checkout():
    root=workspace/'tl';pin=manifest['tl'];pin_root(root,pin)
    table=committed(root,pin['commit'])
    check(index(root)==table and not git(root,'status','--porcelain=v1','--untracked-files=all'),'exact clean committed TL source')
    selected={n:v for n,v in table.items() if n.startswith(('eng/unity/','unity/','src/','tools/')) or re.fullmatch(r'Directory\.[^/]+',n)}
    check(len(selected)==pin['selected']==1385,'exact official copied TL leaf census')
    actual=verify_files(root,selected)
    check(sum((root/n).stat().st_size for n in selected)==pin['selectedBytes'],'actual full selected AA1 source bytes')
    for n,g in (('eng/unity/standin/src/publish.sh','publish'),('eng/unity/standin/run.sh','run'),('eng/unity/standin/build.sh','build'),('NuGet.Config','nugetConfig')):
        check(blob(raw(root/n))==pin[g],'exact AA1 script/config '+n)
    return root,actual
def barrier_check(tl):
    outv={n:sha(raw(work/n,sha(b))) for n,b in BUILD_BARRIERS.items()}
    expected=raw(tl/'NuGet.Config')
    check(blob(expected)==manifest['tl']['nugetConfig'] and raw(work/'NuGet.Config')==expected,'only exact public NuGet.org configuration')
    outv['NuGet.Config']=sha(expected)
    user=work/'msbuild-user';check(user.is_dir() and user.resolve()==user and not user.is_symlink() and not any(user.iterdir()),'isolated MSBuild user extensions')
    for d in {work,*work.parents,sdk,sdk/'sdk'/SDKVER}:
        check(all(absent(d/n) for n in ('MSBuild.rsp','MSBuild.dll.rsp','Directory.Build.rsp')),'no unreviewed automatic response file')
    return outv
def sdk_seal():
    actual={n:digest(sdk/n) for n in SDK_PINS};check(actual==SDK_PINS,'exact official Linux SDK/runtime binary identity');return actual
def sdk_check():
    outputs={}
    for name,arg in (('version','--version'),('sdks','--list-sdks'),('runtimes','--list-runtimes')):
        rec,l,e=run('sdk-'+name,[dot,arg],work,deadline=30,active_required=False);check(raw(e)==b'','SDK stderr')
        records['sdk-'+name]=rec;outputs[name]=raw(l).decode().strip()
    check(outputs['version']==SDKVER and outputs['sdks'].splitlines()==[f'{SDKVER} [{sdk}/sdk]'],'sole exact selected SDK')
    check({line for line in outputs['runtimes'].splitlines() if line.startswith('Microsoft.NETCore.App ')}=={f'Microsoft.NETCore.App {RUNTIME} [{sdk}/shared/Microsoft.NETCore.App]'},'sole selected core runtime')
    return sdk_seal()
def load_live_observer(tl_seal,target_seal):
    p=manifest['observer'];expected=doc(helper/'dependency-observer.json',p['manifestSHA256'])
    code=raw(helper/'dependency-observer.py',p['moduleSHA256'])
    check(blob(code)==p['moduleGit'] and blob(raw(helper/'dependency-observer.json',p['manifestSHA256']))==p['manifestGit'],'exact reviewed observer bytes')
    check(expected['cache18IdentityDigest']==p['cache18IdentityDigest'] and expected['selected16IdentityDigest']==p['selected16IdentityDigest']==manifest['packageDigest'] and expected['copiedSourceSHA256']==p['copiedSourceSHA256'],'exact observed 18 cache / 16 selected identity')
    check(len(manifest['packages'])==16 and jhash(manifest['packages'])==manifest['packageDigest'] and {k:{n:expected['cache'][k][n] for n in ('archiveSHA256','archiveSHA512','contentHash')} for k in expected['selected']}==manifest['packages'],'all original 16 package identities preserved')
    source=dict(tl_seal)
    for name in ('BeginSimulation.cs','Turning.cs'):
        source['eng/unity/standin/src/Unity/'+name]=target_seal['Checks~/StandIn/'+name]
    ns={'__name__':'target26_dependency_observer'}
    exec(compile(code,str(helper/'dependency-observer.py'),'exec'),ns)
    return ns['WrapperDependencyObserver'](expected,source,work,tmp,sdk,feed)
def save_dependency_observation(dep,assets):
    allowed={r+s for r in ('Unity','Driver','Runner','Tl.Gen.Unity') for s in ('','.second')}
    check(set(assets)<=allowed and {r:sha(b) for r,b in assets.items() if not r.endswith('.second')}==dep['assetSHA256'] and {r[:-7]:sha(b) for r,b in assets.items() if r.endswith('.second')}==dep['changedSecondAssetSHA256'],'exact observer receipt keys and byte hashes')
    for r,b in assets.items():exclusive(out/('wrapper-'+r+'.assets.json'),b)
    write(out/'wrapper-dependency-observation.json',dep)
def verify_dependency_observation(dep,assets,observer,tr,log):
    again,raw_assets=observer.result(tr,log)
    check(again==dep and raw_assets==assets,'terminal same dependency observation')
    check(doc(out/'wrapper-dependency-observation.json')==json.loads(json.dumps(dep)),'terminal exact observer payload')
    check(all(raw(out/('wrapper-'+r+'.assets.json'))==b for r,b in assets.items()),'terminal exact graph evidence bytes')
def trace_judge(text,tmp_root,dot_root,sdk_root):
    choices={m.group(1) for line in text.splitlines() if (m:=re.fullmatch(r'Chose FX version \[([^\]\r\n]+)\]',line.strip()))}
    check(choices=={str(sdk_root/'shared/Microsoft.NETCore.App'/RUNTIME)},'actual single selected framework in host trace')
    launch=[]
    for line in text.splitlines():
        if not line.startswith('Launch host: '):continue
        m=re.fullmatch(r'Launch host: (.+), app: (.+), argc: (\d+), args: (.*)',line)
        if m and P(m[2]).name in ('standin-build.dll','standin-run.dll'):launch.append(m.groups())
    check(len(launch)==3 and all(x[0]==str(dot_root) for x in launch),'exact actual Driver, lead, one worker launch')
    driver=[x for x in launch if P(x[1]).name=='standin-build.dll']
    check(len(driver)==1,'one official Driver launch')
    d=P(driver[0][1]);check(d.is_relative_to(tmp_root),'actual private wrapper temporary tree')
    rel=d.relative_to(tmp_root).parts
    check(rel and re.fullmatch(r'tmp\.[A-Za-z0-9]{10}',rel[0]),'actual wrapper owned temporary directory')
    copied=tmp_root/rel[0]/'tl'
    root=copied/'unity';stand=copied/'eng/unity/standin'
    output=stand/'out'/str(root).replace('/','_').replace(' ','_')
    expected_driver=(str(dot_root),str(stand/'bin/driver/standin-build.dll'),'5',','.join([str(root),str(output),str(stand/'bin/UnityStandIn.dll'),'Tl.Target.Clips.Tests','--skip=Runtime/Panel','']))
    runner=str(stand/'bin/runner/standin-run.dll')
    expected_lead=(str(dot_root),runner,'5',','.join(['lead',str(output),'Tl.Target.Clips.Tests',manifest['selector'],'-v','']))
    expected_worker=(str(dot_root),runner,'3',','.join(['work',str(output),'Tl.Target.Clips.Tests','']))
    check(launch==[expected_driver,expected_lead,expected_worker],'exact actual unmodified wrapper Driver/selector and one natural worker')
    return {'runtime':RUNTIME,'launches':3,'wrapperScratch':str(copied.parent),'dynamicAssemblyTraceClaim':False}
def judge(text,code):
    check(code==0 and text.endswith('\n'),'actual wrapper exit and terminal newline')
    lines=text.splitlines();check(len(lines)==10,'exact one-case raw console census')
    check(lines[0]=='published','one actual new StandIn publication')
    built=re.fullmatch(r'built 9 assemblies in [0-9]+(?:\.[0-9]+)? s: (.+)',lines[1])
    check(built and len(built[1].split(', '))==9 and set(built[1].split(', '))==set(manifest['assemblies']),'actual nine generated assemblies only')
    name=manifest['name'];check(re.fullmatch(r'pass  '+re.escape(name)+r'  [0-9]+ ms',lines[2]),'exact one actual high case pass')
    check(lines[3]=='      output:','actual focused marker output')
    seq=manifest['firstSlots'];prefix='      SET_TARGET_NONPERIODIC high=True crossings=50 expected=32 runs=32 changes=32 expectedSlots='+seq+' actualSlots='+seq+' finalMatches=True'
    check(lines[4]==prefix,'exact historical semantic prefix retained')
    end=re.fullmatch(r'      SET_TARGET_NONPERIODIC_REWIND crossings=49 retained=32 changedSlots=32 saved=([0-9]+) replayed=([0-9]+) restoredAndReplayed=True',lines[5])
    check(end is not None and int(end[2])==int(end[1])+1,'unique final added oracle marker and clock progression')
    check(lines[6]=='','one report separator')
    check(re.fullmatch(r'  Tl\.Targeting\.Clips\.Tests\.MoveToTests: 1 passed, 0 failed, [0-9]+(?:\.[0-9]+)? s',lines[7]),'exact group summary')
    check(re.fullmatch(r'  slow: '+re.escape(name)+r' [0-9]+ ms',lines[8]),'single verbose row summary')
    check(re.fullmatch(r'PASS: 1 passed, 0 failed, 0 skipped of 1 in [0-9]+(?:\.[0-9]+)? s',lines[9]),'exact final result no extra failures/leaks/skip')
    return {'name':name,'passed':1,'failed':0,'skipped':0,'firstCrossings':50,'secondCrossings':49,'retained':32,'changedSlots':32,'saved':int(end[1]),'replayed':int(end[2]),'markerVerified':True}
def main():
    global workspace,temp,helper,manifest,sdk,dot,work,out,home,rawdir,feed,tmp,config,env,affinity,stage_id,global_deadline,records,stage_owned,legacy_enabled,legacy_identity
    check(__debug__ and len(sys.argv)==1 and sys.platform=='linux' and os.uname().machine=='x86_64' and os.getuid()!=0,'hosted ordinary Linux x64')
    workspace=P(os.environ['GITHUB_WORKSPACE']);temp=P(os.environ['RUNNER_TEMP']);helper=workspace/'helper'/HELPER
    check(workspace.resolve()==workspace and temp.resolve()==temp and helper==P(__file__).absolute().parent and helper.resolve()==helper,'canonical hosted roots')
    check(workspace.stat().st_uid==temp.stat().st_uid==os.getuid() and workspace.stat().st_dev==temp.stat().st_dev,'same-volume ownership')
    check(os.environ.get('GITHUB_REPOSITORY','').casefold()=='iafahim/tl.target' and os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1' and os.environ.get('GITHUB_REF')=='refs/heads/'+BRANCH,'exact first-push identity')
    event=json.loads(P(os.environ['GITHUB_EVENT_PATH']).read_text());head=os.environ['GITHUB_SHA'];runid=os.environ['GITHUB_RUN_ID']
    check(re.fullmatch(r'[0-9a-f]{40}',head) and re.fullmatch(r'[1-9]\d*',runid) and event['created'] is True and event['deleted'] is False and event['forced'] is False and event['before']=='0'*40 and event['after']==head and event['ref']==os.environ['GITHUB_REF'],'first created branch only')
    manifest=doc(helper/'manifest.json',MANIFEST_SHA);check(manifest['scope']=='target26-nonperiodic-highword-rewind-one-case-live-dependencies-r3' and manifest['sdk']==SDKVER and manifest['runtime']==RUNTIME,'exact manifest')
    helper_seal=helper_check()
    sdk=temp/'target26-observed-sdk';dot=sdk/'dotnet'
    check(sdk.resolve()==sdk and sdk.is_dir() and sdk.stat().st_uid==os.getuid() and P(os.environ['DOTNET_ROOT']).resolve()==sdk and P(shutil.which('dotnet')).resolve()==dot,'isolated SDK actual command')
    work=temp/'target26-observed-work';out=temp/'target26-observed-proof'
    check(absent(work) and absent(out) and absent(LEGACY),'fresh stage and unused legacy fixed log')
    folder(work);folder(out);stage_owned=True;stage_id={p:(p.stat().st_dev,p.stat().st_ino,p.stat().st_uid) for p in (temp,work,out)}
    owner={'schema':1,'head':head,'parent':BASE,'runId':runid,'attempt':1,'workInode':stage_id[work][1],'outInode':stage_id[out][1],'device':stage_id[out][0],'uid':os.getuid()}
    write(out/'owner.json',owner);owner_hash=digest(out/'owner.json')
    home=folder(work/'home');rawdir=folder(work/'raw');feed=folder(work/'packages');tmp=folder(work/'tmp')
    for n in ('cli-home','http-cache','scratch','plugins','msbuild-user'):folder(work/n)
    for n,b in BUILD_BARRIERS.items():exclusive(work/n,b)
    target,_=target_checkout(False)
    git(target,'apply','--check','--index','--whitespace=error-all',helper/'fixture.patch')
    git(target,'apply','--index','--whitespace=error-all',helper/'fixture.patch')
    target,target_seal=target_checkout(True);tl,tl_seal=tl_checkout()
    exclusive(work/'NuGet.Config',raw(tl/'NuGet.Config'));config=work/'NuGet.Config';barriers=barrier_check(tl)
    env={'PATH':str(sdk)+':/usr/bin:/bin','DOTNET_ROOT':str(sdk),'DOTNET_ROOT_X64':str(sdk),'DOTNET_HOST_PATH':str(dot),'DOTNET_MULTILEVEL_LOOKUP':'0','HOME':str(home),'DOTNET_CLI_HOME':str(work/'cli-home'),'TMPDIR':str(tmp),'NUGET_PACKAGES':str(feed),'NUGET_HTTP_CACHE_PATH':str(work/'http-cache'),'NUGET_SCRATCH':str(work/'scratch'),'NUGET_PLUGINS_CACHE_PATH':str(work/'plugins'),'DOTNET_CLI_TELEMETRY_OPTOUT':'1','DOTNET_NOLOGO':'1','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE':'true','DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER':'1','MSBUILDDISABLENODEREUSE':'1','UseSharedCompilation':'false','MSBuildUserExtensionsPath':str(work/'msbuild-user'),'ImportUserLocationsByWildcardBeforeMicrosoftCommonProps':'false','ImportUserLocationsByWildcardAfterMicrosoftCommonProps':'false','ImportUserLocationsByWildcardBeforeMicrosoftCommonTargets':'false','ImportUserLocationsByWildcardAfterMicrosoftCommonTargets':'false','DOTNET_CLI_UI_LANGUAGE':'en-US','LANG':'C.UTF-8','LC_ALL':'C.UTF-8'}
    check(not any(k.startswith('STANDIN_') for k in env),'natural official StandIn scheduler')
    affinity=sorted(os.sched_getaffinity(0));global_deadline=time.monotonic()+7*60;records={};legacy_enabled=False;legacy_identity=None;resources();pins=sdk_check()
    check(absent(LEGACY) and target_checkout(True)[1]==target_seal and tl_checkout()[1]==tl_seal and barrier_check(tl)==barriers,'fresh exact official wrapper inputs')
    observer=load_live_observer(tl_seal,target_seal)
    legacy_enabled=True
    trace=rawdir/'clips'/'hosttrace.log'
    rec,log,err=run('clips',['/bin/bash',target/'Checks~/clips.sh',tl,manifest['selector'],'-v'],target,deadline=6*60,trace=trace,active_required=True,passive=observer.sample)
    records['clips']=rec;check(raw(err)==b'','unexpected wrapper stderr')
    verdict=judge(raw(log).decode(),rec['exit'])
    tr=trace_judge(raw(trace).decode(),tmp,dot,sdk)
    check(absent(P(tr['wrapperScratch'])),'official wrapper removed only its own copied project')
    dep,assets=observer.result(tr,log)
    save_dependency_observation(dep,assets)
    check(dep['status'] in ('EXACT_WRAPPER_CACHE18_SELECTED16','WRAPPER_DEPENDENCY_HOLD'),'exact observer verdict scope')
    qualified=dep['status']=='EXACT_WRAPPER_CACHE18_SELECTED16'
    pack=dep['cache'];legacy=raw(LEGACY)
    check(legacy_identity is not None and legacy_log_bytes(None)>=0 and len(legacy)<=LOG_MAX,'actual bounded owned publish log')
    check(re.findall(rb'(?m)^\s*(\d+) Warning\(s\)\s*$',legacy)==[b'0'] and re.findall(rb'(?m)^\s*(\d+) Error\(s\)\s*$',legacy)==[b'0'] and b'Build succeeded.' in legacy,'actual final quiet Runner publish build without diagnostics')
    check(helper_check()==helper_seal and target_checkout(True)[1]==target_seal and tl_checkout()[1]==tl_seal and barrier_check(tl)==barriers and sdk_seal()==pins ,'terminal exact immutable sources/SDK')
    verify_dependency_observation(dep,assets,observer,tr,log)
    check(digest(log)==rec['stdoutSHA256'] and digest(err)==rec['stderrSHA256'] and digest(trace)==rec['hosttraceSHA256'] and judge(raw(log).decode(),rec['exit'])==verdict,'terminal raw exact result reparse')
    exclusive(out/'focused.log',raw(log));exclusive(out/'hosttrace.log',raw(trace));exclusive(out/'legacy-publish.log',legacy)
    final=resources()
    check(digest(out/'owner.json')==owner_hash and legacy_log_bytes(None)>=0 and raw(LEGACY)==legacy,'terminal owned receipt and publish log')
    status='ONE_R3_HIGHWORD_REWIND_CASE_GREEN' if qualified else 'ONE_R3_HIGHWORD_REWIND_DEPENDENCY_HOLD'
    write(out/'terminal.json',{'status':status,'qualification':qualified,'previousHoldUnaffected':True,'dependencyStatus':dep['status'],'dependencyObservationSHA256':digest(out/'wrapper-dependency-observation.json'),'dependencyDifference':dep['difference'],'scope':manifest['scope'],'head':head,'parent':BASE,'runId':runid,'ownerSHA256':owner_hash,'targetTree':manifest['target']['testTree'],'tl':manifest['tl']['commit'],'sdk':pins,'packages':pack,'targetSourceSHA256':jhash(target_seal),'tlSourceSHA256':jhash(tl_seal),
        'legacyPublishLog':sha(legacy),'records':records,'trace':tr,'verdict':verdict,'finalResource':final,
        'artifactFiles':{p.name:digest(p) for p in out.iterdir() if p.name!='owner.json'},'artifactLogs':{p.name:digest(p) for p in out.glob('*.log')},'timing':False,'native':False,'fullSuite':False,'release':False,'wholePackage':False})
    print(status+' ordinary scoped StandIn dependency-observed case only; previous HOLD unaffected; no whole-package/native/timing/overflow qualification',flush=True)
    return 0 if qualified else 2
if __name__=='__main__':
    stage_owned=False
    try:code=main()
    except BaseException as e:
        if stage_owned and absent(out/'HOLD.json') and absent(out/'terminal.json'):
            try:write(out/'HOLD.json',{'status':'HOLD','noRetry':True,'reason':str(e)[:400]})
            except BaseException:pass
        print('TARGET26_HOLD '+str(e)[:400],flush=True)
        sys.exit(1)
    sys.exit(code)
