using NUnit.Framework;
using Unity.Entities;

namespace Tl.Targeting.Tests
{
    public struct Seen : IComponentData
    {
        public TargetRole Role;
        public Entity Found;
        public bool Ok;
    }

    [DisableAutoCreation]
    public partial struct FindTargetsSystem : ISystem
    {
        TargetLookup lookup;
        EntityQuery query;

        public void OnCreate(ref SystemState state)
        {
            lookup = new TargetLookup(ref state);
            query = state.GetEntityQuery(ComponentType.ReadWrite<Seen>());
        }

        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            lookup.Update(ref state);
            var manager = state.EntityManager;
            using var entities = query.ToEntityArray(global::Unity.Collections.Allocator.Temp);
            foreach (var self in entities)
            {
                var seen = manager.GetComponentData<Seen>(self);
                seen.Ok = lookup.TryGet(self, seen.Role, out seen.Found);
                manager.SetComponentData(self, seen);
            }
        }
    }

    public sealed class TargetsTests
    {
        World world;
        EntityManager manager;
        SystemHandle finder;

        [SetUp]
        public void MakeWorld()
        {
            world = new World("Targets");
            manager = world.EntityManager;
            finder = world.CreateSystem<FindTargetsSystem>();
        }

        [TearDown]
        public void DropWorld() => world.Dispose();

        Seen Find(Entity self, TargetRole role)
        {
            manager.SetComponentData(self, new Seen { Role = role });
            finder.Update(world.Unmanaged);
            return manager.GetComponentData<Seen>(self);
        }

        [Test]
        public void EachRoleFindsItsOwnEntity()
        {
            var arrow = manager.CreateEntity(ComponentType.ReadWrite<Seen>(), ComponentType.ReadWrite<Targets>());
            var stored = new Targets { Owner = manager.CreateEntity(), Source = manager.CreateEntity(), Target = manager.CreateEntity(), Custom = manager.CreateEntity() };
            manager.SetComponentData(arrow, stored);

            Assert.AreEqual(arrow, Find(arrow, TargetRole.Self).Found);
            Assert.AreEqual(stored.Owner, Find(arrow, TargetRole.Owner).Found);
            Assert.AreEqual(stored.Source, Find(arrow, TargetRole.Source).Found);
            Assert.AreEqual(stored.Target, Find(arrow, TargetRole.Target).Found);
            Assert.AreEqual(stored.Custom, Find(arrow, TargetRole.Custom).Found);
        }

        [Test]
        public void NoneEmptyAndUnknownRolesFindNothing()
        {
            var arrow = manager.CreateEntity(ComponentType.ReadWrite<Seen>(), ComponentType.ReadWrite<Targets>());
            foreach (var role in new[] { TargetRole.None, TargetRole.Owner, TargetRole.Source, TargetRole.Target, TargetRole.Custom, (TargetRole)200 })
            {
                var seen = Find(arrow, role);
                Assert.IsFalse(seen.Ok, role.ToString());
                Assert.AreEqual(Entity.Null, seen.Found, role.ToString());
            }
        }

        [Test]
        public void DestroyedTargetIsNotFoundEvenWhenItsIndexIsReused()
        {
            var arrow = manager.CreateEntity(ComponentType.ReadWrite<Seen>(), ComponentType.ReadWrite<Targets>());
            var wolf = manager.CreateEntity();
            manager.SetComponentData(arrow, new Targets { Target = wolf });
            Assert.IsTrue(Find(arrow, TargetRole.Target).Ok);

            manager.DestroyEntity(wolf);
            manager.CreateEntity();

            var seen = Find(arrow, TargetRole.Target);
            Assert.IsFalse(seen.Ok);
            Assert.AreEqual(Entity.Null, seen.Found);
        }

        [Test]
        public void EntityWithoutTargetsStillFindsItself()
        {
            var crate = manager.CreateEntity(ComponentType.ReadWrite<Seen>());

            Assert.AreEqual(crate, Find(crate, TargetRole.Self).Found);
            Assert.IsFalse(Find(crate, TargetRole.Target).Ok);
        }

        [Test]
        public void SpawnedEntitiesKeepTheFirstOwnerAndTheTarget()
        {
            var archer = manager.CreateEntity();
            var arrow = manager.CreateEntity();
            var wolf = manager.CreateEntity();
            var bear = manager.CreateEntity();

            var onArrow = new Targets { Target = wolf }.ForSpawn(archer);
            var onSplinter = onArrow.ForSpawn(arrow, bear);

            Assert.AreEqual(archer, onArrow.Owner);
            Assert.AreEqual(archer, onArrow.Source);
            Assert.AreEqual(wolf, onArrow.Target);
            Assert.AreEqual(archer, onSplinter.Owner);
            Assert.AreEqual(arrow, onSplinter.Source);
            Assert.AreEqual(bear, onSplinter.Target);
        }
    }
}
