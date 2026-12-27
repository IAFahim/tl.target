using System;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Tl.Targeting.Authoring.Tests
{
    public sealed class TlTargetsBakerTests
    {
        [Test]
        public void WholeWaitsToBeLinkedAndPartKnowsItsWhole()
        {
            var archer = new GameObject("Archer");
            var hand = new GameObject("Hand");
            var bow = new GameObject("Bow");
            hand.transform.SetParent(archer.transform);
            bow.transform.SetParent(hand.transform);
            var onArcher = archer.AddComponent<TlTargets>();
            onArcher.AimAt = TargetRole.Self;
            onArcher.Custom = bow;
            bow.AddComponent<TlTargets>();
            using var world = new World("TlTargetsBaking");
            using var blobs = new BlobAssetStore(16);
            try
            {
                Bake(world, blobs, archer);
                var manager = world.EntityManager;
                var whole = Single<SpawnedBy>(manager);
                var part = Single<PartOf>(manager);

                Assert.IsTrue(manager.IsComponentEnabled<SpawnedBy>(whole));
                Assert.AreEqual(Entity.Null, manager.GetComponentData<SpawnedBy>(whole).Spawner);
                Assert.AreEqual(TargetRole.Self, manager.GetComponentData<AimOnSpawn>(whole).At);
                Assert.AreEqual(part, manager.GetComponentData<Targets>(whole).Custom);
                Assert.AreEqual(Entity.Null, manager.GetComponentData<Targets>(whole).Target);
                Assert.AreEqual(part, manager.GetComponentData<PrefabTargets>(whole).Custom);
                Assert.AreEqual(Entity.Null, manager.GetComponentData<PrefabTargets>(whole).Target);
                Assert.AreEqual(whole, manager.GetComponentData<PartOf>(part).Whole);
                Assert.IsTrue(manager.HasComponent<Targets>(part));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(archer);
            }
        }

        static Entity Single<T>(EntityManager manager) where T : unmanaged, IComponentData
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using var found = query.ToEntityArray(Allocator.Temp);
            Assert.AreEqual(1, found.Length, typeof(T).Name);
            return found[0];
        }

        static void Bake(World world, BlobAssetStore blobs, params GameObject[] roots)
        {
            var hybrid = typeof(Baker<>).Assembly;
            var utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
            var flags = Enum.Parse(utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic), "AssignName");
            var settings = Activator.CreateInstance(hybrid.GetType("Unity.Entities.BakingSettings", true), flags, blobs);
            utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { world, roots, settings });
        }
    }
}
