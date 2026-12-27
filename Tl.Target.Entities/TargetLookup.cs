using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting
{
    public struct TargetLookup
    {
        internal const int MostLevels = 16;

        [ReadOnly] ComponentLookup<Targets> targets;
        [ReadOnly] ComponentLookup<PartOf> parts;
        [ReadOnly] EntityStorageInfoLookup alive;

        public TargetLookup(ref SystemState state)
        {
            targets = state.GetComponentLookup<Targets>(true);
            parts = state.GetComponentLookup<PartOf>(true);
            alive = state.GetEntityStorageInfoLookup();
        }

        public void Update(ref SystemState state)
        {
            targets.Update(ref state);
            parts.Update(ref state);
            alive.Update(ref state);
        }

        public readonly bool TryGet(Entity self, TargetRole role, out Entity found)
            => TryGet(in targets, in parts, in alive, self, role, out found);

        internal static bool Lives(in EntityStorageInfoLookup alive, Entity entity)
            => entity != Entity.Null && alive.Exists(entity);

        internal static bool TryGet(in ComponentLookup<Targets> targets, in ComponentLookup<PartOf> parts, in EntityStorageInfoLookup alive, Entity self, TargetRole role, out Entity found)
        {
            found = Entity.Null;
            if (!Lives(in alive, self)) return false;
            if (role == TargetRole.Self)
            {
                found = self;
                return true;
            }
            var part = self;
            for (var level = 0; level <= MostLevels; level++)
            {
                if (targets.TryGetComponent(part, out var stored))
                {
                    found = stored.Stored(role);
                    if (Lives(in alive, found)) return true;
                }
                if (!parts.TryGetComponent(part, out var partOf) || !Lives(in alive, partOf.Whole))
                {
                    var isPart = part != self;
                    found = isPart && (role == TargetRole.Owner || role == TargetRole.Source) ? part : Entity.Null;
                    return found != Entity.Null;
                }
                part = partOf.Whole;
            }
            found = Entity.Null;
            return false;
        }
    }
}
