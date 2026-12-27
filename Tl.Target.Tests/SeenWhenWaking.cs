using UnityEngine;

namespace Tl.Targeting.Tests
{
    public sealed class SeenWhenWaking : MonoBehaviour
    {
        public GameObject OwnerInAwake;
        public GameObject TargetInOnEnable;
        public Vector3 PositionInAwake;
        public int Awakes;

        void Awake()
        {
            Awakes++;
            PositionInAwake = transform.position;
            TlTargets.TryGet(gameObject, TargetRole.Owner, out OwnerInAwake);
        }

        void OnEnable() => TlTargets.TryGet(gameObject, TargetRole.Target, out TargetInOnEnable);
    }
}
