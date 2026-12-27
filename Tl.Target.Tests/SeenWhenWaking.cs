using UnityEngine;

namespace Tl.Targeting.Tests
{
    public sealed class SeenWhenWaking : MonoBehaviour
    {
        public GameObject OwnerInAwake;
        public GameObject TargetInOnEnable;
        public int Awakes;

        void Awake()
        {
            Awakes++;
            TlTargets.TryGet(gameObject, TargetRole.Owner, out OwnerInAwake);
        }

        void OnEnable() => TlTargets.TryGet(gameObject, TargetRole.Target, out TargetInOnEnable);
    }
}
