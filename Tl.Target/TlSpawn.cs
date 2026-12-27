using UnityEngine;

namespace Tl.Targeting
{
    public static class TlSpawn
    {
        public static TlTargets Spawn(this TlTargets spawner, TlTargets prefab, Vector3 position, Quaternion rotation, GameObject newTarget = null, Transform parent = null)
        {
            var asleep = Asleep(spawner);
            try
            {
                var spawned = Object.Instantiate(prefab, position, rotation, asleep.transform);
                spawned.SpawnedBy(spawner, newTarget);
                if (parent != null)
                    spawned.transform.SetLocalPositionAndRotation(parent.InverseTransformPoint(position), Quaternion.Inverse(parent.rotation) * rotation);
                spawned.transform.SetParent(parent, false);
                return spawned;
            }
            finally
            {
                Drop(asleep);
            }
        }

        internal static void SpawnHeld(this TlTargets holder, TlTargets prefab, TargetName grip, GameObject source, Vector3 position, Quaternion rotation)
        {
            var asleep = Asleep(holder);
            try
            {
                var held = Object.Instantiate(prefab, asleep.transform);
                held.Source = source;
                holder.Hold(held, grip);
                held.transform.SetLocalPositionAndRotation(position, rotation);
                held.transform.SetParent(holder.transform, false);
            }
            finally
            {
                Drop(asleep);
            }
        }

        static GameObject Asleep(TlTargets spawner)
        {
            var asleep = new GameObject("Tl Spawn");
            asleep.SetActive(false);
            asleep.transform.SetParent(spawner.transform, false);
            asleep.transform.SetParent(null, false);
            return asleep;
        }

        static void Drop(GameObject asleep)
        {
            if (Application.isPlaying) Object.Destroy(asleep);
            else Object.DestroyImmediate(asleep);
        }
    }
}
