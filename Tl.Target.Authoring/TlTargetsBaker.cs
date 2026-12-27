using System.Collections.Generic;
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
            AddComponent<TargetVersion>(entity);
            AddComponent<Untargetable>(entity);
            SetComponentEnabled<Untargetable>(entity, authoring.Untargetable);
            if (authoring.DropOnDeath) AddComponent<DropOnDeath>(entity);
            BakeName(entity, authoring);
            BakeParts(entity, authoring);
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

        void BakeName(Entity entity, TlTargets authoring)
        {
            var name = DependsOn(authoring.Name);
            if (name == null) return;
            if (name.Step == 0) Debug.LogError($"Tl Targets: the name {name.name} has no number yet. Reimport the asset.", name);
            else if (name.IsGlobal) AddComponent(entity, new GlobalName { Name = name.Step });
        }

        void BakeParts(Entity entity, TlTargets authoring)
        {
            var known = new List<FixedPart>();
            foreach (var part in GetComponentsInChildren<TlTargets>())
            {
                if (part == authoring || WholeOf(part.gameObject) != authoring.gameObject) continue;
                var name = DependsOn(part.Name);
                if (name == null || name.Step == 0 || name.IsGlobal) continue;
                foreach (var other in known)
                    if (other.Name == name.Step) Debug.LogError($"Tl Targets: {authoring.name} has two parts called {name.name}. Routes find the first one.", part);
                known.Add(new FixedPart { Is = GetEntity(part, TransformUsageFlags.Dynamic), Name = name.Step });
            }
            if (known.Count == 0) return;
            var baked = AddBuffer<FixedPart>(entity);
            foreach (var part in known) baked.Add(part);
        }

        GameObject WholeOf(GameObject part)
        {
            for (var above = GetParent(part); above != null; above = GetParent(above))
                if (GetComponent<TlTargets>(above) != null) return above;
            return null;
        }
    }
}
