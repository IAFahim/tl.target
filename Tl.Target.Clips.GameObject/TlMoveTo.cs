using System.Collections.Generic;
using Tl.Unity;
using UnityEngine;

namespace Tl.Targeting.Clips
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Move To")]
    public sealed class TlMoveTo : TlBinding<MoveToClip>
    {
        struct Run
        {
            public int ClipStart;
            public int Tick;
            public bool Picked;
            public bool Over;
            public bool KnowsPlace;
            public GameObject Held;
            public Route Selected;
            public Vector3 LastPlace;
        }

        readonly List<Run> runs = new List<Run>();
        Vector3 placeBeforePreview;
        bool previewing;

        protected override void Apply(in MoveToClip clip, int tick, int within, int length)
        {
            if (!Application.isPlaying && !previewing)
            {
                previewing = true;
                placeBeforePreview = transform.localPosition;
            }
            var run = Continue(tick, tick - within, out var ticks);
            if (TryFind(clip.To, ref run, out var target))
            {
                if (!target.transform.IsChildOf(transform))
                {
                    run.LastPlace = target.transform.position;
                    run.KnowsPlace = true;
                    Step(clip, run.LastPlace, ticks);
                }
            }
            else if (clip.FinishAtLastPlace && run.KnowsPlace) Step(clip, run.LastPlace, ticks);
            runs.Add(run);
        }

        public override void ResetState()
        {
            runs.Clear();
            if (!previewing) return;
            previewing = false;
            transform.localPosition = placeBeforePreview;
        }

        void OnDisable() => ResetState();

        Run Continue(int tick, int clipStart, out int ticks)
        {
            for (var i = 0; i < runs.Count; i++)
            {
                var run = runs[i];
                if (run.ClipStart != clipStart || run.Tick >= tick) continue;
                runs.RemoveAt(i);
                ticks = tick - run.Tick;
                run.Tick = tick;
                return run;
            }
            ticks = 1;
            return new Run { ClipStart = clipStart, Tick = tick };
        }

        void Step(in MoveToClip clip, Vector3 place, int ticks)
        {
            var way = place - transform.position;
            var distance = way.magnitude;
            var length = Mathf.Min(clip.Speed * ticks / TickRate, distance - clip.StopAt);
            if (length > 0f) transform.position += way * (length / distance);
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
            return !run.Selected.IsSelf && !run.Selected.IsAimed || target == gameObject || !TlTargets.IsUntargetable(target);
        }
    }
}
