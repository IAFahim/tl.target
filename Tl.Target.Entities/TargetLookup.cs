using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting
{
    public struct TargetLookup
    {
        [ReadOnly] ComponentLookup<Targets> targets;
        [ReadOnly] EntityStorageInfoLookup alive;

        public TargetLookup(ref SystemState state)
        {
            targets = state.GetComponentLookup<Targets>(true);
            alive = state.GetEntityStorageInfoLookup();
        }

        public void Update(ref SystemState state)
        {
            targets.Update(ref state);
            alive.Update(ref state);
        }

        public readonly bool TryGet(Entity self, TargetRole role, out Entity found)
        {
            found = role == TargetRole.Self ? self
                : targets.TryGetComponent(self, out var stored) ? stored.Get(role, self)
                : Entity.Null;
            if (found != Entity.Null && alive.Exists(found)) return true;
            found = Entity.Null;
            return false;
        }
    }
}
