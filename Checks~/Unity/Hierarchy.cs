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

    public readonly struct EntityId
    {
        readonly int id;
        public EntityId(int id) => this.id = id;
        public static bool operator ==(EntityId a, EntityId b) => a.id == b.id;
        public static bool operator !=(EntityId a, EntityId b) => a.id != b.id;
        public override bool Equals(object other) => other is EntityId entity && this == entity;
        public override int GetHashCode() => id;
    }

    public partial class GameObject
    {
        public EntityId GetEntityId() => new EntityId(GetInstanceID());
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
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public class BeginSimulationEntityCommandBufferSystem : ComponentSystemGroup { }
}
