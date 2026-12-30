using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Tl.Targeting.Tests
{
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TlTargetsTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        GameObject Make(string name)
        {
            var created = new GameObject(name);
            made.Add(created);
            return created;
        }

        [TearDown]
        public void DestroyEverything()
        {
            foreach (var created in made)
                if (created != null) Object.DestroyImmediate(created);
            made.Clear();
        }

        [Test]
        public void SelfIsTheRoleOfAnythingSavedWithoutOne() => Assert.AreEqual(TargetRole.Self, default(TargetRole));

        [Test]
        public void EachRoleFindsItsOwnObject()
        {
            var arrow = Make("Arrow");
            var targets = arrow.AddComponent<TlTargets>();
            targets.Owner = Make("Archer");
            targets.Source = Make("Turret");
            targets.Target = Make("Wolf");
            targets.Custom = Make("Banner");

            Assert.IsTrue(targets.TryGet(TargetRole.Self, out var self));
            Assert.IsTrue(targets.TryGet(TargetRole.Owner, out var owner));
            Assert.IsTrue(targets.TryGet(TargetRole.Source, out var source));
            Assert.IsTrue(targets.TryGet(TargetRole.Target, out var target));
            Assert.IsTrue(targets.TryGet(TargetRole.Custom, out var custom));
            Assert.AreSame(arrow, self);
            Assert.AreSame(targets.Owner, owner);
            Assert.AreSame(targets.Source, source);
            Assert.AreSame(targets.Target, target);
            Assert.AreSame(targets.Custom, custom);
        }

        [Test]
        public void NoneEmptyAndUnknownRolesFindNothing()
        {
            var targets = Make("Arrow").AddComponent<TlTargets>();
            foreach (var role in new[] { TargetRole.None, TargetRole.Owner, TargetRole.Source, TargetRole.Target, TargetRole.Custom, (TargetRole)200 })
            {
                Assert.IsFalse(targets.TryGet(role, out var found), role.ToString());
                Assert.IsTrue(ReferenceEquals(found, null), role.ToString());
            }
        }

        [Test]
        public void DestroyedTargetIsNotFound()
        {
            var targets = Make("Arrow").AddComponent<TlTargets>();
            targets.Target = Make("Wolf");
            Object.DestroyImmediate(targets.Target);

            Assert.IsFalse(targets.TryGet(TargetRole.Target, out var found));
            Assert.IsTrue(ReferenceEquals(found, null));
        }

        [Test]
        public void ObjectWithoutTargetsStillFindsItself()
        {
            var crate = Make("Crate");

            Assert.IsTrue(TlTargets.TryGet(crate, TargetRole.Self, out var self));
            Assert.AreSame(crate, self);
            Assert.IsFalse(TlTargets.TryGet(crate, TargetRole.Target, out _));
            Assert.IsFalse(TlTargets.TryGet(null, TargetRole.Self, out _));
        }

        [Test]
        public void ArrowRemembersWhoShotItAndKeepsTheTarget()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");
            archer.Custom = Make("Banner");
            var arrow = Make("Arrow").AddComponent<TlTargets>();

            arrow.SpawnedBy(archer);

            Assert.AreSame(archer.gameObject, arrow.Owner);
            Assert.AreSame(archer.gameObject, arrow.Source);
            Assert.AreSame(archer.Target, arrow.Target);
            Assert.AreSame(archer.Custom, arrow.Custom);
        }

        [Test]
        public void SplinterKeepsTheFirstOwnerAndTakesTheNewTarget()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");
            var arrow = Make("Arrow").AddComponent<TlTargets>();
            arrow.SpawnedBy(archer);
            var splinter = Make("Splinter").AddComponent<TlTargets>();
            var bear = Make("Bear");

            splinter.SpawnedBy(arrow, bear);

            Assert.AreSame(archer.gameObject, splinter.Owner);
            Assert.AreSame(arrow.gameObject, splinter.Source);
            Assert.AreSame(bear, splinter.Target);
        }

        [Test]
        public void PrefabKeepsWhatItAlreadyNames()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");
            archer.Custom = Make("Banner");
            var arrow = Make("Arrow").AddComponent<TlTargets>();
            var bear = arrow.Target = Make("Bear");
            var flag = arrow.Custom = Make("Flag");

            arrow.SpawnedBy(archer);

            Assert.AreSame(bear, arrow.Target);
            Assert.AreSame(flag, arrow.Custom);
        }

        [Test]
        public void AimAtChoosesWhomToAimAtFromTheSpawnersSide()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Owner = Make("Captain");
            archer.Target = Make("Wolf");

            GameObject Aim(TargetRole role)
            {
                var spawned = Make("Spawned").AddComponent<TlTargets>();
                spawned.AimAt = role;
                spawned.SpawnedBy(archer);
                return spawned.Target;
            }

            Assert.AreSame(archer.Target, Aim(TargetRole.Target));
            Assert.AreSame(archer.gameObject, Aim(TargetRole.Self));
            Assert.AreSame(archer.Owner, Aim(TargetRole.Owner));
            Assert.IsTrue(Aim(TargetRole.None) == null);
        }

        [Test]
        public void PartUsesTheWholeForWhatItLeavesEmptyButNotForWhatItLost()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            var hand = Make("Hand");
            var bow = Make("Bow").AddComponent<TlTargets>();
            hand.transform.SetParent(archer.transform);
            bow.transform.SetParent(hand.transform);

            Assert.IsFalse(bow.TryGet(TargetRole.Target, out _));
            Assert.IsTrue(bow.TryGet(TargetRole.Owner, out var owner));
            Assert.AreSame(archer.gameObject, owner);
            Assert.IsFalse(archer.TryGet(TargetRole.Owner, out _));

            archer.Target = Make("Wolf");
            Assert.IsTrue(bow.TryGet(TargetRole.Target, out var wolf));
            Assert.AreSame(archer.Target, wolf);

            bow.Target = Make("Bear");
            Assert.IsTrue(bow.TryGet(TargetRole.Target, out var bear));
            Assert.AreSame(bow.Target, bear);

            Object.DestroyImmediate(bow.Target);
            Assert.AreEqual(Answer.Lost, bow.Walk(TargetRole.Target, out _));
            Assert.IsTrue(bow.TryChoose(new Choice { Route = TargetRole.Target, Else = Route.To(TargetRole.Whole).Then(TargetRole.Target) }, out var instead));
            Assert.AreSame(archer.Target, instead);
        }

        [Test]
        public void ArrowShotByAPartBelongsToTheWhole()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");
            var bow = Make("Bow").AddComponent<TlTargets>();
            bow.transform.SetParent(archer.transform);
            var arrow = Make("Arrow").AddComponent<TlTargets>();

            arrow.SpawnedBy(bow);

            Assert.AreSame(archer.gameObject, arrow.Owner);
            Assert.AreSame(bow.gameObject, arrow.Source);
            Assert.AreSame(archer.Target, arrow.Target);
        }

        [Test]
        public void TurretDoesNotTakeTheCreditOfItsDestroyedArcher([Values(false, true)] bool shotByAPart)
        {
            var archer = Make("Archer");
            var turret = Make("Turret").AddComponent<TlTargets>();
            var barrel = Make("Barrel").AddComponent<TlTargets>();
            barrel.transform.SetParent(turret.transform);
            turret.Owner = archer;
            Object.DestroyImmediate(archer);
            var arrow = Make("Arrow").AddComponent<TlTargets>();

            arrow.SpawnedBy(shotByAPart ? barrel : turret);

            Assert.IsTrue(ReferenceEquals(archer, arrow.Owner));
            Assert.IsFalse(arrow.TryGet(TargetRole.Owner, out _));
        }

        [Test]
        public void ReusedArrowForgetsItsLastShot()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");
            archer.Custom = Make("Banner");
            var arrow = Make("Arrow").AddComponent<TlTargets>();
            var seeker = Make("Seeker").AddComponent<TlTargets>();
            var own = seeker.Target = Make("Own");
            arrow.SpawnedBy(archer);
            seeker.SpawnedBy(archer, Make("Other"));
            archer.Target = Make("Bear");
            archer.Custom = Make("Flag");

            arrow.SpawnedBy(archer);
            seeker.SpawnedBy(archer);

            Assert.AreSame(archer.Target, arrow.Target);
            Assert.AreSame(archer.Custom, arrow.Custom);
            Assert.AreSame(own, seeker.Target);
        }

        static readonly TargetName Hand = TargetName.Make(1), Leg = TargetName.Make(2), Grip = TargetName.Make(3);

        TlTargets MakePart(string name, TlTargets whole, TargetName called = null)
        {
            var part = Make(name).AddComponent<TlTargets>();
            part.Name = called;
            if (whole != null) part.transform.SetParent(whole.transform);
            return part;
        }

        static GameObject Go(TlTargets self, Route route) => self.TryGet(route, out var found) ? found : null;

        [Test]
        public void LegFindsItsOwnTargetThePlayersAndTheHands()
        {
            var player = MakePart("Player", null);
            var hand = MakePart("Hand", player, Hand);
            var leg = MakePart("Leg", player, Leg);
            var finger = MakePart("Finger", hand);
            var boss = MakePart("Boss", null);
            var sword = Make("Sword");
            var boot = Make("Boot");
            player.Target = boss.gameObject;
            boss.Target = player.gameObject;
            hand.Target = sword;
            leg.Target = boot;

            Assert.AreSame(boot, Go(leg, TargetRole.Target));
            Assert.AreSame(boss.gameObject, Go(leg, Route.To(TargetRole.Whole).Then(TargetRole.Target)));
            Assert.AreSame(sword, Go(leg, Route.To(Hand.Step).Then(TargetRole.Target)));
            Assert.AreSame(sword, Go(finger, TargetRole.Target));
            Assert.AreSame(player.gameObject, Go(finger, TargetRole.Whole));
            Assert.AreSame(player.gameObject, Go(player, Route.To(TargetRole.Target).Then(TargetRole.Target)));
        }

        [Test]
        public void PickedUpThingIsFoundInTheGripAndTheNewestWins()
        {
            var player = MakePart("Player", null);
            var hand = MakePart("Hand", player, Hand);
            var leg = MakePart("Leg", player, Leg);
            var boss = MakePart("Boss", null);
            var sword = MakePart("Sword", null);
            var axe = MakePart("Axe", null);
            var grip = Route.To(Hand.Step).Then(Grip.Step);
            Assert.AreEqual(Answer.Empty, leg.Walk(grip, out _));

            Assert.IsTrue(hand.Attach(sword, Grip));
            Assert.AreSame(sword.gameObject, Go(leg, grip));
            Assert.AreSame(player.gameObject, sword.Owner);
            Assert.IsTrue(hand.Attach(axe, Grip));
            Assert.AreSame(axe.gameObject, Go(leg, grip));
            axe.gameObject.SetActive(false);
            Assert.AreSame(sword.gameObject, Go(leg, grip));
            axe.Detach();

            Assert.IsTrue(boss.Attach(sword, Grip));
            Assert.AreEqual(Answer.Empty, leg.Walk(grip, out _));
            Assert.AreSame(sword.gameObject, Go(boss, Route.To(Grip.Step)));
            Assert.IsFalse(sword.Attach(boss));
            Assert.IsFalse(sword.Attach(sword));
        }

        [Test]
        public void DetachedNamedPartCanDieWithoutHidingTheLiveAncestor()
        {
            var player = MakePart("Player", null);
            var hand = MakePart("Hand", player, Hand);
            var fallback = MakePart("Fallback", player, Grip);
            var original = MakePart("Original", hand, Grip);
            var route = Route.To(Grip.Step);
            Assert.AreSame(original.gameObject, Go(hand, route));

            original.Detach();
            Assert.AreSame(fallback.gameObject, Go(hand, route));
            Assert.IsTrue(hand.Attach(original));
            Assert.AreSame(original.gameObject, Go(hand, route));
            original.Detach();
            Assert.AreSame(fallback.gameObject, Go(hand, route));

            Object.DestroyImmediate(original.gameObject);
            Assert.AreSame(fallback.gameObject, Go(hand, route));
            var replacement = MakePart("Replacement", null);
            Assert.IsTrue(hand.Attach(replacement));
            Assert.IsNull(replacement.Name);
            Assert.AreSame(fallback.gameObject, Go(hand, route));
        }

        [Test]
        public void KilledPlayerDropsWhatStaysWithWhatThatHolds()
        {
            var player = MakePart("Player", null);
            var hand = MakePart("Hand", player, Hand);
            var hat = MakePart("Hat", null);
            var sword = MakePart("Sword", null);
            var gem = MakePart("Gem", null);
            sword.DropOnDeath = true;
            gem.DropOnDeath = true;
            player.Attach(hat);
            hand.Attach(sword, Grip);
            sword.Attach(gem);

            player.DropWhatStays();

            Assert.IsNull(sword.Whole);
            Assert.AreSame(sword, gem.Whole);
            Assert.AreSame(player, hat.Whole);
            Assert.AreEqual(Answer.Empty, hand.Walk(Route.To(Grip.Step), out _));
        }

        [Test]
        public void NobodyAimsAtSomethingUntargetable()
        {
            var healer = MakePart("Healer", null);
            var head = MakePart("Head", healer);
            var tank = MakePart("Tank", null);
            var boss = MakePart("Boss", null);
            var pet = MakePart("Pet", null);
            healer.Target = tank.gameObject;
            boss.Target = head.gameObject;
            pet.Owner = healer.gameObject;
            healer.Untargetable = true;

            Assert.AreEqual(Answer.Lost, boss.Walk(TargetRole.Target, out _));
            Assert.AreEqual(Answer.Lost, boss.Walk(Route.To(TargetRole.Target).Then(TargetRole.Whole), out _));
            Assert.AreSame(tank.gameObject, Go(pet, Route.To(TargetRole.Owner).Then(TargetRole.Target)));
        }

        [Test]
        public void ElseNeverAnswersYourselfUnlessYouPickMe()
        {
            var boss = MakePart("Boss", null);

            Assert.IsFalse(boss.TryChoose(new Choice { Route = TargetRole.Target }, out _));
            Assert.IsFalse(boss.TryChoose(new Choice { Route = TargetRole.Target, Else = TargetRole.Whole }, out _));
            Assert.IsTrue(boss.TryChoose(new Choice { Route = TargetRole.Target, Else = TargetRole.Me }, out var me));
            Assert.AreSame(boss.gameObject, me);
        }
    }
}
