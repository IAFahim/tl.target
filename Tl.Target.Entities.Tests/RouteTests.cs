using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting.Tests
{
    public struct Asked : IComponentData
    {
        public Choice Choice;
        public Entity Found;
        public Answer Answer;
        public Entity Chosen;
    }

    [DisableAutoCreation]
    public partial struct WalkRoutesSystem : ISystem
    {
        TargetLookup lookup;
        EntityQuery query;

        public void OnCreate(ref SystemState state)
        {
            lookup = new TargetLookup(ref state);
            query = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Asked>().WithOptions(EntityQueryOptions.IncludeDisabledEntities).Build(ref state);
        }

        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            lookup.Update(ref state);
            using var entities = query.ToEntityArray(Allocator.Temp);
            foreach (var self in entities)
            {
                var asked = state.EntityManager.GetComponentData<Asked>(self);
                asked.Answer = lookup.Walk(self, asked.Choice.Route, out asked.Found);
                lookup.TryChoose(self, asked.Choice, out asked.Chosen);
                state.EntityManager.SetComponentData(self, asked);
            }
        }
    }

    public sealed class RouteTests
    {
        const ushort Hand = 16, Leg = 17, Grip = 18, Arena = Route.FirstGlobalName + 1, Relic = Route.FirstGlobalName + 2;

        World world;
        EntityManager manager;

        [SetUp]
        public void MakeWorld()
        {
            world = new World("Routes");
            manager = world.EntityManager;
        }

        [TearDown]
        public void DropWorld() => world.Dispose();

        Entity Make() => manager.CreateEntity(ComponentType.ReadWrite<Asked>(), ComponentType.ReadWrite<Targets>());

        Entity MakePart(Entity whole, ushort name = 0)
        {
            var part = Make();
            manager.AddComponentData(part, new PartOf { Whole = whole });
            if (name == 0) return part;
            if (!manager.HasBuffer<FixedPart>(whole)) manager.AddBuffer<FixedPart>(whole);
            manager.GetBuffer<FixedPart>(whole).Add(new FixedPart { Is = part, Name = name });
            return part;
        }

        void Aim(Entity self, Entity target)
        {
            var targets = manager.GetComponentData<Targets>(self);
            targets.Target = target;
            manager.SetComponentData(self, targets);
        }

        Asked Ask(Entity self, Route route, Route other = default)
        {
            manager.SetComponentData(self, new Asked { Choice = new Choice { Route = route, Else = other } });
            world.GetOrCreateSystem<WalkRoutesSystem>().Update(world.Unmanaged);
            return manager.GetComponentData<Asked>(self);
        }

        Entity Go(Entity self, Route route)
        {
            var asked = Ask(self, route);
            return asked.Answer == Answer.Found ? asked.Found : Entity.Null;
        }

        void Link() => world.GetOrCreateSystem<LinkSpawnedSystem>().Update(world.Unmanaged);

        void Attach(Entity thing, Entity holder, ushort name = Grip)
        {
            if (!manager.HasComponent<AttachTo>(thing)) manager.AddComponent<AttachTo>(thing);
            manager.SetComponentData(thing, new AttachTo { Holder = holder, Name = name });
            manager.SetComponentEnabled<AttachTo>(thing, true);
            Link();
        }

        static Route Path(params int[] steps)
        {
            var route = default(Route);
            foreach (var step in steps) route = route.Then((ushort)step);
            return route;
        }

        const int Owner = (int)TargetRole.Owner, Source = (int)TargetRole.Source, Target = (int)TargetRole.Target, Whole = (int)TargetRole.Whole, Me = (int)TargetRole.Me;

        [Test]
        public void RouteHoldsUpToFourSteps()
        {
            var route = Path(Whole, Target, Hand, Arena);

            Assert.AreEqual(4, route.Count);
            Assert.AreEqual(Hand, route[2]);
            Assert.AreEqual(Arena, route[3]);
            Assert.IsTrue(route.IsValid);
            Assert.Throws<InvalidOperationException>(() => route.Then(TargetRole.Me));
            Assert.Throws<ArgumentException>(() => default(Route).Then(TargetRole.Self));
            Assert.IsFalse(new Route { Steps = (ulong)Target << 16 }.IsValid);
            Assert.IsFalse(Route.To(9).IsValid);
            Assert.IsTrue(default(Route).IsSelf);
        }

        [Test]
        public void LegFindsItsOwnTargetThePlayersAndTheHands()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var leg = MakePart(player, Leg);
            var finger = MakePart(hand);
            Entity boss = Make(), sword = Make(), boot = Make();
            Aim(player, boss);
            Aim(boss, player);
            Aim(hand, sword);
            Aim(leg, boot);

            Assert.AreEqual(boot, Go(leg, TargetRole.Target));
            Assert.AreEqual(boss, Go(leg, Path(Whole, Target)));
            Assert.AreEqual(sword, Go(leg, Path(Hand, Target)));
            Assert.AreEqual(sword, Go(player, Path(Hand, Target)));
            Assert.AreEqual(sword, Go(finger, TargetRole.Target));
            Assert.AreEqual(player, Go(finger, TargetRole.Whole));
            Assert.AreEqual(player, Go(player, Path(Target, Target)));
            Assert.AreEqual(player, Go(player, Path(Target, Target, Target, Target)));

            manager.DestroyEntity(boot);
            Assert.AreEqual(Answer.Lost, Ask(leg, TargetRole.Target).Answer);
            Assert.AreEqual(boss, Ask(leg, TargetRole.Target, Path(Whole, Target)).Chosen);
            Assert.AreEqual(Entity.Null, Ask(leg, TargetRole.Target).Chosen);

            manager.DestroyEntity(player);
            Assert.AreEqual(Answer.Lost, Ask(leg, default).Answer);
        }

        [Test]
        public void PickedUpThingIsFoundInTheGripAndTheNewestWins()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var leg = MakePart(player, Leg);
            Entity boss = Make(), sword = Make(), axe = Make(), prey = Make();
            Aim(hand, prey);
            Assert.AreEqual(Answer.Empty, Ask(leg, Path(Hand, Grip)).Answer);

            Attach(sword, hand);
            Assert.AreEqual(sword, Go(leg, Path(Hand, Grip)));
            Assert.AreEqual(prey, Go(leg, Path(Hand, Target)));
            Assert.AreEqual(player, manager.GetComponentData<Targets>(sword).Owner);
            Assert.IsFalse(manager.IsComponentEnabled<AttachTo>(sword));

            Attach(axe, hand);
            Assert.AreEqual(axe, Go(leg, Path(Hand, Grip)));
            manager.DestroyEntity(axe);
            Assert.AreEqual(sword, Go(leg, Path(Hand, Grip)));

            Attach(sword, boss);
            Assert.AreEqual(Entity.Null, Go(leg, Path(Hand, Grip)));
            Assert.AreEqual(sword, Go(boss, Path(Grip)));
            Assert.AreEqual(boss, manager.GetComponentData<Targets>(sword).Owner);

            Attach(sword, Entity.Null);
            Assert.AreEqual(Answer.Empty, Ask(boss, Path(Grip)).Answer);
            Assert.AreEqual(sword, Go(sword, TargetRole.Whole));
        }

        [Test]
        public void FormerFixedPartCannotHideTheLiveAncestorAfterItDies()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var other = MakePart(player, Grip);
            var previous = MakePart(hand, Grip);
            Assert.AreEqual(previous, Go(hand, Path(Grip)));

            Parts.Detach(manager, previous);
            Assert.AreEqual(other, Go(hand, Path(Grip)));

            manager.DestroyEntity(previous);
            var replacement = Make();
            Assert.AreEqual(previous.Index, replacement.Index);
            Assert.AreNotEqual(previous.Version, replacement.Version);
            Assert.AreEqual(other, Go(hand, Path(Grip)));
            Assert.IsTrue(manager.Exists(other) && manager.Exists(replacement));

            Assert.IsTrue(Parts.Attach(manager, replacement, hand, 0));
            Assert.AreEqual(other, Go(hand, Path(Grip)));
        }

        [Test]
        public void AFixedPartDestroyedWhileStillHeldRemainsLostNotAnAncestorAnswer()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var other = MakePart(player, Grip);
            var lost = MakePart(hand, Grip);
            Assert.AreEqual(lost, Go(hand, Path(Grip)));
            manager.DestroyEntity(lost);
            Assert.AreEqual(Answer.Lost, Ask(hand, Path(Grip)).Answer);
            Assert.IsTrue(manager.Exists(other));
        }

        [Test]
        public void AStaleAttachmentRequestCannotGrabTheReplacementHolder()
        {
            var dying = Make();
            var neighbor = Make();
            var bag = Make();
            var coin = Make();
            var hat = Make();
            manager.AddComponent<DropOnDeath>(bag);
            Attach(bag, dying);
            Attach(coin, bag);
            Attach(hat, neighbor);

            Parts.DropWhatStays(manager, dying);
            manager.DestroyEntity(dying);
            var replacement = Make();
            Assert.AreEqual(dying.Index, replacement.Index);
            Assert.AreNotEqual(dying.Version, replacement.Version);
            Assert.AreEqual(Answer.Lost, Ask(bag, TargetRole.Owner).Answer);
            Assert.AreEqual(bag, Go(coin, TargetRole.Whole));
            Assert.AreEqual(hat, Go(neighbor, Path(Grip)));

            Assert.IsFalse(Parts.Attach(manager, hat, dying, Grip));
            Attach(hat, dying);
            Assert.AreEqual(hat, Go(neighbor, Path(Grip)));
            Assert.AreEqual(Answer.Empty, Ask(replacement, Path(Grip)).Answer);

            Assert.IsTrue(Parts.Attach(manager, bag, replacement, Grip));
            Assert.AreEqual(bag, Go(replacement, Path(Grip)));
            Assert.AreEqual(replacement, Go(bag, TargetRole.Owner));
            manager.DestroyEntity(replacement);
            Assert.IsFalse(manager.Exists(bag) || manager.Exists(coin));
            Assert.IsTrue(manager.Exists(neighbor) && manager.Exists(hat));
            Assert.AreEqual(hat, Go(neighbor, Path(Grip)));
        }

        [Test]
        public void AFixedPartReattachedWithoutANewNameKeepsItsOriginalSlot()
        {
            var player = Make();
            var boot = MakePart(player, Grip);
            Parts.Detach(manager, boot);
            Assert.AreEqual(Answer.Empty, Ask(player, Path(Grip)).Answer);
            Assert.IsTrue(Parts.Attach(manager, boot, player, 0));
            Assert.AreEqual(boot, Go(player, Path(Grip)));
        }

        [Test]
        public void ThingCannotBeAttachedInsideItself()
        {
            var bag = Make();
            var pouch = MakePart(bag);

            Assert.IsFalse(Parts.Attach(manager, bag, pouch, Grip));
            Assert.IsFalse(Parts.Attach(manager, bag, bag, Grip));
            Assert.AreEqual(bag, Go(pouch, TargetRole.Whole));
        }

        [Test]
        public void ClimbedNameNeverAnswersTheAsker()
        {
            var player = Make();
            var backpack = MakePart(player, Grip);

            Assert.AreEqual(Answer.Empty, Ask(backpack, Path(Grip)).Answer);
        }

        [Test]
        public void ThingSpawnedAndAttachedAtOnceBelongsToTheHolder()
        {
            Entity shop = Make(), player = Make(), sword = Make();
            manager.AddComponentData(sword, new SpawnedBy { Spawner = shop });

            Attach(sword, player);

            var targets = manager.GetComponentData<Targets>(sword);
            Assert.AreEqual(player, targets.Owner);
            Assert.AreEqual(shop, targets.Source);
            Assert.AreEqual(sword, Go(player, Path(Grip)));
        }

        [Test]
        public void NobodyAimsAtSomethingUntargetableOrSwitchedOff()
        {
            Entity healer = Make(), tank = Make(), boss = Make(), pet = Make();
            var head = MakePart(healer);
            Aim(healer, tank);
            Aim(boss, head);
            manager.SetComponentData(pet, new Targets { Owner = healer });
            manager.AddComponent<Untargetable>(healer);

            Assert.AreEqual(Answer.Lost, Ask(boss, TargetRole.Target).Answer);
            Assert.AreEqual(Answer.Lost, Ask(boss, Path(Target, Whole)).Answer);
            Assert.AreEqual(tank, Go(pet, Path(Owner, Target)));
            Assert.AreEqual(healer, Go(healer, default));

            manager.SetComponentEnabled<Untargetable>(healer, false);
            Assert.AreEqual(head, Go(boss, TargetRole.Target));

            manager.AddComponent<Disabled>(healer);
            Assert.AreEqual(Answer.Lost, Ask(boss, TargetRole.Target).Answer);
        }

        [Test]
        public void ElseNeverAnswersYourselfUnlessYouPickMe()
        {
            var boss = Make();

            Assert.AreEqual(Entity.Null, Ask(boss, TargetRole.Target).Chosen);
            Assert.AreEqual(Entity.Null, Ask(boss, TargetRole.Target, TargetRole.Whole).Chosen);
            Assert.AreEqual(boss, Ask(boss, TargetRole.Target, TargetRole.Me).Chosen);
        }

        [Test]
        public void GlobalNameIsFoundFromAnywhere()
        {
            Entity asker = Make(), centre = Make(), prey = Make();
            Aim(centre, prey);
            Assert.AreEqual(Answer.Empty, Ask(asker, Path(Arena)).Answer);

            manager.AddComponentData(centre, new GlobalName { Name = Arena });
            Link();
            Assert.AreEqual(centre, Go(asker, Path(Arena)));
            Assert.AreEqual(prey, Go(asker, Path(Arena, Target)));
            Assert.AreEqual(Answer.Empty, Ask(asker, Path(Relic)).Answer);

            manager.DestroyEntity(centre);
            Assert.AreEqual(Answer.Lost, Ask(asker, Path(Arena)).Answer);
            var next = Make();
            manager.AddComponentData(next, new GlobalName { Name = Arena });
            Link();
            Assert.AreEqual(next, Go(asker, Path(Arena)));
        }

        [Test]
        public void RenamedAndRemovedGlobalNamesAreLostAndCanBeClaimedAgain()
        {
            var asker = Make();
            var centre = Make();
            var replacement = Make();
            Assert.AreEqual(Answer.Empty, Ask(asker, Path(Arena)).Answer);
            manager.AddComponentData(centre, new GlobalName { Name = Arena });
            Link();
            Assert.AreEqual(centre, Go(asker, Path(Arena)));
            Assert.AreEqual(Answer.Empty, Ask(asker, Path(Relic)).Answer);

            manager.SetComponentData(centre, new GlobalName { Name = Relic });
            var stale = Ask(asker, Path(Arena));
            Assert.AreEqual(Answer.Lost, stale.Answer);
            Assert.AreEqual(Entity.Null, stale.Chosen);
            Link();
            Assert.AreEqual(Answer.Lost, Ask(asker, Path(Arena)).Answer);
            Assert.AreEqual(centre, Go(asker, Path(Relic)));

            manager.AddComponentData(replacement, new GlobalName { Name = Arena });
            Link();
            Assert.AreEqual(replacement, Go(asker, Path(Arena)));
            Assert.AreEqual(centre, Go(asker, Path(Relic)));

            manager.RemoveComponent<GlobalName>(centre);
            stale = Ask(asker, Path(Relic));
            Assert.AreEqual(Answer.Lost, stale.Answer);
            Assert.AreEqual(Entity.Null, stale.Chosen);
            Link();
            Assert.AreEqual(Answer.Lost, Ask(asker, Path(Relic)).Answer);
            Assert.AreEqual(replacement, Go(asker, Path(Arena)));
            Assert.IsTrue(manager.Exists(centre));

            manager.RemoveComponent<GlobalName>(replacement);
            Link();
            stale = Ask(asker, Path(Arena));
            Assert.AreEqual(Answer.Lost, stale.Answer);
            Assert.AreEqual(Entity.Null, stale.Chosen);
            Assert.AreEqual(Answer.Lost, Ask(asker, Path(Relic)).Answer);
        }

        [Test]
        public void DisabledGlobalOwnerStillReservesTheNameUntilItIsRemoved()
        {
            var asker = Make();
            var owner = Make();
            var next = Make();
            manager.AddComponentData(owner, new GlobalName { Name = Arena });
            Link();
            manager.AddComponent<Disabled>(owner);
            manager.AddComponentData(next, new GlobalName { Name = Arena });
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, "Tl Targets: two objects have the same global name. Routes find the first one.");
            Link();
            var lost = Ask(asker, Path(Arena));
            Assert.AreEqual(Answer.Lost, lost.Answer);
            Assert.AreEqual(Entity.Null, lost.Chosen);
            manager.RemoveComponent<Disabled>(owner);
            Link();
            Assert.AreEqual(owner, Go(asker, Path(Arena)));
            manager.RemoveComponent<GlobalName>(owner);
            Link();
            Assert.AreEqual(next, Go(asker, Path(Arena)));
        }

        [Test]
        public void RandomRoutesMatchASecondWayOfFindingTheAnswer()
        {
            var random = new Random(7);
            var steps = new[] { 1, Owner, Source, Target, 5, Whole, Me, 16, 17, 18, Arena, Relic };
            var wrong = new List<string>();
            for (var round = 0; round < 60; round++)
            {
                world.Dispose();
                MakeWorld();
                var things = Enumerable.Range(0, 24).Select(_ => Make()).ToArray();
                Entity Pick() => random.Next(3) == 0 ? Entity.Null : things[random.Next(things.Length)];
                for (var i = 0; i < things.Length; i++)
                {
                    manager.SetComponentData(things[i], new Targets { Owner = Pick(), Source = Pick(), Target = Pick(), Custom = Pick() });
                    if (i > 0 && random.Next(3) == 0) manager.AddComponentData(things[i], new PartOf { Whole = things[random.Next(i)] });
                    manager.AddBuffer<FixedPart>(things[i]);
                    manager.AddBuffer<AddedPart>(things[i]);
                    if (random.Next(8) == 0) manager.AddComponent<Untargetable>(things[i]);
                    if (random.Next(10) == 0) manager.AddComponent<Disabled>(things[i]);
                }
                foreach (var part in things)
                    if (WholeOf(part) != Entity.Null)
                    {
                        if (random.Next(2) == 0) manager.GetBuffer<FixedPart>(WholeOf(part)).Add(new FixedPart { Is = part, Name = (ushort)(16 + random.Next(3)) });
                        else manager.GetBuffer<AddedPart>(WholeOf(part)).Add(new AddedPart { Is = part, Name = (ushort)(16 + random.Next(3)) });
                    }
                for (var i = 0; i < 12; i++)
                    manager.GetBuffer<AddedPart>(things[random.Next(things.Length)]).Add(new AddedPart { Is = things[random.Next(things.Length)], Name = (ushort)(16 + random.Next(3)) });
                var centre = things.First(x => !manager.HasComponent<Disabled>(x));
                manager.AddComponentData(centre, new GlobalName { Name = Arena });
                Link();
                for (var ask = 0; ask < 60; ask++)
                {
                    var self = things[random.Next(things.Length)];
                    var path = Enumerable.Range(0, random.Next(5)).Select(_ => steps[random.Next(steps.Length)]).ToArray();
                    var expected = Slowly(self, path, centre);
                    var got = Go(self, Path(path));
                    if (got != expected) wrong.Add($"round {round}: {self} by {string.Join(" > ", path)} gave {got}, expected {expected}");
                }
            }
            Assert.AreEqual(0, wrong.Count, string.Join("\n", wrong.Take(5)));
        }

        Entity WholeOf(Entity part) => manager.HasComponent<PartOf>(part) ? manager.GetComponentData<PartOf>(part).Whole : Entity.Null;

        List<Entity> Up(Entity from)
        {
            var up = new List<Entity>();
            for (; from != Entity.Null; from = WholeOf(from)) up.Add(from);
            return up;
        }

        bool IsOn(Entity entity) => Up(entity).All(x => !manager.HasComponent<Disabled>(x));

        Entity Slowly(Entity self, int[] path, Entity centre)
        {
            if (!IsOn(self)) return Entity.Null;
            var at = self;
            foreach (var step in path)
            {
                var up = Up(at);
                var to = Entity.Null;
                if (step == Me) to = at;
                else if (step == Whole) to = up.Last();
                else if (step == Arena) to = centre;
                else if (step >= Owner && step <= 5)
                {
                    to = up.Select(x => manager.GetComponentData<Targets>(x).Stored((TargetRole)step)).FirstOrDefault(x => x != Entity.Null);
                    if (to == Entity.Null && step <= Source && up.Count > 1) to = up.Last();
                }
                else if (step >= 16 && step < Route.FirstGlobalName)
                    to = up.Select(holder => Called(holder, step, at)).Where(x => x.Count > 0).Select(x => x.FirstOrDefault(IsOn)).FirstOrDefault();
                if (to == Entity.Null || !IsOn(to)) return Entity.Null;
                at = to;
            }
            var aimed = Array.IndexOf(path, Target) >= 0 || Array.IndexOf(path, 5) >= 0;
            return aimed && at != self && Up(at).Any(x => manager.HasComponent<Untargetable>(x)) ? Entity.Null : at;
        }

        List<Entity> Called(Entity holder, int name, Entity asker)
        {
            var added = manager.GetBuffer<AddedPart>(holder).AsNativeArray().ToArray().Reverse().Where(x => x.Name == name).Select(x => x.Is);
            var baked = manager.GetBuffer<FixedPart>(holder).AsNativeArray().ToArray().Where(x => !x.Detached && x.Name == name).Select(x => x.Is);
            return added.Concat(baked).Where(x => x != asker && WholeOf(x) == holder).ToList();
        }

        [TestCase(false, 0)]
        [TestCase(true, 0)]
        [TestCase(false, 1)]
        [TestCase(true, 1)]
        [TestCase(false, 2)]
        [TestCase(true, 2)]
        public void BakedNestedPartCarriesAllOfItsChildrenWhenDetached(bool dropOnDeath, int innerGroup)
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var grip = MakePart(hand, Grip);
            var neighbor = MakePart(player, Leg);

            var original = manager.AddBuffer<LinkedEntityGroup>(player);
            original.Add(player);
            original.Add(hand);
            original.Add(grip);
            original.Add(neighbor);
            Assert.IsFalse(manager.HasBuffer<LinkedEntityGroup>(hand));
            Assert.AreEqual(grip, Go(player, Path(Hand, Grip)));
            Assert.AreEqual(player, Go(grip, TargetRole.Whole));

            Entity tool = Entity.Null;
            if (innerGroup == 1)
            {
                tool = Make();
                Assert.IsTrue(Parts.Attach(manager, tool, hand, 0));
                CollectionAssert.AreEqual(new[] { hand, tool },
                    manager.GetBuffer<LinkedEntityGroup>(hand, true).AsNativeArray().Reinterpret<Entity>().ToArray());
            }
            else if (innerGroup == 2)
            {
                var inner = manager.AddBuffer<LinkedEntityGroup>(hand);
                inner.Add(hand);
                inner.Add(grip);
            }

            if (dropOnDeath)
            {
                manager.AddComponent<DropOnDeath>(hand);
                Parts.DropWhatStays(manager, player);
            }
            else Parts.Detach(manager, hand);

            Assert.AreEqual(hand, manager.GetComponentData<PartOf>(grip).Whole);
            Assert.AreEqual(grip, Go(hand, Path(Grip)));
            Assert.AreEqual(hand, Go(grip, TargetRole.Whole));
            CollectionAssert.AreEqual(new[] { player, neighbor },
                manager.GetBuffer<LinkedEntityGroup>(player, true).AsNativeArray().Reinterpret<Entity>().ToArray(),
                "the former owner must no longer contain any member of the detached subtree");

            var other = Make();
            Assert.IsTrue(Parts.Attach(manager, hand, other, Hand));
            var carried = manager.GetBuffer<LinkedEntityGroup>(other, true).AsNativeArray().Reinterpret<Entity>().ToArray();
            Assert.AreEqual(other, carried[0]);
            CollectionAssert.AreEquivalent(innerGroup == 1
                ? new[] { other, hand, grip, tool } : new[] { other, hand, grip }, carried);

            manager.DestroyEntity(player);
            Assert.IsFalse(manager.Exists(neighbor));
            Assert.IsTrue(manager.Exists(hand) && manager.Exists(grip));
            if (innerGroup == 1) Assert.IsTrue(manager.Exists(tool));
            manager.DestroyEntity(other);
            Assert.IsFalse(manager.Exists(hand) || manager.Exists(grip));
            if (innerGroup == 1) Assert.IsFalse(manager.Exists(tool));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NestedDetachmentPreservesOnlyExplicitlyOwnedVisualMembers(bool dropOnDeath)
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var grip = MakePart(hand, Grip);
            var neighbor = MakePart(player, Leg);
            var handVisual = manager.CreateEntity();
            var gripVisual = manager.CreateEntity();
            var neighborVisual = manager.CreateEntity();
            var otherVisual = manager.CreateEntity();

            var rootGroup = manager.AddBuffer<LinkedEntityGroup>(player);
            foreach (var member in new[] { player, hand, handVisual, grip, gripVisual, neighbor, neighborVisual, otherVisual })
                rootGroup.Add(member);
            var handGroup = manager.AddBuffer<LinkedEntityGroup>(hand);
            handGroup.Add(hand);
            handGroup.Add(handVisual);
            var gripGroup = manager.AddBuffer<LinkedEntityGroup>(grip);
            gripGroup.Add(grip);
            gripGroup.Add(gripVisual);
            var neighborGroup = manager.AddBuffer<LinkedEntityGroup>(neighbor);
            neighborGroup.Add(neighbor);
            neighborGroup.Add(neighborVisual);
            Assert.AreEqual(grip, Go(player, Path(Hand, Grip)));

            if (dropOnDeath)
            {
                manager.AddComponent<DropOnDeath>(hand);
                Parts.DropWhatStays(manager, player);
            }
            else Parts.Detach(manager, hand);

            CollectionAssert.AreEqual(new[] { player, neighbor, neighborVisual, otherVisual },
                manager.GetBuffer<LinkedEntityGroup>(player, true).AsNativeArray().Reinterpret<Entity>().ToArray());
            CollectionAssert.AreEqual(new[] { hand, handVisual, grip, gripVisual },
                manager.GetBuffer<LinkedEntityGroup>(hand, true).AsNativeArray().Reinterpret<Entity>().ToArray());
            CollectionAssert.AreEqual(new[] { grip, gripVisual },
                manager.GetBuffer<LinkedEntityGroup>(grip, true).AsNativeArray().Reinterpret<Entity>().ToArray());
            CollectionAssert.AreEqual(new[] { neighbor, neighborVisual },
                manager.GetBuffer<LinkedEntityGroup>(neighbor, true).AsNativeArray().Reinterpret<Entity>().ToArray());

            manager.DestroyEntity(player);
            Assert.IsFalse(manager.Exists(neighbor) || manager.Exists(neighborVisual) || manager.Exists(otherVisual));
            Assert.IsTrue(manager.Exists(hand) && manager.Exists(handVisual) && manager.Exists(grip) && manager.Exists(gripVisual));
            manager.DestroyEntity(hand);
            Assert.IsFalse(manager.Exists(hand) || manager.Exists(handVisual) || manager.Exists(grip) || manager.Exists(gripVisual));
        }

        [Test]
        public void WhatIsHeldIsDestroyedWithItsHolderAndWhatWasDroppedIsNot()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            Entity bag = Make(), pouch = Make(), sword = Make(), coin = Make();
            Attach(bag, hand);
            Attach(pouch, bag);
            Attach(sword, hand);
            Attach(coin, pouch);
            Attach(bag, Entity.Null);

            manager.DestroyEntity(player);

            Assert.IsFalse(manager.Exists(sword));
            Assert.IsTrue(manager.Exists(bag) && manager.Exists(pouch) && manager.Exists(coin));
            manager.DestroyEntity(bag);
            Assert.IsFalse(manager.Exists(pouch) || manager.Exists(coin));
        }

        [Test]
        public void KilledPlayerDropsWhatStaysWithWhatThatHolds()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            Entity hat = Make(), sword = Make(), gem = Make();
            manager.AddComponent<DropOnDeath>(sword);
            manager.AddComponent<DropOnDeath>(gem);
            Attach(gem, sword);
            Attach(hat, player, Leg);
            Attach(sword, hand);

            Parts.DropWhatStays(manager, player);

            Assert.AreEqual(Answer.Empty, Ask(hand, Path(Grip)).Answer);
            Assert.AreEqual(sword, manager.GetComponentData<PartOf>(gem).Whole);
            manager.DestroyEntity(player);
            Assert.IsFalse(manager.Exists(hat));
            Assert.IsTrue(manager.Exists(sword) && manager.Exists(gem));
        }
    }
}
