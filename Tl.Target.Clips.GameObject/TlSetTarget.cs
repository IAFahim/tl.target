using System.Collections.Generic;
using Tl.Unity;
using UnityEngine;

namespace Tl.Targeting.Clips
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Set Target")]
    public sealed class TlSetTarget : TlBinding<SetTargetClip>
    {
        struct Change
        {
            public TlTargets On;
            public TargetRole Role;
            public GameObject Before;
        }

        readonly List<(int, SetTargetClip)> started = new List<(int, SetTargetClip)>();
        readonly List<Change> previewed = new List<Change>();

        protected override void Apply(in SetTargetClip clip, int tick, int within, int length)
        {
            var start = (tick - within, clip);
            if (started.Contains(start)) return;
            started.Add(start);
            var role = (TargetRole)clip.Role;
            if (!TlTargets.TryGet(gameObject, clip.On, out var found) || !found.TryGetComponent<TlTargets>(out var on)) return;
            if (!TlTargets.TryChoose(gameObject, clip.To, out var to) && clip.To.Route != Route.To(TargetRole.None)) return;
            if (!Application.isPlaying) previewed.Add(new Change { On = on, Role = role, Before = on.Stored(role) });
            on.Store(role, to);
        }

        public override void ResetState()
        {
            started.Clear();
            BringBack();
        }

        void OnDisable() => BringBack();

        void BringBack()
        {
            for (var i = previewed.Count - 1; i >= 0; i--)
                if (previewed[i].On != null) previewed[i].On.Store(previewed[i].Role, previewed[i].Before);
            previewed.Clear();
        }
    }
}
