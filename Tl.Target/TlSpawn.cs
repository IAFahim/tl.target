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
                spawned.transform.SetParent(parent, true);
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
