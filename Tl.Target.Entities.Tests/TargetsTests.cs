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

        Entity Make() => manager.CreateEntity(ComponentType.ReadWrite<Seen>(), ComponentType.ReadWrite<Targets>());

        Entity Make(Targets stored)
        {
            var made = Make();
            manager.SetComponentData(made, stored);
            return made;
        }

        Entity Spawn(Entity spawner, Entity newTarget = default, Targets stored = default)
        {
            var made = Make(stored);
            manager.AddComponentData(made, new SpawnedBy { Spawner = spawner, NewTarget = newTarget });
            return made;
        }

        void Link() => world.GetOrCreateSystem<LinkSpawnedSystem>().Update(world.Unmanaged);

        Targets Of(Entity entity) => manager.GetComponentData<Targets>(entity);

        [Test]
        public void ArrowRemembersWhoShotItAndKeepsTheTarget()
        {
            var wolf = Make();
            var banner = Make();
            var archer = Make(new Targets { Target = wolf, Custom = banner });
            var arrow = Spawn(archer);

            Link();

            Assert.AreEqual(archer, Of(arrow).Owner);
            Assert.AreEqual(archer, Of(arrow).Source);
            Assert.AreEqual(wolf, Of(arrow).Target);
            Assert.AreEqual(banner, Of(arrow).Custom);
            Assert.IsFalse(manager.IsComponentEnabled<SpawnedBy>(arrow));
        }

        [Test]
        public void SplinterSpawnedInTheSameFrameWaitsForItsArrow([Values(false, true)] bool splinterComesFirst)
        {
            var archer = Make(new Targets { Target = Make() });
            var bear = Make();
            var first = Make();
            var second = Make();
            var splinter = splinterComesFirst ? first : second;
            var arrow = splinterComesFirst ? second : first;
            manager.AddComponentData(splinter, new SpawnedBy { Spawner = arrow, NewTarget = bear });
            manager.AddComponentData(arrow, new SpawnedBy { Spawner = archer });

            Link();

            Assert.AreEqual(archer, Of(splinter).Owner);
            Assert.AreEqual(arrow, Of(splinter).Source);
            Assert.AreEqual(bear, Of(splinter).Target);
        }

        [Test]
        public void LinkingHappensOnce()
        {
            var archer = Make(new Targets { Target = Make() });
            var arrow = Spawn(archer);
            Link();
            var bear = Make();
            manager.SetComponentData(arrow, new Targets { Target = bear });

            Link();

            Assert.AreEqual(bear, Of(arrow).Target);
            Assert.AreEqual(Entity.Null, Of(arrow).Owner);
        }

        [Test]
        public void EntityPlacedInTheSceneKeepsItsOwnTargets()
        {
            var stored = new Targets { Owner = Make(), Target = Make() };
            var crate = Spawn(Entity.Null, default, stored);

            Link();

            Assert.AreEqual(stored.Owner, Of(crate).Owner);
            Assert.AreEqual(stored.Target, Of(crate).Target);
            Assert.IsFalse(manager.IsComponentEnabled<SpawnedBy>(crate));
        }

        [Test]
        public void PrefabKeepsWhatItAlreadyNames()
        {
            var archer = Make(new Targets { Target = Make(), Custom = Make() });
            var own = new Targets { Target = Make(), Custom = Make() };
            var arrow = Spawn(archer, default, own);

            Link();

            Assert.AreEqual(own.Target, Of(arrow).Target);
            Assert.AreEqual(own.Custom, Of(arrow).Custom);
        }

        [Test]
        public void AimAtChoosesWhomToAimAtFromTheSpawnersSide()
        {
            var stored = new Targets { Owner = Make(), Target = Make() };
            var archer = Make(stored);

            Entity Aim(TargetRole role)
            {
                var spawned = Spawn(archer);
                manager.AddComponentData(spawned, new AimOnSpawn { At = role });
                Link();
                return Of(spawned).Target;
            }

            Assert.AreEqual(stored.Target, Aim(TargetRole.Target));
            Assert.AreEqual(archer, Aim(TargetRole.Self));
            Assert.AreEqual(stored.Owner, Aim(TargetRole.Owner));
            Assert.AreEqual(Entity.Null, Aim(TargetRole.None));
        }

        [Test]
        public void PartUsesTheWholeForWhatItLeavesEmptyButNotForWhatItLost()
        {
            var wolf = Make();
            var archer = Make();
            var bow = Make();
            manager.AddComponentData(bow, new PartOf { Whole = archer });

            Assert.IsFalse(Find(bow, TargetRole.Target).Ok);
            Assert.AreEqual(archer, Find(bow, TargetRole.Owner).Found);
            Assert.IsFalse(Find(archer, TargetRole.Owner).Ok);

            manager.SetComponentData(archer, new Targets { Target = wolf });
            Assert.AreEqual(wolf, Find(bow, TargetRole.Target).Found);

            var bear = Make();
            manager.SetComponentData(bow, new Targets { Target = bear });
            Assert.AreEqual(bear, Find(bow, TargetRole.Target).Found);

            manager.DestroyEntity(bear);
            Assert.IsFalse(Find(bow, TargetRole.Target).Ok);
        }

        [Test]
        public void ArrowShotByAPartOfSomethingJustSpawnedBelongsToTheFirstOwner()
        {
            var wolf = Make();
            var captain = Make(new Targets { Target = wolf });
            var bow = Make();
            var arrow = Spawn(bow);
            var archer = Spawn(captain);
            manager.AddComponentData(bow, new PartOf { Whole = archer });

            Link();

            Assert.AreEqual(captain, Of(arrow).Owner);
            Assert.AreEqual(bow, Of(arrow).Source);
            Assert.AreEqual(wolf, Of(arrow).Target);
        }

        [Test]
        public void EntitiesThatSpawnedEachOtherDoNotHang()
        {
            var first = Make();
            var second = Make();
            manager.AddComponentData(first, new SpawnedBy { Spawner = second });
            manager.AddComponentData(second, new SpawnedBy { Spawner = first });

            Link();

            Assert.AreEqual(second, Of(first).Source);
            Assert.AreEqual(first, Of(second).Source);
        }

        [Test]
        public void ThingSpawnedByAnArcherWhoDiedRightAfterStillNamesTheArcher()
        {
            var bear = Make();
            var archer = Make(new Targets { Target = Make() });
            var arrow = Spawn(archer, bear);
            manager.DestroyEntity(archer);

            Link();

            Assert.AreEqual(archer, Of(arrow).Owner);
            Assert.AreEqual(archer, Of(arrow).Source);
            Assert.AreEqual(bear, Of(arrow).Target);
            Assert.IsFalse(Find(arrow, TargetRole.Owner).Ok);
        }

        [Test]
        public void TurretDoesNotTakeTheCreditOfItsDestroyedArcher([Values(false, true)] bool shotByAPart)
        {
            var archer = Make();
            var turret = Make(new Targets { Owner = archer });
            var barrel = Make();
            manager.AddComponentData(barrel, new PartOf { Whole = turret });
            manager.DestroyEntity(archer);
            var shooter = shotByAPart ? barrel : turret;
            var arrow = Spawn(shooter);

            Link();

            Assert.AreEqual(archer, Of(arrow).Owner);
            Assert.AreEqual(shooter, Of(arrow).Source);
            Assert.IsFalse(Find(arrow, TargetRole.Owner).Ok);
        }

        [Test]
        public void ReusedArrowForgetsItsLastShot()
        {
            var bear = Make();
            var flag = Make();
            var archer = Make(new Targets { Target = Make(), Custom = Make() });
            var arrow = Spawn(archer);
            var own = Make();
            var seeker = Spawn(archer, Make(), new Targets { Target = own });
            manager.AddComponentData(arrow, default(PrefabTargets));
            manager.AddComponentData(seeker, new PrefabTargets { Target = own });
            Link();
            manager.SetComponentData(archer, new Targets { Target = bear, Custom = flag });

            foreach (var reused in new[] { arrow, seeker })
            {
                manager.SetComponentData(reused, new SpawnedBy { Spawner = archer });
                manager.SetComponentEnabled<SpawnedBy>(reused, true);
            }
            Link();

            Assert.AreEqual(bear, Of(arrow).Target);
            Assert.AreEqual(flag, Of(arrow).Custom);
            Assert.AreEqual(own, Of(seeker).Target);
        }

        [Test]
        public void PartsOfEachOtherDoNotHang()
        {
            var first = Make();
            var second = Make();
            manager.AddComponentData(first, new PartOf { Whole = second });
            manager.AddComponentData(second, new PartOf { Whole = first });
            var arrow = Spawn(first);

            Link();

            Assert.IsFalse(Find(first, TargetRole.Target).Ok);
            Assert.AreEqual(Entity.Null, Find(first, TargetRole.Owner).Found);
            Assert.AreEqual(first, Of(arrow).Source);
        }

        [Test]
        public void PartFindsTheWholeSixteenLevelsUpAndNoFurther()
        {
            var wolf = Make();
            var whole = Make(new Targets { Target = wolf });
            var part = whole;
            for (var level = 0; level < 16; level++)
            {
                var below = Make();
                manager.AddComponentData(below, new PartOf { Whole = part });
                part = below;
            }
            var tooDeep = Make();
            manager.AddComponentData(tooDeep, new PartOf { Whole = part });

            Assert.AreEqual(wolf, Find(part, TargetRole.Target).Found);
            Assert.AreEqual(whole, Find(part, TargetRole.Owner).Found);
            Assert.IsFalse(Find(tooDeep, TargetRole.Target).Ok);
        }

        [Test]
        public void ThingsSpawnedAroundAndInsideTheFixedStepAreLinkedBeforeTheNextSystemsRun()
        {
            DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(world,
                typeof(BeginSimulationEntityCommandBufferSystem), typeof(LinkSpawnedSystem), typeof(FixedStepSimulationSystemGroup),
                typeof(BeginFixedStepSimulationEntityCommandBufferSystem), typeof(LinkSpawnedAtStepStartSystem),
                typeof(EndFixedStepSimulationEntityCommandBufferSystem), typeof(LinkSpawnedAtStepEndSystem),
                typeof(SpawnAsTheStepBegins), typeof(SpawnInTheStep));
            world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>().RateManager = null;
            var begins = world.GetExistingSystemManaged<SpawnAsTheStepBegins>();
            var inside = world.GetExistingSystemManaged<SpawnInTheStep>();
            var archer = Make();
            var beforeTheStep = Spawn(archer);
            begins.Spawner = inside.Spawner = archer;
            begins.Earlier = beforeTheStep;

            world.GetExistingSystemManaged<SimulationSystemGroup>().Update();

            Assert.AreEqual(archer, begins.OwnerOfEarlier);
            Assert.AreEqual(archer, inside.OwnerOfEarlier);
            Assert.AreEqual(archer, Of(inside.Spawned).Owner);
        }
    }

    [DisableAutoCreation]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(BeginFixedStepSimulationEntityCommandBufferSystem))]
    public partial class SpawnAsTheStepBegins : SystemBase
    {
        public Entity Spawner, Earlier, OwnerOfEarlier;

        protected override void OnUpdate()
        {
            OwnerOfEarlier = EntityManager.GetComponentData<Targets>(Earlier).Owner;
            World.GetExistingSystemManaged<SpawnInTheStep>().Earlier = SpawnInTheStep.Spawn(EntityManager, Spawner);
        }
    }

    [DisableAutoCreation]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    public partial class SpawnInTheStep : SystemBase
    {
        public Entity Spawner, Earlier, OwnerOfEarlier, Spawned;

        public static Entity Spawn(EntityManager manager, Entity spawner)
        {
            var made = manager.CreateEntity(ComponentType.ReadWrite<Targets>());
            manager.AddComponentData(made, new SpawnedBy { Spawner = spawner });
            return made;
        }

        protected override void OnUpdate()
        {
            OwnerOfEarlier = EntityManager.GetComponentData<Targets>(Earlier).Owner;
            Spawned = Spawn(EntityManager, Spawner);
        }
    }
}
