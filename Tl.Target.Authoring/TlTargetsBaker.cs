using Unity.Entities;

namespace Tl.Targeting.Authoring
{
    public sealed class TlTargetsBaker : Baker<TlTargets>
    {
        public override void Bake(TlTargets authoring)
        {
            AddComponent(GetEntity(TransformUsageFlags.Dynamic), new Targets
            {
                Owner = GetEntity(authoring.Owner, TransformUsageFlags.Dynamic),
                Source = GetEntity(authoring.Source, TransformUsageFlags.Dynamic),
                Target = GetEntity(authoring.Target, TransformUsageFlags.Dynamic),
                Custom = GetEntity(authoring.Custom, TransformUsageFlags.Dynamic)
            });
        }
    }
}
