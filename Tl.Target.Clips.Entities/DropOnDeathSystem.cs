using Tl.Unity;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting.Clips
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LinkSpawnedAtStepEndSystem))]
    [UpdateBefore(typeof(TlRewindRecordSystem))]
    public partial struct DropOnDeathSystem : ISystem
    {
        EntityQuery dying;
        EntityQuery direction;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            dying = new EntityQueryBuilder(Allocator.Temp).WithAll<TlDestroyed>().Build(ref state);
            direction = new EntityQueryBuilder(Allocator.Temp).WithAll<TimelineStep>().Build(ref state);
            state.RequireForUpdate(dying);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (direction.TryGetSingleton<TimelineStep>(out var step) && !step.Forward) return;
            state.CompleteDependency();
            var entities = dying.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities) Parts.DropWhatStays(state.EntityManager, entity);
            entities.Dispose();
        }
    }
}
