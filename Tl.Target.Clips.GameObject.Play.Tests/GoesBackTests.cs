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

        TlTargets Child(TlTargets parent, ushort step)
        {
            var child = Thing("Part " + step, Vector3.zero);
            child.Name = TargetName.Make((ushort)(step - 15));
            made.Add(child.Name);
            Assert.AreEqual(step, child.Name.Step);
            child.transform.SetParent(parent.transform, false);
            return child;
        }

        [UnityTest]
        public IEnumerator SimultaneousSetTargetTracksKeepTheirOwnRoutes([Values] bool sameKey)
        {
            var actor = Thing("Hero", Vector3.zero, typeof(TlSetTarget));
            var holder = Child(Child(Child(actor, 16), 17), 18);
            var first = Child(holder, 19);
            var second = Child(holder, (ushort)(sameKey ? 0x1013 : 0x1014));
            var branch = Route.To((ushort)16).Then((ushort)17).Then((ushort)18);
            var changed = actor.Source = Thing("Source", Vector3.zero).gameObject;
            var oldFirst = first.Custom = Thing("Old first", Vector3.zero).gameObject;
            var oldSecond = second.Target = Thing("Old second", Vector3.zero).gameObject;
            var a = Set(TargetRole.Source, branch.Then(first.Name.Step));
            a.Role = StoredRole.Custom;
            var b = Set(TargetRole.Source, branch.Then(second.Name.Step));
            Clip(actor, 2, 3, a);
            Clip(actor, 2, 3, b);
            yield return null;

            At(2);
            Assert.AreSame(changed, first.Custom);
            Assert.AreSame(changed, second.Target);
            actor.Source = Thing("Different source", Vector3.zero).gameObject;
            At(4);
            Assert.AreSame(changed, first.Custom);
            Assert.AreSame(changed, second.Target);
            At(1);
            Assert.AreSame(oldFirst, first.Custom);
            Assert.AreSame(oldSecond, second.Target);
        }

        [UnityTest]
        public IEnumerator SetTargetAppliesBothStartsEvenWhenTheirKeysMatch([Values] bool sameKey)
        {
            var secondName = (ushort)(sameKey ? 0x5930 : 0x5931);
            var actor = Thing("Hero", Vector3.zero, typeof(TlSetTarget));
            var holder = Child(actor, 16);
            var first = Child(holder, 17);
            var second = Child(holder, secondName);
            var x = Thing("X", Vector3.zero).gameObject;
            var y = Thing("Y", Vector3.zero).gameObject;
            var oldFirst = Thing("Old first", Vector3.zero).gameObject;
            var oldSecond = Thing("Old second", Vector3.zero).gameObject;
            first.Custom = oldFirst;
            second.Custom = oldSecond;
            actor.Source = x;
            var track = timeline.CreateTrack<TlTrack>(null, "Copy");
            made.Add(track);
            track.Template = new Tl_Targeting_Clips_SetTargetClip_TlData();
            player.SetGenericBinding(track, actor.gameObject);
            void Copy(int tick, ushort name)
            {
                var clip = track.CreateClip<TlClip>();
                made.Add(clip.asset);
                clip.start = tick / 60.0;
                clip.duration = 1 / 60.0;
                var data = Set(TargetRole.Source, Route.To((ushort)16).Then(name));
                data.Role = StoredRole.Custom;
                ((TlClip)clip.asset).Data = data;
            }
            Copy(2, 17);
            Copy(5, secondName);
            yield return null;

            for (var i = 0; i <= 3; i++) At(i);
            Assert.AreSame(x, first.Custom);
            Assert.AreSame(oldSecond, second.Custom);
            actor.Source = y;
            for (var i = 4; i <= 7; i++) At(i);
            Assert.AreSame(x, first.Custom);
            Assert.AreSame(y, second.Custom);
            At(3);
            Assert.AreSame(x, first.Custom);
            Assert.AreSame(oldSecond, second.Custom);
            At(1);
            Assert.AreSame(oldFirst, first.Custom);
            Assert.AreSame(oldSecond, second.Custom);
        }

        [UnityTest]
        public IEnumerator SetTargetResamplingKeepsTheWholeRoute([Values] bool fallback)
        {
            var actor = Thing("Hero", Vector3.zero, typeof(TlSetTarget));
            var source = Thing("Source", Vector3.zero);
            actor.Source = source.gameObject;
            var old = actor.Target = Thing("Old", Vector3.zero).gameObject;
            var first = source.Owner = Thing("First", Vector3.zero).gameObject;
            var route = Route.To(TargetRole.Source).Then(TargetRole.Owner);
            var set = Set(route);
            if (fallback) set.To = new Choice { Route = TargetRole.Custom, Else = route };
            Clip(actor, 2, 3, set);
            yield return null;

            At(2);
            Assert.AreSame(first, actor.Target);
            source.Owner = Thing("Next", Vector3.zero).gameObject;
            At(4);
            Assert.AreSame(first, actor.Target);
            At(1);
            Assert.AreSame(old, actor.Target);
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
        public IEnumerator SetTargetHandsOffOnlyToTheNextWriteOfTheSameRole()
        {
            var receiver = Thing("Receiver", Vector3.zero);
            var original = receiver.Target = Thing("Old target", Vector3.zero).gameObject;
            var other = receiver.Custom = Thing("Old custom", Vector3.zero).gameObject;
            TlTargets Write(string name, int tick, StoredRole role = StoredRole.Target)
            {
                var writer = Thing(name, Vector3.zero, typeof(TlSetTarget));
                writer.Owner = receiver.gameObject;
                var data = Set(TargetRole.Me, TargetRole.Owner);
                data.Role = role;
                Clip(writer, tick, 1, data);
                return writer;
            }
            var earlier = Write("Earlier", 1);
            var removed = Write("Removed", 2);
            var unrelated = Write("Other role", 3, StoredRole.Custom);
            var next = Write("Next", 4);
            var latest = Write("Latest", 5);
            yield return null;

            for (var tick = 0; tick <= 6; tick++) At(tick);
            Assert.AreSame(latest.gameObject, receiver.Target);
            Assert.AreSame(unrelated.gameObject, receiver.Custom);
            removed.GetComponent<TlSetTarget>().ResetState();
            Assert.AreSame(latest.gameObject, receiver.Target);
            latest.GetComponent<TlSetTarget>().ResetState();
            Assert.AreSame(next.gameObject, receiver.Target);
            next.GetComponent<TlSetTarget>().ResetState();
            Assert.AreSame(earlier.gameObject, receiver.Target);
            Assert.AreSame(unrelated.gameObject, receiver.Custom);
            unrelated.GetComponent<TlSetTarget>().ResetState();
            Assert.AreSame(other, receiver.Custom);
            earlier.GetComponent<TlSetTarget>().ResetState();
            Assert.AreSame(original, receiver.Target);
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
