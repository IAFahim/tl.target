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

        [TestCase(3f, 4f, .6f, .8f, false)]
        [TestCase(3f, 4f, .6f, .8f, true)]
        [TestCase(3e20f, 4e20f, .6f, .8f, false)]
        [TestCase(3e20f, 4e20f, .6f, .8f, true)]
        [TestCase(-3e20f, 4e20f, -.6f, .8f, false)]
        [TestCase(-3e20f, 4e20f, -.6f, .8f, true)]
        public void PreviewTakesARepresentableStepTowardFiniteDistantTarget(float x, float y, float dx, float dy, bool locked)
        {
            var target = Thing("Target", 0f);
            target.transform.position = new Vector3(x, y, 0f);
            Assert.AreEqual(x, target.transform.position.x);
            Assert.AreEqual(y, target.transform.position.y);
            var mover = Thing("Mover", 0f, typeof(TlMoveTo));
            mover.Target = target.gameObject;
            Clip(mover, 0, 1, Go(TargetRole.Target, locked ? Take.Lock : Take.Follow));

            At(1);
            Assert.AreEqual(dx * 2f, mover.transform.position.x, .001f);
            Assert.AreEqual(dy * 2f, mover.transform.position.y, .001f);
            Assert.AreEqual(0f, mover.transform.position.z);
            host.Stop();
            Assert.AreEqual(Vector3.zero, mover.transform.position);
        }

        [TestCase(3e-25f, 4e-25f, 0f, 60f, 3e-25f, 4e-25f, 1e-30f)]
        [TestCase(3e-25f, 4e-25f, 1e-25f, 60f, 2.4e-25f, 3.2e-25f, 1e-30f)]
        [TestCase(3e-22f, 4e-22f, 1e-22f, 60f, 2.4e-22f, 3.2e-22f, 1e-28f)]
        [TestCase(3e18f, 4e18f, 0f, 6e-29f, 6e-31f, 8e-31f, 1e-35f)]
        [TestCase(3e18f, 4e18f, 0f, 6e-25f, 6e-27f, 8e-27f, 1e-31f)]
        [TestCase(3e20f, 4e20f, 1e20f, 60f, .6f, .8f, .001f)]
        [TestCase(3e20f, 4e20f, 6e20f, 60f, 0f, 0f, .001f)]
        public void PreviewPreservesFiniteMotionAndStop(float tx, float ty, float stopAt, float speed, float x, float y, float tolerance)
        {
            var target = Thing("Target", 0f);
            target.transform.position = new Vector3(tx, ty, 0f);
            Assert.AreEqual(tx, target.transform.position.x);
            Assert.AreEqual(ty, target.transform.position.y);
            var mover = Thing("Mover", 0f, typeof(TlMoveTo));
            mover.Target = target.gameObject;
            var data = Go(TargetRole.Target, stopAt: stopAt);
            data.Speed = speed;
            Clip(mover, 0, 1, data);
            At(0);
            Assert.AreEqual(x, mover.transform.position.x, tolerance);
            Assert.AreEqual(y, mover.transform.position.y, tolerance);
            Assert.AreEqual(0f, mover.transform.position.z);
            host.Stop();
            Assert.AreEqual(Vector3.zero, mover.transform.position);
        }

        [Test]
        public void PreviewKeepsARepresentableStepWhenTheFiniteEndpointsSubtractToInfinity()
        {
            const float start = 2e38f;
            var target = Thing("Target", -start);
            var mover = Thing("Mover", start, typeof(TlMoveTo));
            Assert.AreEqual(-start, target.transform.position.x);
            Assert.AreEqual(start, mover.transform.position.x);
            mover.Target = target.gameObject;
            var data = Go(TargetRole.Target);
            data.Speed = float.MaxValue;
            Clip(mover, 0, 1, data);
            At(0);
            Assert.AreEqual(start - float.MaxValue / 60f, mover.transform.position.x);
            Assert.AreEqual(0f, mover.transform.position.y);
            Assert.AreEqual(0f, mover.transform.position.z);
            host.Stop();
            Assert.AreEqual(start, mover.transform.position.x);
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

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void LockKeepsTheChosenOwnerRouteWhenHiddenOwnerMoves(bool fallback, bool finish)
        {
            var owner = Thing("Owner", 100f);
            var rival = Thing("Rival", 500f);
            var locked = Thing("Lock", 0f, typeof(TlMoveTo));
            var follows = Thing("Follow", 0f, typeof(TlMoveTo));
            var aimed = Thing("Aimed", 0f, typeof(TlMoveTo));
            locked.Owner = follows.Owner = owner.gameObject;
            aimed.Target = owner.gameObject;
            var lockClip = Go(fallback ? TargetRole.Target : TargetRole.Owner, Take.Lock,
                fallback ? TargetRole.Owner : default);
            var followClip = Go(TargetRole.Owner);
            var aimClip = Go(TargetRole.Target, Take.Lock);
            lockClip.FinishAtLastPlace = followClip.FinishAtLastPlace = aimClip.FinishAtLastPlace = finish;
            Clip(locked, 0, 2, lockClip);
            Clip(follows, 0, 2, followClip);
            Clip(aimed, 0, 2, aimClip);
            At(2);
            Near(3f, locked);
            Near(3f, follows);
            Near(3f, aimed);
            owner.transform.position = new Vector3(-100f, 0f, 0f);
            owner.Untargetable = true;
            locked.Owner = locked.Target = rival.gameObject;
            At(3);
            Near(2f, follows);
            Near(finish ? 4f : 3f, aimed);
            Near(2f, locked);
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
