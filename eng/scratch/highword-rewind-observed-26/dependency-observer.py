# Private reusable observer fragment; no execution entry point.
import base64,hashlib,json,os,pathlib,re,stat
P=pathlib.Path
ROLES=('Unity','Driver','Runner','Tl.Gen.Unity')
SOURCE='https://api.nuget.org/v3/index.json'
MARK=b'published\n'
EXTRA={'system.collections.immutable/5.0.0','system.runtime.compilerservices.unsafe/4.5.3'}
def obcheck(ok,msg):
    if not ok:raise RuntimeError(msg)
def obsha(b):return hashlib.sha256(b).hexdigest()
def objhash(v):return obsha(json.dumps(v,sort_keys=True,separators=(',',':')).encode())
def obrel(n):
    p=P(n);obcheck(not p.is_absolute() and p.as_posix()==n and all(x not in ('','.','..') for x in p.parts),'safe relative observer path');return p
def obkey(k):
    obcheck(re.fullmatch(r'[a-z0-9][a-z0-9._-]*/[a-z0-9][a-z0-9._+-]*',k) is not None,'canonical public package identity');return k
def ob512(s):
    obcheck(isinstance(s,str) and len(base64.b64decode(s,validate=True))==64,'valid SHA512');return s
def ident(st):
    return (st.st_dev,st.st_ino,st.st_uid,st.st_mode,st.st_nlink,st.st_size,st.st_mtime_ns,st.st_ctime_ns)
def inode(st):return (st.st_dev,st.st_ino,st.st_uid)
class BoundTree:
    def __init__(self,root,dev):
        self.root=P(root);self.dev=dev;self.fds={}
    def __enter__(self):
        obcheck(self.root.resolve()==self.root and not self.root.is_symlink(),'actual canonical observed tree')
        fd=os.open(self.root,os.O_RDONLY|os.O_DIRECTORY|os.O_NOFOLLOW)
        try:
            a=os.fstat(fd);obcheck(a.st_dev==self.dev and a.st_uid==os.getuid() and inode(a)==inode(self.root.lstat()),'owned observed root')
            self.fds[()]=fd
        except BaseException:
            os.close(fd);raise
        return self
    def __exit__(self,*_):
        for fd in reversed(tuple(self.fds.values())):os.close(fd)
    def parent(self,parts):
        obcheck(inode(os.fstat(self.fds[()]))==inode(self.root.lstat()),'root path/inode')
        path=()
        for part in parts:
            old=self.fds[path];path+=part,
            if path not in self.fds:
                f=os.open(part,os.O_RDONLY|os.O_DIRECTORY|os.O_NOFOLLOW,dir_fd=old)
                try:
                    a=os.fstat(f);obcheck(a.st_dev==self.dev and a.st_uid==os.getuid(),'owned observed directory')
                    self.fds[path]=f
                except BaseException:
                    os.close(f);raise
            f=self.fds[path];obcheck(inode(os.fstat(f))==inode(os.stat(part,dir_fd=old,follow_symlinks=False)),'same bound directory')
        return self.fds[path]
    def read(self,n,max_bytes,stream=False):
        p=obrel(n);pa=self.parent(p.parts[:-1]);pre=os.stat(p.name,dir_fd=pa,follow_symlinks=False)
        obcheck(stat.S_ISREG(pre.st_mode) and pre.st_dev==self.dev and pre.st_uid==os.getuid() and pre.st_nlink==1 and pre.st_size<=max_bytes,'bounded owned regular file before open')
        f=os.open(p.name,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK,dir_fd=pa)
        try:
            st=os.fstat(f)
            obcheck(ident(st)==ident(pre),'same pre-admitted regular file after open')
            count=0;data=[];h=hashlib.sha256();h2=hashlib.sha512()
            while True:
                q=os.read(f,1024**2)
                if not q:break
                count+=len(q);obcheck(count<=max_bytes,'bounded read')
                if stream:h.update(q);h2.update(q)
                else:data.append(q)
            obcheck(count==st.st_size and ident(st)==ident(os.fstat(f))==ident(os.stat(p.name,dir_fd=pa,follow_symlinks=False)),'same actual file before/after read')
            return ({'archiveSHA256':h.hexdigest(),'archiveSHA512':base64.b64encode(h2.digest()).decode()} if stream else b''.join(data)),ident(st)
        finally:os.close(f)
def proc_owner(pid,start):
    s=(P('/proc')/str(pid)/'stat').read_text();a=s[s.rfind(')')+2:].split()
    obcheck(a[0] not in ('Z','X') and int(a[1])==os.getpid() and int(a[2])==int(a[3])==pid and int(a[19])==start and pid!=os.getpid(),'actual live direct held leader')
    return P(os.readlink(P('/proc')/str(pid)/'cwd'))
