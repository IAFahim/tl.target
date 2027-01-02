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
            var last = changes.Count - 1;
            if (last >= 0)
            {
                var latest = changes[last];
                if (latest.ClipStart == start && latest.Matches(clip)) return;
                for (var i = 0; i < last; i++)
                {
                    var change = changes[i];
                    if (change.ClipStart == start && change.Matches(clip)) return;
                }
            }
            changes.Add(Change.Create(clip, start, tick, gameObject));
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

        class Change
        {
            [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            static readonly ConditionalWeakTable<TlTargets, List<Change>> all = new ConditionalWeakTable<TlTargets, List<Change>>();

            public readonly int Began;

            public readonly int ClipStart;
            readonly ushort receiver;
            readonly ushort route;
            readonly ushort fallback;
            readonly Take take;
            readonly TargetRole role;
            readonly TlTargets on;
            GameObject before;

            public static Change Create(in SetTargetClip clip, int start, int tick, GameObject self)
                => (clip.On.Steps | clip.To.Route.Steps | clip.To.Else.Steps) <= ushort.MaxValue
                    ? new Change(clip, start, tick, self)
                    : new LongRoute(clip, start, tick, self);

            Change(in SetTargetClip clip, int start, int tick, GameObject self)
            {
                Began = tick;
                ClipStart = start;
                receiver = unchecked((ushort)clip.On.Steps);
                route = unchecked((ushort)clip.To.Route.Steps);
                fallback = unchecked((ushort)clip.To.Else.Steps);
                take = clip.To.Take;
                role = (TargetRole)clip.Role;
                if (!TlTargets.TryGet(self, clip.On, out var found) || !found.TryGetComponent<TlTargets>(out var targets)) return;
                if (!TlTargets.TryChoose(self, clip.To, out var to) && clip.To.Route != Route.To(TargetRole.None)) return;
                on = targets;
                before = on.Stored(role);
                all.GetOrCreateValue(on).Add(this);
                on.Store(role, to);
            }

            public bool Matches(in SetTargetClip clip)
                => role == (TargetRole)clip.Role && take == clip.To.Take && RoutesMatch(clip);

            protected virtual bool RoutesMatch(in SetTargetClip clip)
                => receiver == clip.On.Steps && route == clip.To.Route.Steps && fallback == clip.To.Else.Steps;

            sealed class LongRoute : Change
            {
                readonly Route fullReceiver;
                readonly Route fullRoute;
                readonly Route fullFallback;

                public LongRoute(in SetTargetClip clip, int start, int tick, GameObject self) : base(clip, start, tick, self)
                {
                    fullReceiver = clip.On;
                    fullRoute = clip.To.Route;
                    fullFallback = clip.To.Else;
                }

                protected override bool RoutesMatch(in SetTargetClip clip)
                    => fullReceiver == clip.On && fullRoute == clip.To.Route && fullFallback == clip.To.Else;
            }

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
