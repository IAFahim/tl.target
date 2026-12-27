using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tl.Targeting.Tests
{
    public sealed class TlSpawnsWithTests
    {
        readonly List<Object> made = new List<Object>();
        GameObject shelf;

        [SetUp]
        public void MakeShelf()
        {
            shelf = new GameObject("Shelf");
            shelf.SetActive(false);
            made.Add(shelf);
        }

        [TearDown]
        public void DestroyEverything()
        {
            foreach (var one in made)
                if (one != null) Object.DestroyImmediate(one);
            made.Clear();
        }

        TlTargets OnShelf(string name, Transform under = null)
        {
            var prefab = new GameObject(name);
            prefab.transform.SetParent(under != null ? under : shelf.transform, false);
            return prefab.AddComponent<TlTargets>();
        }

        TargetName Name(ushort number)
        {
            var name = TargetName.Make(number);
            made.Add(name);
            return name;
        }

        TlTargets Spawn(TlTargets prefab)
        {
            var spawned = Object.Instantiate(prefab);
            made.Add(spawned.gameObject);
            return spawned;
        }

        [Test]
        public void SwordAppearsInTheHandAndIsReadyWhenItWakes()
        {
            TargetName hand = Name(1), grip = Name(2);
            var wolf = new GameObject("Wolf");
            made.Add(wolf);
            var sword = OnShelf("Sword");
            sword.gameObject.AddComponent<SeenWhenWaking>();
            var hero = OnShelf("Hero");
            hero.Target = wolf;
            OnShelf("Hand", hero.transform).Name = hand;
            hero.gameObject.AddComponent<TlSpawnsWith>().Extras.Add(new TlSpawnsWith.Extra
            {
                Prefab = sword,
                In = Route.To(hand.Step),
                As = grip,
                Position = new Vector3(0f, 2f, 0f),
                Rotation = new Vector3(0f, 90f, 0f)
            });

            var spawned = Spawn(hero);

            Assert.IsTrue(spawned.TryGet(Route.To(hand.Step).Then(grip.Step), out var held));
            Assert.AreEqual("Hand", held.transform.parent.name);
            Assert.AreEqual(new Vector3(0f, 2f, 0f), held.transform.localPosition);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), held.transform.localRotation), 0.01f);
            var seen = held.GetComponent<SeenWhenWaking>();
            Assert.AreEqual(1, seen.Awakes);
            Assert.AreSame(spawned.gameObject, seen.OwnerInAwake);
            Assert.AreSame(wolf, seen.TargetInOnEnable);
            Assert.AreSame(spawned.gameObject, held.GetComponent<TlTargets>().Source);
            Object.DestroyImmediate(spawned.gameObject);
            Assert.IsTrue(held == null);
        }

        [UnityTest]
        public System.Collections.IEnumerator DespawnLeavesTheSwordThatStays()
        {
            var hand = Name(1);
            var sword = OnShelf("Sword");
            sword.DropOnDeath = true;
            var hero = OnShelf("Hero");
            OnShelf("Hand", hero.transform).Name = hand;
            hero.gameObject.AddComponent<TlSpawnsWith>().Extras.Add(new TlSpawnsWith.Extra { Prefab = sword, In = Route.To(hand.Step), Position = new Vector3(0f, 2f, 0f) });
            var spawned = Spawn(hero);
            spawned.transform.position = new Vector3(5f, 0f, 0f);
            Assert.IsTrue(spawned.TryGet(Route.To(hand.Step), out var holder));
            var held = holder.transform.GetChild(0).gameObject;
            made.Add(held);

            spawned.Despawn();
            yield return null;

            Assert.IsTrue(spawned == null);
            Assert.IsTrue(held != null && held.activeInHierarchy);
            Assert.AreEqual(new Vector3(5f, 2f, 0f), held.transform.position);
        }

        [Test]
        public void MissingHandIsReported()
        {
            var hero = OnShelf("Hero");
            hero.gameObject.AddComponent<TlSpawnsWith>().Extras.Add(new TlSpawnsWith.Extra { Prefab = OnShelf("Sword"), In = Route.To(Name(1).Step) });
            LogAssert.Expect(LogType.Error, new Regex("spawns with Sword, but the object that should hold it was not found"));

            Assert.AreEqual(0, Spawn(hero).transform.childCount);
        }

        [Test]
        public void PrefabThatSpawnsWithItselfStops()
        {
            var egg = OnShelf("Egg");
            var other = OnShelf("Other egg");
            egg.gameObject.AddComponent<TlSpawnsWith>().Extras.Add(new TlSpawnsWith.Extra { Prefab = other });
            other.gameObject.AddComponent<TlSpawnsWith>().Extras.Add(new TlSpawnsWith.Extra { Prefab = egg });
            LogAssert.Expect(LogType.Error, new Regex("more than 8 deep"));

            Assert.AreEqual(9, Spawn(egg).GetComponentsInChildren<TlSpawnsWith>().Length);
        }
    }
}
