using UnityEngine;

namespace Tl.Targeting
{
    [DisallowMultipleComponent, AddComponentMenu("Tl/Targets")]
    public sealed class TlTargets : MonoBehaviour
    {
        [Tooltip("Who this object belongs to. An arrow belongs to the archer. Filled in when it is spawned.")]
        public GameObject Owner;

        [Tooltip("What created this object. For an arrow shot from a turret, the turret. Filled in when it is spawned.")]
        public GameObject Source;

        [Tooltip("Who this object is aimed at. Leave it empty to let Aim At decide when it is spawned.")]
        public GameObject Target;

        [Tooltip("One extra object with a meaning you choose. Leave it empty to take the spawner's.")]
        public GameObject Custom;

        [Tooltip("Who to aim at when this is spawned, seen from the spawner. Target: whoever the spawner aims at. Self: the spawner. None: nobody.")]
        public TargetRole AimAt = TargetRole.Target;

        [SerializeField, HideInInspector] bool linkedBefore;
        [SerializeField, HideInInspector] GameObject prefabTarget;
        [SerializeField, HideInInspector] GameObject prefabCustom;

        TlTargets Whole => transform.parent != null ? transform.parent.GetComponentInParent<TlTargets>(true) : null;

        public bool TryGet(TargetRole role, out GameObject found)
        {
            found = role == TargetRole.Self ? gameObject : null;
            var part = this;
            while (found == null)
            {
                found = part.Stored(role);
                if (found != null) break;
                var whole = part.Whole;
                if (whole == null)
                {
                    if (part != this && (role == TargetRole.Owner || role == TargetRole.Source)) found = part.gameObject;
                    break;
                }
                part = whole;
            }
            if (found != null) return true;
            found = null;
            return false;
        }

        public static bool TryGet(GameObject self, TargetRole role, out GameObject found)
        {
            found = null;
            if (self == null) return false;
            if (role == TargetRole.Self)
            {
                found = self;
                return true;
            }
            var targets = self.GetComponent<TlTargets>();
            return targets != null && targets.TryGet(role, out found);
        }

        public void SpawnedBy(TlTargets spawner, GameObject newTarget = null)
        {
            if (linkedBefore)
            {
                Target = prefabTarget;
                Custom = prefabCustom;
            }
            else
            {
                prefabTarget = Target;
                prefabCustom = Custom;
                linkedBefore = true;
            }
            Owner = spawner.OwnerOfWhatItSpawns();
            Source = spawner.gameObject;
            if (newTarget != null) Target = newTarget;
            else if (Target == null && spawner.TryGet(AimAt, out var aimedAt)) Target = aimedAt;
            if (Custom == null && spawner.TryGet(TargetRole.Custom, out var custom)) Custom = custom;
        }

        GameObject OwnerOfWhatItSpawns()
        {
            GameObject gone = null;
            var part = this;
            while (true)
            {
                if (part.Owner != null) return part.Owner;
                if (gone is null && WasDestroyed(part.Owner)) gone = part.Owner;
                var whole = part.Whole;
                if (whole == null) return gone is null ? part.gameObject : gone;
                part = whole;
            }
        }

        static bool WasDestroyed(GameObject named) => named is object && named == null && named.GetEntityId() != default(EntityId);

        GameObject Stored(TargetRole role) => role switch
        {
            TargetRole.Owner => Owner,
            TargetRole.Source => Source,
            TargetRole.Target => Target,
            TargetRole.Custom => Custom,
            _ => null
        };
    }
}