def marker_prefix(log,dev):
    st=log.lstat();obcheck(log.resolve()==log and stat.S_ISREG(st.st_mode) and st.st_dev==dev and st.st_uid==os.getuid() and st.st_nlink==1,'actual owned stdout file')
    f=os.open(log,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK)
    try:
        a=os.fstat(f);obcheck(inode(st)==inode(a),'same stdout fd')
        b=os.read(f,len(MARK));z=os.fstat(f)
        obcheck(inode(a)==inode(z)==inode(log.lstat()) and z.st_size>=a.st_size,'append-only observed stdout path')
        return b==MARK,inode(a)
    finally:os.close(f)
def parse_asset(raw,expected,role,copyroot,work,sdk,feed):
    a=json.loads(raw);r=a['project']['restore'];p=copyroot/obrel(expected['project']);fw=expected['tfm']
    obcheck(r['projectName']==expected['projectName'] and r['projectPath']==r['projectUniqueName']==str(p) and P(r['outputPath'])==p.parent/'obj','actual copied project path identity')
    obcheck(r['projectStyle']=='PackageReference' and P(r['packagesPath'])==feed and {P(n) for n in a['packageFolders']}=={feed} and set(r['sources'])=={SOURCE} and not r.get('fallbackFolders'),'one exact public fresh package source/cache')
    configs=[P(n) for n in r['configFilePaths']]
    obcheck(configs==[work/'NuGet.Config',work/'cli-home/.nuget/NuGet/NuGet.Config'],'exact fresh public NuGet config paths')
    frameworks=a['project']['frameworks'];obcheck(set(frameworks)==set(r['frameworks'])==set(a['targets'])=={fw} and r['originalTargetFrameworks']==[fw],'actual selected framework')
    refs=r['frameworks'][fw]['projectReferences']
    want={str(copyroot/'eng/unity/standin/src/Unity/Unity.csproj')} if role=='Runner' else set()
    obcheck(set(refs)==want and all(n==v['projectPath'] for n,v in refs.items()),'exact authorized project edge')
    obcheck(P(frameworks[fw]['runtimeIdentifierGraphPath'])==sdk/obrel(expected['runtimeGraph']),'actual pinned SDK framework graph')
    frameworks[fw]['runtimeIdentifierGraphPath']=expected['runtimeGraph']
    core={n:objhash(a[n]) for n in ('targets','libraries','projectFileDependencyGroups')}
    selected={};libs=a['libraries'];target=a['targets'][fw]
    obcheck(set(libs)==set(target),'actual full target and library census')
    projects=[]
    for n,v in libs.items():
        obcheck(v['type']==target[n]['type'],'matching target/library type')
        if v['type']=='package':
            k=obkey(n.lower());obcheck(k==v['path'] and k not in selected,'exact package library cache path')
            selected[k]=ob512(v['sha512'])
        else:
            obcheck(role=='Runner' and n=='UnityStandIn/1.0.0' and v['type']=='project' and v['path']==v['msbuildProject']=='../Unity/Unity.csproj','one actual Unity project edge')
            projects.append(n)
    obcheck(projects==(['UnityStandIn/1.0.0'] if role=='Runner' else []),'actual project library identity')
    actual={'coreSHA256':core,'frameworksSHA256':objhash(frameworks),'logical':selected,'assetFormat':a['version'],'sdkAnalysisLevel':r['SdkAnalysisLevel']}
    return actual,all(actual[k]==expected[k] for k in actual)
def cache_observation(feed,dev):
    actual={}
    with BoundTree(feed,dev) as tree:
        files=sorted(p for p in feed.rglob('*') if p.suffix.lower()=='.nupkg')
        obcheck(len(files)<=128,'bounded actual package census')
        for p in files:
            rel=p.relative_to(feed);obcheck(len(rel.parts)==3,'canonical cache placement')
            n,v,f=rel.parts;k=obkey(n+'/'+v);obcheck(f==n+'.'+v+'.nupkg' and k not in actual,'canonical cache file')
            arc,_=tree.read(str(rel),512*1024**2,stream=True)
            side,_=tree.read(str(rel)+'.sha512',1024)
            md,_=tree.read(str(rel.parent/'.nupkg.metadata'),4096)
            m=json.loads(md);obcheck(m.get('source')==SOURCE and isinstance(m.get('version'),int),'exact public cache metadata source')
            actual[k]={**arc,'contentHash':ob512(m['contentHash']),'sidecarSHA512':ob512(side.decode().strip()),'source':SOURCE,'metadataVersion':m['version'],'metadataSHA256':obsha(md)}
        obcheck({p.parent for p in feed.rglob('.nupkg.metadata')}=={f.parent for f in files} and {p for p in feed.rglob('*.nupkg.sha512')}=={f.parent/(f.name+'.sha512') for f in files},'complete actual cache archive/sidecar/metadata census')
    return actual
