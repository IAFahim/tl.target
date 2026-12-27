using UnityEngine;

namespace Tl.Targeting
{
    public static class TlSpawn
    {
        public static TlTargets Spawn(this TlTargets spawner, TlTargets prefab, Vector3 position, Quaternion rotation, GameObject newTarget = null, Transform parent = null)
        {
            var asleep = new GameObject("Tl Spawn");
            asleep.SetActive(false);
            asleep.transform.SetParent(spawner.transform, false);
            asleep.transform.SetParent(null, false);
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
                if (Application.isPlaying) Object.Destroy(asleep);
                else Object.DestroyImmediate(asleep);
            }
        }
    }
}
