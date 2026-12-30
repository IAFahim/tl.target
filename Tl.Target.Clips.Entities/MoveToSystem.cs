using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Tl.Targeting.Clips
{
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
        ComponentTypeHandle<MoveToPlace> next;
        ComponentTypeHandle<LocalTransform> transforms;
        BufferTypeHandle<MoveToRun> runs;
        BufferTypeHandle<MoveToRunBefore> before;
        BufferTypeHandle<MoveToPast> past;
        EntityTypeHandle entities;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            withoutRuns = new EntityQueryBuilder(Allocator.Temp).WithAll<MoveToNow, LocalTransform>().WithNone<MoveToRun>().Build(ref state);
            movers = new EntityQueryBuilder(Allocator.Temp).WithAllRW<MoveToNow, MoveToPlace>().WithAllRW<MoveToRun, MoveToRunBefore>().WithAllRW<MoveToPast, LocalTransform>().Build(ref state);
            lookup = new TargetLookup(ref state);
            versions = new TargetVersions(ref state);
            parts = state.GetComponentLookup<PartOf>(true);
            places = state.GetComponentLookup<LocalTransform>(true);
            stills = state.GetComponentLookup<LocalToWorld>(true);
            parents = state.GetComponentLookup<Parent>(true);
            orders = state.GetComponentTypeHandle<MoveToNow>(false);
            next = state.GetComponentTypeHandle<MoveToPlace>(false);
            transforms = state.GetComponentTypeHandle<LocalTransform>(false);
            runs = state.GetBufferTypeHandle<MoveToRun>(false);
            before = state.GetBufferTypeHandle<MoveToRunBefore>(false);
            past = state.GetBufferTypeHandle<MoveToPast>(false);
            entities = state.GetEntityTypeHandle();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!withoutRuns.IsEmptyIgnoreFilter) state.EntityManager.AddComponent(withoutRuns, MoveToHistory.Parts);
            if (movers.IsEmptyIgnoreFilter) return;
            versions.AddMissing(ref state);
            lookup.Update(ref state);
            parts.Update(ref state);
            places.Update(ref state);
            stills.Update(ref state);
            parents.Update(ref state);
            orders.Update(ref state);
            next.Update(ref state);
            transforms.Update(ref state);
            runs.Update(ref state);
            before.Update(ref state);
            past.Update(ref state);
            entities.Update(ref state);
            state.Dependency = versions.RaiseChanged(ref state, state.Dependency);
            state.Dependency = new DecideJob
            {
                Lookup = lookup,
                Parts = parts,
                Places = new WorldPlaces { Locals = places, Stills = stills, Parents = parents },
                Entities = entities,
                Orders = orders,
                Next = next,
                Runs = runs,
                Before = before,
                Past = past,
                SecondsPerTick = state.WorldUnmanaged.Time.DeltaTime,
                Since = state.LastSystemVersion
            }.ScheduleParallel(movers, state.Dependency);
            state.Dependency = new MoveJob { Next = next, Transforms = transforms, Since = state.LastSystemVersion }.ScheduleParallel(movers, state.Dependency);
        }

        [BurstCompile]
        struct DecideJob : IJobChunk
        {
            public TargetLookup Lookup;
            [ReadOnly] public ComponentLookup<PartOf> Parts;
            public WorldPlaces Places;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<MoveToNow> Orders;
            public ComponentTypeHandle<MoveToPlace> Next;
            public BufferTypeHandle<MoveToRun> Runs;
            public BufferTypeHandle<MoveToRunBefore> Before;
            public BufferTypeHandle<MoveToPast> Past;
            public float SecondsPerTick;
            public uint Since;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (!chunk.DidChange(ref Orders, Since)) return;
                var orders = chunk.GetNativeArray(ref Orders);
                var next = chunk.GetNativeArray(ref Next);
                var entities = chunk.GetNativeArray(Entities);
                var runs = chunk.GetBufferAccessor(ref Runs);
                var before = chunk.GetBufferAccessor(ref Before);
                var past = chunk.GetBufferAccessor(ref Past);
                for (var row = 0; row < chunk.Count; row++)
                {
                    var now = orders[row].Orders;
                    if (now.Count == 0) continue;
                    orders[row] = default;
                    var history = new MoveToHistory { Runs = runs[row], Before = before[row], Past = past[row] };
                    next[row] = Decide(entities[row], now, ref history);
                }
            }

            MoveToPlace Decide(Entity self, in MoveToOrders orders, ref MoveToHistory history)
            {
                var place = default(MoveToPlace);
                history.Undo(orders, ref place);
                var from = place.IsNew ? place.Position : Places.Locals[self].Position;
                var way = float3.zero;
                var usedWide = false;
                var used = default(FixedList64Bytes<ulong>);
                for (var i = 0; i < orders.Count; i++)
                {
                    var order = orders[i];
                    if (order.Backward) continue;
                    var at = history.Begin(order, ref used);
                    var old = history.Runs[at];
                    var run = old;
                    (run.Within, run.Ended) = (order.Within, order.Ends);
                    var step = StepOf(self, order, ref run, out var wide);
                    history.Go(at, old, run, order.First);
                    if (step.Equals(float3.zero)) continue;
                    var moving = way + step;
                    var moved = from + moving;
                    if ((usedWide || wide) && (!MoveToMath.Finite(moving.x, moving.y, moving.z)
                        || !MoveToMath.Finite(moved.x, moved.y, moved.z) || !Places.CanPlace(self, moved))) continue;
                    history.Add(run, MoveToChange.Moved, from);
                    way = moving;
                    usedWide |= wide;
                    place = new MoveToPlace { Position = moved, IsNew = true };
                }
                return place;
            }

            float3 StepOf(Entity self, in MoveToOrder order, ref MoveToRun run, out bool wide)
            {
                wide = false;
                var here = Places.Of(self, out var parentTurn, out var parentScale);
                var place = run.LastPlace;
                if (TryFind(self, order, ref run, out var target))
                {
                    if (HangsUnder(self, target)) return float3.zero;
                    place = Places.Of(target, out _, out _);
                    if (order.FinishAtLastPlace) (run.LastPlace, run.KnowsPlace) = (place, true);
                }
                else if (!run.KnowsPlace) return float3.zero;
                var way = place - here;
                var distance = math.length(way);
                var travel = order.Speed * SecondsPerTick * (order.Within - order.First + 1);
                var length = math.min(travel, distance - order.StopAt);
                if (parentScale == 0f) return float3.zero;
                var wideDistance = MoveToMath.NeedsWideDistance(distance, way.x, way.y, way.z);
                if (!wideDistance && !(length > 0f)) return float3.zero;
                var fraction = wideDistance ? 0f : length / distance;
                if (wideDistance || fraction < MoveToMath.NormalFraction)
                {
                    if (!MoveToMath.TryWideStep(here.x, here.y, here.z, place.x, place.y, place.z, travel, order.StopAt, out var x, out var y, out var z)
                        || (x == 0f && y == 0f && z == 0f)) return float3.zero;
                    var inverse = math.inverse(parentTurn).value;
                    if (!MoveToMath.TryWideLocal(x, y, z, inverse.x, inverse.y, inverse.z, inverse.w, parentScale, out var lx, out var ly, out var lz)) return float3.zero;
                    wide = true;
                    return new float3(lx, ly, lz);
                }
                return math.mul(math.inverse(parentTurn), way * fraction) / parentScale;
            }

            bool TryFind(Entity self, in MoveToOrder order, ref MoveToRun run, out Entity target)
            {
                target = Entity.Null;
                if (order.Take == Take.Follow) return Lookup.TryChoose(self, order.Choice, ref run.Memory, out target);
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
            public ComponentTypeHandle<MoveToPlace> Next;
            public ComponentTypeHandle<LocalTransform> Transforms;
            public uint Since;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (!chunk.DidChange(ref Next, Since)) return;
                var next = chunk.GetNativeArray(ref Next);
                var transforms = default(NativeArray<LocalTransform>);
                for (var row = 0; row < chunk.Count; row++)
                {
                    if (!next[row].IsNew) continue;
                    if (!transforms.IsCreated) transforms = chunk.GetNativeArray(ref Transforms);
                    var transform = transforms[row];
                    transform.Position = next[row].Position;
                    transforms[row] = transform;
                    next[row] = default;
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

        public readonly bool CanPlace(Entity entity, float3 place)
        {
            for (var level = 0; level < MostLevels && Parents.TryGetComponent(entity, out var parent); level++)
            {
                entity = parent.Value;
                if (!Locals.TryGetComponent(entity, out var above)) break;
                place = above.Position + math.mul(above.Rotation, place * above.Scale);
                if (!MoveToMath.Finite(place.x, place.y, place.z)) return false;
            }
            return true;
        }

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
