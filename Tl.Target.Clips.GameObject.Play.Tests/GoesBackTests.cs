using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Tl.Generated;
using Tl.Unity;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Tl.Targeting.Clips.Tests
{
    public sealed class GoesBackTests
    {
        const int Ticks = 50;

        readonly List<Object> made = new List<Object>();
        TimelineAsset timeline;
        PlayableDirector player;
        TlDirector host;

        [SetUp]
        public void MakeStage()
        {
            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 1;
            made.Add(timeline);
            var director = new GameObject("Director");
            made.Add(director);
            player = director.AddComponent<PlayableDirector>();
            player.playOnAwake = false;
            player.timeUpdateMode = DirectorUpdateMode.Manual;
            player.playableAsset = timeline;
            host = director.AddComponent<TlDirector>();
        }

        [TearDown]
        public void Clear()
        {
            for (var i = made.Count - 1; i >= 0; i--)
                if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        TlTargets Thing(string name, Vector3 position, params Type[] receivers)
        {
            var thing = new GameObject(name, receivers);
            made.Add(thing);
            thing.transform.position = position;
            return thing.AddComponent<TlTargets>();
        }

        void Clip<T>(TlTargets actor, int start, int ticks, T data) where T : TlClipData, new()
        {
            var track = timeline.CreateTrack<TlTrack>(null, typeof(T).Name);
            made.Add(track);
            track.Template = new T();
            player.SetGenericBinding(track, actor.gameObject);
            var clip = track.CreateClip<TlClip>();
            made.Add(clip.asset);
            clip.start = start / 60.0;
            clip.duration = ticks / 60.0;
            ((TlClip)clip.asset).Data = data;
        }

        void At(int tick)
        {
            player.time = tick / 60.0;
            player.Evaluate();
            Assert.IsNull(host.BindingError);
            Assert.AreEqual(tick, host.Tick);
        }

        static Tl_Targeting_Clips_MoveToClip_TlData Go(Route route, Take take = Take.Follow, bool finish = false, float speed = 37f)
            => new Tl_Targeting_Clips_MoveToClip_TlData { To = new Choice { Route = route, Take = take }, Speed = speed, StopAt = 0.3f, FinishAtLastPlace = finish };

        static Tl_Targeting_Clips_SetTargetClip_TlData Set(Route to, Route on = default)
            => new Tl_Targeting_Clips_SetTargetClip_TlData { To = new Choice { Route = to }, On = on, Role = StoredRole.Target };

        static string State(TlTargets[] things)
        {
            var said = "";
            foreach (var thing in things)
            {
                var place = thing.transform.localPosition;
                said += $"{thing.name} at {place.x:R} {place.y:R} {place.z:R} targets {(thing.Target == null ? "nobody" : thing.Target.name)}\n";
            }
            return said;
        }

        void ComesBackExactly(params TlTargets[] things)
        {
            var seen = new List<string>();
            void Same(int tick)
            {
                At(tick);
                Assert.AreEqual(seen[tick], State(things), "tick " + tick);
            }
            for (var tick = 0; tick < Ticks; tick++)
            {
                At(tick);
                seen.Add(State(things));
            }
            Assert.AreNotEqual(seen[0], seen[Ticks - 1]);
            for (var tick = Ticks - 1; tick >= 0; tick--) Same(tick);
            for (var tick = 0; tick < Ticks; tick++) Same(tick);
            for (var tick = Ticks - 1; tick >= 0; tick -= 7) Same(tick);
            for (var tick = 0; tick < 30; tick++) Same(tick);
            for (var tick = 29; tick >= 12; tick--) Same(tick);
            for (var tick = 12; tick < Ticks; tick++) Same(tick);
            Same(0);
        }

        [UnityTest]
        public IEnumerator SetTargetGivesBackWhatWasThere()
        {
            var wolf = Thing("Wolf", Vector3.one);
            var bear = Thing("Bear", Vector3.up);
            var hero = Thing("Hero", Vector3.zero, typeof(TlSetTarget));
            hero.Target = wolf.gameObject;
            hero.Custom = bear.gameObject;
            wolf.Target = hero.gameObject;
            Clip(hero, 5, 10, Set(TargetRole.Custom));
            Clip(hero, 8, 10, Set(TargetRole.None));
            Clip(hero, 8, 3, Set(TargetRole.Self));
            Clip(hero, 20, 1, Set(TargetRole.Custom, Route.To(TargetRole.Target)));
            yield return null;
            ComesBackExactly(hero, wolf, bear);
        }

        [UnityTest]
        public IEnumerator TwoWhoSetTheTargetOfOneAreUndoneOneByOne()
        {
            var wolf = Thing("Wolf", Vector3.one);
            var bear = Thing("Bear", Vector3.up, typeof(TlSetTarget));
            var hero = Thing("Hero", Vector3.zero, typeof(TlSetTarget));
            hero.Target = bear.Target = wolf.gameObject;
            Clip(hero, 5, 20, Set(TargetRole.Self, Route.To(TargetRole.Target)));
            Clip(bear, 9, 4, Set(TargetRole.Self, Route.To(TargetRole.Target)));
            yield return null;
            ComesBackExactly(hero, wolf, bear);
        }

        [UnityTest]
        public IEnumerator MoveToGoesBackTheWayItCame([Values] Take take, [Values] bool finish)
        {
            var wolf = Thing("Wolf", new Vector3(17.3f, 2.1f, -5.7f), typeof(TlMoveTo));
            var bear = Thing("Bear", new Vector3(-11.9f, 0.7f, 23.3f), typeof(TlSetTarget));
            var hero = Thing("Hero", new Vector3(0.1f, 0.2f, 0.3f), typeof(TlMoveTo), typeof(TlSetTarget));
            wolf.Target = hero.gameObject;
            hero.Target = wolf.gameObject;
            hero.Custom = bear.gameObject;
            Clip(hero, 3, 25, Go(TargetRole.Target, take, finish));
            Clip(hero, 3, 9, Go(TargetRole.Custom, take, finish, 11f));
            Clip(wolf, 6, 30, Go(TargetRole.Target, take, finish, 23f));
            Clip(hero, 14, 2, Set(TargetRole.Custom));
            Clip(hero, 22, 2, Set(TargetRole.None));
            yield return null;
            ComesBackExactly(hero, wolf, bear);
        }

        [UnityTest]
        public IEnumerator MoveToGoesBackInATurnedParent()
        {
            var wolf = Thing("Wolf", new Vector3(17.3f, 2.1f, -5.7f));
            var parent = Thing("Parent", new Vector3(3.3f, 1.1f, 0.9f));
            var hero = Thing("Hero", new Vector3(0.1f, 0.2f, 0.3f), typeof(TlMoveTo));
            parent.transform.rotation = Quaternion.Euler(10f, 20f, 30f);
            parent.transform.localScale = new Vector3(2f, 3f, 0.7f);
            hero.transform.SetParent(parent.transform, true);
            hero.Target = wolf.gameObject;
            Clip(hero, 3, 40, Go(TargetRole.Target));
            yield return null;
            ComesBackExactly(hero, wolf);
        }
    }
}
