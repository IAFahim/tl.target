using Unity.Entities;
using UnityEngine;

namespace Tl.Targeting.Authoring
{
    public sealed class TlSpawnsWithBaker : Baker<TlSpawnsWith>
    {
        public override void Bake(TlSpawnsWith authoring)
        {
            var entity = GetEntity(TransformUsageFlags.Dynamic);
            var baked = AddBuffer<SpawnsWith>(entity);
            foreach (var extra in authoring.Extras)
            {
                if (extra.Prefab == null) continue;
                var name = DependsOn(extra.As);
                if (name == null) name = DependsOn(extra.Prefab.Name);
                if (name != null && name.Step == 0) Debug.LogError($"Tl Targets: the name {name.name} has no number yet. Reimport the asset.", name);
                baked.Add(new SpawnsWith
                {
                    Prefab = GetEntity(extra.Prefab, TransformUsageFlags.Dynamic),
                    In = extra.In,
                    Position = extra.Position,
                    Rotation = Quaternion.Euler(extra.Rotation),
                    Name = name != null && !name.IsGlobal ? name.Step : (ushort)0
                });
            }
            AddComponent<WaitsForExtras>(entity);
        }
    }
}
