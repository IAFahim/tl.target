using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting.Tests
{
    public struct Remembers : IComponentData
    {
        public Choice Choice;
        public RouteMemory Memory;
        public Entity Found;
        public Entity Walked;
        public bool Any;
        public bool WalkedAny;
    }

    [DisableAutoCreation]
    public partial struct RememberRoutesSystem : ISystem
    {
        TargetVersions versions;
        TargetLookup lookup;
        EntityQuery query;

        public void OnCreate(ref SystemState state)
        {
            versions = new TargetVersions(ref state);
            lookup = new TargetLookup(ref state);
            query = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Remembers>().WithOptions(EntityQueryOptions.IncludeDisabledEntities).Build(ref state);
        }

        public void OnUpdate(ref SystemState state)
        {
            versions.AddMissing(ref state);
            lookup.Update(ref state);
            versions.RaiseChanged(ref state, state.Dependency).Complete();
            using var entities = query.ToEntityArray(Allocator.Temp);
            foreach (var self in entities)
            {
                var asked = state.EntityManager.GetComponentData<Remembers>(self);
                asked.Any = lookup.TryChoose(self, asked.Choice, ref asked.Memory, out asked.Found);
                asked.WalkedAny = lookup.TryChoose(self, asked.Choice, out asked.Walked);
                state.EntityManager.SetComponentData(self, asked);
            }
        }
    }

    public sealed class RouteMemoryTests
    {
        const ushort Hand = 16, Grip = 18;

        World world;
        EntityManager manager;

        [SetUp]
        public void MakeWorld()
        {
            world = new World("Route memory");
            manager = world.EntityManager;
        }

        [TearDown]
        public void DropWorld() => world.Dispose();

        Entity Make()
        {
            var made = manager.CreateEntity(typeof(Targets), typeof(PartOf), typeof(Untargetable), typeof(Remembers));
            manager.SetComponentEnabled<Untargetable>(made, false);
            return made;
        }

        void Tick() => world.GetOrCreateSystem<RememberRoutesSystem>().Update(world.Unmanaged);

        Remembers Ask(Entity self)
        {
            Tick();
            var asked = manager.GetComponentData<Remembers>(self);
            Assert.AreEqual(asked.WalkedAny, asked.Any);
            Assert.AreEqual(asked.Walked, asked.Found);
            return asked;
        }

        void Aim(Entity self, Entity at) => manager.SetComponentData(self, new Targets { Target = at });

        void Want(Entity self, Route route, Route other = default) => manager.SetComponentData(self, new Remembers { Choice = new Choice { Route = route, Else = other } });

        [Test]
        public void CopiedRouteMemoryDoesNotAnswerForThePreviousActor()
        {
            Entity player = Make(), other = Make(), wolf = Make(), bear = Make();
            Aim(player, wolf);
            Aim(other, bear);
            Want(player, TargetRole.Target);
            Want(other, TargetRole.Target);
            var saved = Ask(player);
            Assert.AreEqual(wolf, saved.Found);
            Assert.AreEqual(2, saved.Memory.Count);
            Assert.AreEqual(bear, Ask(other).Found);

            manager.SetComponentData(other, saved);
            Assert.AreEqual(bear, Ask(other).Found);
            Assert.AreEqual(wolf, Ask(player).Found);
        }

        [Test]
        public void CopiedMeRouteBelongsToTheNewCaller()
        {
            Entity player = Make(), other = Make();
            Want(player, TargetRole.Me);
            Want(other, TargetRole.Me);
            var saved = Ask(player);
            Assert.AreEqual(player, saved.Found);
            Assert.AreEqual(1, saved.Memory.Count);
            manager.SetComponentData(other, saved);
            Assert.AreEqual(other, Ask(other).Found);
            Assert.AreEqual(player, Ask(player).Found);
        }

        [Test]
        public void TransferredMemoriesMatchTheWalkForEveryLiveCaller()
        {
            var random = new System.Random(73);
            var players = new Entity[12];
            var targets = new Entity[12];
            for (var i = 0; i < players.Length; i++)
            {
                players[i] = Make();
                targets[i] = Make();
                Aim(players[i], targets[i]);
                Want(players[i], TargetRole.Target);
            }
            for (var i = 0; i < players.Length; i++) Assert.AreEqual(targets[i], Ask(players[i]).Found);
            for (var i = 0; i < 96; i++)
            {
                var from = random.Next(players.Length);
                var to = (from + random.Next(1, players.Length)) % players.Length;
                var remembered = Ask(players[from]);
                Assert.AreEqual(targets[from], remembered.Found);
                manager.SetComponentData(players[to], remembered);
                Assert.AreEqual(targets[to], Ask(players[to]).Found);
                Assert.AreEqual(targets[from], Ask(players[from]).Found);
            }
        }

        [Test]
        public void RememberedAncestorSurvivesADetachedFixedPartAndItsReplacement()
        {
            Entity player = Make(), hand = Make(), fallback = Make(), original = Make();
            manager.SetComponentData(hand, new PartOf { Whole = player });
            manager.SetComponentData(fallback, new PartOf { Whole = player });
            manager.SetComponentData(original, new PartOf { Whole = hand });
            manager.AddBuffer<FixedPart>(player).Add(new FixedPart { Is = fallback, Name = Grip });
            manager.AddBuffer<FixedPart>(hand).Add(new FixedPart { Is = original, Name = Grip });
            Want(hand, Route.To(Grip));
            var first = Ask(hand);
            Assert.AreEqual(original, first.Found);
            Assert.AreEqual(3, first.Memory.Count);

            Parts.Detach(manager, original);
            Assert.AreEqual(fallback, Ask(hand).Found);
            Assert.IsTrue(Parts.Attach(manager, original, hand, 0));
            Assert.AreEqual(original, Ask(hand).Found);
            Parts.Detach(manager, original);
            Assert.AreEqual(fallback, Ask(hand).Found);

            manager.DestroyEntity(original);
            var replacement = Make();
            Assert.AreEqual(original.Index, replacement.Index);
            Assert.AreNotEqual(original.Version, replacement.Version);
            Assert.AreEqual(fallback, Ask(hand).Found);
            Assert.IsTrue(Parts.Attach(manager, replacement, hand, 0));
            Assert.AreEqual(fallback, Ask(hand).Found);
            Assert.IsTrue(manager.Exists(fallback) && manager.Exists(replacement));
        }

        [Test]
        public void AFixedPartDetachedBitAloneInvalidatesTheRememberedRoute()
        {
            Entity player = Make(), hand = Make(), fallback = Make(), original = Make();
            manager.SetComponentData(hand, new PartOf { Whole = player });
            manager.SetComponentData(fallback, new PartOf { Whole = player });
            manager.SetComponentData(original, new PartOf { Whole = hand });
            manager.AddBuffer<FixedPart>(player).Add(new FixedPart { Is = fallback, Name = Grip });
            manager.AddBuffer<FixedPart>(hand).Add(new FixedPart { Is = original, Name = Grip });
            Want(hand, Route.To(Grip));
            var attached = Ask(hand);
            Assert.AreEqual(original, attached.Found);
            Assert.AreEqual(3, attached.Memory.Count);
            var version = manager.GetComponentData<TargetVersion>(hand).Value;

            var fixedParts = manager.GetBuffer<FixedPart>(hand);
            var slot = fixedParts[0];
            slot.Detached = true;
            fixedParts[0] = slot;
            Assert.AreEqual(fallback, Ask(hand).Found);
            Assert.AreNotEqual(version, manager.GetComponentData<TargetVersion>(hand).Value);

            fixedParts = manager.GetBuffer<FixedPart>(hand);
            slot = fixedParts[0];
            slot.Detached = false;
            fixedParts[0] = slot;
            var restored = Ask(hand);
            Assert.AreEqual(original, restored.Found);
            Assert.AreEqual(version, manager.GetComponentData<TargetVersion>(hand).Value);
            Assert.AreEqual(attached.Memory.Sum, restored.Memory.Sum);
        }

        [Test]
        public void LegNoticesEveryChangeOnItsPath()
        {
            Entity player = Make(), leg = Make(), wolf = Make(), bear = Make(), other = Make();
            manager.SetComponentData(leg, new PartOf { Whole = player });
            Aim(player, wolf);
            Aim(other, bear);
            Want(leg, Route.To(TargetRole.Whole).Then(TargetRole.Target), TargetRole.Me);
            Assert.AreEqual(wolf, Ask(leg).Found);
            Assert.AreEqual(3, Ask(leg).Memory.Count);
            Aim(player, bear);
            Assert.AreEqual(bear, Ask(leg).Found);
            manager.SetComponentEnabled<Untargetable>(bear, true);
            Assert.AreEqual(leg, Ask(leg).Found);
            manager.SetComponentEnabled<Untargetable>(bear, false);
            Assert.AreEqual(bear, Ask(leg).Found);
            manager.AddComponent<Disabled>(bear);
            Assert.AreEqual(leg, Ask(leg).Found);
            manager.RemoveComponent<Disabled>(bear);
            Assert.AreEqual(bear, Ask(leg).Found);
            Aim(player, wolf);
            Assert.AreEqual(wolf, Ask(leg).Found);
            manager.SetComponentData(leg, new PartOf { Whole = other });
            Assert.AreEqual(bear, Ask(leg).Found);
            manager.DestroyEntity(bear);
            Assert.AreEqual(leg, Ask(leg).Found);
            manager.DestroyEntity(other);
            Ask(leg);
        }

        [Test]
        public void EmptyRoleOfAPartNoticesItsWholeAndItself()
        {
            Entity player = Make(), leg = Make(), wolf = Make(), bear = Make();
            manager.SetComponentData(leg, new PartOf { Whole = player });
            Aim(player, wolf);
            Want(leg, TargetRole.Target);
            Assert.AreEqual(wolf, Ask(leg).Found);
            Aim(player, bear);
            Assert.AreEqual(bear, Ask(leg).Found);
            Aim(leg, wolf);
            Assert.AreEqual(wolf, Ask(leg).Found);
        }

        [Test]
        public void NothingIsLookedUpAgainUntilSomethingChanges()
        {
            Entity player = Make(), wolf = Make(), bear = Make();
            Aim(player, wolf);
            Want(player, TargetRole.Target);
            Ask(player);
            var sum = Ask(player).Memory.Sum;
            var before = manager.GetComponentData<TargetVersion>(player).Value;
            for (var i = 0; i < 5; i++) Tick();
            Assert.AreEqual(before, manager.GetComponentData<TargetVersion>(player).Value);
            Assert.AreEqual(sum, Ask(player).Memory.Sum);
            Aim(player, bear);
            Tick();
            Assert.AreNotEqual(before, manager.GetComponentData<TargetVersion>(player).Value);
            Assert.AreEqual(bear, Ask(player).Found);
            Aim(player, wolf);
            Assert.AreEqual(sum, Ask(player).Memory.Sum);
            Assert.AreEqual(before, manager.GetComponentData<TargetVersion>(player).Value);
        }

        [Test]
        public void RandomChangesNeverLeaveAnOldAnswer()
        {
            var random = new System.Random(11);
            var steps = new[] { (ushort)TargetRole.Owner, (ushort)TargetRole.Target, (ushort)TargetRole.Custom, (ushort)TargetRole.Whole, (ushort)TargetRole.Me, Hand, Grip };
            var things = new List<Entity>();
            var remembered = 0;
            Route Some()
            {
                var route = default(Route);
                for (var i = random.Next(1, 5); i > 0; i--) route = route.Then(steps[random.Next(steps.Length)]);
                return route;
            }
            Entity One() => random.Next(6) == 0 ? Entity.Null : things[random.Next(things.Count)];
            for (var i = 0; i < 24; i++) things.Add(Make());
            foreach (var thing in things) Want(thing, Some(), Some());
            for (var tick = 0; tick < 4000; tick++)
            {
                for (var change = random.Next(3); change > 0; change--)
                {
                    var at = random.Next(things.Count);
                    var thing = things[at];
                    switch (random.Next(9))
                    {
                        case 0: case 1: manager.SetComponentData(thing, new Targets { Owner = One(), Target = One(), Custom = One() }); break;
                        case 2: Parts.Attach(manager, thing, things[random.Next(things.Count)], random.Next(2) == 0 ? Hand : Grip); break;
                        case 3: Parts.Detach(manager, thing); break;
                        case 4: manager.SetComponentEnabled<Untargetable>(thing, random.Next(3) == 0); break;
                        case 5: if (manager.HasComponent<Disabled>(thing)) manager.RemoveComponent<Disabled>(thing); else if (random.Next(2) == 0) manager.AddComponent<Disabled>(thing); break;
                        case 6: Want(thing, Some(), Some()); break;
                        case 7: if (manager.HasBuffer<AddedPart>(thing)) manager.RemoveComponent<AddedPart>(thing); break;
                        default:
                            Parts.Detach(manager, thing);
                            if (manager.HasBuffer<LinkedEntityGroup>(thing)) manager.RemoveComponent<LinkedEntityGroup>(thing);
                            manager.DestroyEntity(thing);
                            things[at] = Make();
                            Want(things[at], Some(), Some());
                            break;
                    }
                }
                Tick();
                foreach (var thing in things)
                {
                    var asked = manager.GetComponentData<Remembers>(thing);
                    if (asked.Memory.Count > 0) remembered++;
                    if (asked.Any != asked.WalkedAny || asked.Found != asked.Walked) Assert.Fail($"Tick {tick}: remembered {asked.Found}, walked {asked.Walked}");
                }
            }
            Assert.Greater(remembered, 1000);
        }
    }
}
