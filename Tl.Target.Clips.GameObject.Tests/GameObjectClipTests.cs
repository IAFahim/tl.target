using System;
using System.Collections.Generic;
using NUnit.Framework;
using Tl.Generated;
using Tl.Targeting.Editor;
using Tl.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Tl.Targeting.Clips.Tests
{
    public class GameObjectClipTests
    {
        readonly List<Object> made = new List<Object>();
        TimelineAsset timeline;
        PlayableDirector player;
        TlDirector host;

        [SetUp]
        public void MakeStage()
        {
            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 10;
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

        TlTargets Thing(string name, float x, params Type[] receivers)
        {
            var thing = new GameObject(name, receivers);
            made.Add(thing);
            thing.transform.position = new Vector3(x, 0f, 0f);
            return thing.AddComponent<TlTargets>();
        }

        void Clip<T>(TlTargets actor, double start, double seconds, T data) where T : TlClipData, new()
        {
            var track = timeline.CreateTrack<TlTrack>(null, typeof(T).Name);
            made.Add(track);
            track.Template = new T();
            player.SetGenericBinding(track, actor.gameObject);
            var clip = track.CreateClip<TlClip>();
            made.Add(clip.asset);
            clip.start = start;
            clip.duration = seconds;
            ((TlClip)clip.asset).Data = data;
        }

        void At(int tick)
        {
            player.time = tick / 60.0;
            player.Evaluate();
            Assert.IsNull(host.BindingError);
            Assert.AreEqual(tick, host.Tick);
        }

        static Tl_Targeting_Clips_MoveToClip_TlData Go(Route route, Take take = Take.Follow, Route otherwise = default, float stopAt = 0f)
            => new Tl_Targeting_Clips_MoveToClip_TlData { To = new Choice { Route = route, Else = otherwise, Take = take }, Speed = 60f, StopAt = stopAt };

        static void Near(float x, TlTargets thing) => Assert.AreEqual(x, thing.transform.position.x, 0.001f);

        [Test]
        public void MovesStopsInFrontAndGoesHomeAfterThePreview()
        {
            var wolf = Thing("Wolf", 20f);
            var mover = Thing("Mover", 0f, typeof(TlMoveTo));
            mover.Target = wolf.gameObject;
            Clip(mover, 0, 1, Go(default, stopAt: 2f));

            At(9);
            Near(10f, mover);
            At(40);
            Near(18f, mover);
            At(4);
            Near(5f, mover);
            host.Stop();

            Near(0f, mover);
        }

        [Test]
        public void FollowTurnsLockStaysAndElseIsUsedWhenTheTargetIsGone()
        {
            var wolf = Thing("Wolf", 1000f);
            var bear = Thing("Bear", -1000f);
            var follows = Thing("Follows", 0f, typeof(TlMoveTo));
            var locked = Thing("Locked", 0f, typeof(TlMoveTo));
            follows.Target = locked.Target = wolf.gameObject;
            follows.Source = bear.gameObject;
            Clip(follows, 0, 2, Go(TargetRole.Target, Take.Follow, TargetRole.Source));
            Clip(locked, 0, 2, Go(TargetRole.Target, Take.Lock));

            At(9);
            follows.Target = locked.Target = bear.gameObject;
            At(19);
            Near(0f, follows);
            Near(20f, locked);
            wolf.gameObject.SetActive(false);
            follows.Target = wolf.gameObject;
            At(29);

            Near(-10f, follows);
            Near(20f, locked);
        }

        [Test]
        public void LockWaitsWhileItsTargetHides()
        {
            var wolf = Thing("Wolf", 1000f);
            var mover = Thing("Mover", 0f, typeof(TlMoveTo));
            mover.Target = wolf.gameObject;
            Clip(mover, 0, 2, Go(TargetRole.Target, Take.Lock));

            At(9);
            wolf.Untargetable = true;
            At(19);
            Near(10f, mover);
            wolf.Untargetable = false;
            At(29);

            Near(20f, mover);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LockKeepsTheAimPolicyOfTheActuallySelectedRoute(bool initiallyHidden)
        {
            var owner = Thing("Owner", 100f);
            var rival = Thing("Rival", -100f);
            var follows = Thing("Follow owner", 0f, typeof(TlMoveTo));
            var locked = Thing("Lock owner", 0f, typeof(TlMoveTo));
            var fallback = Thing("Lock fallback owner", 0f, typeof(TlMoveTo));
            var aimed = Thing("Lock target", 0f, typeof(TlMoveTo));
            var fallbackAimed = Thing("Lock fallback target", 0f, typeof(TlMoveTo));
            follows.Owner = locked.Owner = fallback.Owner = owner.gameObject;
            aimed.Target = fallbackAimed.Target = owner.gameObject;
            Clip(follows, 0, 2, Go(TargetRole.Owner));
            Clip(locked, 0, 2, Go(TargetRole.Owner, Take.Lock));
            Clip(fallback, 0, 2, Go(TargetRole.Target, Take.Lock, TargetRole.Owner));
            Clip(aimed, 0, 2, Go(TargetRole.Target, Take.Lock));
            Clip(fallbackAimed, 0, 2, Go(TargetRole.Owner, Take.Lock, TargetRole.Target));
            owner.Untargetable = initiallyHidden;
            At(2);
            foreach (var actor in new[] { follows, locked, fallback }) Near(3f, actor);
            var initialAim = initiallyHidden ? 0f : 3f;
            Near(initialAim, aimed);
            Near(initialAim, fallbackAimed);
            fallback.Target = rival.gameObject;
            if (!initiallyHidden) fallbackAimed.Owner = rival.gameObject;
            owner.Untargetable = true;
            At(5);
            foreach (var actor in new[] { follows, locked, fallback }) Near(6f, actor);
            Near(initialAim, aimed);
            Near(initialAim, fallbackAimed);
            owner.Untargetable = false;
            At(8);
            foreach (var actor in new[] { follows, locked, fallback }) Near(9f, actor);
            Near(initialAim + 3f, aimed);
            Near(initialAim + 3f, fallbackAimed);
        }

        [Test]
        public void NothingChasesWhatHangsUnderIt()
        {
            var mover = Thing("Mover", 0f, typeof(TlMoveTo));
            var held = Thing("Held", 50f);
            held.transform.SetParent(mover.transform, true);
            mover.Target = held.gameObject;
            Clip(mover, 0, 1, Go(TargetRole.Target));

            At(20);

            Near(0f, mover);
        }

        [Test]
        public void SetTargetChangesTheRoleOnceAndThePreviewGivesItBack()
        {
            var wolf = Thing("Wolf", 0f);
            var bear = Thing("Bear", 0f);
            var hero = Thing("Hero", 0f, typeof(TlSetTarget));
            hero.Target = wolf.gameObject;
            wolf.Target = bear.gameObject;
            Clip(hero, 0.1, 1, new Tl_Targeting_Clips_SetTargetClip_TlData
            {
                To = new Choice { Route = Route.To(TargetRole.Target).Then(TargetRole.Target) },
                Role = StoredRole.Target
            });

            At(5);
            Assert.AreSame(wolf.gameObject, hero.Target);
            At(30);
            Assert.AreSame(bear.gameObject, hero.Target);
            host.Stop();

            Assert.AreSame(wolf.gameObject, hero.Target);
        }

        [Test]
        public void ANewClipGoesToTheTargetAndStoresItsRoute()
        {
            var data = new Tl_Targeting_Clips_MoveToClip_TlData();
            Assert.AreEqual(5f, data.Speed);
            Assert.AreEqual(1f, data.StopAt);
            Assert.AreEqual(Route.To(TargetRole.Target), data.To.First);
            Assert.AreEqual(StoredRole.Target, new Tl_Targeting_Clips_SetTargetClip_TlData().Role);

            var clip = ScriptableObject.CreateInstance<TlClip>();
            made.Add(clip);
            var hand = TargetName.Make(7);
            made.Add(hand);
            data.To.Route = Route.To(TargetRole.Target).Then(hand.Step);
            data.To.Take = Take.Lock;
            clip.Data = data;
            var copy = Object.Instantiate(clip);
            made.Add(copy);

            var stored = ((Tl_Targeting_Clips_MoveToClip_TlData)copy.Data).To;
            Assert.AreEqual(data.To.Route, stored.Route);
            Assert.AreEqual(Take.Lock, stored.Take);
        }

        [Test]
        public void TheEditorShowsWhereARouteLeads()
        {
            var boss = Thing("Boss", 0f);
            var player = Thing("Player", 0f);
            var leg = Thing("Leg", 0f);
            leg.transform.SetParent(player.transform, true);
            leg.Owner = player.gameObject;
            player.Target = boss.gameObject;
            var route = Route.To(TargetRole.Owner).Then(TargetRole.Target);

            Assert.AreEqual("Leg › Player › Boss", RouteDrawer.Trail(leg.gameObject, route));
            Assert.AreEqual("Leg › Player › Boss › nobody", RouteDrawer.Trail(leg.gameObject, route.Then(TargetRole.Target)));
            boss.Untargetable = true;
            Assert.AreEqual("Leg › Player › Boss (can't be found now)", RouteDrawer.Trail(leg.gameObject, route));
        }

        [Test]
        public void EveryTargetNameGetsItsOwnNumberAndKeepsIt()
        {
            const string folder = "Assets/TlTargetNameTest";
            AssetDatabase.CreateFolder("Assets", "TlTargetNameTest");
            try
            {
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<TargetName>(), folder + "/Hand.asset");
                AssetDatabase.Refresh();
                var hand = AssetDatabase.LoadAssetAtPath<TargetName>(folder + "/Hand.asset");
                var number = hand.Number;
                Assert.AreNotEqual(0, number);

                AssetDatabase.CopyAsset(folder + "/Hand.asset", folder + "/Foot.asset");
                AssetDatabase.Refresh();
                var foot = AssetDatabase.LoadAssetAtPath<TargetName>(folder + "/Foot.asset");

                Assert.AreEqual(number, hand.Number);
                Assert.AreNotEqual(0, foot.Number);
                Assert.AreNotEqual(number, foot.Number);
                Assert.AreEqual("Hand", RouteDrawer.NameOf(hand.Step));
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
