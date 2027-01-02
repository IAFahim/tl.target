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

        Entity Mover(ushort timeline, Entity target, float x = 0f, ushort at = 0)
        {
            var made = Thing(x);
            manager.AddComponent<Tl.Unity.Playback>(made);
            manager.AddComponent<TimelineRequest>(made);
            manager.AddComponent<TimelinePlaying>(made);
            manager.SetComponentEnabled<TimelinePlaying>(made, false);
            manager.SetComponentData(made, new Targets { Target = target });
            Ask(made, TimelineRequest.Start(0, timeline, at));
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

        [TestCase(3f, 4f, .6f, .8f, false)]
        [TestCase(3f, 4f, .6f, .8f, true)]
        [TestCase(3e20f, 4e20f, .6f, .8f, false)]
        [TestCase(3e20f, 4e20f, .6f, .8f, true)]
        [TestCase(-3e20f, 4e20f, -.6f, .8f, false)]
        [TestCase(-3e20f, 4e20f, -.6f, .8f, true)]
        public void MoveToTakesARepresentableStepTowardFiniteDistantTarget(float x, float y, float dx, float dy, bool locked)
        {
            Play(Timeline("chase", 12, false, Track(0, 12, Go(TargetRole.Target, locked ? Take.Lock : Take.Follow))));
            var target = Thing(x, y);
            var arrow = Mover(1, target);

            Run(1);
            Near(dx, dy, arrow);
            Run(1);
            Near(dx * 2f, dy * 2f, arrow);
            Assert.AreEqual(0f, Where(arrow).z);
            Assert.AreEqual(x, Where(target).x);
            Assert.AreEqual(y, Where(target).y);
        }

        [TestCase(3e-25f, 4e-25f, 0f, 3e-25f, 4e-25f, 1e-30f)]
        [TestCase(3e-25f, 4e-25f, 1e-25f, 2.4e-25f, 3.2e-25f, 1e-30f)]
        [TestCase(3e-22f, 4e-22f, 1e-22f, 2.4e-22f, 3.2e-22f, 1e-28f)]
        public void MoveToKeepsARepresentableTinyDistanceAndStop(float tx, float ty, float stopAt, float x, float y, float tolerance)
        {
            Play(Timeline("chase", 12, false, Track(0, 12, Go(TargetRole.Target, stopAt: stopAt))));
            var arrow = Mover(1, Thing(tx, ty));

            for (var i = 0; i < 2; i++)
            {
                Run(1);
                Assert.AreEqual(x, Where(arrow).x, tolerance, "x");
                Assert.AreEqual(y, Where(arrow).y, tolerance, "y");
                Assert.AreEqual(0f, Where(arrow).z);
            }
        }

        [TestCase(3f, 4f, 4f, .6f, .8f)]
        [TestCase(3f, 4f, 6f, 0f, 0f)]
        [TestCase(3e20f, 4e20f, 6e20f, 0f, 0f)]
        [TestCase(3e20f, 4e20f, 1e20f, .6f, .8f)]
        public void MoveToRetainsStopAtForFiniteDistances(float x, float y, float stopAt, float dx, float dy)
        {
            Play(Timeline("chase", 12, false, Track(0, 12, Go(TargetRole.Target, stopAt: stopAt))));
            var target = Thing(x, y);
            var arrow = Mover(1, target);
            Run(1);
            Near(dx, dy, arrow);
            Assert.AreEqual(x, Where(target).x);
            Assert.AreEqual(y, Where(target).y);
        }

        [TestCase(6e-29f, 6e-31f, 8e-31f, 1e-35f)]
        [TestCase(6e-25f, 6e-27f, 8e-27f, 1e-31f)]
        public void MoveToDoesNotLoseARepresentableStepInTheNormalizationRatio(float speed, float x, float y, float tolerance)
        {
            var clip = Go(TargetRole.Target);
            clip.Speed = speed;
            Play(Timeline("chase", 12, false, Track(0, 12, clip)));
            var arrow = Mover(1, Thing(3e18f, 4e18f));
            Run(1);
            Assert.AreEqual(x, Where(arrow).x, tolerance, "x");
            Assert.AreEqual(y, Where(arrow).y, tolerance, "y");
            Assert.AreEqual(0f, Where(arrow).z);
        }

        [Test]
        public void MoveToKeepsARepresentableStepWhenTheFiniteEndpointsSubtractToInfinity()
        {
            var clip = Go(TargetRole.Target);
            clip.Speed = float.MaxValue;
            Play(Timeline("chase", 12, false, Track(0, 12, clip)));
            const float start = 2e38f;
            var arrow = Mover(1, Thing(-start), start);
            Run(1);
            Assert.AreEqual(start - float.MaxValue * Tick, Where(arrow).x);
            Assert.AreEqual(0f, Where(arrow).y);
            Assert.AreEqual(0f, Where(arrow).z);
        }

        [Test]
        public void MoveToKeepsOrdinaryFloatStepBits()
        {
            const float stopAt = .37f;
            Play(Timeline("chase", 12, false, Track(0, 12, Go(TargetRole.Target, stopAt: stopAt))));
            var random = new System.Random(7193);
            var arrows = new Entity[129];
            var results = new float3[arrows.Length];
            for (var i = 0; i < arrows.Length; i++)
            {
                var scale = i % 3 == 0 ? .01f : i % 3 == 1 ? 1f : 1000f;
                var direction = i == 0 ? float3.zero : new float3(
                    random.Next(-100, 101) * scale, random.Next(-100, 101) * scale, random.Next(-100, 101) * scale);
                var target = Thing(direction.x, direction.y);
                manager.SetComponentData(target, LocalTransform.FromPosition(direction));
                arrows[i] = Mover(1, target);
                var distance = math.length(direction);
                var length = math.min(60f * Tick, distance - stopAt);
                if (!(length > 0f)) continue;
                var delta = math.mul(math.inverse(quaternion.identity), direction * (length / distance)) / 1f;
                if (!delta.Equals(float3.zero)) results[i] = float3.zero + delta;
            }

            Run(1);
            for (var i = 0; i < arrows.Length; i++)
            {
                var place = Where(arrows[i]);
                Assert.AreEqual(BitConverter.SingleToInt32Bits(results[i].x), BitConverter.SingleToInt32Bits(place.x), "x");
                Assert.AreEqual(BitConverter.SingleToInt32Bits(results[i].y), BitConverter.SingleToInt32Bits(place.y), "y");
                Assert.AreEqual(BitConverter.SingleToInt32Bits(results[i].z), BitConverter.SingleToInt32Bits(place.z), "z");
            }
        }

        [Test]
        public void MoveToRejectsAnUnsafeWideParentPlaceWithoutStoppingTheFreeMover()
        {
            var clip = Go(TargetRole.Target);
            clip.Speed = 2e38f;
            Play(Timeline("chase", 12, false, Track(0, 12, clip)));
            var target = Thing(3e38f);
            var parent = Thing(0f);
            var turn = new quaternion(0f, 0f, 1f, 0f);
            manager.SetComponentData(parent, new LocalTransform { Position = float3.zero, Rotation = turn, Scale = 1f });
            var free = Mover(1, target);
            var child = Mover(1, target);
            manager.AddComponentData(child, new Parent { Value = parent });

            world.SetTime(new TimeData(world.Time.ElapsedTime + 1f, 1f));
            step.Update();
            manager.CompleteAllTrackedJobs();

            Assert.AreEqual(1, manager.GetBuffer<MoveToRun>(free).Length);
            Assert.AreEqual(1, manager.GetBuffer<MoveToRun>(child).Length);
            Assert.AreEqual(3e38f, Where(target).x);
            Assert.AreEqual(float3.zero, Where(parent));
            Assert.AreEqual(float3.zero, Where(child));
            Assert.AreEqual(new float3(2e38f, 0f, 0f), Where(free));

            world.SetTime(new TimeData(world.Time.ElapsedTime + 1f, 1f));
            step.Update();
            manager.CompleteAllTrackedJobs();
            Assert.AreEqual(float3.zero, Where(child));
            Assert.AreEqual(new float3(3e38f, 0f, 0f), Where(free));
        }

        [Test]
        public void MoveToKeepsTheWideStepInARepresentableParentSpace()
        {
            Play(Timeline("chase", 12, false, Track(0, 12, Go(TargetRole.Target))));
            var target = Thing(3e20f, 4e20f);
            var parent = Thing(0f);
            var turn = new quaternion(0f, 0f, math.sin(math.PI / 4f), math.cos(math.PI / 4f));
            manager.SetComponentData(parent, new LocalTransform { Position = float3.zero, Rotation = turn, Scale = 2f });
            var child = Mover(1, target);
            manager.AddComponentData(child, new Parent { Value = parent });

            Run(1);
            Near(.4f, -.3f, child);
            Run(1);
            Near(.8f, -.6f, child);
            Assert.AreEqual(0f, Where(child).z);
            Assert.AreEqual(new float3(3e20f, 4e20f, 0f), Where(target));
        }

        [Test]
        public void MoveToRejectsAnEndpointSumThatRoundsToInfinity()
        {
            var clip = Go(TargetRole.Target);
            clip.Speed = float.MaxValue;
            Play(Timeline("chase", 12, false, Track(0, 12, clip)));
            var start = BitConverter.Int32BitsToSingle(0x73c00000);
            var target = Thing(float.MaxValue);
            var actor = Mover(1, target, start);

            world.SetTime(new TimeData(world.Time.ElapsedTime + 1f, 1f));
            step.Update();
            manager.CompleteAllTrackedJobs();

            Assert.AreEqual(1, manager.GetBuffer<MoveToRun>(actor).Length);
            Assert.AreEqual(new float3(start, 0f, 0f), Where(actor));
            Assert.AreEqual(float.MaxValue, Where(target).x);
        }

        [Test]
        public void MoveToRejectsTheUnrepresentableOverlapAndReplaysTheAcceptedMove()
        {
            var first = Go(TargetRole.Target);
            first.Speed = float.MaxValue;
            var second = Go(TargetRole.Owner);
            second.Speed = float.MaxValue;
            Play(Timeline("both", 12, false, Track(2, 12, first), Track(2, 12, second)));
            const float start = 3.37e38f;
            var target = Thing(float.MaxValue);
            var actor = Mover(1, target, start);
            manager.SetComponentData(actor, new Targets { Target = target, Owner = target });
            var rewind = TlRewindBuffer.Create(manager, 100).KeepTargets();

            Run(2);
            Assert.AreEqual(new float3(start, 0f, 0f), Where(actor));
            var before = rewind.Now;

            Run(1);
            Assert.AreEqual(2, manager.GetBuffer<MoveToRun>(actor).Length);
            Assert.AreEqual(new float3(float.MaxValue, 0f, 0f), Where(actor));

            rewind.Rewind(manager, before);
            Assert.AreEqual(new float3(start, 0f, 0f), Where(actor));
            Run(1);
            Assert.AreEqual(2, manager.GetBuffer<MoveToRun>(actor).Length);
            Assert.AreEqual(new float3(float.MaxValue, 0f, 0f), Where(actor));
            Assert.AreEqual(float.MaxValue, Where(target).x);
        }

        [Test]
        public void TwoClipsOnOneObjectEachKeepTheirOwnAnswer()
        {
            Play(Timeline("both", 20, false, Track(0, 20, Go(TargetRole.Target, finish: true)), Track(5, 20, Go(TargetRole.Owner, finish: true))));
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

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void LockKeepsTheChosenOwnerRouteWhenHiddenOwnerMoves(bool fallback, bool finish)
        {
            Play(Timeline("a-lock", 60, false, Track(0, 60, Go(fallback ? TargetRole.Target : TargetRole.Owner,
                    Take.Lock, finish: finish, other: fallback ? TargetRole.Owner : default))),
                Timeline("b-follow", 60, false, Track(0, 60, Go(TargetRole.Owner, finish: finish))),
                Timeline("c-aimed", 60, false, Track(0, 60, Go(TargetRole.Target, Take.Lock, finish: finish))));
            var owner = Thing(100f);
            var rival = Thing(500f);
            var locked = Mover(1, Entity.Null);
            var follows = Mover(2, Entity.Null);
            var aimed = Mover(3, owner);
            manager.SetComponentData(locked, new Targets { Owner = owner });
            manager.SetComponentData(follows, new Targets { Owner = owner });
            manager.AddComponent<Untargetable>(owner);
            manager.SetComponentEnabled<Untargetable>(owner, false);
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(3);
            Near(3f, 0f, locked);
            Near(3f, 0f, follows);
            Near(3f, 0f, aimed);
            var before = buffer.Now;
            Assert.AreEqual(owner, manager.GetBuffer<MoveToRun>(locked, true)[0].Held);

            for (var replay = 0; replay < 2; replay++)
            {
                manager.SetComponentData(owner, LocalTransform.FromPosition(new float3(-100f, 0f, 0f)));
                manager.SetComponentEnabled<Untargetable>(owner, true);
                manager.SetComponentData(locked, new Targets { Owner = rival, Target = rival });
                Run(1);
                Near(2f, 0f, follows);
                Near(finish ? 4f : 3f, 0f, aimed);
                Near(2f, 0f, locked);
                var run = manager.GetBuffer<MoveToRun>(locked, true)[0];
                Assert.AreEqual(owner, run.Held);
                if (finish) Assert.AreEqual(-100f, run.LastPlace.x);
                if (replay == 0)
                {
                    buffer.Rewind(manager, before);
                    Near(3f, 0f, locked);
                    Near(3f, 0f, follows);
                    Near(3f, 0f, aimed);
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LockCanInitiallySelectAnUntargetableOwnerRoute(bool fallback)
        {
            Play(Timeline("a-lock", 60, false, Track(0, 60, Go(fallback ? TargetRole.Target : TargetRole.Owner,
                    Take.Lock, other: fallback ? TargetRole.Owner : default))),
                Timeline("b-follow", 60, false, Track(0, 60, Go(TargetRole.Owner))),
                Timeline("c-aimed", 60, false, Track(0, 60, Go(TargetRole.Target, Take.Lock))));
            var owner = Thing(100f);
            manager.AddComponent<Untargetable>(owner);
            var locked = Mover(1, Entity.Null);
            var follows = Mover(2, Entity.Null);
            var aimed = Mover(3, owner);
            manager.SetComponentData(locked, new Targets { Owner = owner });
            manager.SetComponentData(follows, new Targets { Owner = owner });
            Run(3);
            Near(3f, 0f, follows);
            Near(0f, 0f, aimed);
            Near(3f, 0f, locked);
            Assert.AreEqual(owner, manager.GetBuffer<MoveToRun>(locked, true)[0].Held);
        }

        [Test]
        public void SeparateLockFollowLockClipsNeverInheritTheRivalLastPlace()
        {
            var track = Track(0, 1, Go(TargetRole.Target, Take.Lock, finish: true));
            track.Clips.Add(Track(1, 2, Go(TargetRole.Owner, finish: true)).Clips[0]);
            track.Clips.Add(Track(2, 5, Go(TargetRole.Target, Take.Lock, finish: true)).Clips[0]);
            Play(Timeline("three-clips", 6, false, track));
            var target = Thing(100f);
            var rival = Thing(-100f);
            var mover = Mover(1, target);
            manager.SetComponentData(mover, new Targets { Target = target, Owner = rival });
            Run(1);
            Near(1f, 0f, mover);
            Run(1);
            Near(0f, 0f, mover);
            manager.AddComponent<Untargetable>(target);
            Run(1);
            Near(0f, 0f, mover);
            manager.SetComponentEnabled<Untargetable>(target, false);
            Run(1);
            Near(1f, 0f, mover);
            manager.SetComponentEnabled<Untargetable>(target, true);
            Run(1);
            Near(2f, 0f, mover);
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
            var seen = new List<float3> { Where(arrow) };
            for (var i = 0; i < 10; i++)
            {
                Run(1);
                seen.Add(Where(arrow));
            }
            Assert.AreEqual(resumed + 20f, seen[10].x, 1.001f);
            manager.GetBuffer<TimelineRequest>(arrow).Reverse(1, true);
            for (var i = 9; i >= 0; i--)
            {
                Run(1);
                Assert.AreEqual(seen[i], Where(arrow), "step " + i);
            }
        }

        static string Exact(float3 place) => $"({place.x:R}, {place.y:R}, {place.z:R})";

        string Look(List<Entity> all)
        {
            var said = "";
            for (var i = 0; i < all.Count; i++)
            {
                var place = manager.GetComponentData<LocalTransform>(all[i]).Position;
                var roles = manager.GetComponentData<Targets>(all[i]);
                said += $"{i} at {Exact(place)} targets {roles.Target} {roles.Custom} version {manager.GetComponentData<TargetVersion>(all[i]).Value}\n";
                foreach (var run in manager.GetBuffer<MoveToRun>(all[i], true))
                    said += $"  {run.Clip}/{run.Copy} {run.Within} {run.Holding} {run.Held} {run.KnowsPlace} {run.Ended} {Exact(run.LastPlace)} {run.Memory.Sum} {run.Memory.Count}\n";
            }
            return said;
        }

        [Test]
        public void MoversThatChaseEachOtherGoBackExactly([Range(1, 60)] int seed)
        {
            var random = new System.Random(seed);
            var roles = new[] { TargetRole.Target, TargetRole.Custom };
            Route Some() => random.Next(3) == 0 ? Route.To(TargetRole.Target).Then(roles[random.Next(2)]) : Route.To(roles[random.Next(2)]);
            TypedTimeline Story(string name)
            {
                var tracks = new List<TypedTrack>();
                for (var i = random.Next(1, 5); i > 0; i--)
                {
                    var start = (uint)random.Next(0, 20);
                    tracks.Add(Track(start, start + (uint)random.Next(1, 12), Go(Some(), (Take)random.Next(2), random.Next(2) == 0, random.Next(2) == 0 ? default : Some(), random.Next(3))));
                }
                for (var i = random.Next(3); i > 0; i--)
                {
                    var start = (uint)random.Next(0, 25);
                    tracks.Add(Track(start, start + 3, new SetTargetClip { To = new Choice { Route = random.Next(4) == 0 ? Route.To(TargetRole.None) : Some() }, Role = random.Next(2) == 0 ? StoredRole.Target : StoredRole.Custom, On = random.Next(2) == 0 ? default : Some() }));
                }
                var loops = random.Next(2) == 0;
                return Timeline(name, loops ? (uint)random.Next(31, 40) : 200, loops, tracks.ToArray());
            }
            Play(Story("a"), Story("b"), Story("c"));
            var all = new List<Entity>();
            for (var i = 0; i < 6; i++) all.Add(Mover((ushort)random.Next(1, 4), Entity.Null, (float)random.NextDouble() * 100f - 50f));
            foreach (var one in all) manager.SetComponentData(one, new Targets { Target = all[random.Next(6)], Custom = all[random.Next(6)] });
            var seen = new List<string>();
            for (var i = 0; i < 90; i++)
            {
                Run(1);
                seen.Add(Look(all));
            }
            using var way = manager.CreateEntityQuery(typeof(TimelineStep));
            foreach (var turn in new[] { 40, 0 })
            {
                way.SetSingleton(new TimelineStep { Forward = false });
                for (var i = 88; i >= turn; i--)
                {
                    Run(1);
                    Assert.AreEqual(seen[i], Look(all), "back to " + i);
                }
                way.SetSingleton(new TimelineStep { Forward = true });
                for (var i = turn + 1; i < 90; i++)
                {
                    Run(1);
                    Assert.AreEqual(seen[i], Look(all), "forward to " + i);
                }
            }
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
        public void RewindRestoresTheOriginalFixedNameAfterExplicitDetach()
        {
            const ushort grip = Route.FirstName;
            Play(Timeline("follow-fixed-name", 200, false, Track(0, 200, Go(Route.To(TargetRole.Target).Then(grip)))));
            var player = Thing(0f);
            var hand = Thing(0f);
            var original = Thing(1000f);
            var fallback = Thing(-1000f);
            var watcher = Mover(1, hand);
            manager.AddComponentData(hand, new PartOf { Whole = player });
            manager.AddComponentData(original, new PartOf { Whole = hand });
            manager.AddComponentData(fallback, new PartOf { Whole = player });
            manager.AddBuffer<FixedPart>(hand).Add(new FixedPart { Is = original, Name = grip });
            manager.AddBuffer<FixedPart>(player).Add(new FixedPart { Is = fallback, Name = grip });
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();

            Run(5);
            var before = buffer.Now;
            var place = Where(watcher).x;
            Near(5f, 0f, watcher);
            Fixed(false);

            Parts.Detach(manager, original);
            Fixed(true);
            Run(5);
            Near(place - 5f, 0f, watcher);
            var after = buffer.Now;
            Assert.IsTrue(buffer.GoTo(manager, before));
            Fixed(false);
            Near(place, 0f, watcher);
            Assert.IsTrue(buffer.GoTo(manager, after));
            Fixed(true);
            Near(place - 5f, 0f, watcher);

            buffer.Rewind(manager, before);
            Fixed(false);
            Run(5);
            Near(place + 5f, 0f, watcher);
            Fixed(false);

            void Fixed(bool detached)
            {
                var slots = manager.GetBuffer<FixedPart>(hand, true);
                Assert.AreEqual(1, slots.Length);
                Assert.AreEqual(original, slots[0].Is);
                Assert.AreEqual(grip, slots[0].Name);
                Assert.AreEqual(detached, slots[0].Detached);
            }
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

        [Test]
        public void APlayerThatWasNeverThereTakesTheBootThatStaysAlong()
        {
            Play(Timeline("idle", 20, false, Track(0, 20, Go(TargetRole.Target))));
            var player = Thing(10f);
            var boot = Thing(0f);
            manager.AddComponent<DropOnDeath>(boot);
            Parts.Attach(manager, boot, player, 0);
            Run(1);
            manager.CreateEntityQuery(typeof(TimelineStep)).SetSingleton(new TimelineStep { Forward = false });
            manager.AddComponent<TlDestroyed>(player);

            Run(1);

            Assert.IsFalse(manager.Exists(player));
            Assert.IsFalse(manager.Exists(boot));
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
        public void SetTargetReturningFromInsideAClipUndoesBothVisits([Range(1, 7)] int at)
        {
            var setter = new SetTargetClip { To = new Choice { Route = TargetRole.Source }, Role = StoredRole.Custom };
            Play(Timeline("middle", 10, true, Track(1, 8, setter)));
            var before = Thing(1f);
            var first = Thing(2f);
            var next = Thing(3f);
            var actor = Mover(1, Entity.Null, at: (ushort)at);
            manager.SetComponentData(actor, new Targets { Source = first, Custom = before });
            void Check(int count, Entity expected)
            {
                var runs = manager.GetBuffer<SetTargetRun>(actor, true).Length;
                var changes = manager.GetBuffer<SetTargetChange>(actor, true).Length;
                Assert.AreEqual(expected, manager.GetComponentData<Targets>(actor).Custom, $"entry={at} runs={runs} changes={changes}");
                Assert.AreEqual(count, runs);
                Assert.AreEqual(count, changes);
            }

            Run(1);
            Check(1, first);
            manager.SetComponentData(actor, new Targets { Source = next, Custom = first });
            Run(10);
            Check(2, next);
            Ask(actor, TimelineRequest.Reverse(0, 1, true));
            Run(at);
            Check(1, first);
            Run(10);
            Check(0, before);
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

        static SetTargetClip RatedSetter(Route on = default)
            => new SetTargetClip { To = new Choice { Route = TargetRole.Source }, On = on, Role = StoredRole.Custom };

        unsafe void RatedSlot(Entity actor, int tick, bool backward, int visits = -1)
        {
            var slot = stackalloc global::Tl.Playback[1];
            Assert.AreEqual(1, TimelineTicks.Read(manager, actor, slot, 1));
            Assert.AreEqual(1, (int)slot[0].Timeline);
            Assert.AreEqual(tick, (int)slot[0].Tick);
            Assert.AreEqual(backward, (slot[0].Flags & global::Tl.PlaybackFlags.Reverse) != 0);
            if (visits < 0) return;
            var crossed = manager.GetBuffer<PlaybackCrossing>(actor, true);
            Assert.AreEqual(visits * 2, crossed.Length);
            Assert.AreEqual(crossed.Length, (int)manager.GetComponentData<TimelinePlaying>(actor).Copies);
            var starts = 0;
            for (var i = 0; i < crossed.Length; i++)
            {
                var crossing = crossed[i].Value;
                Assert.AreEqual(1, (int)crossing.Timeline);
                Assert.AreEqual(0, (int)crossing.Slot);
                Assert.AreEqual(i, (int)crossing.Substep);
                Assert.AreEqual(backward, (crossing.Flags & global::Tl.PlaybackFlags.Reverse) != 0);
                if (crossing.Tick == 1) starts++;
            }
            Assert.AreEqual(visits, starts);
            TestContext.WriteLine($"SET_TARGET_CROSS visits={visits} crossings={crossed.Length} starts={starts} tick={tick} backward={backward}");
        }

        void RatedSpeed(Entity actor, int speed)
            => Ask(actor, TimelineRequest.SetSpeed(0, 1, (ushort)speed));

        void RatedTurnBack(Entity actor)
        {
            RatedSpeed(actor, 16);
            Ask(actor, TimelineRequest.Reverse(0, 1, true));
        }

        void RatedHistory(Entity actor, int count, Entity expected)
        {
            var runs = manager.GetBuffer<SetTargetRun>(actor, true).Length;
            var changes = manager.GetBuffer<SetTargetChange>(actor, true).Length;
            var stored = manager.GetComponentData<Targets>(actor).Custom;
            TestContext.WriteLine($"SET_TARGET_HISTORY expected={count} runs={runs} changes={changes} targetMatches={stored == expected}");
            Assert.AreEqual(count, runs, "SetTarget run history");
            Assert.AreEqual(count, changes, "SetTarget change history");
            Assert.AreEqual(expected, stored, "SetTarget visible target");
        }

        [TestCase(128, 4, false)]
        [TestCase(160, 5, false)]
        [TestCase(160, 5, true)]
        [TestCase(192, 6, false)]
        public void RatedSingleSetTargetKeepsEveryVisitAndUndoesInOrder(int rate, int visits, bool split)
        {
            Play(Timeline("rated-loop", 2, true, Track(1, 2, RatedSetter())));
            var before = Thing(1f);
            var to = Thing(2f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = to, Custom = before });
            Run(1);
            RatedSlot(actor, 0, false);
            if (split)
            {
                RatedSpeed(actor, 64);
                Run(1);
                RatedSlot(actor, 0, false, 2);
                RatedHistory(actor, 2, to);
                RatedSpeed(actor, rate - 64);
                Run(1);
                RatedSlot(actor, 0, false, visits - 2);
            }
            else
            {
                RatedSpeed(actor, rate);
                Run(1);
                RatedSlot(actor, 0, false, visits);
            }
            RatedHistory(actor, visits, to);
            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            var changes = manager.GetBuffer<SetTargetChange>(actor, true);
            for (var i = 0; i < visits; i++)
            {
                Assert.AreEqual(actor, runs[i].On);
                Assert.AreEqual(actor, changes[i].By);
                Assert.AreEqual(runs[0].Clip, runs[i].Clip);
                Assert.AreEqual(runs[0].Clip, changes[i].Clip);
                Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                Assert.AreEqual(i == 0 ? before : to, changes[i].Before);
            }
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedHistory(actor, visits, to);
            for (var i = 0; i < visits; i++)
            {
                var remaining = visits - i - 1;
                Run(1);
                RatedSlot(actor, 1, true);
                RatedHistory(actor, remaining, remaining == 0 ? before : to);
                Run(1);
                RatedSlot(actor, 0, true);
                RatedHistory(actor, remaining, remaining == 0 ? before : to);
            }
        }

        [TestCase(128, 4)]
        [TestCase(160, 5)]
        public void RatedSetTargetBackwardConsumesEveryEarlierVisit(int rate, int inverses)
        {
            const int visits = 5;
            Play(Timeline("rated-reverse", 2, true, Track(1, 2, RatedSetter())));
            var before = Thing(1f);
            var to = Thing(2f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = to, Custom = before });
            Run(1);
            for (var i = 0; i < visits; i++)
            {
                Run(1);
                RatedSlot(actor, 1, false);
                RatedHistory(actor, i + 1, to);
                Run(1);
                RatedSlot(actor, 0, false);
                RatedHistory(actor, i + 1, to);
            }
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedHistory(actor, visits, to);
            RatedSpeed(actor, rate);
            Run(1);
            RatedSlot(actor, 0, true, inverses);
            var remaining = visits - inverses;
            RatedHistory(actor, remaining, remaining == 0 ? before : to);
        }

        [Test]
        public void RatedSetTargetTurnForwardAfterPartialReverseKeepsTheHistory()
        {
            Play(Timeline("rated-turns", 2, true, Track(1, 2, RatedSetter())));
            var before = Thing(1f);
            var to = Thing(2f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = to, Custom = before });
            Run(1);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, false, 5);
            RatedHistory(actor, 5, to);
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            Run(1);
            RatedSlot(actor, 1, true);
            RatedHistory(actor, 4, to);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedHistory(actor, 4, to);
            Ask(actor, TimelineRequest.Reverse(0, 1, false));
            Run(1);
            RatedSlot(actor, 0, false);
            RatedHistory(actor, 4, to);
            RatedSpeed(actor, 32);
            Run(1);
            RatedSlot(actor, 0, false, 1);
            RatedHistory(actor, 5, to);
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedHistory(actor, 5, to);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, true, 5);
            RatedHistory(actor, 0, before);
        }

        [Test]
        public void RatedSetTargetSharedReceiverUndoesAllVisitsFromBothActors()
        {
            const int visits = 5;
            Play(Timeline("rated-shared", 2, true, Track(1, 2, RatedSetter(TargetRole.Owner))));
            var before = Thing(1f);
            var toA = Thing(2f);
            var toB = Thing(3f);
            var receiver = Thing(4f);
            manager.SetComponentData(receiver, new Targets { Custom = before });
            var a = Mover(1, Entity.Null);
            var b = Mover(1, Entity.Null);
            manager.SetComponentData(a, new Targets { Owner = receiver, Source = toA });
            manager.SetComponentData(b, new Targets { Owner = receiver, Source = toB });
            Run(1);
            RatedSpeed(a, 160);
            RatedSpeed(b, 160);
            Run(1);
            RatedSlot(a, 0, false, visits);
            RatedSlot(b, 0, false, visits);
            foreach (var actor in new[] { a, b })
            {
                var runs = manager.GetBuffer<SetTargetRun>(actor, true);
                TestContext.WriteLine($"SET_TARGET_SHARED expected={visits} runs={runs.Length} receiverChanges={manager.GetBuffer<SetTargetChange>(receiver, true).Length}");
                Assert.AreEqual(visits, runs.Length, "SetTarget shared receiver run history");
                for (var i = 0; i < runs.Length; i++) Assert.AreEqual(receiver, runs[i].On);
            }
            var changes = manager.GetBuffer<SetTargetChange>(receiver, true);
            Assert.AreEqual(visits * 2, changes.Length);
            var preceding = before;
            int countA = 0, countB = 0;
            for (var i = 0; i < changes.Length; i++)
            {
                var change = changes[i];
                Assert.AreEqual(preceding, change.Before);
                Assert.AreEqual(StoredRole.Custom, change.Role);
                if (change.By == a) { countA++; preceding = toA; }
                else
                {
                    Assert.AreEqual(b, change.By);
                    countB++;
                    preceding = toB;
                }
            }
            Assert.AreEqual(visits, countA);
            Assert.AreEqual(visits, countB);
            Assert.AreEqual(preceding, manager.GetComponentData<Targets>(receiver).Custom);
            RatedTurnBack(a);
            RatedTurnBack(b);
            Run(1);
            RatedSlot(a, 0, true);
            RatedSlot(b, 0, true);
            Assert.AreEqual(visits * 2, manager.GetBuffer<SetTargetChange>(receiver, true).Length);
            RatedSpeed(a, 160);
            RatedSpeed(b, 160);
            Run(1);
            RatedSlot(a, 0, true, visits);
            RatedSlot(b, 0, true, visits);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetRun>(a, true).Length);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetRun>(b, true).Length);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetChange>(receiver, true).Length);
            Assert.AreEqual(before, manager.GetComponentData<Targets>(receiver).Custom);
        }

        [Test]
        public void RatedSetTargetMissingTargetKeepsTheUnappliedHistoryInOrder()
        {
            const int visits = 5;
            Play(Timeline("rated-missing", 2, true, Track(1, 2, RatedSetter())));
            var before = Thing(1f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Custom = before });
            Run(1);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, false, visits);
            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            TestContext.WriteLine($"SET_TARGET_MISSING expected={visits} runs={runs.Length} changes={manager.GetBuffer<SetTargetChange>(actor, true).Length}");
            Assert.AreEqual(visits, runs.Length, "SetTarget missing target run history");
            for (var i = 0; i < visits; i++) Assert.AreEqual(Entity.Null, runs[i].On);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetChange>(actor, true).Length);
            Assert.AreEqual(before, manager.GetComponentData<Targets>(actor).Custom);
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, true, visits);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetRun>(actor, true).Length);
            Assert.AreEqual(0, manager.GetBuffer<SetTargetChange>(actor, true).Length);
            Assert.AreEqual(before, manager.GetComponentData<Targets>(actor).Custom);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RatedSetTargetFourDistinctOrdersKeepTheSameHistory(bool sampled)
        {
            var roles = new[] { TargetRole.Source, TargetRole.Target, TargetRole.Owner, TargetRole.None };
            Play(Timeline("rated-distinct", 2, true, roles.Select(role => Track(1, 2,
                new SetTargetClip { To = new Choice { Route = role }, Role = StoredRole.Custom })).ToArray()));
            var before = Thing(1f);
            var source = Thing(2f);
            var target = Thing(3f);
            var owner = Thing(4f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = source, Target = target, Owner = owner, Custom = before });
            Run(1);
            RatedSlot(actor, 0, false);
            if (sampled)
            {
                RatedSpeed(actor, 32);
                Run(1);
                RatedSlot(actor, 0, false, 1);
            }
            else
            {
                Run(1);
                RatedSlot(actor, 1, false);
                Run(1);
                RatedSlot(actor, 0, false);
            }

            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            var changes = manager.GetBuffer<SetTargetChange>(actor, true);
            Assert.AreEqual(4, runs.Length);
            Assert.AreEqual(4, changes.Length);
            Assert.AreEqual(before, changes[0].Before);
            var keys = new List<uint>();
            var previous = new List<Entity>();
            var labels = new[] { before, source, target, owner, Entity.Null };
            for (var i = 0; i < changes.Length; i++)
            {
                Assert.AreEqual(actor, runs[i].On);
                Assert.AreEqual(actor, changes[i].By);
                Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                Assert.AreEqual(runs[i].Clip, changes[i].Clip);
                keys.Add(changes[i].Clip);
                previous.Add(changes[i].Before);
            }
            Assert.AreEqual(4, keys.Distinct().Count());
            previous.Add(manager.GetComponentData<Targets>(actor).Custom);
            CollectionAssert.AreEquivalent(labels, previous);
            TestContext.WriteLine($"SET_TARGET_DISTINCT sampled={sampled} keys={string.Join(",", keys.Select(x => x.ToString("x8")))} values={string.Join(",", previous.Select(x => Array.IndexOf(labels, x)))}");
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            Assert.AreEqual(4, manager.GetBuffer<SetTargetRun>(actor, true).Length);
            if (sampled)
            {
                RatedSpeed(actor, 32);
                Run(1);
                RatedSlot(actor, 0, true, 1);
            }
            else
            {
                Run(1);
                RatedSlot(actor, 1, true);
            }
            RatedHistory(actor, 0, before);
        }

        [TestCase(64, 2)]
        [TestCase(96, 3)]
        public void RatedSetTargetRepeatedDistinctOrdersKeepCrossingOrder(int rate, int visits)
        {
            var first = RatedSetter();
            var second = new SetTargetClip { To = new Choice { Route = TargetRole.Owner }, Role = StoredRole.Custom };
            Play(Timeline("rated-mixed", 2, true, Track(1, 2, first), Track(1, 2, second)));
            var before = Thing(1f);
            var source = Thing(2f);
            var owner = Thing(3f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = source, Owner = owner, Custom = before });
            Run(1);
            RatedSlot(actor, 0, false);
            RatedSpeed(actor, rate);
            Run(1);
            RatedSlot(actor, 0, false, visits);
            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            var changes = manager.GetBuffer<SetTargetChange>(actor, true);
            var admitted = visits * 2;
            Assert.AreEqual(admitted, runs.Length);
            Assert.AreEqual(admitted, changes.Length);
            var key0 = runs[0].Clip;
            var key1 = runs[1].Clip;
            Assert.AreNotEqual(key0, key1);
            var value0 = changes[1].Before;
            var value1 = changes[2].Before;
            CollectionAssert.AreEquivalent(new[] { source, owner }, new[] { value0, value1 });
            Assert.AreEqual(before, changes[0].Before);
            for (var i = 0; i < admitted; i++)
            {
                Assert.AreEqual(actor, runs[i].On);
                Assert.AreEqual(actor, changes[i].By);
                Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                Assert.AreEqual(i % 2 == 0 ? key0 : key1, runs[i].Clip);
                Assert.AreEqual(runs[i].Clip, changes[i].Clip);
                if (i > 0) Assert.AreEqual(i % 2 == 0 ? value1 : value0, changes[i].Before);
            }
            Assert.AreEqual(value1, manager.GetComponentData<Targets>(actor).Custom);
            TestContext.WriteLine($"SET_TARGET_MIXED rate={rate} crossings={visits * 2} authored={visits * 2} admitted={admitted} keys={key0:x8},{key1:x8} firstValue={(value0 == source ? 1 : 2)}");
            RatedSpeed(actor, 32);
            Run(1);
            RatedSlot(actor, 0, false, 1);
            RatedHistory(actor, admitted + 2, value1);
            runs = manager.GetBuffer<SetTargetRun>(actor, true);
            changes = manager.GetBuffer<SetTargetChange>(actor, true);
            Assert.AreEqual(key0, runs[admitted].Clip);
            Assert.AreEqual(key1, runs[admitted + 1].Clip);
            Assert.AreEqual(value1, changes[admitted].Before);
            Assert.AreEqual(value0, changes[admitted + 1].Before);
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedHistory(actor, admitted + 2, value1);
            RatedSpeed(actor, 32);
            for (var remaining = admitted; remaining >= 0; remaining -= 2)
            {
                Run(1);
                RatedSlot(actor, 0, true, 1);
                RatedHistory(actor, remaining, remaining == 0 ? before : value1);
            }
        }

        [Test]
        public unsafe void RatedSetTargetTransportKeepsTheAuthoredValueSize()
        {
            Assert.AreEqual(48, sizeof(SetTargetOrder));
            Assert.AreEqual(200, sizeof(SetTargetOrders));
            Assert.LessOrEqual(sizeof(SetTargetNow), 224);
            Play(Timeline("rated-layout", 2, true, Track(1, 2, RatedSetter())));
            var section = library.Component.View.Kinds;
            var index = section.IndexOf(typeof(SetTargetKind).FullName);
            Assert.GreaterOrEqual(index, 0);
            var kind = section.Kinds[index];
            var attribute = (global::Tl.TlKindAttribute)Attribute.GetCustomAttribute(typeof(SetTargetKind), typeof(global::Tl.TlKindAttribute));
            Assert.AreEqual((byte)attribute.Mode, kind.Mode);
            Assert.AreEqual((byte)global::Tl.KindEntries.Pulses, kind.Accepts);
            Assert.AreEqual(0, (int)kind.Flags);
            Assert.AreEqual(200u, kind.ValueBytes);
            Assert.AreEqual(208u, kind.EntryBytes);
            TestContext.WriteLine($"SET_TARGET_LAYOUT order={sizeof(SetTargetOrder)} orders={sizeof(SetTargetOrders)} state={sizeof(SetTargetNow)} mode={attribute.Mode} bakedMode={kind.Mode} bakedValue={kind.ValueBytes} bakedEntry={kind.EntryBytes}");
            TestContext.WriteLine($"SET_TARGET_RUNTIME {Environment.Version}");
            TestContext.WriteLine($"SET_TARGET_LOAD_CLIPS {typeof(SetTargetKind).Assembly.Location}");
            TestContext.WriteLine($"SET_TARGET_LOAD_SYSTEM {typeof(SetTargetSystem).Assembly.Location}");
            TestContext.WriteLine($"SET_TARGET_LOAD_TESTS {typeof(MoveToTests).Assembly.Location}");
            TestContext.WriteLine($"SET_TARGET_LOAD_TL {typeof(global::Tl.Playback).Assembly.Location}");
            TestContext.WriteLine($"SET_TARGET_LOAD_UNITY {typeof(TlLibrary).Assembly.Location}");
        }

        unsafe void RatedMixedSlots(Entity actor, int aTick, int bTick, bool reverse, bool paused)
        {
            var slots = stackalloc global::Tl.Playback[2];
            Assert.AreEqual(2, TimelineTicks.Read(manager, actor, slots, 2));
            Assert.AreEqual(1, (int)slots[0].Timeline);
            Assert.AreEqual(2, (int)slots[1].Timeline);
            Assert.AreEqual(aTick, (int)slots[0].Tick);
            Assert.AreEqual(bTick, (int)slots[1].Tick);
            Assert.AreEqual(reverse, (slots[0].Flags & global::Tl.PlaybackFlags.Reverse) != 0);
            Assert.AreEqual(paused, (slots[1].Flags & global::Tl.PlaybackFlags.Paused) != 0);
            Assert.IsFalse((slots[1].Flags & global::Tl.PlaybackFlags.Reverse) != 0);
        }

        [TestCase(32, 16, 32)]
        [TestCase(160, 48, 128)]
        [TestCase(160, 48, 160)]
        public unsafe void RatedSetTargetMixedRepeatsDoNotLoseOlderSameLifetimeHistory(int forwardRate, int otherRate, int backwardRate)
        {
            const int prior = 4;
            var setter = RatedSetter();
            var other = new SetTargetClip { To = new Choice { Route = TargetRole.Source }, Role = StoredRole.Owner };
            Play(Timeline("a-rated-owned-loop", 2, true, Track(1, 2, setter)),
                Timeline("b-rated-burst", 8, false, Track(0, 1, other), Track(0, 1, other), Track(0, 1, other), Track(2, 3, other)));
            var before = Thing(1f);
            var to = Thing(2f);
            var ownerBefore = Thing(3f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = to, Owner = ownerBefore, Custom = before });
            Run(1);
            RatedSlot(actor, 0, false);
            for (var i = 0; i < prior; i++)
            {
                Run(1);
                RatedSlot(actor, 1, false);
                RatedHistory(actor, i + 1, to);
                if (i + 1 != prior)
                {
                    Run(1);
                    RatedSlot(actor, 0, false);
                    RatedHistory(actor, i + 1, to);
                }
            }
            var key = manager.GetBuffer<SetTargetRun>(actor, true)[0].Clip;

            Ask(actor, TimelineRequest.Start(0, 2, 0));
            RatedSpeed(actor, forwardRate);
            Ask(actor, TimelineRequest.SetSpeed(0, 2, (ushort)otherRate));
            Run(1);

            var aCrosses = forwardRate / 16;
            var bCrosses = otherRate == 16 ? 0 : otherRate / 16;
            var bTick = otherRate == 16 ? 0 : 2;
            RatedMixedSlots(actor, 1, bTick, false, false);
            var crossed = manager.GetBuffer<PlaybackCrossing>(actor, true);
            Assert.AreEqual(aCrosses + bCrosses, crossed.Length);
            Assert.AreEqual(crossed.Length, (int)manager.GetComponentData<TimelinePlaying>(actor).Copies);
            int a = 0, b = 0;
            for (var i = 0; i < crossed.Length; i++)
            {
                var c = crossed[i].Value;
                Assert.IsFalse((c.Flags & global::Tl.PlaybackFlags.Reverse) != 0);
                if (c.Timeline == 1)
                {
                    Assert.AreEqual(0, (int)c.Slot);
                    Assert.AreEqual(a, (int)c.Substep);
                    Assert.AreEqual(a & 1, (int)c.Tick);
                    a++;
                }
                else
                {
                    Assert.AreEqual(2, (int)c.Timeline);
                    Assert.AreEqual(1, (int)c.Slot);
                    Assert.AreEqual(b, (int)c.Substep);
                    Assert.AreEqual(b, (int)c.Tick);
                    b++;
                }
            }
            Assert.AreEqual(aCrosses, a);
            Assert.AreEqual(bCrosses, b);

            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            var changes = manager.GetBuffer<SetTargetChange>(actor, true);
            var visits = forwardRate / 32;
            var inverses = backwardRate / 32;
            var admitted = prior + 3 + visits;
            Assert.AreEqual(admitted, runs.Length, "every repeated A visit must be admitted in order despite the unrelated distinct overflow");
            Assert.AreEqual(admitted, changes.Length);
            var otherKeys = new HashSet<uint>();
            for (var i = 0; i < runs.Length; i++)
            {
                Assert.AreEqual(actor, runs[i].On);
                Assert.AreEqual(actor, changes[i].By);
                Assert.AreEqual(runs[i].Clip, changes[i].Clip);
                if (i < prior || i >= prior + 3)
                {
                    Assert.AreEqual(key, runs[i].Clip, "every later A visit belongs to the same lifetime and preserves its position after the B prefix");
                    Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                    Assert.AreEqual(i == 0 ? before : to, changes[i].Before);
                }
                else
                {
                    Assert.AreNotEqual(key, runs[i].Clip);
                    Assert.IsTrue(otherKeys.Add(runs[i].Clip));
                    Assert.AreEqual(StoredRole.Owner, changes[i].Role);
                    Assert.AreEqual(i == prior ? ownerBefore : to, changes[i].Before);
                }
            }
            Assert.AreEqual(3, otherKeys.Count);
            Assert.AreEqual(to, manager.GetComponentData<Targets>(actor).Custom);
            Assert.AreEqual(to, manager.GetComponentData<Targets>(actor).Owner);
            TestContext.WriteLine($"SET_TARGET_OWNED_MIXED_FORWARD rate={forwardRate} otherRate={otherRate} aCrossings={aCrosses} bCrossings={bCrosses} aVisits={visits} admittedA={visits} oldA={prior} otherOrders={otherKeys.Count}");

            Ask(actor, TimelineRequest.Pause(0, 2));
            RatedSpeed(actor, 16);
            Run(1);
            RatedMixedSlots(actor, 0, bTick, false, true);
            Assert.AreEqual(admitted, manager.GetBuffer<SetTargetRun>(actor, true).Length);
            RatedTurnBack(actor);
            Run(1);
            RatedMixedSlots(actor, 0, bTick, true, true);
            Assert.AreEqual(admitted, manager.GetBuffer<SetTargetRun>(actor, true).Length);
            Assert.AreEqual(to, manager.GetComponentData<Targets>(actor).Custom);

            RatedSpeed(actor, backwardRate);
            Run(1);
            RatedMixedSlots(actor, 0, bTick, true, true);
            crossed = manager.GetBuffer<PlaybackCrossing>(actor, true);
            Assert.AreEqual(backwardRate / 16, crossed.Length);
            Assert.AreEqual(crossed.Length, (int)manager.GetComponentData<TimelinePlaying>(actor).Copies);
            for (var i = 0; i < crossed.Length; i++)
            {
                var c = crossed[i].Value;
                Assert.AreEqual(1, (int)c.Timeline);
                Assert.AreEqual(0, (int)c.Slot);
                Assert.AreEqual(i, (int)c.Substep);
                Assert.AreEqual((i + 1) & 1, (int)c.Tick);
                Assert.IsTrue((c.Flags & global::Tl.PlaybackFlags.Reverse) != 0);
            }
            runs = manager.GetBuffer<SetTargetRun>(actor, true);
            changes = manager.GetBuffer<SetTargetChange>(actor, true);
            var keptA = 0;
            var keptOther = new HashSet<uint>();
            for (var i = 0; i < runs.Length; i++)
            {
                Assert.AreEqual(actor, runs[i].On);
                if (runs[i].Clip == key) keptA++;
                else Assert.IsTrue(keptOther.Add(runs[i].Clip));
            }
            CollectionAssert.AreEquivalent(otherKeys, keptOther);
            int changedA = 0, changedOther = 0;
            for (var i = 0; i < changes.Length; i++)
            {
                Assert.AreEqual(actor, changes[i].By);
                if (changes[i].Clip == key)
                {
                    Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                    changedA++;
                }
                else
                {
                    Assert.IsTrue(otherKeys.Contains(changes[i].Clip));
                    Assert.AreEqual(StoredRole.Owner, changes[i].Role);
                    changedOther++;
                }
            }
            Assert.AreEqual(3, changedOther);
            var stored = manager.GetComponentData<Targets>(actor);
            Assert.AreEqual(to, stored.Owner, "the paused other playback must keep its applied owner writes");
            var expectedA = prior + visits - inverses;
            TestContext.WriteLine($"SET_TARGET_OWNED_MIXED_REVERSE rate={backwardRate} visits={inverses} admittedForward={visits} expectedA={expectedA} actualRunsA={keptA} actualChangesA={changedA} customTo={stored.Custom == to} customBefore={stored.Custom == before}");
            Assert.AreEqual(to, stored.Custom, "undoing recent applied visits must never restore the value from before the older applied history");
            Assert.AreEqual(expectedA, keptA, "all and only corresponding applied recent A visits must consume A history");
            Assert.AreEqual(expectedA, changedA, "recent visits must not consume older A change history");
        }

        [TestCase(128, 8)]
        [TestCase(255, 15)]
        public void RatedSetTargetRepeatSequenceKeepsOrderAcrossBothWords(int rate, int crossings)
        {
            var roles = new[] { TargetRole.Source, TargetRole.Target, TargetRole.Owner, TargetRole.None };
            Play(Timeline("rated-one-tick", 1, true, roles.Select(role => Track(0, 1,
                new SetTargetClip { To = new Choice { Route = role }, Role = StoredRole.Custom })).ToArray()));
            var before = Thing(1f);
            var source = Thing(2f);
            var target = Thing(3f);
            var owner = Thing(4f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = source, Target = target, Owner = owner, Custom = before });
            Run(1);
            RatedSlot(actor, 0, false);
            var runs = manager.GetBuffer<SetTargetRun>(actor, true);
            var changes = manager.GetBuffer<SetTargetChange>(actor, true);
            Assert.AreEqual(4, runs.Length);
            Assert.AreEqual(4, changes.Length);
            var keys = new uint[4];
            var values = new Entity[4];
            for (var i = 0; i < 4; i++)
            {
                keys[i] = runs[i].Clip;
                values[i] = i == 3 ? manager.GetComponentData<Targets>(actor).Custom : changes[i + 1].Before;
            }
            Assert.AreEqual(4, keys.Distinct().Count());
            CollectionAssert.AreEquivalent(new[] { source, target, owner, Entity.Null }, values);

            RatedSpeed(actor, rate);
            for (var turn = 0; turn < 2; turn++)
            {
                Run(1);
                RatedSlot(actor, 0, false);
                var crossed = manager.GetBuffer<PlaybackCrossing>(actor, true);
                var expected = rate == 255 && turn == 1 ? 16 : crossings;
                Assert.AreEqual(expected, crossed.Length);
                Assert.AreEqual(expected, (int)manager.GetComponentData<TimelinePlaying>(actor).Copies);
                for (var i = 0; i < crossed.Length; i++)
                {
                    var c = crossed[i].Value;
                    Assert.AreEqual(1, (int)c.Timeline);
                    Assert.AreEqual(0, (int)c.Slot);
                    Assert.AreEqual(i, (int)c.Substep);
                    Assert.AreEqual(0, (int)c.Tick);
                    Assert.IsFalse((c.Flags & global::Tl.PlaybackFlags.Reverse) != 0);
                }
                TestContext.WriteLine($"SET_TARGET_PACKED_REPEAT rate={rate} crossings={expected} authored={expected * 4}");
                runs = manager.GetBuffer<SetTargetRun>(actor, true);
                changes = manager.GetBuffer<SetTargetChange>(actor, true);
                Assert.AreEqual(SetTargetRun.Most, runs.Length);
                Assert.AreEqual(SetTargetChange.Most, changes.Length);
                for (var i = 0; i < changes.Length; i++)
                {
                    Assert.AreEqual(actor, runs[i].On);
                    Assert.AreEqual(actor, changes[i].By);
                    Assert.AreEqual(StoredRole.Custom, changes[i].Role);
                    Assert.AreEqual(keys[i & 3], runs[i].Clip);
                    Assert.AreEqual(keys[i & 3], changes[i].Clip);
                    Assert.AreEqual(values[(i + 3) & 3], changes[i].Before);
                }
                Assert.AreEqual(values[3], manager.GetComponentData<Targets>(actor).Custom);
            }
        }

        [Test]
        public void RatedSetTargetRepeatSequenceSurvivesSnapshotAndReplay()
        {
            Play(Timeline("rated-replay", 2, true, Track(1, 2, RatedSetter())));
            var before = Thing(1f);
            var to = Thing(2f);
            var actor = Mover(1, Entity.Null);
            manager.SetComponentData(actor, new Targets { Source = to, Custom = before });
            var buffer = TlRewindBuffer.Create(manager, 100).KeepTargets();
            Run(1);
            RatedSlot(actor, 0, false);
            RatedHistory(actor, 0, before);
            var initial = buffer.Now;

            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, false, 5);
            RatedHistory(actor, 5, to);
            var filled = buffer.Now;
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, true, 5);
            RatedHistory(actor, 0, before);

            Assert.IsTrue(buffer.GoTo(manager, filled));
            RatedSlot(actor, 0, false);
            RatedHistory(actor, 5, to);
            Assert.IsTrue(buffer.GoTo(manager, initial));
            RatedSlot(actor, 0, false);
            RatedHistory(actor, 0, before);
            buffer.Resume(manager);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, false, 5);
            RatedHistory(actor, 5, to);
            RatedTurnBack(actor);
            Run(1);
            RatedSlot(actor, 0, true);
            RatedSpeed(actor, 160);
            Run(1);
            RatedSlot(actor, 0, true, 5);
            RatedHistory(actor, 0, before);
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
