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
    }
}
