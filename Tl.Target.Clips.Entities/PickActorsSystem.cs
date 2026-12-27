using Tl.Unity;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting.Clips
{
    [BurstCompile]
    [UpdateInGroup(typeof(TimelineSimulationGroup), OrderFirst = true)]
    [UpdateBefore(typeof(TlPickRequestSystem))]
    public partial struct PickActorsSystem : ISystem
    {
        EntityQuery asking;
        TargetLookup lookup;
        EntityTypeHandle entities;
        BufferTypeHandle<TlPickedActor> picks;
        BufferTypeHandle<TimelineRequest> requests;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            asking = new EntityQueryBuilder(Allocator.Temp).WithAllRW<TlPickedActor>().WithAll<TimelineRequest>().Build(ref state);
            asking.SetChangedVersionFilter(ComponentType.ReadOnly<TimelineRequest>());
            lookup = new TargetLookup(ref state);
            entities = state.GetEntityTypeHandle();
            picks = state.GetBufferTypeHandle<TlPickedActor>(false);
            requests = state.GetBufferTypeHandle<TimelineRequest>(true);
            state.RequireForUpdate<TlPickedActor>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (asking.IsEmpty) return;
            lookup.Update(ref state);
            entities.Update(ref state);
            picks.Update(ref state);
            requests.Update(ref state);
            state.Dependency = new FindJob { Lookup = lookup, Entities = entities, Picks = picks, Requests = requests }.ScheduleParallel(asking, state.Dependency);
        }

        [BurstCompile]
        struct FindJob : IJobChunk
        {
            [ReadOnly] public TargetLookup Lookup;
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public BufferTypeHandle<TimelineRequest> Requests;
            public BufferTypeHandle<TlPickedActor> Picks;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var requests = chunk.GetBufferAccessor(ref Requests);
                var picks = chunk.GetBufferAccessor(ref Picks);
                for (var row = 0; row < chunk.Count; row++)
                {
                    if (requests[row].Length == 0) continue;
                    var actors = picks[row];
                    for (var i = 0; i < actors.Length; i++)
                    {
                        var pick = actors[i];
                        Lookup.TryGet(entities[row], new Route { Steps = pick.Who }, out pick.Found);
                        actors[i] = pick;
                    }
                }
            }
        }
    }
}
