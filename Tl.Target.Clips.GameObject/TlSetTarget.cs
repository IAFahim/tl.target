using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Tl.Unity;
using UnityEngine;

namespace Tl.Targeting.Clips
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Set Target")]
    public sealed class TlSetTarget : TlBinding<SetTargetClip>
    {
        readonly List<Change> changes = new List<Change>();

        protected override void Apply(in SetTargetClip clip, int tick, int within, int length)
        {
            var start = tick - within;
            foreach (var change in changes)
                if (change.Matches(clip, start)) return;
            changes.Add(new Change(clip, start, tick, gameObject));
        }

        public override void ResetState() => UndoAfter(-1);

        internal override void ReturnTo(int tick) => UndoAfter(Application.isPlaying ? tick : -1);

        internal override void ReplayTo(int tick) => ReturnTo(tick);

        internal override void LoopState() => EndState();

        internal override void ReleaseState()
        {
            if (!Application.isPlaying) ResetState();
        }

        internal override void EndState()
        {
            if (Application.isPlaying) Forget();
            else ResetState();
        }

        void OnDisable() => ReleaseState();

        void OnDestroy() => EndState();

        void UndoAfter(int tick)
        {
            for (var i = changes.Count - 1; i >= 0; i--)
            {
                if (changes[i].Began <= tick) continue;
                changes[i].Undo();
                changes.RemoveAt(i);
            }
        }

        void Forget()
        {
            foreach (var change in changes) change.Forget();
            changes.Clear();
        }

        sealed class Change
        {
            [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            static readonly ConditionalWeakTable<TlTargets, List<Change>> all = new ConditionalWeakTable<TlTargets, List<Change>>();

            public readonly int Began;

            readonly int clipStart;
            readonly Route receiver;
            readonly Route route;
            readonly Route fallback;
            readonly Take take;
            readonly TargetRole role;
            readonly TlTargets on;
            GameObject before;

            public Change(in SetTargetClip clip, int start, int tick, GameObject self)
            {
                Began = tick;
                clipStart = start;
                receiver = clip.On;
                route = clip.To.Route;
                fallback = clip.To.Else;
                take = clip.To.Take;
                role = (TargetRole)clip.Role;
                if (!TlTargets.TryGet(self, clip.On, out var found) || !found.TryGetComponent<TlTargets>(out var targets)) return;
                if (!TlTargets.TryChoose(self, clip.To, out var to) && clip.To.Route != Route.To(TargetRole.None)) return;
                on = targets;
                before = on.Stored(role);
                all.GetOrCreateValue(on).Add(this);
                on.Store(role, to);
            }

            public bool Matches(in SetTargetClip clip, int start)
                => clipStart == start && receiver == clip.On && role == (TargetRole)clip.Role
                    && route == clip.To.Route && fallback == clip.To.Else && take == clip.To.Take;

            public void Undo()
            {
                if (!TryLeave(out var changes, out var index)) return;
                for (var i = index; i < changes.Count; i++)
                {
                    if (changes[i].role != role) continue;
                    changes[i].before = before;
                    return;
                }
                if (on != null) on.Store(role, before);
            }

            public void Forget() => TryLeave(out _, out _);

            bool TryLeave(out List<Change> changes, out int index)
            {
                changes = null;
                index = -1;
                if (ReferenceEquals(on, null) || !all.TryGetValue(on, out changes)) return false;
                index = changes.IndexOf(this);
                if (index >= 0) changes.RemoveAt(index);
                return index >= 0;
            }
        }
    }
}
