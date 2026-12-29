using Tl.Unity;
using Unity.Burst;
using Unity.Entities;

namespace Tl.Targeting.Clips
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(DropOnDeathSystem))]
    [UpdateBefore(typeof(TlRewindRecordSystem))]
    public partial struct TargetVersionSystem : ISystem
    {
        TargetVersions versions;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            versions = new TargetVersions(ref state);
            state.RequireForUpdate<MoveToNow>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) => state.Dependency = versions.RaiseChanged(ref state, state.Dependency);
    }
}
