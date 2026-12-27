using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace Tl.Targeting.Clips
{
    [BurstCompile]
    [UpdateInGroup(typeof(global::Tl.TlSimulationGroup), OrderLast = true)]
    [UpdateAfter(typeof(MoveToSystem))]
    public partial struct SetTargetSystem : ISystem
    {
        EntityQuery asking;
        TargetLookup lookup;
        ComponentLookup<Targets> targets;
        EntityTypeHandle entities;
        ComponentTypeHandle<SetTargetNow> orders;
        NativeList<Change> changes;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            asking = new EntityQueryBuilder(Allocator.Temp).WithAllRW<SetTargetNow>().Build(ref state);
            lookup = new TargetLookup(ref state);
            targets = state.GetComponentLookup<Targets>(false);
            entities = state.GetEntityTypeHandle();
            orders = state.GetComponentTypeHandle<SetTargetNow>(false);
            changes = new NativeList<Change>(Allocator.Persistent);
            state.RequireForUpdate(asking);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.CompleteDependency();
            changes.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            lookup.Update(ref state);
            targets.Update(ref state);
            entities.Update(ref state);
            orders.Update(ref state);
            state.Dependency = new FindJob { Lookup = lookup, Entities = entities, Orders = orders, Changes = changes }.Schedule(asking, state.Dependency);
            state.Dependency = new WriteJob { Targets = targets, Changes = changes }.Schedule(state.Dependency);
        }

        struct Change
        {
            public Entity On;
            public Entity To;
            public TargetRole Role;
        }

        [BurstCompile]
        struct FindJob : IJobChunk
        {
            public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            public ComponentTypeHandle<SetTargetNow> Orders;
            public NativeList<Change> Changes;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var orders = chunk.GetNativeArray(ref Orders);
                for (var row = 0; row < chunk.Count; row++)
                {
                    var now = orders[row].Orders;
                    if (now.Count == 0) continue;
                    for (var i = 0; i < now.Count; i++) Find(entities[row], now[i]);
                    orders[row] = default;
                }
            }

            void Find(Entity self, SetTargetClip order)
            {
                if (!Lookup.TryGet(self, order.On, out var on)) return;
                if (!Lookup.TryChoose(self, order.To, out var to) && order.To.Route != Route.To(TargetRole.None)) return;
                Changes.Add(new Change { On = on, To = to, Role = (TargetRole)order.Role });
            }
        }

        [BurstCompile]
        struct WriteJob : IJob
        {
            public ComponentLookup<Targets> Targets;
            public NativeList<Change> Changes;

            public void Execute()
            {
                foreach (var change in Changes)
                {
                    if (!Targets.TryGetComponent(change.On, out var stored)) continue;
                    stored.Store(change.Role, change.To);
                    Targets[change.On] = stored;
                }
                Changes.Clear();
            }
        }
    }
}
