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

        public void GetComponentsInChildren<T>(bool includeInactive, System.Collections.Generic.List<T> found) where T : class
        {
            found.Clear();
            transform.Collect(found);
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
        bool inactive;
        public Transform transform => made ??= new Transform { gameObject = this };
        public bool activeInHierarchy => !inactive && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public void SetActive(bool active) => inactive = !active;
    }

    public sealed class Transform : Component
    {
        readonly System.Collections.Generic.List<Transform> children = new System.Collections.Generic.List<Transform>();
        public Transform parent { get; private set; }

        public void SetParent(Transform above) => SetParent(above, true);

        public void SetParent(Transform above, bool worldPositionStays)
        {
            parent?.children.Remove(this);
            parent = above;
            above?.children.Add(this);
        }

        public bool IsChildOf(Transform other)
        {
            for (var at = this; at != null; at = at.parent)
                if (at == other) return true;
            return false;
        }

        internal void Collect<T>(System.Collections.Generic.List<T> found) where T : class
        {
            if (gameObject.GetComponent<T>() is T own) found.Add(own);
            foreach (var child in children)
                if (child.gameObject != null) child.Collect(found);
        }
    }

}
