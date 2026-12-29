using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Tl.Targeting.Clips
{
    [InternalBufferCapacity(0)]
    public struct MoveToRun : IBufferElementData
    {
        public Entity Held;
        public RouteMemory Memory;
        public float3 LastPlace;
        public float3 Step;
        public ushort Track;
        public ushort ClipStart;
        public ushort Within;
        public Holding Holding;
        public bool KnowsPlace;
    }

    public enum Holding : byte
    {
        Nobody = 0,
        Someone = 1,
        Over = 2
    }

    [BurstCompile]
    [UpdateInGroup(typeof(global::Tl.TlSimulationGroup), OrderLast = true)]
    public partial struct MoveToSystem : ISystem
    {
        EntityQuery withoutRuns;
        EntityQuery movers;
        TargetLookup lookup;
        TargetVersions versions;
        ComponentLookup<PartOf> parts;
        ComponentLookup<LocalTransform> places;
        ComponentLookup<LocalToWorld> stills;
        ComponentLookup<Parent> parents;
        ComponentTypeHandle<MoveToNow> orders;
        ComponentTypeHandle<LocalTransform> transforms;
        BufferTypeHandle<MoveToRun> runs;
        EntityTypeHandle entities;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            withoutRuns = new EntityQueryBuilder(Allocator.Temp).WithAll<MoveToNow, LocalTransform>().WithNone<MoveToRun>().Build(ref state);
            movers = new EntityQueryBuilder(Allocator.Temp).WithAll<MoveToNow>().WithAllRW<LocalTransform, MoveToRun>().Build(ref state);
            lookup = new TargetLookup(ref state);
            versions = new TargetVersions(ref state);
            parts = state.GetComponentLookup<PartOf>(true);
            places = state.GetComponentLookup<LocalTransform>(true);
            stills = state.GetComponentLookup<LocalToWorld>(true);
            parents = state.GetComponentLookup<Parent>(true);
            orders = state.GetComponentTypeHandle<MoveToNow>(true);
            transforms = state.GetComponentTypeHandle<LocalTransform>(false);
            runs = state.GetBufferTypeHandle<MoveToRun>(false);
            entities = state.GetEntityTypeHandle();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!withoutRuns.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<MoveToRun>(withoutRuns);
            if (movers.IsEmptyIgnoreFilter) return;
            versions.AddMissing(ref state);
            lookup.Update(ref state);
            parts.Update(ref state);
            places.Update(ref state);
            stills.Update(ref state);
            parents.Update(ref state);
            orders.Update(ref state);
            transforms.Update(ref state);
            runs.Update(ref state);
            entities.Update(ref state);
            state.Dependency = versions.RaiseChanged(ref state, state.Dependency);
            state.Dependency = new DecideJob
            {
                Lookup = lookup,
                Parts = parts,
                Places = new WorldPlaces { Locals = places, Stills = stills, Parents = parents },
                Orders = orders,
                Runs = runs,
                Entities = entities,
                SecondsPerTick = state.WorldUnmanaged.Time.DeltaTime
            }.ScheduleParallel(movers, state.Dependency);
            state.Dependency = new MoveJob { Runs = runs, Transforms = transforms }.ScheduleParallel(movers, state.Dependency);
        }

        [BurstCompile]
        struct DecideJob : IJobChunk
        {
            public TargetLookup Lookup;
            [ReadOnly] public ComponentLookup<PartOf> Parts;
            public WorldPlaces Places;
            [ReadOnly] public ComponentTypeHandle<MoveToNow> Orders;
            [ReadOnly] public EntityTypeHandle Entities;
            public BufferTypeHandle<MoveToRun> Runs;
            public float SecondsPerTick;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var orders = chunk.GetNativeArray(ref Orders);
                var entities = chunk.GetNativeArray(Entities);
                var runs = chunk.GetBufferAccessor(ref Runs);
                for (var row = 0; row < chunk.Count; row++)
                    Decide(entities[row], orders[row].Orders, runs[row]);
            }

            void Decide(Entity self, in MoveToOrders orders, DynamicBuffer<MoveToRun> runs)
            {
                var old = runs.Length;
                if (old == 0 && orders.Count == 0) return;
                for (var i = 0; i < orders.Count; i++)
                {
                    var order = orders[i];
                    var ticks = Continue(runs, ref old, in order, out var run);
                    run.Track = order.Track;
                    run.ClipStart = order.ClipStart;
                    run.Within = order.Within;
                    run.Step = ticks > 0 ? StepOf(self, in order, ticks, ref run) : float3.zero;
                    runs.Add(run);
                }
                runs.RemoveRange(0, old);
            }

            static int Continue(DynamicBuffer<MoveToRun> runs, ref int old, in MoveToOrder order, out MoveToRun run)
            {
                var best = -1;
                var ticks = int.MaxValue;
                for (var i = 0; i < old; i++)
                {
                    if (runs[i].Track != order.Track || runs[i].ClipStart != order.ClipStart) continue;
                    var passed = order.Backward ? runs[i].Within - order.Within : order.Within - runs[i].Within;
                    if (passed < 0 || passed >= ticks) continue;
                    best = i;
                    ticks = passed;
                }
                run = best < 0 ? default : runs[best];
                if (best >= 0)
                {
                    runs.RemoveAt(best);
                    old--;
                }
                return order.Backward ? 0 : best < 0 ? 1 : ticks;
            }

            float3 StepOf(Entity self, in MoveToOrder order, int ticks, ref MoveToRun run)
            {
                var here = Places.Of(self, out var parentTurn, out var parentScale);
                if (TryFind(self, in order, ref run, out var target))
                {
                    if (HangsUnder(self, target)) return float3.zero;
                    run.LastPlace = Places.Of(target, out _, out _);
                    run.KnowsPlace = true;
                }
                else if (!order.FinishAtLastPlace || !run.KnowsPlace) return float3.zero;
                var way = run.LastPlace - here;
                var distance = math.length(way);
                var length = math.min(order.Speed * SecondsPerTick * ticks, distance - order.StopAt);
                if (!(length > 0f) || parentScale == 0f) return float3.zero;
                return math.mul(math.inverse(parentTurn), way * (length / distance)) / parentScale;
            }

            bool TryFind(Entity self, in MoveToOrder order, ref MoveToRun run, out Entity target)
            {
                target = Entity.Null;
                if (order.Take == Take.Follow)
                    return run.Holding == Holding.Nobody
                        ? Lookup.TryChoose(self, order.Choice, ref run.Memory, out target)
                        : Lookup.TryChoose(self, order.Choice, out target);
                if (run.Holding == Holding.Nobody && Lookup.TryChooseForLock(self, order.Choice, ref run.Memory, out run.Held)) run.Holding = Holding.Someone;
                if (run.Holding != Holding.Someone) return false;
                if (!Lookup.Lives(run.Held))
                {
                    run.Holding = Holding.Over;
                    return false;
                }
                target = run.Held;
                return !run.Memory.RequiresTargetableForLock || target == self || !Lookup.IsUntargetable(target);
            }

            bool HangsUnder(Entity self, Entity target)
            {
                var above = target;
                for (var level = 0; level < WorldPlaces.MostLevels; level++)
                {
                    if (above == self) return true;
                    if (!Places.Parents.TryGetComponent(above, out var parent)) break;
                    above = parent.Value;
                }
                above = target;
                for (var level = 0; level < WorldPlaces.MostLevels; level++)
                {
                    if (above == self) return true;
                    if (!Parts.TryGetComponent(above, out var part) || part.Whole == Entity.Null) break;
                    above = part.Whole;
                }
                return false;
            }
        }

        [BurstCompile]
        struct MoveJob : IJobChunk
        {
            [ReadOnly] public BufferTypeHandle<MoveToRun> Runs;
            public ComponentTypeHandle<LocalTransform> Transforms;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var runs = chunk.GetBufferAccessor(ref Runs);
                var moved = default(NativeArray<LocalTransform>);
                for (var row = 0; row < chunk.Count; row++)
                {
                    var step = float3.zero;
                    foreach (var run in runs[row]) step += run.Step;
                    if (step.x == 0f && step.y == 0f && step.z == 0f) continue;
                    if (!moved.IsCreated) moved = chunk.GetNativeArray(ref Transforms);
                    var transform = moved[row];
                    transform.Position += step;
                    moved[row] = transform;
                }
            }
        }
    }

    struct WorldPlaces
    {
        public const int MostLevels = 64;

        [ReadOnly] public ComponentLookup<LocalTransform> Locals;
        [ReadOnly] public ComponentLookup<LocalToWorld> Stills;
        [ReadOnly] public ComponentLookup<Parent> Parents;

        public readonly float3 Of(Entity entity, out quaternion parentTurn, out float parentScale)
        {
            parentTurn = quaternion.identity;
            parentScale = 1f;
            if (!Locals.TryGetComponent(entity, out var local))
                return Stills.TryGetComponent(entity, out var still) ? still.Value.c3.xyz : float3.zero;
            var place = local.Position;
            for (var level = 0; level < MostLevels && Parents.TryGetComponent(entity, out var parent); level++)
            {
                entity = parent.Value;
                if (!Locals.TryGetComponent(entity, out var above)) break;
                place = above.Position + math.mul(above.Rotation, place * above.Scale);
                parentTurn = math.mul(above.Rotation, parentTurn);
                parentScale *= above.Scale;
            }
            return place;
        }
    }
}
