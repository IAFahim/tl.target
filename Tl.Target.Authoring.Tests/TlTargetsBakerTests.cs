using System;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Unity.Entities;
using UnityEngine;

namespace Tl.Targeting.Authoring.Tests
{
    public struct BakedFixedPartQuestion : IComponentData
    {
        public Route Route;
        public RouteMemory Memory;
        public Answer Answer;
        public Entity Walked;
        public bool Any;
        public Entity Chosen;
    }

    [DisableAutoCreation]
    public partial struct BakedFixedPartRoutes : ISystem
    {
        TargetVersions versions;
        TargetLookup lookup;
        EntityQuery questions;

        public void OnCreate(ref SystemState state)
        {
            versions = new TargetVersions(ref state);
            lookup = new TargetLookup(ref state);
            questions = state.GetEntityQuery(ComponentType.ReadWrite<BakedFixedPartQuestion>());
        }

        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            versions.AddMissing(ref state);
            lookup.Update(ref state);
            versions.RaiseChanged(ref state, state.Dependency).Complete();
            using var entities = questions.ToEntityArray(Allocator.Temp);
            foreach (var actor in entities)
            {
                var question = state.EntityManager.GetComponentData<BakedFixedPartQuestion>(actor);
                question.Answer = lookup.Walk(actor, question.Route, out question.Walked);
                question.Any = lookup.TryChoose(actor, new Choice { Route = question.Route }, ref question.Memory, out question.Chosen);
                state.EntityManager.SetComponentData(actor, question);
            }
        }
    }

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

        [TestCase(false)]
        [TestCase(true)]
        public void ReopenedFixedPartPrefabBakesFreshAuthoredRoutes(bool destroyDetached)
        {
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets",
                "TlFixedPartBake" + Guid.NewGuid().ToString("N")));
            Assert.That(folder, Does.StartWith("Assets/TlFixedPartBake"));
            var stage = default(Scene);
            try
            {
                stage = EditorSceneManager.NewPreviewScene();
                var namePath = folder + "/Grip.asset";
                AssetDatabase.CreateAsset(TargetName.Make(1), namePath);
                AssetDatabase.ImportAsset(namePath, ImportAssetOptions.ForceSynchronousImport);
                var name = AssetDatabase.LoadAssetAtPath<TargetName>(namePath);
                Assert.IsNotNull(name);
                Assert.That(name.Step, Is.GreaterThanOrEqualTo(Route.FirstName).And.LessThan(Route.FirstGlobalName));

                var root = Make("Player");
                var hand = Make("Hand", root);
                var fallback = Make("Fallback", root);
                var original = Make("Original", hand);
                fallback.Name = original.Name = name;
                root.Target = fallback.gameObject;
                root.Custom = hand.gameObject;
                hand.Custom = original.gameObject;
                var prefabPath = folder + "/Player.prefab";
                Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(root.gameObject, prefabPath));
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceSynchronousImport);

                // Register the asset through the production baker's Target reference, not a scene prefab instance.
                var registration = Make("PrefabReference");
                using var blobs = new BlobAssetStore(16);
                using var world = new World("FixedPart referenced native prefab");
                var template = BakeReference(world, blobs);
                var m = world.EntityManager;
                var a = ReadParts(m, m.Instantiate(template.Root), false);
                var b = ReadParts(m, m.Instantiate(template.Root), false);
                AssertDistinct(template, a, b);
                CheckParts(m, a, name.Step, false, true);
                CheckParts(m, b, name.Step, false, true);
                AskFrom(world, a.Hand, name.Step);
                AskFrom(world, b.Hand, name.Step);
                Expect(world, a.Hand, a.Original);
                Expect(world, b.Hand, b.Original);
                Assert.That(m.GetComponentData<BakedFixedPartQuestion>(a.Hand).Memory.Count, Is.GreaterThan(0));
                Assert.That(m.GetComponentData<BakedFixedPartQuestion>(b.Hand).Memory.Count, Is.GreaterThan(0));

                Parts.Detach(m, a.Original);
                CheckParts(m, a, name.Step, false, false);
                Expect(world, a.Hand, a.Fallback);
                Assert.IsTrue(Parts.Attach(m, a.Original, a.Hand, 0));
                CheckParts(m, a, name.Step, false, true);
                Expect(world, a.Hand, a.Original);
                Parts.Detach(m, a.Original);
                CheckParts(m, a, name.Step, false, false);
                Expect(world, a.Hand, a.Fallback);
                CheckParts(m, b, name.Step, false, true);
                CheckParts(m, template, name.Step, true, true);
                Expect(world, b.Hand, b.Original);

                // A separate actual fresh prefab bake must not inherit clone A's runtime changes.
                using var freshBlobs = new BlobAssetStore(16);
                using var fresh = new World("Fresh referenced native prefab");
                var freshTemplate = BakeReference(fresh, freshBlobs);
                var f = fresh.EntityManager;
                var newClone = ReadParts(f, f.Instantiate(freshTemplate.Root), false);
                AssertDistinct(freshTemplate, newClone);
                AskFrom(fresh, newClone.Hand, name.Step);
                Expect(fresh, newClone.Hand, newClone.Original);
                CheckParts(f, freshTemplate, name.Step, true, true);
                CheckParts(f, newClone, name.Step, false, true);
                Expect(world, a.Hand, a.Fallback);

                if (destroyDetached) Retire(world, a, b, template, name.Step);
                Expect(fresh, newClone.Hand, newClone.Original);

                TlTargets Make(string label, TlTargets holder = null)
                {
                    var go = new GameObject(label);
                    SceneManager.MoveGameObjectToScene(go, stage);
                    if (holder != null) go.transform.SetParent(holder.transform, false);
                    return go.AddComponent<TlTargets>();
                }

                PartsOf BakeReference(World targetWorld, BlobAssetStore targetBlobs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    Assert.IsNotNull(prefab);
                    Assert.IsTrue(EditorUtility.IsPersistent(prefab));
                    var authored = prefab.GetComponent<TlTargets>();
                    var fallbackName = authored.Target.GetComponent<TlTargets>().Name;
                    var originalName = authored.Custom.GetComponent<TlTargets>().Custom.GetComponent<TlTargets>().Name;
                    Assert.AreEqual(namePath, AssetDatabase.GetAssetPath(fallbackName));
                    Assert.AreEqual(namePath, AssetDatabase.GetAssetPath(originalName));
                    Assert.AreEqual(name.Step, fallbackName.Step);
                    Assert.AreEqual(name.Step, originalName.Step);
                    registration.Target = prefab;
                    Bake(targetWorld, targetBlobs, registration.gameObject);
                    var manager = targetWorld.EntityManager;
                    var carrier = Single<SpawnedBy>(manager);
                    Assert.IsFalse(manager.HasComponent<Prefab>(carrier));
                    var bakedPrefab = manager.GetComponentData<Targets>(carrier).Target;
                    Assert.AreEqual(bakedPrefab, manager.GetComponentData<PrefabTargets>(carrier).Target);
                    var parts = ReadParts(manager, bakedPrefab, true);
                    CheckParts(manager, parts, name.Step, true, true);
                    return parts;
                }
            }
            finally
            {
                try
                {
                    if (stage.IsValid()) Assert.IsTrue(EditorSceneManager.ClosePreviewScene(stage));
                }
                finally
                {
                    Assert.IsTrue(AssetDatabase.DeleteAsset(folder));
                }
            }
        }

        readonly struct PartsOf
        {
            public readonly Entity Root;
            public readonly Entity Hand;
            public readonly Entity Fallback;
            public readonly Entity Original;

            public PartsOf(Entity root, Entity hand, Entity fallback, Entity original)
            {
                Root = root;
                Hand = hand;
                Fallback = fallback;
                Original = original;
            }
        }

        static PartsOf ReadParts(EntityManager manager, Entity root, bool prefab)
        {
            Assert.IsTrue(manager.Exists(root));
            Assert.AreEqual(prefab, manager.HasComponent<Prefab>(root));
            var links = manager.GetComponentData<Targets>(root);
            Assert.IsTrue(manager.Exists(links.Custom) && manager.Exists(links.Target));
            var original = manager.GetComponentData<Targets>(links.Custom).Custom;
            Assert.IsTrue(manager.Exists(original));
            var parts = new PartsOf(root, links.Custom, links.Target, original);
            AssertDistinct(parts);
            return parts;
        }

        static void AssertDistinct(params PartsOf[] sets)
        {
            var entities = new System.Collections.Generic.HashSet<Entity>();
            foreach (var set in sets)
                foreach (var entity in new[] { set.Root, set.Hand, set.Fallback, set.Original })
                    Assert.IsTrue(entities.Add(entity), "Cross-instance or intra-instance entity alias");
        }

        static void CheckParts(EntityManager manager, PartsOf parts, ushort step, bool prefab, bool attached)
        {
            Assert.IsTrue(manager.Exists(parts.Root) && manager.Exists(parts.Hand)
                && manager.Exists(parts.Fallback) && manager.Exists(parts.Original));
            Assert.AreEqual(prefab, manager.HasComponent<Prefab>(parts.Root));
            if (!prefab)
            {
                Assert.IsFalse(manager.HasComponent<Prefab>(parts.Hand));
                Assert.IsFalse(manager.HasComponent<Prefab>(parts.Fallback));
                Assert.IsFalse(manager.HasComponent<Prefab>(parts.Original));
            }
            var links = manager.GetComponentData<Targets>(parts.Root);
            Assert.AreEqual(parts.Hand, links.Custom);
            Assert.AreEqual(parts.Fallback, links.Target);
            Assert.AreEqual(parts.Original, manager.GetComponentData<Targets>(parts.Hand).Custom);
            Assert.AreEqual(parts.Root, manager.GetComponentData<PartOf>(parts.Hand).Whole);
            Assert.AreEqual(parts.Root, manager.GetComponentData<PartOf>(parts.Fallback).Whole);
            Assert.AreEqual(attached ? parts.Hand : Entity.Null, manager.GetComponentData<PartOf>(parts.Original).Whole);
            CheckSlot(manager, parts.Root, parts.Fallback, step, false);
            CheckSlot(manager, parts.Hand, parts.Original, step, !attached);

            Assert.IsTrue(manager.HasBuffer<LinkedEntityGroup>(parts.Root));
            var group = manager.GetBuffer<LinkedEntityGroup>(parts.Root, true);
            Assert.That(group.Length, Is.GreaterThanOrEqualTo(attached ? 4 : 3));
            Assert.AreEqual(parts.Root, group[0].Value);
            var members = new System.Collections.Generic.HashSet<Entity>();
            foreach (var member in group) Assert.IsTrue(members.Add(member.Value));
            Assert.IsTrue(members.Contains(parts.Root) && members.Contains(parts.Hand) && members.Contains(parts.Fallback));
            Assert.AreEqual(attached, members.Contains(parts.Original));
        }

        static void CheckSlot(EntityManager manager, Entity holder, Entity part, ushort step, bool detached)
        {
            var slotInfo = TypeManager.GetTypeInfo(TypeManager.GetTypeIndex<FixedPart>());
            Assert.AreEqual(0, slotInfo.BufferCapacity);
            Assert.AreEqual(UnsafeUtility.SizeOf<FixedPart>(), slotInfo.ElementSize);
            Assert.AreNotEqual(0ul, slotInfo.StableTypeHash);
            var field = typeof(FixedPart).GetField("Detached");
            var offset = field == null ? -1 : UnsafeUtility.GetFieldOffset(field);
            TestContext.WriteLine($"FixedPart element={slotInfo.ElementSize} capacity={slotInfo.BufferCapacity} stable={slotInfo.StableTypeHash:X16} detachedOffset={offset}");
            var slots = manager.GetBuffer<FixedPart>(holder, true);
            Assert.AreEqual(1, slots.Length);
            var slot = slots[0];
            Assert.AreEqual(part, slot.Is);
            Assert.AreEqual(step, slot.Name);
            if (field != null)
            {
                Assert.AreEqual(typeof(bool), field.FieldType);
                Assert.That(offset, Is.GreaterThanOrEqualTo(0).And.LessThan(slotInfo.ElementSize));
                Assert.AreEqual(detached, field.GetValue(slot));
            }
        }

        static void AskFrom(World world, Entity asker, ushort step)
        {
            world.EntityManager.AddComponentData(asker, new BakedFixedPartQuestion { Route = Route.To(step) });
        }

        static void Expect(World world, Entity asker, Entity expected)
        {
            world.GetOrCreateSystem<BakedFixedPartRoutes>().Update(world.Unmanaged);
            var question = world.EntityManager.GetComponentData<BakedFixedPartQuestion>(asker);
            Assert.AreEqual(Answer.Found, question.Answer);
            Assert.AreEqual(expected, question.Walked);
            Assert.IsTrue(question.Any);
            Assert.AreEqual(expected, question.Chosen);
        }

        static void Retire(World world, PartsOf a, PartsOf b, PartsOf template, ushort step)
        {
            var manager = world.EntityManager;
            manager.DestroyEntity(a.Original);
            Assert.IsFalse(manager.Exists(a.Original));
            Assert.IsTrue(manager.Exists(a.Root) && manager.Exists(a.Hand) && manager.Exists(a.Fallback));
            CheckSlot(manager, a.Hand, a.Original, step, true);
            CheckParts(manager, b, step, false, true);
            CheckParts(manager, template, step, true, true);
            Expect(world, a.Hand, a.Fallback);
            Expect(world, b.Hand, b.Original);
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
