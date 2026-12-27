using Unity.Entities;
using UnityEngine;

namespace Tl.Targeting.Authoring
{
    public sealed class TlTargetsBaker : Baker<TlTargets>
    {
        public override void Bake(TlTargets authoring)
        {
            var entity = GetEntity(TransformUsageFlags.Dynamic);
            var targets = new Targets
            {
                Owner = GetEntity(authoring.Owner, TransformUsageFlags.Dynamic),
                Source = GetEntity(authoring.Source, TransformUsageFlags.Dynamic),
                Target = GetEntity(authoring.Target, TransformUsageFlags.Dynamic),
                Custom = GetEntity(authoring.Custom, TransformUsageFlags.Dynamic)
            };
            AddComponent(entity, targets);
            var whole = WholeOf(authoring.gameObject);
            if (whole != null)
            {
                AddComponent(entity, new PartOf { Whole = GetEntity(whole, TransformUsageFlags.Dynamic) });
                return;
            }
            AddComponent(entity, new AimOnSpawn { At = authoring.AimAt });
            AddComponent(entity, new PrefabTargets { Target = targets.Target, Custom = targets.Custom });
            AddComponent(entity, default(SpawnedBy));
        }

        GameObject WholeOf(GameObject part)
        {
            for (var above = GetParent(part); above != null; above = GetParent(above))
                if (GetComponent<TlTargets>(above) != null) return above;
            return null;
        }
    }
}
