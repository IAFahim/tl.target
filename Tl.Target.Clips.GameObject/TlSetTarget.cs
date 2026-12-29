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
            var key = new SetTargetOrder { Clip = clip, ClipStart = (ushort)(tick - within) }.Key;
            foreach (var change in changes)
                if (change.Clip == key) return;
            changes.Add(new Change(clip, key, tick, gameObject));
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

            public readonly uint Clip;
            public readonly int Began;

            readonly TlTargets on;
            readonly TargetRole role;
            GameObject before;

            public Change(in SetTargetClip clip, uint key, int tick, GameObject self)
            {
                Clip = key;
                Began = tick;
                role = (TargetRole)clip.Role;
                if (!TlTargets.TryGet(self, clip.On, out var found) || !found.TryGetComponent<TlTargets>(out var targets)) return;
                if (!TlTargets.TryChoose(self, clip.To, out var to) && clip.To.Route != Route.To(TargetRole.None)) return;
                on = targets;
                before = on.Stored(role);
                all.GetOrCreateValue(on).Add(this);
                on.Store(role, to);
            }

            public void Undo()
            {
                if (!TryLeave(out var changes, out var index)) return;
                var later = changes.FindIndex(index, one => one.role == role);
                if (later >= 0) changes[later].before = before;
                else if (on != null) on.Store(role, before);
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
