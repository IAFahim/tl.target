        const int CostActors = 64;
        const int CostPasses = 512;
        const int CostRows = 7;

        static void CostCycles(GameObject[] objects, int passes)
        {
            for (int pass = 0; pass < passes; pass++)
                for (int actor = 0; actor < objects.Length; actor++)
                {
                    objects[actor].SetActive(false);
                    objects[actor].SetActive(true);
                }
        }

        static void CostAssembly(System.Reflection.Assembly assembly)
        {
            var loaded = assembly.GetLoadedAssemblyPath();
            if (string.IsNullOrEmpty(loaded))
                throw new System.InvalidOperationException("Unity did not report the actual loaded assembly path.");
            var location = System.IO.Path.GetFullPath(loaded);
            Assert.IsTrue(System.IO.File.Exists(location));
            using var hash = System.Security.Cryptography.SHA256.Create();
            using var input = System.IO.File.OpenRead(location);
            var digest = System.BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            TestContext.WriteLine($"TARGET24_COST_ASSEMBLY|{assembly.GetName().Name}|{digest}|{location}");
        }

        static void CostRow(GameObject[] actors, string cohort, int index, System.Diagnostics.Process process)
        {
            int thread = System.Environment.CurrentManagedThreadId;
            int gen0 = System.GC.CollectionCount(0);
            int gen1 = System.GC.CollectionCount(1);
            int gen2 = System.GC.CollectionCount(2);
            process.Refresh();
            long cpuBefore = process.TotalProcessorTime.Ticks;
            long wallBefore = System.Diagnostics.Stopwatch.GetTimestamp();
            long bytesBefore = System.GC.GetAllocatedBytesForCurrentThread();
            CostCycles(actors, CostPasses);
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
            long wall = System.Diagnostics.Stopwatch.GetTimestamp() - wallBefore;
            process.Refresh();
            long cpu = process.TotalProcessorTime.Ticks - cpuBefore;
            int delta0 = System.GC.CollectionCount(0) - gen0;
            int delta1 = System.GC.CollectionCount(1) - gen1;
            int delta2 = System.GC.CollectionCount(2) - gen2;
            TestContext.WriteLine($"TARGET24_COST_ROW|{cohort}|{index}|{CostActors * CostPasses}|{wall}|{cpu}|{bytes}|{delta0}|{delta1}|{delta2}");
            Assert.AreEqual(thread, System.Environment.CurrentManagedThreadId);
            Assert.Greater(wall, 0L);
            Assert.Greater(cpu, 0L);
            Assert.AreEqual(0L, bytes);
            Assert.AreEqual(0, delta0);
            Assert.AreEqual(0, delta1);
            Assert.AreEqual(0, delta2);
        }

        static ulong CostMix(ulong hash, uint value) => unchecked((hash ^ value) * 1099511628211UL);

        static ulong CostVerify(TlTargets asker, TlTargets[] named, TlTargets[] unnamed, TargetName[] names)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < named.Length; i++)
            {
                Assert.IsTrue(named[i].gameObject.activeInHierarchy);
                Assert.AreSame(names[i], named[i].Name);
                Assert.IsTrue(asker.TryGet(Route.To(names[i].Step), out var found));
                Assert.AreSame(named[i].gameObject, found);
                Assert.IsTrue(unnamed[i].gameObject.activeInHierarchy);
                Assert.IsNull(unnamed[i].Name);
                hash = CostMix(hash, (uint)i);
                hash = CostMix(hash, names[i].Step);
                hash = CostMix(hash, 1);
                hash = CostMix(hash, 0);
            }
            return hash;
        }

        [Test]
        public void OrdinaryGlobalNameActivationCost()
        {
            var names = new TargetName[CostActors];
            var named = new TlTargets[CostActors];
            var unnamed = new TlTargets[CostActors];
            var namedObjects = new GameObject[CostActors];
            var unnamedObjects = new GameObject[CostActors];
            try
            {
                var asker = Make("CostObserver").AddComponent<TlTargets>();
                for (int i = 0; i < CostActors; i++)
                {
                    names[i] = TargetName.Make((ushort)(32100 + i), true);
                    names[i].name = "OrdinaryName" + i;
                    named[i] = MakeGlobal("OrdinaryNamedOwner", names[i]);
                    unnamed[i] = Make("OrdinaryUnnamedOwner").AddComponent<TlTargets>();
                    namedObjects[i] = named[i].gameObject;
                    unnamedObjects[i] = unnamed[i].gameObject;
                }
                CostAssembly(typeof(TlTargets).Assembly);
                CostAssembly(typeof(TlSpawnTests).Assembly);
                TestContext.WriteLine($"TARGET24_COST_RUNTIME|{System.Environment.Version}|{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}|{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}|{System.Diagnostics.Stopwatch.Frequency}");
                var before = CostVerify(asker, named, unnamed, names);
                CostCycles(namedObjects, 64);
                CostCycles(unnamedObjects, 64);
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                process.Refresh();
                _ = process.TotalProcessorTime;
                _ = System.GC.GetAllocatedBytesForCurrentThread();
                _ = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < CostRows; i++)
                {
                    if ((i & 1) == 0)
                    {
                        CostRow(unnamedObjects, "unnamed", i, process);
                        CostRow(namedObjects, "named", i, process);
                    }
                    else
                    {
                        CostRow(namedObjects, "named", i, process);
                        CostRow(unnamedObjects, "unnamed", i, process);
                    }
                }
                var after = CostVerify(asker, named, unnamed, names);
                Assert.AreEqual(before, after);
                TestContext.WriteLine($"TARGET24_COST_DIGEST|{before:X16}|{after:X16}");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                DestroyEverything();
                foreach (var name in names)
                    if (name != null) Object.DestroyImmediate(name);
            }
        }

