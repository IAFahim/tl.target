using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tl.Targeting
{
    [DisallowMultipleComponent, RequireComponent(typeof(TlTargets)), AddComponentMenu("Tl/Spawns With")]
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TlSpawnsWith : MonoBehaviour
    {
        public const int MostInsideEachOther = 8;

        [Serializable]
        public struct Extra
        {
            [Tooltip("The prefab to spawn, such as a sword. It needs Tl > Targets.")]
            public TlTargets Prefab;

            [Tooltip("Who holds it, seen from this object. Hand puts it in the hand. Self puts it on this object.")]
            public Route In;

            [Tooltip("What the holder calls it, such as Grip, so that a route can find it. Leave it empty to keep the prefab's own name.")]
            public TargetName As;

            [Tooltip("Where it sits, seen from the holder.")]
            public Vector3 Position;

            [Tooltip("How it is turned, seen from the holder.")]
            public Vector3 Rotation;
        }

        [Tooltip("What appears together with this object. It belongs to this object, and is destroyed with it unless it was detached.")]
        public List<Extra> Extras = new List<Extra>();

        static int inside;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void StartOutside() => inside = 0;

        void Awake()
        {
            if (inside >= MostInsideEachOther)
            {
                Debug.LogError($"Tl Targets: {name} spawns with things that spawn with things, more than {MostInsideEachOther} deep. Check that no prefab spawns with itself.", this);
                return;
            }
            inside++;
            try
            {
                foreach (var extra in Extras) Spawn(extra);
            }
            finally
            {
                inside--;
            }
        }

        void Spawn(in Extra extra)
        {
            if (extra.Prefab == null) return;
            if (!TlTargets.TryGet(gameObject, extra.In, out var found) || !found.TryGetComponent<TlTargets>(out var holder))
            {
                Debug.LogError($"Tl Targets: {name} spawns with {extra.Prefab.name}, but the object that should hold it was not found.", this);
                return;
            }
            holder.SpawnHeld(extra.Prefab, extra.As, gameObject, extra.Position, Quaternion.Euler(extra.Rotation));
        }
    }
}
