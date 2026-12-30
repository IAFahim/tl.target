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

        public void Store(TargetRole role, Entity entity)
        {
            switch (role)
            {
                case TargetRole.Owner: Owner = entity; break;
                case TargetRole.Source: Source = entity; break;
                case TargetRole.Target: Target = entity; break;
                case TargetRole.Custom: Custom = entity; break;
            }
        }
    }

    public struct PartOf : IComponentData
    {
        public Entity Whole;
    }

    [InternalBufferCapacity(0)]
    public struct FixedPart : IBufferElementData
    {
        public Entity Is;
        public ushort Name;
        public bool Detached;
    }

    [InternalBufferCapacity(0)]
    public struct AddedPart : IBufferElementData
    {
        public Entity Is;
        public ushort Name;
    }

    public struct AttachTo : IComponentData, IEnableableComponent
    {
        public Entity Holder;
        public ushort Name;
    }

    public struct DropOnDeath : IComponentData
    {
    }

    public struct Untargetable : IComponentData, IEnableableComponent
    {
    }

    public struct GlobalName : IComponentData
    {
        public ushort Name;
    }

    [InternalBufferCapacity(0)]
    public struct GlobalTarget : IBufferElementData
    {
        public Entity Is;
        public Entity Refused;
        public ushort Name;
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
