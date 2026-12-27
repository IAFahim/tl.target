namespace UnityEngine
{
    public partial class Component
    {
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();

        public T GetComponentInParent<T>(bool includeInactive) where T : class
        {
            for (var at = transform; at != null; at = at.parent)
                if (at.gameObject.GetComponent<T>() is T found) return found;
            return null;
        }
    }

    public partial class GameObject
    {
        Transform made;
        public Transform transform => made ??= new Transform { gameObject = this };
    }

    public sealed class Transform : Component
    {
        public Transform parent { get; private set; }
        public void SetParent(Transform above) => parent = above;
    }
}

namespace Unity.Entities
{
    public class BeginSimulationEntityCommandBufferSystem : ComponentSystemGroup { }
}
