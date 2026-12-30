using System;
using System.Collections.Generic;
using Tl.Unity;
using UnityEngine;

namespace Tl.Targeting.Clips
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Move To")]
    public sealed class TlMoveTo : TlBinding<MoveToClip>
    {
        const int MostPast = 800;
        const int LeftOutAtOnce = 200;

        struct Run
        {
            public uint Clip;
            public int Length;
            public int Number;
            public int Tick;
            public bool Picked;
            public bool Over;
            public bool KnowsPlace;
            public GameObject Held;
            public Route Selected;
            public Vector3 LastPlace;

            public readonly bool Knows(in Run other)
                => Picked == other.Picked && Over == other.Over && KnowsPlace == other.KnowsPlace && ReferenceEquals(Held, other.Held) && Selected == other.Selected && LastPlace.Equals(other.LastPlace);
        }

        struct Change
        {
            public int Tick;
            public bool Began;
            public Run Was;
        }

        readonly List<Run> runs = new List<Run>();
        readonly List<Change> changes = new List<Change>();
        readonly List<(int Tick, Vector3 Was)> places = new List<(int Tick, Vector3 Was)>();
        Vector3 placeBeforePreview;
        bool previewing;
        int last = -1;
        int replayed = -1;
        int begun;

        protected override void Apply(in MoveToClip clip, int tick, int within, int length)
        {
            if (tick <= replayed) return;
            last = tick;
            if (!Application.isPlaying && !previewing)
            {
                previewing = true;
                placeBeforePreview = transform.localPosition;
            }
            var at = Continue(clip, tick, within, length, out var isNew);
            var was = runs[at];
            var run = was;
            run.Tick = tick;
            var ticks = isNew ? 1 : tick - was.Tick;
            if (TryFind(clip.To, ref run, out var target))
            {
                if (!target.transform.IsChildOf(transform))
                {
                    var place = target.transform.position;
                    if (clip.FinishAtLastPlace) (run.LastPlace, run.KnowsPlace) = (place, true);
                    Step(clip, place, ticks);
                }
            }
            else if (run.KnowsPlace) Step(clip, run.LastPlace, ticks);
            runs[at] = run;
            if (Application.isPlaying && (isNew || !run.Knows(was))) Remember(changes, new Change { Tick = tick, Began = isNew, Was = was });
        }

        public override void ResetState()
        {
            Forget();
            if (!previewing) return;
            previewing = false;
            transform.localPosition = placeBeforePreview;
        }

        internal override void ReturnTo(int tick)
        {
            if (Application.isPlaying) GoBackTo(tick);
            else ResetState();
        }

        internal override void ReplayTo(int tick)
        {
            if (Application.isPlaying) GoBackTo(tick);
        }

        internal override void ReleaseState()
        {
            if (!Application.isPlaying) ResetState();
        }

        internal override void EndState()
        {
            if (Application.isPlaying) Forget();
        }

        void OnDisable()
        {
            if (Application.isPlaying) runs.Clear();
            else ResetState();
        }

        void Forget()
        {
            runs.Clear();
            changes.Clear();
            places.Clear();
            last = replayed = -1;
            begun = 0;
        }

        void GoBackTo(int tick)
        {
            replayed = last = Math.Min(tick, last);
            for (var i = places.Count - 1; i >= 0 && places[i].Tick > tick; i--)
            {
                transform.localPosition = places[i].Was;
                places.RemoveAt(i);
            }
            for (var i = changes.Count - 1; i >= 0 && changes[i].Tick > tick; i--)
            {
                var change = changes[i];
                changes.RemoveAt(i);
                for (var at = runs.Count - 1; at >= 0; at--)
                {
                    if (runs[at].Number != change.Was.Number) continue;
                    if (change.Began) runs.RemoveAt(at);
                    else runs[at] = change.Was;
                    break;
                }
            }
            for (var i = 0; i < runs.Count; i++)
            {
                var run = runs[i];
                run.Tick = Math.Min(run.Tick, tick);
                runs[i] = run;
            }
        }

        static void Remember<T>(List<T> past, T change)
        {
            if (past.Count == MostPast) past.RemoveRange(0, LeftOutAtOnce);
            past.Add(change);
        }

        int Continue(in MoveToClip clip, int tick, int within, int length, out bool isNew)
        {
            var key = new MoveToOrder { Route = clip.To.Route, Else = clip.To.Else, Take = clip.To.Take, FinishAtLastPlace = clip.FinishAtLastPlace, ClipStart = (ushort)(tick - within) }.Key;
            isNew = false;
            for (var i = 0; i < runs.Count; i++)
                if (runs[i].Clip == key && runs[i].Length == length && runs[i].Tick < tick) return i;
            isNew = true;
            runs.Add(new Run { Clip = key, Length = length, Number = begun++ });
            return runs.Count - 1;
        }

        void Step(in MoveToClip clip, Vector3 place, int ticks)
        {
            var here = transform.position;
            var way = place - here;
            var distance = way.magnitude;
            var travel = clip.Speed * ticks / TickRate;
            var length = Mathf.Min(travel, distance - clip.StopAt);
            var wideDistance = MoveToMath.NeedsWideDistance(distance, way.x, way.y, way.z);
            if (!wideDistance && !(length > 0f)) return;
            var fraction = wideDistance ? 0f : length / distance;
            if (wideDistance || fraction < MoveToMath.NormalFraction)
            {
                if (!MoveToMath.TryWideStep(here.x, here.y, here.z, place.x, place.y, place.z, travel, clip.StopAt, out var x, out var y, out var z)) return;
                var step = new Vector3(x, y, z);
                if (step.Equals(Vector3.zero)) return;
                var moved = here + step;
                if (!MoveToMath.Finite(moved.x, moved.y, moved.z)) return;
                if (Application.isPlaying) Remember(places, (last, transform.localPosition));
                transform.position = moved;
                return;
            }
            if (Application.isPlaying) Remember(places, (last, transform.localPosition));
            transform.position += way * fraction;
        }

        bool TryFind(in Choice choice, ref Run run, out GameObject target)
        {
            if (choice.Take == Take.Follow) return TlTargets.TryChoose(gameObject, choice, out target);
            target = null;
            if (!run.Picked) run.Picked = TlTargets.TryChoose(gameObject, choice, out run.Held, out run.Selected);
            if (!run.Picked || run.Over) return false;
            if (run.Held == null || !run.Held.activeInHierarchy)
            {
                run.Over = true;
                return false;
            }
            target = run.Held;
            return (!run.Selected.IsSelf && !run.Selected.IsAimed) || target == gameObject || !TlTargets.IsUntargetable(target);
        }
    }
}
