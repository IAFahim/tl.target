using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tl.Targeting.Tests
{
    public sealed class TlSpawnTests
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

        TlTargets MakeGlobal(string who, TargetName targetName, bool wake = true)
        {
            var created = Make(who);
            created.SetActive(false);
            var named = created.AddComponent<TlTargets>();
            named.Name = targetName;
            if (wake) created.SetActive(true);
            return named;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AGlobalGameObjectKeepsItsNameWhileItStillExists(bool disabledOwner)
        {
            var targetName = TargetName.Make((ushort)(disabledOwner ? 32026 : 32024), true);
            var otherName = TargetName.Make((ushort)(disabledOwner ? 32027 : 32025), true);
            targetName.name = "Arena";
            otherName.name = "Relic";
            try
            {
                var asker = Make("Asker").AddComponent<TlTargets>();
                var owner = MakeGlobal("Owner", targetName);
                var neighbor = MakeGlobal("Neighbor", otherName);
                var route = Route.To(targetName.Step);
                var otherRoute = Route.To(otherName.Step);
                Assert.IsTrue(asker.TryGet(route, out var initial));
                Assert.AreSame(owner.gameObject, initial);
                Assert.IsTrue(asker.TryGet(otherRoute, out var other));
                Assert.AreSame(neighbor.gameObject, other);

                if (disabledOwner)
                {
                    owner.gameObject.SetActive(false);
                    Assert.AreEqual(Answer.Lost, asker.Walk(route, out _));
                }

                var claimant = MakeGlobal("Claimant", targetName, false);
                LogAssert.Expect(LogType.Error, $"Tl Targets: {claimant.name} and {owner.name} both have the global name {targetName.name}. Routes find {owner.name}.");
                claimant.gameObject.SetActive(true);
                Assert.IsTrue(claimant.gameObject.activeInHierarchy);
                Assert.AreEqual(disabledOwner ? Answer.Lost : Answer.Found, asker.Walk(route, out var after));
                Assert.AreSame(owner.gameObject, after);
                Assert.AreEqual(!disabledOwner, asker.TryGet(route, out var chosen));
                if (disabledOwner) Assert.IsTrue(ReferenceEquals(chosen, null));
                else Assert.AreSame(owner.gameObject, chosen);

                owner.gameObject.SetActive(true);
                Assert.IsTrue(asker.TryGet(route, out var restored));
                Assert.AreSame(owner.gameObject, restored);
                claimant.gameObject.SetActive(false);
                Assert.IsTrue(asker.TryGet(route, out restored));
                Assert.AreSame(owner.gameObject, restored);
                Object.DestroyImmediate(claimant.gameObject);
                Assert.IsTrue(asker.TryGet(route, out restored));
                Assert.AreSame(owner.gameObject, restored);
                Assert.IsTrue(asker.TryGet(otherRoute, out other));
                Assert.AreSame(neighbor.gameObject, other);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(targetName);
                Object.DestroyImmediate(otherName);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReenabledRenamedGlobalDoesNotReclaimItsPreviousName(bool clearName)
        {
            var targetName = TargetName.Make((ushort)(clearName ? 32036 : 32035), true);
            var grip = TargetName.Make((ushort)(clearName ? 32038 : 32037));
            targetName.name = "Arena";
            grip.name = "Grip";
            try
            {
                var asker = Make("Asker").AddComponent<TlTargets>();
                var holder = Make("Holder").AddComponent<TlTargets>();
                var owner = MakeGlobal("Owner", targetName);
                var route = Route.To(targetName.Step);
                Assert.IsTrue(asker.TryGet(route, out var chosen));
                Assert.AreSame(owner.gameObject, chosen);
                owner.gameObject.SetActive(false);
                Assert.AreEqual(Answer.Lost, asker.Walk(route, out _));
                if (clearName) owner.Name = null;
                else Assert.IsTrue(holder.Attach(owner, grip));
                owner.gameObject.SetActive(true);
                Assert.IsTrue(owner.gameObject.activeInHierarchy);
                Assert.IsFalse(asker.TryGet(route, out chosen));
                Assert.IsTrue(ReferenceEquals(chosen, null));
                var replacement = MakeGlobal("Replacement", targetName);
                Assert.IsTrue(asker.TryGet(route, out chosen));
                Assert.AreSame(replacement.gameObject, chosen);
                if (!clearName)
                {
                    Assert.IsTrue(holder.TryGet(Route.To(grip.Step), out var held));
                    Assert.AreSame(owner.gameObject, held);
                }
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(targetName);
                Object.DestroyImmediate(grip);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnInactiveGlobalGameObjectCanReleaseItsNameByChangingIt(bool clearName)
        {
            var targetName = TargetName.Make((ushort)(clearName ? 32030 : 32029), true);
            var grip = TargetName.Make((ushort)(clearName ? 32032 : 32031));
            targetName.name = "Arena";
            grip.name = "Grip";
            try
            {
                var asker = Make("Asker").AddComponent<TlTargets>();
                var holder = Make("Holder").AddComponent<TlTargets>();
                var owner = MakeGlobal("Owner", targetName);
                var route = Route.To(targetName.Step);
                Assert.IsTrue(asker.TryGet(route, out var initial));
                Assert.AreSame(owner.gameObject, initial);

                owner.gameObject.SetActive(false);
                if (clearName) owner.Name = null;
                else
                {
                    Assert.IsTrue(holder.Attach(owner, grip));
                    Assert.AreSame(grip, owner.Name);
                }
                Assert.IsFalse(owner.gameObject.activeInHierarchy);
                var replacement = MakeGlobal("Replacement", targetName, false);
                replacement.gameObject.SetActive(true);
                Assert.IsTrue(asker.TryGet(route, out var chosen));
                Assert.AreSame(replacement.gameObject, chosen);

                owner.gameObject.SetActive(true);
                Assert.IsTrue(asker.TryGet(route, out chosen));
                Assert.AreSame(replacement.gameObject, chosen);
                if (!clearName)
                {
                    Assert.IsTrue(holder.TryGet(Route.To(grip.Step), out var held));
                    Assert.AreSame(owner.gameObject, held);
                }
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(targetName);
                Object.DestroyImmediate(grip);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AGlobalNameCanBeClaimedAfterItsGameObjectIsDestroyed(bool rejectedBefore)
        {
            var targetName = TargetName.Make((ushort)(rejectedBefore ? 32033 : 32028), true);
            targetName.name = "Arena";
            try
            {
                var asker = Make("Asker").AddComponent<TlTargets>();
                var owner = MakeGlobal("Owner", targetName);
                var route = Route.To(targetName.Step);
                Assert.IsTrue(asker.TryGet(route, out var initial));
                Assert.AreSame(owner.gameObject, initial);

                TlTargets replacement = null;
                if (rejectedBefore)
                {
                    replacement = MakeGlobal("Replacement", targetName, false);
                    LogAssert.Expect(LogType.Error, $"Tl Targets: {replacement.name} and {owner.name} both have the global name {targetName.name}. Routes find {owner.name}.");
                    replacement.gameObject.SetActive(true);
                    Assert.IsTrue(asker.TryGet(route, out var retained));
                    Assert.AreSame(owner.gameObject, retained);
                    replacement.gameObject.SetActive(false);
                }

                Object.DestroyImmediate(owner.gameObject);
                Assert.AreEqual(Answer.Lost, asker.Walk(route, out _));
                Assert.IsFalse(asker.TryGet(route, out var lost));
                Assert.IsTrue(ReferenceEquals(lost, null));

                if (replacement == null) replacement = MakeGlobal("Replacement", targetName, false);
                replacement.gameObject.SetActive(true);
                Assert.IsTrue(asker.TryGet(route, out var chosen));
                Assert.AreSame(replacement.gameObject, chosen);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(targetName);
            }
        }

        TlTargets MakeArrowWithTip()
        {
            var arrow = Make("Arrow").AddComponent<TlTargets>();
            arrow.gameObject.AddComponent<SeenWhenWaking>().Awakes = 0;
            var tip = Make("Tip");
            tip.transform.SetParent(arrow.transform);
            tip.AddComponent<TlTargets>();
            tip.AddComponent<SeenWhenWaking>().Awakes = 0;
            return arrow;
        }

        [Test]
        public void RolesAreReadyBeforeAnythingOnTheSpawnedObjectWakes()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.Target = Make("Wolf");

            var arrow = archer.Spawn(MakeArrowWithTip(), new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
            made.Add(arrow.gameObject);

            foreach (var seen in arrow.GetComponentsInChildren<SeenWhenWaking>())
            {
                Assert.AreEqual(1, seen.Awakes, seen.name);
                Assert.AreSame(archer.gameObject, seen.OwnerInAwake, seen.name);
                Assert.AreSame(archer.Target, seen.TargetInOnEnable, seen.name);
            }
        }

        [UnityTest]
        public IEnumerator SpawnedObjectStandsWhereAskedAndLeavesNoHelperBehind()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            archer.transform.position = new Vector3(5, 5, 5);
            archer.transform.localScale = new Vector3(2, 2, 2);

            var arrow = archer.Spawn(MakeArrowWithTip(), new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
            made.Add(arrow.gameObject);

            Assert.IsNull(arrow.transform.parent);
            Assert.IsTrue(arrow.gameObject.activeInHierarchy);
            Assert.AreEqual(archer.gameObject.scene, arrow.gameObject.scene);
            Assert.Less(Vector3.Distance(new Vector3(1, 2, 3), arrow.transform.position), 1e-5f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0, 90, 0), arrow.transform.rotation), 0.01f);
            Assert.AreEqual(Vector3.one, arrow.transform.localScale);
            Assert.AreEqual(0, archer.transform.childCount);
            yield return null;
            foreach (var root in archer.gameObject.scene.GetRootGameObjects())
                Assert.AreNotEqual("Tl Spawn", root.name);
        }

        [Test]
        public void SpawnedObjectGoesUnderTheParentAskedFor()
        {
            var archer = Make("Archer").AddComponent<TlTargets>();
            var folder = Make("Arrows");
            folder.transform.SetPositionAndRotation(new Vector3(10, 0, 0), Quaternion.Euler(0, 30, 0));
            folder.transform.localScale = new Vector3(2, 2, 2);
            var prefab = MakeArrowWithTip();
            prefab.transform.localScale = new Vector3(1, 3, 1);

            var arrow = archer.Spawn(prefab, new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0), null, folder.transform);

            Assert.AreSame(folder.transform, arrow.transform.parent);
            Assert.Less(Vector3.Distance(new Vector3(1, 2, 3), arrow.transform.position), 1e-4f);
            Assert.Less(Vector3.Distance(new Vector3(1, 2, 3), arrow.GetComponent<SeenWhenWaking>().PositionInAwake), 1e-4f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0, 90, 0), arrow.transform.rotation), 0.1f);
            Assert.AreEqual(new Vector3(1, 3, 1), arrow.transform.localScale);
        }
    }
}
