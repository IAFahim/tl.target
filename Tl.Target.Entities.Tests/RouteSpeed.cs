using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting.Tests
{
    public struct RouteFound : IComponentData
    {
        public Entity Value;
    }

    public struct TargetVersion : IComponentData
    {
        public uint Value;
    }

    public struct RememberedPath : IComponentData
    {
        public Entity Whole;
        public Entity Target;
        public uint Sum;
    }

    public enum FindBy
    {
        Walking,
        Versions,
        VersionsAndAlive
    }

    public struct RouteSpeedMode : IComponentData
    {
        public FindBy By;
    }

    [DisableAutoCreation, BurstCompile]
    public partial struct RouteSpeedSystem : ISystem
    {
        EntityQuery askers;
        TargetLookup lookup;
        EntityTypeHandle entities;
        ComponentTypeHandle<RouteFound> found;
        ComponentTypeHandle<RememberedPath> paths;
        ComponentTypeHandle<TargetVersion> own;
        ComponentLookup<TargetVersion> versions;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            askers = new EntityQueryBuilder(Allocator.Temp).WithAllRW<RouteFound>().WithAll<RememberedPath, TargetVersion>().Build(ref state);
            lookup = new TargetLookup(ref state);
            entities = state.GetEntityTypeHandle();
            found = state.GetComponentTypeHandle<RouteFound>(false);
            paths = state.GetComponentTypeHandle<RememberedPath>(true);
            own = state.GetComponentTypeHandle<TargetVersion>(true);
            versions = state.GetComponentLookup<TargetVersion>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            lookup.Update(ref state);
            entities.Update(ref state);
            found.Update(ref state);
            paths.Update(ref state);
            own.Update(ref state);
            versions.Update(ref state);
            var by = SystemAPI.GetSingleton<RouteSpeedMode>().By;
            if (by == FindBy.Walking)
                state.Dependency = new WalkJob { Lookup = lookup, Entities = entities, Found = found, Route = Route.To(TargetRole.Whole).Then(TargetRole.Target) }.Schedule(askers, state.Dependency);
            else
                state.Dependency = new CheckJob { Lookup = lookup, Paths = paths, Own = own, Versions = versions, Found = found, ChecksWhole = by == FindBy.VersionsAndAlive }.Schedule(askers, state.Dependency);
            state.CompleteDependency();
        }

        [BurstCompile]
        struct WalkJob : IJobChunk
        {
            [ReadOnly] public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<RouteFound> Found;
            public Route Route;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var found = chunk.GetNativeArray(ref Found);
                for (var row = 0; row < chunk.Count; row++)
                {
                    Lookup.TryGet(entities[row], Route, out var target);
                    found[row] = new RouteFound { Value = target };
                }
            }
        }

        [BurstCompile]
        struct CheckJob : IJobChunk
        {
            [ReadOnly] public TargetLookup Lookup;
            [ReadOnly] public ComponentTypeHandle<RememberedPath> Paths;
            [ReadOnly] public ComponentTypeHandle<TargetVersion> Own;
            [ReadOnly] public ComponentLookup<TargetVersion> Versions;
            public ComponentTypeHandle<RouteFound> Found;
            public bool ChecksWhole;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var paths = chunk.GetNativeArray(ref Paths);
                var own = chunk.GetNativeArray(ref Own);
                var found = chunk.GetNativeArray(ref Found);
                for (var row = 0; row < chunk.Count; row++)
                {
                    var path = paths[row];
                    var isSame = Versions.TryGetComponent(path.Whole, out var whole) && whole.Value + own[row].Value == path.Sum;
                    var isGood = isSame && (!ChecksWhole || Lookup.Lives(path.Whole)) && Lookup.Lives(path.Target) && !Lookup.IsUntargetable(path.Target);
                    found[row] = new RouteFound { Value = isGood ? path.Target : Entity.Null };
                }
            }
        }
    }

    public sealed class RouteSpeed
    {
        [Test, Explicit("Prints how long routes take")]
        public void HundredThousandLegsFindTheirPlayersTarget()
        {
            const int Count = 100000;
            using var world = new World("Route speed");
            var manager = world.EntityManager;
            using var players = manager.CreateEntity(manager.CreateArchetype(typeof(Targets), typeof(TargetVersion), typeof(Untargetable)), Count, Allocator.Temp);
            using var legs = manager.CreateEntity(manager.CreateArchetype(typeof(Targets), typeof(PartOf), typeof(RouteFound), typeof(TargetVersion), typeof(RememberedPath)), Count, Allocator.Temp);
            for (var i = 0; i < Count; i++)
            {
                var target = players[(int)(i * 7919L % Count)];
                var player = players[(int)(i * 6101L % Count)];
                manager.SetComponentEnabled<Untargetable>(players[i], false);
                manager.SetComponentData(player, new Targets { Target = target });
                manager.SetComponentData(legs[i], new PartOf { Whole = player });
                manager.SetComponentData(legs[i], new RememberedPath { Whole = player, Target = target });
            }
            var mode = manager.CreateEntity(typeof(RouteSpeedMode));
            var system = world.CreateSystem<RouteSpeedSystem>();
            foreach (var by in new[] { FindBy.Walking, FindBy.Versions, FindBy.VersionsAndAlive, FindBy.Walking, FindBy.Versions, FindBy.VersionsAndAlive })
            {
                manager.SetComponentData(mode, new RouteSpeedMode { By = by });
                for (var i = 0; i < 50; i++) system.Update(world.Unmanaged);
                var times = new double[101];
                for (var i = 0; i < times.Length; i++)
                {
                    var clock = Stopwatch.StartNew();
                    system.Update(world.Unmanaged);
                    times[i] = clock.Elapsed.TotalMilliseconds;
                }
                Assert.AreEqual(players[7919], manager.GetComponentData<RouteFound>(legs[1]).Value);
                times = times.OrderBy(time => time).ToArray();
                TestContext.WriteLine($"{by}: 100,000 legs, Whole then Target, one thread, Burst {BurstCompiler.IsEnabled}: median {times[50]:0.00} ms, fastest {times[0]:0.00} ms, slowest {times[100]:0.00} ms");
            }
        }
    }
}
