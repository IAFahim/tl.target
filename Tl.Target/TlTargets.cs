using UnityEngine;

namespace Tl.Targeting
{
    [DisallowMultipleComponent, AddComponentMenu("Tl/Targets")]
    public sealed class TlTargets : MonoBehaviour
    {
        [Tooltip("Who this object belongs to. An arrow belongs to the archer.")]
        public GameObject Owner;

        [Tooltip("What created this object. For an arrow shot from a turret, the turret.")]
        public GameObject Source;

        [Tooltip("Who this object is aimed at.")]
        public GameObject Target;

        [Tooltip("One extra object with a meaning you choose.")]
        public GameObject Custom;

        public bool TryGet(TargetRole role, out GameObject found)
        {
            found = role switch
            {
                TargetRole.Self => gameObject,
                TargetRole.Owner => Owner,
                TargetRole.Source => Source,
                TargetRole.Target => Target,
                TargetRole.Custom => Custom,
                _ => null
            };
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
            Owner = spawner.Owner != null ? spawner.Owner : spawner.gameObject;
            Source = spawner.gameObject;
            Target = newTarget != null ? newTarget : spawner.Target;
            Custom = spawner.Custom;
        }
    }
}