def identity_digest(cache):
    return objhash({k:{n:v[n] for n in ('archiveSHA256','archiveSHA512','contentHash')} for k,v in cache.items()})
def compare_observation(expected,cache,assets):
    old=expected['cache'];a=set(cache);e=set(old)
    different={k:{n:{'expected':old[k][n],'actual':cache[k].get(n)} for n in old[k] if cache[k].get(n)!=old[k][n]} for k in sorted(a&e)}
    different={k:v for k,v in different.items() if v}
    selected={}
    conflict=[]
    for r in ROLES:
        for k,v in assets.get(r,{}).get('logical',{}).items():
            if k in selected and selected[k]!=v:conflict.append(k)
            selected[k]=v
    noarchive=sorted(set(selected)-a)
    badlogical=sorted(k for k,v in selected.items() if k in cache and cache[k]['contentHash']!=v)
    badside=sorted(k for k,v in cache.items() if v['archiveSHA512']!=v['sidecarSHA512'])
    goodgraphs=set(assets)==set(ROLES) and all(all(assets[r].get(n)==expected['roles'][r][n] for n in ('coreSHA256','frameworksSHA256','logical','assetFormat','sdkAnalysisLevel')) for r in ROLES)
    selected_digest=identity_digest({k:cache[k] for k in selected}) if not noarchive else None
    good=cache==old and identity_digest(cache)==expected['cache18IdentityDigest'] and len(cache)==18 and goodgraphs and selected==expected['selected'] and len(selected)==16 and a-set(selected)==EXTRA and not conflict and not noarchive and not badlogical and not badside and selected_digest==expected['selected16IdentityDigest']
    return good,{'cacheCount':len(cache),'selectedCount':len(selected),'cache18IdentityDigest':identity_digest(cache),'selected16IdentityDigest':selected_digest,'selectedLogicalSHA256':objhash(selected),'missingCache':sorted(e-a),'additionalCache':sorted(a-e),'changedCacheFields':different,'graphsExact':goodgraphs,'selectedExact':selected==expected['selected'],'cacheOutsideSelected':sorted(a-set(selected)),'selectedWithoutCache':noarchive,'assetMetadataMismatch':badlogical,'sidecarMismatch':badside,'conflictingSelectedLogical':conflict}
