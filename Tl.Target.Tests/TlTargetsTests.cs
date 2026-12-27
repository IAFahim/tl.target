using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Tl.Targeting.Tests
{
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
        public void PartUsesTheWholeForWhatItLeavesEmpty()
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
            Assert.IsTrue(bow.TryGet(TargetRole.Target, out wolf));
            Assert.AreSame(archer.Target, wolf);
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
    }
}
