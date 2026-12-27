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

    [DisableAutoCreation, BurstCompile]
    public partial struct RouteSpeedSystem : ISystem
    {
        EntityQuery askers;
        TargetLookup lookup;
        EntityTypeHandle entities;
        ComponentTypeHandle<RouteFound> found;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            askers = new EntityQueryBuilder(Allocator.Temp).WithAllRW<RouteFound>().Build(ref state);
            lookup = new TargetLookup(ref state);
            entities = state.GetEntityTypeHandle();
            found = state.GetComponentTypeHandle<RouteFound>(false);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            lookup.Update(ref state);
            entities.Update(ref state);
            found.Update(ref state);
            state.Dependency = new WalkJob { Lookup = lookup, Entities = entities, Found = found, Route = Route.To(TargetRole.Whole).Then(TargetRole.Target) }.Schedule(askers, state.Dependency);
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
    }

    public sealed class RouteSpeed
    {
        [Test, Explicit("Prints how long routes take")]
        public void HundredThousandLegsFindTheirPlayersTarget()
        {
            const int Count = 100000;
            using var world = new World("Route speed");
            var manager = world.EntityManager;
            using var players = manager.CreateEntity(manager.CreateArchetype(typeof(Targets)), Count, Allocator.Temp);
            using var legs = manager.CreateEntity(manager.CreateArchetype(typeof(Targets), typeof(PartOf), typeof(RouteFound)), Count, Allocator.Temp);
            for (var i = 0; i < Count; i++)
            {
                manager.SetComponentData(players[i], new Targets { Target = players[(int)(i * 7919L % Count)] });
                manager.SetComponentData(legs[i], new PartOf { Whole = players[i] });
            }
            var system = world.CreateSystem<RouteSpeedSystem>();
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
            TestContext.WriteLine($"100,000 legs, Whole then Target, one thread, Burst {BurstCompiler.IsEnabled}: median {times[50]:0.00} ms, fastest {times[0]:0.00} ms, slowest {times[100]:0.00} ms");
        }
    }
}