class WrapperDependencyObserver:
    def __init__(self,expected,source,work,tmp,sdk,feed):
        self.e=expected;self.source=source;self.work=P(work);self.tmp=P(tmp);self.sdk=P(sdk);self.feed=P(feed);self.dev=self.work.stat().st_dev;self.first=None;self.second=None;self.confirmed=False;self.problem=None
        obcheck(expected['scope']=='exact-AA1-sdk405-wrapper-dependency-observer-only' and expected['tl']=='aa1f748f551f60ab84e795cb447ffc32524ef304' and expected['sdk']=='10.0.405' and expected['runtime']=='10.0.16' and len(expected['cache'])==18 and len(expected['selected'])==16 and set(expected['cache'])-set(expected['selected'])==EXTRA and identity_digest(expected['cache'])==expected['cache18IdentityDigest'] and identity_digest({k:expected['cache'][k] for k in expected['selected']})==expected['selected16IdentityDigest'],'exact observed baseline identities')
        obcheck(len(source)==1387 and objhash(source)==expected['copiedSourceSHA256'],'exact copied public source expected map')
    def sample(self,pid,start,log):
        if self.confirmed or self.problem is not None:return
        try:
            # No source opens are made before the actual complete publication marker.
            ready,logid=marker_prefix(P(log),self.dev)
            if not ready:return
            root=proc_owner(pid,start)
            obcheck(root.parent.parent==self.tmp and root.name=='tl' and re.fullmatch(r'tmp\.[A-Za-z0-9]{10}',root.parent.name) is not None,'actual live wrapper copy path')
            rootid=inode(root.lstat())
            graph={};data={};fingerprints={}
            with BoundTree(root,self.dev) as tree:
                # Full exact copied tracked bytes; only the original two approved overlays are added.
                for n,wanted in self.source.items():
                    b,_=tree.read(n,16*1024**2);obcheck(obsha(b)==wanted,'actual copied tracked source bytes')
                barrier_names=('Directory.Build.props','Directory.Build.targets','Directory.Packages.props','NuGet.Config','global.json','MSBuild.rsp','MSBuild.dll.rsp','Directory.Build.rsp')
                for role in ROLES:
                    expected=self.e['roles'][role];pr=obrel(expected['project'])
                    for d in (pr.parent,*pr.parent.parents):
                        for n in barrier_names:
                            q=d/n
                            if q.as_posix() not in self.source:
                                x=root/q;obcheck(not x.exists() and not x.is_symlink(),'no unreviewed nearer build/config override')
                    assets=(pr.parent/'obj/project.assets.json').as_posix()
                    b,f=tree.read(assets,2*1024**2);g,_=parse_asset(b,expected,role,root,self.work,self.sdk,self.feed)
                    graph[role]=g;data[role]=b;fingerprints[role]=f
                for d in (root.parent,self.tmp):
                    for n in barrier_names:
                        p=d/n;obcheck(not p.exists() and not p.is_symlink(),'no unreviewed wrapper ancestor override')
            ready2,logid2=marker_prefix(P(log),self.dev)
            obcheck(ready2 and logid2==logid and proc_owner(pid,start)==root and inode(root.lstat())==rootid,'same active owned wrapper and publication marker after read')
            snap={'root':str(root),'rootIdentity':rootid,'logIdentity':logid,'pid':pid,'start':start,'assetFingerprints':fingerprints,'graphs':graph,'assets':data,'sourceSHA256':objhash(self.source)}
            if self.first is None:self.first=snap
            else:
                self.second=snap
                if snap==self.first:self.confirmed=True
                else:self.problem='PASSIVE_GRAPH_CHANGED_BETWEEN_CAPTURES'
        except (OSError,RuntimeError,ValueError,KeyError,TypeError) as e:
            # Passive observation can never stop, delay, retry or signal the original child.
            # Incomplete, wrong-path, or changed evidence cannot authorize success.
            self.problem='PASSIVE_GRAPH_CAPTURE_UNPROVEN: '+(str(e) if isinstance(e,RuntimeError) else type(e).__name__)
    def result(self,trace,log):
        # Call only after existing held child drain, actual historical judge, and trace judge.
        # This does not re-open deleted wrapper files or claim final equality after cleanup.
        assets=self.first['assets'] if self.first else {};graphs=self.first['graphs'] if self.first else {}
        problem=self.problem
        if self.confirmed:
            try:
                root=P(self.first['root']);obcheck(P(trace['wrapperScratch'])/'tl'==root and not root.exists() and not root.is_symlink(),'trace binds cleaned actual wrapper copy')
                log=P(log);ready,logid=marker_prefix(log,self.dev)
                obcheck(ready and logid==self.first['logIdentity'],'terminal marker bound to captured actual stdout')
                with BoundTree(log.parent,self.dev) as tree:
                    b,_=tree.read(log.name,32*1024**2);obcheck(b.startswith(MARK) and b.splitlines().count(b'published')==1,'exact unique terminal publication marker')
                for role in ROLES:
                    g,_=parse_asset(assets[role],self.e['roles'][role],role,root,self.work,self.sdk,self.feed)
                    obcheck(g==graphs[role],'captured raw graph readback')
            except (OSError,RuntimeError,ValueError,KeyError,TypeError):
                problem='PASSIVE_GRAPH_TERMINAL_UNPROVEN'
        else:problem=problem or 'TWO_POST_PUBLISH_CAPTURES_MISSING'
        try:
            cache=cache_observation(self.feed,self.dev);good,delta=compare_observation(self.e,cache,graphs)
        except (OSError,RuntimeError,ValueError,KeyError,TypeError):
            cache={};good=False;delta={'error':'CACHE_OBSERVATION_UNPROVEN'}
        status='EXACT_WRAPPER_CACHE18_SELECTED16' if problem is None and self.confirmed and good else 'WRAPPER_DEPENDENCY_HOLD'
        second_data=(self.second or {}).get('assets',{}) if self.problem=='PASSIVE_GRAPH_CHANGED_BETWEEN_CAPTURES' else {}
        receipt={'status':status,'problem':problem,'cache':cache,'difference':delta,'graphs':graphs,'assetSHA256':{r:obsha(b) for r,b in assets.items()},'changedSecondAssetSHA256':{r:obsha(b) for r,b in second_data.items()},'changedSecondGraphs':(self.second or {}).get('graphs',{}) if second_data else {},'capture':{k:v for k,v in (self.first or {}).items() if k not in ('assets','graphs')},'twoPostPublishLiveCaptures':self.confirmed,'markerOffset':0,'markerSHA256':obsha(MARK),'noOriginalFileReopenAfterCleanup':True,'notQualificationAlone':True}
        return receipt,{**assets,**{r+'.second':b for r,b in second_data.items()}}
