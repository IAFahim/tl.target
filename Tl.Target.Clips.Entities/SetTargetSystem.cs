using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace Tl.Targeting.Clips
{
    [InternalBufferCapacity(0)]
    public struct SetTargetRun : IBufferElementData
    {
        public const int Most = 32;

        public Entity On;
        public uint Clip;
        internal byte Track;
        internal ushort ClipStart;
    }

    [InternalBufferCapacity(0)]
    public struct SetTargetChange : IBufferElementData
    {
        public const int Most = 32;

        public Entity By;
        public Entity Before;
        public uint Clip;
        public StoredRole Role;
        internal byte Track;
        internal ushort ClipStart;
    }

    [BurstCompile]
    [UpdateInGroup(typeof(global::Tl.TlSimulationGroup), OrderLast = true)]
    [UpdateAfter(typeof(MoveToSystem))]
    public partial struct SetTargetSystem : ISystem
    {
        EntityQuery withoutRuns;
        EntityQuery withoutChanges;
        EntityQuery asking;
        TargetLookup lookup;
        ComponentLookup<Targets> targets;
        BufferLookup<SetTargetChange> changes;
        BufferTypeHandle<SetTargetRun> runs;
        EntityTypeHandle entities;
        ComponentTypeHandle<SetTargetNow> orders;
        NativeList<Ask> asks;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            withoutRuns = new EntityQueryBuilder(Allocator.Temp).WithAll<SetTargetNow>().WithNone<SetTargetRun>().Build(ref state);
            withoutChanges = new EntityQueryBuilder(Allocator.Temp).WithAll<Targets>().WithNone<SetTargetChange>().WithOptions(EntityQueryOptions.IncludeDisabledEntities).Build(ref state);
            asking = new EntityQueryBuilder(Allocator.Temp).WithAllRW<SetTargetNow, SetTargetRun>().Build(ref state);
            lookup = new TargetLookup(ref state);
            targets = state.GetComponentLookup<Targets>(false);
            changes = state.GetBufferLookup<SetTargetChange>(false);
            runs = state.GetBufferTypeHandle<SetTargetRun>(false);
            entities = state.GetEntityTypeHandle();
            orders = state.GetComponentTypeHandle<SetTargetNow>(false);
            asks = new NativeList<Ask>(Allocator.Persistent);
            state.RequireForUpdate<SetTargetNow>();
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.CompleteDependency();
            asks.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!withoutRuns.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<SetTargetRun>(withoutRuns);
            if (!withoutChanges.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<SetTargetChange>(withoutChanges);
            lookup.Update(ref state);
            targets.Update(ref state);
            changes.Update(ref state);
            runs.Update(ref state);
            entities.Update(ref state);
            orders.Update(ref state);
            state.Dependency = new FindJob { Lookup = lookup, Entities = entities, Orders = orders, Runs = runs, Asks = asks }.Schedule(asking, state.Dependency);
            state.Dependency = new WriteJob { Targets = targets, Changes = changes, Asks = asks }.Schedule(state.Dependency);
        }

        struct Ask
        {
            public Entity By;
            public Entity On;
            public Entity To;
            public uint Clip;
            public StoredRole Role;
            public bool Backward;
            public byte Track;
            public ushort ClipStart;
        }

        [BurstCompile]
        struct FindJob : IJobChunk
        {
            public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<SetTargetNow> Orders;
            public BufferTypeHandle<SetTargetRun> Runs;
            public NativeList<Ask> Asks;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var orders = chunk.GetNativeArray(ref Orders);
                var runs = default(BufferAccessor<SetTargetRun>);
                for (var row = 0; row < chunk.Count; row++)
                {
                    var now = orders[row].Orders;
                    if (now.Count == 0) continue;
                    if (runs.Length == 0) runs = chunk.GetBufferAccessor(ref Runs);
                    for (var i = 0; i < now.Count; i++)
                    {
                        var order = now[i];
                        if (order.Backward) TakeBack(entities[row], order, runs[row]);
                        else Find(entities[row], order, runs[row]);
                    }
                    orders[row] = default;
                }
            }

            void Find(Entity self, in SetTargetOrder order, DynamicBuffer<SetTargetRun> runs)
            {
                var ask = new Ask { By = self, Clip = order.Key, Role = order.Clip.Role, Track = (byte)order.Track, ClipStart = order.ClipStart };
                var isFound = Lookup.TryGet(self, order.Clip.On, out ask.On) && (Lookup.TryChoose(self, order.Clip.To, out ask.To) || order.Clip.To.Route == Route.To(TargetRole.None));
                if (runs.Length == SetTargetRun.Most) runs.RemoveAt(0);
                runs.Add(new SetTargetRun { On = isFound ? ask.On : Entity.Null, Clip = ask.Clip, Track = ask.Track, ClipStart = ask.ClipStart });
                if (isFound) Asks.Add(ask);
            }

            void TakeBack(Entity self, in SetTargetOrder order, DynamicBuffer<SetTargetRun> runs)
            {
                var clip = order.Key;
                for (var i = runs.Length - 1; i >= 0; i--)
                {
                    var run = runs[i];
                    if (run.Clip != clip || run.Track != (byte)order.Track || run.ClipStart != order.ClipStart) continue;
                    if (run.On != Entity.Null)
                        Asks.Add(new Ask { By = self, On = run.On, Clip = clip, Track = run.Track, ClipStart = run.ClipStart, Backward = true });
                    runs.RemoveAt(i);
                    return;
                }
            }
        }

        [BurstCompile]
        struct WriteJob : IJob
        {
            public ComponentLookup<Targets> Targets;
            public BufferLookup<SetTargetChange> Changes;
            public NativeList<Ask> Asks;

            public void Execute()
            {
                foreach (var ask in Asks)
                {
                    if (!Targets.TryGetComponent(ask.On, out var stored) || !Changes.TryGetBuffer(ask.On, out var changes)) continue;
                    if (ask.Backward) Undo(ask, stored, changes);
                    else Do(ask, stored, changes);
                }
                Asks.Clear();
            }

            void Do(in Ask ask, Targets stored, DynamicBuffer<SetTargetChange> changes)
            {
                if (changes.Length == SetTargetChange.Most) changes.RemoveAt(0);
                changes.Add(new SetTargetChange
                {
                    By = ask.By, Before = stored.Stored((TargetRole)ask.Role), Clip = ask.Clip,
                    Role = ask.Role, Track = ask.Track, ClipStart = ask.ClipStart
                });
                stored.Store((TargetRole)ask.Role, ask.To);
                Targets[ask.On] = stored;
            }

            void Undo(in Ask ask, Targets stored, DynamicBuffer<SetTargetChange> changes)
            {
                for (var i = changes.Length - 1; i >= 0; i--)
                {
                    var change = changes[i];
                    if (change.By != ask.By || change.Clip != ask.Clip || change.Track != ask.Track || change.ClipStart != ask.ClipStart) continue;
                    changes.RemoveAt(i);
                    if (TryHandOver(change, changes, i)) return;
                    stored.Store((TargetRole)change.Role, change.Before);
                    Targets[ask.On] = stored;
                    return;
                }
            }

            static bool TryHandOver(in SetTargetChange undone, DynamicBuffer<SetTargetChange> changes, int from)
            {
                for (var i = from; i < changes.Length; i++)
                {
                    var later = changes[i];
                    if (later.Role != undone.Role) continue;
                    later.Before = undone.Before;
                    changes[i] = later;
                    return true;
                }
                return false;
            }
        }
    }
}
