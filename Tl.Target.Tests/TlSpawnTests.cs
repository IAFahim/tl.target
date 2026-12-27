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
            folder.transform.position = new Vector3(10, 0, 0);

            var arrow = archer.Spawn(MakeArrowWithTip(), new Vector3(1, 2, 3), Quaternion.identity, null, folder.transform);

            Assert.AreSame(folder.transform, arrow.transform.parent);
            Assert.Less(Vector3.Distance(new Vector3(1, 2, 3), arrow.transform.position), 1e-5f);
        }
    }
}
