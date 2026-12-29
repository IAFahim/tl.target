using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Tl.Gen.Tlb;
using Tl.Unity;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Tl.Targeting.Clips.Tests
{
    public sealed class MoveToTests
    {
        const float Tick = 1f / 60f;

        TlLibrary library;
        World world;
        EntityManager manager;
        FixedStepSimulationSystemGroup step;

        static unsafe byte[] Raw<T>(T value) where T : unmanaged
        {
            var bytes = new byte[sizeof(T)];
            fixed (byte* at = bytes) *(T*)at = value;
            return bytes;
        }

        static TypedTrack Track<T>(uint start, uint end, T clip) where T : unmanaged
            => new TypedTrack { Type = typeof(TlNoSettings<T>), Clips = { new TypedClip { Type = typeof(T), Start = start, End = end, Data = Raw(clip) } } };

        static MoveToClip Go(Route route, Take take = Take.Follow, bool finish = false, Route other = default, float stopAt = 0f)
            => new MoveToClip { To = new Choice { Route = route, Else = other, Take = take }, Speed = 60f, StopAt = stopAt, FinishAtLastPlace = finish };

        void Play(params TypedTimeline[] timelines)
        {
            var manifest = LibraryBake.Manifest(timelines.Select(x => x.Name).ToList(), new List<string>(), 60);
            var kinds = LibraryBake.Kinds(new[] { typeof(MoveToKind).Assembly });
            var parts = new List<LibraryPart>();
            foreach (var timeline in timelines)
            {
                var tlb = LibraryBake.BakeTyped(timeline, manifest);
                parts.Add(new LibraryPart { Name = timeline.Name, Tlb = tlb, Kinds = LibraryBake.KindPayload(timeline.Name, tlb, kinds) });
            }
            library = TlLibrary.FromBytes(LibraryAssembler.Assemble(parts, 60, LibrarySettings.Default));
            world = new World("MoveTo");
            manager = world.EntityManager;
            library.Publish(manager);
            DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(world, DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default).Where(IsNeeded).ToArray());
            step = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            step.RateManager = null;
        }

        static bool IsNeeded(Type system)
        {
            var name = system.IsGenericType ? system.GenericTypeArguments[0].Assembly.GetName().Name : system.Assembly.GetName().Name;
            return name == "Tl.Unity" || name.StartsWith("Tl.Target") || system.Name.Contains("FixedStep") || system == typeof(BeginSimulationEntityCommandBufferSystem);
        }

        static TypedTimeline Timeline(string name, uint duration, bool loops, params TypedTrack[] tracks)
        {
            var timeline = new TypedTimeline { Name = name, Duration = duration, Loops = loops };
            timeline.Tracks.AddRange(tracks);
            return timeline;
        }

        [TearDown]
        public void Drop()
        {
            world?.Dispose();
            library?.Dispose();
            world = null;
            library = null;
        }

        Entity Thing(float x, float y = 0f)
        {
            var made = manager.CreateEntity(typeof(Targets), typeof(LocalTransform));
            manager.SetComponentData(made, LocalTransform.FromPosition(new float3(x, y, 0f)));
            return made;
        }

        Entity Mover(ushort timeline, Entity target, float x = 0f)
        {
            var made = Thing(x);
            manager.AddComponent<Tl.Unity.Playback>(made);
            manager.AddComponent<TimelineRequest>(made);
            manager.AddComponent<TimelinePlaying>(made);
            manager.SetComponentEnabled<TimelinePlaying>(made, false);
            manager.SetComponentData(made, new Targets { Target = target });
            Ask(made, TimelineRequest.Start(0, timeline, 0));
            return made;
        }

        void Ask(Entity mover, TimelineRequest request) => manager.GetBuffer<TimelineRequest>(mover).Add(request);

        void Run(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                world.SetTime(new TimeData(world.Time.ElapsedTime + Tick, Tick));
                step.Update();
            }
            manager.CompleteAllTrackedJobs();
        }

        float3 Where(Entity thing) => manager.GetComponentData<LocalTransform>(thing).Position;

        void Near(float x, float y, Entity thing)
        {
            Assert.AreEqual(x, Where(thing).x, 1e-3f, "x");
            Assert.AreEqual(y, Where(thing).y, 1e-3f, "y");
        }

        [Test]
        public void MovesToWhoeverIsTheTargetAndStopsInFront()
        {
            Play(Timeline("chase", 60, false, Track(0, 60, Go(default, stopAt: 2f))));
            var wolf = Thing(10f);
            var arrow = Mover(1, wolf);

            Run(5);
            Near(5f, 0f, arrow);
            Run(20);
            Near(8f, 0f, arrow);
        }

        [Test]
        public void TwoClipsOnOneObjectEachKeepTheirOwnAnswer()
        {
            Play(Timeline("both", 20, false, Track(0, 20, Go(TargetRole.Target)), Track(5, 20, Go(TargetRole.Owner))));
            var right = Thing(100f);
            var up = Thing(0f, 100f);
            var arrow = Mover(1, right);
            manager.SetComponentData(arrow, new Targets { Target = right, Owner = up });

            Run(5);
            Near(5f, 0f, arrow);
            Run(1);
            Assert.Greater(Where(arrow).y, 0.9f);
            var runs = manager.GetBuffer<MoveToRun>(arrow);
            Assert.AreEqual(2, runs.Length);
            Assert.AreEqual(100f, runs[0].LastPlace.x);
            Assert.AreEqual(100f, runs[1].LastPlace.y);
        }

        [Test]
        public void FollowTurnsToANewTargetAndLockDoesNot()
        {
            Play(Timeline("follow", 60, false, Track(0, 60, Go(TargetRole.Target))), Timeline("lock", 60, false, Track(0, 60, Go(TargetRole.Target, Take.Lock))));
            var wolf = Thing(100f);
            var bear = Thing(-100f);
            var follower = Mover(1, wolf);
            var locked = Mover(2, wolf);
            Run(5);
            manager.SetComponentData(follower, new Targets { Target = bear });
            manager.SetComponentData(locked, new Targets { Target = bear });

            Run(5);

            Near(0f, 0f, follower);
            Near(10f, 0f, locked);
            manager.DestroyEntity(wolf);
            Run(5);
            Near(10f, 0f, locked);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LockUsesTheAimPolicyOfTheRouteItActuallySelected(bool initiallyHidden)
        {
            Play(Timeline("a-follow", 60, false, Track(0, 60, Go(TargetRole.Owner))),
                Timeline("b-owner-lock", 60, false, Track(0, 60, Go(TargetRole.Owner, Take.Lock))),
                Timeline("c-fallback-lock", 60, false, Track(0, 60, Go(TargetRole.Target, Take.Lock, other: TargetRole.Owner))),
                Timeline("d-aim-lock", 60, false, Track(0, 60, Go(TargetRole.Target, Take.Lock))),
                Timeline("e-fallback-aim", 60, false, Track(0, 60, Go(TargetRole.Owner, Take.Lock, other: TargetRole.Target))));
            var owner = Thing(100f);
            var follows = Mover(1, Entity.Null);
            var locked = Mover(2, Entity.Null);
            var fallback = Mover(3, Entity.Null);
            var aimed = Mover(4, owner);
            var fallbackAimed = Mover(5, owner);
            foreach (var actor in new[] { follows, locked, fallback })
                manager.SetComponentData(actor, new Targets { Owner = owner });
            if (initiallyHidden) manager.AddComponent<Untargetable>(owner);
            Run(3);
            foreach (var actor in new[] { follows, locked, fallback }) Near(3f, 0f, actor);
            var initialAim = initiallyHidden ? 0f : 3f;
            Near(initialAim, 0f, aimed);
            Near(initialAim, 0f, fallbackAimed);
            var rival = Thing(-100f);
            manager.SetComponentData(fallback, new Targets { Owner = owner, Target = rival });
            if (!initiallyHidden)
                manager.SetComponentData(fallbackAimed, new Targets { Owner = rival, Target = owner });
            if (!initiallyHidden) manager.AddComponent<Untargetable>(owner);
            Run(3);
            foreach (var actor in new[] { follows, locked, fallback }) Near(6f, 0f, actor);
            Near(initialAim, 0f, aimed);
            Near(initialAim, 0f, fallbackAimed);
            manager.SetComponentEnabled<Untargetable>(owner, false);
            Run(3);
            foreach (var actor in new[] { follows, locked, fallback }) Near(9f, 0f, actor);
            Near(initialAim + 3f, 0f, aimed);
            Near(initialAim + 3f, 0f, fallbackAimed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChangingTakeMidRunDoesNotOverwriteTheLockedRoutePolicy(bool lockedWasAimed)
        {
            Play(Timeline("move", 60, false, Track(0, 60, Go(TargetRole.Owner))));
            var owner = Thing(100f);
            var rival = Thing(-100f);
            var mover = Thing(0f);
            var lockedRoute = lockedWasAimed ? TargetRole.Target : TargetRole.Owner;
            var followRoute = lockedWasAimed ? TargetRole.Owner : TargetRole.Target;
            manager.SetComponentData(mover, lockedWasAimed
                ? new Targets { Target = owner, Owner = rival }
                : new Targets { Owner = owner, Target = rival });
            manager.AddComponent<MoveToNow>(mover);
            manager.AddComponent<Untargetable>(owner);
            manager.SetComponentEnabled<Untargetable>(owner, false);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            void Order(TargetRole route, Take take, ushort within)
            {
                var orders = default(MoveToOrders);
                orders.Add(new MoveToOrder { Route = route, Take = take, Speed = 60f, Within = within });
                manager.SetComponentData(mover, new MoveToNow { Orders = orders });
                world.SetTime(new TimeData(world.Time.ElapsedTime + Tick, Tick));
                world.GetOrCreateSystem<MoveToSystem>().Update(world.Unmanaged);
                manager.CompleteAllTrackedJobs();
                buffer.Record(manager);
            }

            Order(lockedRoute, Take.Lock, 0);
            Near(1f, 0f, mover);
            Order(followRoute, Take.Follow, 1);
            Near(0f, 0f, mover);
            var afterFollow = buffer.Now;

            for (var replay = 0; replay < 2; replay++)
            {
                manager.SetComponentEnabled<Untargetable>(owner, true);
                Order(lockedRoute, Take.Lock, 2);
                Near(lockedWasAimed ? 0f : 1f, 0f, mover);
                Assert.AreEqual(owner, manager.GetBuffer<MoveToRun>(mover)[0].Held);
                manager.SetComponentEnabled<Untargetable>(owner, false);
                Order(lockedRoute, Take.Lock, 3);
                Near(lockedWasAimed ? 1f : 2f, 0f, mover);
                if (replay == 0)
                {
                    buffer.Rewind(manager, afterFollow);
                    Near(0f, 0f, mover);
                }
            }
        }

        [Test]
        public void LockWaitsWhileItsTargetHidesAndPicksAgainOnTheNextLap()
        {
            Play(Timeline("lock", 10, true, Track(0, 10, Go(TargetRole.Target, Take.Lock))));
            var wolf = Thing(100f);
            var bear = Thing(-100f);
            var locked = Mover(1, wolf);
            Run(3);
            manager.AddComponent<Untargetable>(wolf);
            manager.SetComponentData(locked, new Targets { Target = bear });

            Run(3);
            Near(3f, 0f, locked);
            manager.SetComponentEnabled<Untargetable>(wolf, false);
            Run(4);
            Near(7f, 0f, locked);
            Run(10);
            Near(-3f, 0f, locked);
        }

        [Test]
        public void NobodyMeansStandStillOrFinishAtTheLastPlace()
        {
            Play(Timeline("a-stop", 60, false, Track(0, 60, Go(TargetRole.Target))), Timeline("b-finish", 60, false, Track(0, 60, Go(TargetRole.Target, finish: true))));
            var wolf = Thing(20f);
            var stops = Mover(1, wolf);
            var finishes = Mover(2, wolf);
            Run(5);
            manager.DestroyEntity(wolf);

            Run(30);

            Near(5f, 0f, stops);
            Near(20f, 0f, finishes);
        }

        [Test]
        public void ElseIsUsedWhenTheTargetIsGone()
        {
            Play(Timeline("else", 60, false, Track(0, 60, Go(TargetRole.Target, other: TargetRole.Owner))));
            var wolf = Thing(100f);
            var home = Thing(0f, 100f);
            var dog = Mover(1, wolf);
            manager.SetComponentData(dog, new Targets { Target = wolf, Owner = home });
            manager.DestroyEntity(wolf);

            Run(5);

            Near(0f, 5f, dog);
        }

        [Test]
        public void LegMovesInTheSpaceOfItsTurnedAndScaledParent()
        {
            Play(Timeline("kick", 60, false, Track(0, 60, Go(Route.To(TargetRole.Whole).Then(TargetRole.Target)))));
            var player = Thing(10f);
            manager.SetComponentData(player, new LocalTransform { Position = new float3(10f, 0f, 0f), Rotation = new quaternion(0f, 0f, math.sin(math.PI / 4f), math.cos(math.PI / 4f)), Scale = 2f });
            var boss = Thing(10f, 100f);
            manager.SetComponentData(player, new Targets { Target = boss });
            var leg = Mover(1, Entity.Null);
            manager.AddComponentData(leg, new PartOf { Whole = player });
            manager.AddComponentData(leg, new Parent { Value = player });

            Run(4);

            Near(2f, 0f, leg);
        }

        [Test]
        public void NothingChasesItselfOrWhatItHolds()
        {
            Play(Timeline("a-self", 60, false, Track(0, 60, Go(TargetRole.Me))), Timeline("b-held", 60, false, Track(0, 60, Go(TargetRole.Target))));
            var self = Mover(1, Entity.Null);
            var sword = Thing(3f);
            var holder = Mover(2, sword);
            manager.AddComponentData(sword, new Parent { Value = holder });

            Run(10);

            Near(0f, 0f, self);
            Near(0f, 0f, holder);
        }

        [Test]
        public void SpeedPauseAndBackwardFollowTheTimeline()
        {
            Play(Timeline("chase", 200, false, Track(0, 200, Go(TargetRole.Target, Take.Lock))));
            var wolf = Thing(1000f);
            var bear = Thing(-1000f);
            var arrow = Mover(1, wolf);
            Run(4);
            manager.SetComponentData(arrow, new Targets { Target = bear });
            Ask(arrow, TimelineRequest.Pause(0, 1));
            Run(5);
            Near(4f, 0f, arrow);
            Ask(arrow, TimelineRequest.Resume(0, 1));
            Run(1);
            var resumed = Where(arrow).x;
            Assert.GreaterOrEqual(resumed, 4f);
            manager.GetBuffer<TimelineRequest>(arrow).SetSpeed(1, 32);
            Run(10);
            Assert.AreEqual(resumed + 20f, Where(arrow).x, 1.001f);
            manager.GetBuffer<TimelineRequest>(arrow).Reverse(1, true);
            var turned = Where(arrow).x;
            Run(5);
            Assert.AreEqual(turned, Where(arrow).x, 2.001f);
        }

        [Test]
        public void RewindBringsBackTheTargetTheLockAndThePlace()
        {
            Play(Timeline("lock", 200, false, Track(0, 200, Go(TargetRole.Target, Take.Lock))));
            var wolf = Thing(1000f);
            var bear = Thing(-1000f);
            var locked = Mover(1, wolf);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(10);
            var tick = buffer.Now;
            var place = Where(locked).x;
            Run(5);
            manager.SetComponentData(locked, new Targets { Target = bear });
            Ask(locked, TimelineRequest.Start(0, 1, 0));
            Run(30);

            Assert.IsTrue(buffer.GoTo(manager, tick));
            buffer.Resume(manager);
            Assert.AreEqual(place, Where(locked).x);
            Assert.AreEqual(wolf, manager.GetComponentData<Targets>(locked).Target);
            Run(5);

            Near(place + 5f, 0f, locked);
        }

        [Test]
        public void RewindRestoresTheLockedFallbackRouteEvenWhenBothRolesChange()
        {
            Play(Timeline("lock", 200, false, Track(0, 200, Go(TargetRole.Target, Take.Lock, other: TargetRole.Owner))));
            var owner = Thing(100f);
            var rival = Thing(-100f);
            var locked = Mover(1, Entity.Null);
            manager.SetComponentData(locked, new Targets { Owner = owner });
            manager.AddComponent<Untargetable>(owner);
            manager.SetComponentEnabled<Untargetable>(owner, false);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(3);
            var tick = buffer.Now;
            Near(3f, 0f, locked);
            for (var replay = 0; replay < 2; replay++)
            {
                manager.SetComponentData(locked, new Targets { Target = rival, Owner = rival });
                manager.SetComponentEnabled<Untargetable>(owner, true);
                Run(3);
                Near(6f, 0f, locked);
                if (replay == 0) buffer.Rewind(manager, tick);
            }
        }

        [Test]
        public void RewindTakesTheBootOffAndPutsItOnAgain()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(5);
            var bare = buffer.Now;
            Parts.Attach(manager, boot, player, 0);
            Run(5);
            var worn = buffer.Now;

            Assert.IsTrue(buffer.GoTo(manager, bare));
            Worn(boot, player, false);
            Assert.IsTrue(buffer.GoTo(manager, worn));
            Worn(boot, player, true);
            buffer.Rewind(manager, bare);
            Worn(boot, player, false);
            Run(5);
            Worn(boot, player, false);
        }

        [Test]
        public void RewindBringsBackAKilledPlayerWithTheBootOn()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(5);
            Parts.Attach(manager, boot, player, 0);
            Run(5);
            var worn = buffer.Now;
            manager.TlDestroy(player);
            Run(5);
            Assert.IsTrue(manager.HasComponent<Disabled>(boot));

            buffer.Rewind(manager, worn);

            Assert.IsFalse(manager.HasComponent<Disabled>(player));
            Assert.IsFalse(manager.HasComponent<Disabled>(boot));
            Worn(boot, player, true);
        }

        [Test]
        public void RewindPutsBackOnABootThatWasDroppedBeforeItsPlayerDied()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(5);
            Parts.Attach(manager, boot, player, 0);
            Run(5);
            var worn = buffer.Now;
            Parts.Detach(manager, boot);
            manager.TlDestroy(player);
            Run(5);
            Assert.IsFalse(manager.HasComponent<Disabled>(boot));
            Worn(boot, player, false);

            buffer.Rewind(manager, worn);

            Assert.IsFalse(manager.HasComponent<Disabled>(player));
            Assert.IsFalse(manager.HasComponent<Disabled>(boot));
            Worn(boot, player, true);
        }

        [Test]
        public void KilledPlayerDropsTheBootThatStaysAndRewindPutsItBackOn()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            var hat = Thing(0f);
            manager.AddComponent<DropOnDeath>(boot);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(5);
            Parts.Attach(manager, hat, player, 1);
            Parts.Attach(manager, boot, player, 0);
            Run(5);
            var worn = buffer.Now;
            manager.AddComponent<TlDestroyed>(player);
            Run(5);

            Assert.IsTrue(manager.HasComponent<Disabled>(player));
            Assert.IsTrue(manager.HasComponent<Disabled>(hat));
            Assert.IsFalse(manager.HasComponent<Disabled>(boot));
            Worn(boot, player, false);

            buffer.Rewind(manager, worn);

            Assert.IsFalse(manager.HasComponent<Disabled>(player));
            Assert.IsFalse(manager.HasComponent<Disabled>(hat));
            Worn(boot, player, true);
        }

        [Test]
        public void WithoutRewindTheKilledPlayerIsGoneAndTheBootStays()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            manager.AddComponent<DropOnDeath>(boot);
            Parts.Attach(manager, boot, player, 0);
            manager.AddComponent<TlDestroyed>(player);

            Run(1);

            Assert.IsFalse(manager.Exists(player));
            Assert.IsTrue(manager.Exists(boot));
            Assert.AreEqual(0f, Where(boot).x, 0.001f);
        }

        void Worn(Entity boot, Entity player, bool isWorn)
        {
            Assert.AreEqual(isWorn ? player : Entity.Null, manager.HasComponent<PartOf>(boot) ? manager.GetComponentData<PartOf>(boot).Whole : Entity.Null);
            var isHeld = false;
            if (manager.HasBuffer<AddedPart>(player))
                foreach (var one in manager.GetBuffer<AddedPart>(player, true)) isHeld |= one.Is == boot;
            Assert.AreEqual(isWorn, isHeld);
            var goesWith = false;
            if (manager.HasBuffer<LinkedEntityGroup>(player))
                foreach (var one in manager.GetBuffer<LinkedEntityGroup>(player, true)) goesWith |= one.Value == boot;
            Assert.AreEqual(isWorn, goesWith);
        }

        [Test]
        public void FollowNoticesARewindAndADifferentChoiceAfterIt()
        {
            Play(Timeline("follow", 200, false, Track(0, 200, Go(TargetRole.Target))));
            Entity wolf = Thing(1000f), bear = Thing(-1000f), above = Thing(0f, 1000f);
            var mover = Mover(1, wolf);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(10);
            var tick = buffer.Now;
            var place = Where(mover);
            manager.SetComponentData(mover, new Targets { Target = bear });
            Run(5);
            Assert.Less(Where(mover).x, place.x);

            buffer.Rewind(manager, tick);
            Assert.AreEqual(place.x, Where(mover).x);
            manager.SetComponentData(mover, new Targets { Target = above });
            Run(5);

            Assert.Greater(Where(mover).y, place.y + 1f);
            buffer.Rewind(manager, tick);
            Run(5);
            Near(place.x + 5f, 0f, mover);
        }

        [Test]
        public void SetTargetChangesTheRoleOnceAndAllReadTheSamePicture()
        {
            var swap = new SetTargetClip { To = new Choice { Route = Route.To(TargetRole.Target).Then(TargetRole.Target) }, Role = StoredRole.Target };
            var clear = new SetTargetClip { To = new Choice { Route = TargetRole.None }, Role = StoredRole.Custom };
            var help = new SetTargetClip { To = new Choice { Route = TargetRole.Me }, On = TargetRole.Owner, Role = StoredRole.Custom };
            Play(Timeline("a-swap", 20, false, Track(2, 10, swap)), Timeline("b-clear", 20, false, Track(0, 10, clear)), Timeline("c-help", 20, false, Track(0, 10, help)));
            Entity a = Mover(1, Entity.Null), b = Mover(1, Entity.Null), c = Mover(1, Entity.Null);
            manager.SetComponentData(a, new Targets { Target = b });
            manager.SetComponentData(b, new Targets { Target = c });
            manager.SetComponentData(c, new Targets { Target = a });
            var lost = Mover(1, a);
            var clears = Mover(2, Entity.Null);
            manager.SetComponentData(clears, new Targets { Custom = a, Target = b });
            var pet = Mover(3, Entity.Null);
            manager.SetComponentData(pet, new Targets { Owner = lost });

            Run(2);
            Assert.AreEqual(b, manager.GetComponentData<Targets>(a).Target);
            Run(3);

            Assert.AreEqual(c, manager.GetComponentData<Targets>(a).Target);
            Assert.AreEqual(a, manager.GetComponentData<Targets>(b).Target);
            Assert.AreEqual(b, manager.GetComponentData<Targets>(c).Target);
            Assert.AreEqual(b, manager.GetComponentData<Targets>(lost).Target);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<Targets>(clears).Custom);
            Assert.AreEqual(b, manager.GetComponentData<Targets>(clears).Target);
            Assert.AreEqual(pet, manager.GetComponentData<Targets>(lost).Custom);
        }

        static readonly global::Unity.Entities.Hash128 Whole = new global::Unity.Entities.Hash128(1u, 2u, 3u, 4u);

        Entity Player(Entity target, params Route[] picks)
        {
            var player = Mover(1, target);
            manager.AddBuffer<TlPickedActor>(player);
            manager.AddBuffer<TlTimelineSet>(player).Add(new TlTimelineSet { Id = 1 });
            for (var i = 0; i < picks.Length; i++)
            {
                manager.GetBuffer<TlPickedActor>(player).Add(new TlPickedActor { Who = picks[i].Steps, Original = Whole, Slot = 0, Set = i + 1 });
                manager.GetBuffer<TlTimelineSet>(player).Add(new TlTimelineSet { Id = (ushort)(i + 2) });
            }
            return player;
        }

        void PlayTwoTracks(uint duration = 60)
            => Play(Timeline("a-self", duration, false, Track(0, duration, Go(TargetRole.Target))), Timeline("b-target", duration, false, Track(0, duration, Go(TargetRole.Owner))));

        [Test]
        public void OneTimelineMovesSelfAndItsTargetEachWithItsOwnTrack()
        {
            PlayTwoTracks();
            var cave = Thing(-1000f);
            var wolf = Thing(100f);
            manager.SetComponentData(wolf, new Targets { Owner = cave });
            var hunter = Player(wolf, TargetRole.Target);

            Run(10);

            Near(10f, 0f, hunter);
            Near(90f, 0f, wolf);
        }

        [Test]
        public void ATrackStaysWithWhoeverItPickedUntilTheTimelineStartsAgain()
        {
            PlayTwoTracks();
            var cave = Thing(-1000f);
            Entity wolf = Thing(100f), bear = Thing(200f);
            manager.SetComponentData(wolf, new Targets { Owner = cave });
            manager.SetComponentData(bear, new Targets { Owner = cave });
            var hunter = Player(wolf, TargetRole.Target);
            Run(10);
            manager.SetComponentData(hunter, new Targets { Target = bear });
            Run(10);
            Near(80f, 0f, wolf);
            Near(200f, 0f, bear);

            Ask(hunter, new TimelineRequest { Slot = -1, Asset = Whole, Op = RequestOp.Start });
            Run(10);
            Near(80f, 0f, wolf);
            Near(190f, 0f, bear);
            Ask(hunter, TimelineRequest.Pause(-1, 1));
            Run(5);
            Near(190f, 0f, bear);
            Ask(hunter, TimelineRequest.Resume(-1, 1));
            Run(5);
            Near(185f, 0f, bear);
            Ask(hunter, TimelineRequest.Stop(-1, 1));
            Run(5);

            Near(185f, 0f, bear);
        }

        [Test]
        public void TwoPlayersOnOneTargetStopOnlyTheirOwnTrack()
        {
            PlayTwoTracks(600);
            var cave = Thing(-10000f);
            var wolf = Thing(1000f);
            manager.SetComponentData(wolf, new Targets { Owner = cave });
            Entity first = Player(wolf, TargetRole.Target), second = Player(wolf, TargetRole.Target);
            Run(10);
            Near(980f, 0f, wolf);

            Ask(first, TimelineRequest.StopAll(-1));
            Run(10);
            Near(970f, 0f, wolf);
            manager.DestroyEntity(second);
            Run(10);

            Near(970f, 0f, wolf);
            Assert.IsFalse(manager.HasBuffer<TlPickedRun>(second));
        }

        [Test]
        public void ATrackThatFindsNobodyPlaysOnNobody()
        {
            PlayTwoTracks();
            var hunter = Player(Entity.Null, TargetRole.Target);

            Run(10);

            Near(0f, 0f, hunter);
            Assert.AreEqual(0, manager.GetBuffer<TlPickedRun>(hunter).Length);
        }

        [Test]
        public void LockSurvivesAPause()
        {
            Play(Timeline("lock", 200, false, Track(0, 200, Go(TargetRole.Target, Take.Lock))));
            var wolf = Thing(1000f);
            var bear = Thing(-1000f);
            var mover = Mover(1, wolf);
            Run(5);
            Ask(mover, TimelineRequest.Pause(0, 1));
            Run(5);
            Near(5f, 0f, mover);
            manager.SetComponentData(mover, new Targets { Target = bear });
            Ask(mover, TimelineRequest.Resume(0, 1));
            Run(5);

            Near(10f, 0f, mover);
        }
    }
}
