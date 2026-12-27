using Unity.Entities;

namespace Tl.Targeting
{
    public struct Targets : IComponentData
    {
        public Entity Owner;
        public Entity Source;
        public Entity Target;
        public Entity Custom;

        public readonly Entity Get(TargetRole role, Entity self) => role switch
        {
            TargetRole.Self => self,
            TargetRole.Owner => Owner,
            TargetRole.Source => Source,
            TargetRole.Target => Target,
            TargetRole.Custom => Custom,
            _ => Entity.Null
        };

        public readonly Targets ForSpawn(Entity spawner, Entity newTarget = default) => new Targets
        {
            Owner = Owner != Entity.Null ? Owner : spawner,
            Source = spawner,
            Target = newTarget != Entity.Null ? newTarget : Target,
            Custom = Custom
        };
    }
}
