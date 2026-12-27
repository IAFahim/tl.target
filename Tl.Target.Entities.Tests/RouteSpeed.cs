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

    public struct RememberedPath : IComponentData
    {
        public RouteMemory Memory;
    }

    public enum FindBy
    {
        Walking,
        Remembering,
        RememberingWhileAllChanges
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
        TargetVersions versions;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            askers = new EntityQueryBuilder(Allocator.Temp).WithAllRW<RouteFound, RememberedPath>().Build(ref state);
            lookup = new TargetLookup(ref state);
            versions = new TargetVersions(ref state);
            entities = state.GetEntityTypeHandle();
            found = state.GetComponentTypeHandle<RouteFound>(false);
            paths = state.GetComponentTypeHandle<RememberedPath>(false);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            versions.AddMissing(ref state);
            lookup.Update(ref state);
            entities.Update(ref state);
            found.Update(ref state);
            paths.Update(ref state);
            var choice = new Choice { Route = Route.To(TargetRole.Whole).Then(TargetRole.Target) };
            if (SystemAPI.GetSingleton<RouteSpeedMode>().By == FindBy.Walking)
                state.Dependency = new WalkJob { Lookup = lookup, Entities = entities, Found = found, Choice = choice }.Schedule(askers, state.Dependency);
            else
            {
                state.Dependency = versions.RaiseChanged(ref state, state.Dependency);
                state.Dependency = new RememberJob { Lookup = lookup, Entities = entities, Paths = paths, Found = found, Choice = choice }.Schedule(askers, state.Dependency);
            }
            state.CompleteDependency();
        }

        [BurstCompile]
        struct WalkJob : IJobChunk
        {
            [ReadOnly] public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<RouteFound> Found;
            public Choice Choice;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var found = chunk.GetNativeArray(ref Found);
                for (var row = 0; row < chunk.Count; row++)
                {
                    Lookup.TryChoose(entities[row], Choice, out var target);
                    found[row] = new RouteFound { Value = target };
                }
            }
        }

        [BurstCompile]
        struct RememberJob : IJobChunk
        {
            [ReadOnly] public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<RememberedPath> Paths;
            public ComponentTypeHandle<RouteFound> Found;
            public Choice Choice;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var paths = chunk.GetNativeArray(ref Paths).AsSpan();
                var found = chunk.GetNativeArray(ref Found);
                for (var row = 0; row < chunk.Count; row++)
                {
                    Lookup.TryChoose(entities[row], Choice, ref paths[row].Memory, out var target);
                    found[row] = new RouteFound { Value = target };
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
            using var players = manager.CreateEntity(manager.CreateArchetype(typeof(Targets), typeof(Untargetable)), Count, Allocator.Temp);
            using var legs = manager.CreateEntity(manager.CreateArchetype(typeof(Targets), typeof(PartOf), typeof(RouteFound), typeof(RememberedPath)), Count, Allocator.Temp);
            for (var i = 0; i < Count; i++)
            {
                var target = players[(int)(i * 7919L % Count)];
                var player = players[(int)(i * 6101L % Count)];
                manager.SetComponentEnabled<Untargetable>(players[i], false);
                manager.SetComponentData(player, new Targets { Target = target });
                manager.SetComponentData(legs[i], new PartOf { Whole = player });
            }
            var mode = manager.CreateEntity(typeof(RouteSpeedMode));
            var system = world.CreateSystem<RouteSpeedSystem>();
            foreach (var by in new[] { FindBy.Walking, FindBy.Remembering, FindBy.RememberingWhileAllChanges, FindBy.Walking, FindBy.Remembering, FindBy.RememberingWhileAllChanges })
            {
                manager.SetComponentData(mode, new RouteSpeedMode { By = by });
                for (var i = 0; i < 50; i++) system.Update(world.Unmanaged);
                var times = new double[101];
                for (var i = 0; i < times.Length; i++)
                {
                    if (by == FindBy.RememberingWhileAllChanges)
                        foreach (var player in players) manager.SetComponentData(player, manager.GetComponentData<Targets>(player));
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
