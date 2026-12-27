using Unity.Entities;

namespace Tl.Targeting
{
    public struct Targets : IComponentData
    {
        public Entity Owner;
        public Entity Source;
        public Entity Target;
        public Entity Custom;

        public readonly Entity Stored(TargetRole role) => role switch
        {
            TargetRole.Owner => Owner,
            TargetRole.Source => Source,
            TargetRole.Target => Target,
            TargetRole.Custom => Custom,
            _ => Entity.Null
        };
    }

    public struct PartOf : IComponentData
    {
        public Entity Whole;
    }

    public struct AimOnSpawn : IComponentData
    {
        public TargetRole At;
    }

    public struct PrefabTargets : IComponentData
    {
        public Entity Target;
        public Entity Custom;
    }

    public struct SpawnedBy : IComponentData, IEnableableComponent
    {
        public Entity Spawner;
        public Entity NewTarget;
    }
}
