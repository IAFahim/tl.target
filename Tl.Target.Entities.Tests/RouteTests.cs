using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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
        public void RandomRoutesMatchASecondWayOfFindingTheAnswer()
        {
            var random = new System.Random(7);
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
            var baked = manager.GetBuffer<FixedPart>(holder).AsNativeArray().ToArray().Where(x => x.Name == name).Select(x => x.Is);
            return added.Concat(baked).Where(x => x != asker && WholeOf(x) == holder).ToList();
        }

        static readonly quaternion Quarter = new quaternion(0f, 0f, math.sin(math.PI / 4f), math.cos(math.PI / 4f));

        void Stand(Entity thing, float x, float y, float scale = 1f)
            => manager.AddComponentData(thing, new LocalTransform { Position = new float3(x, y, 0f), Rotation = Quarter, Scale = scale });

        static void Near(float x, float y, float3 place) => Assert.Less(math.length(place - new float3(x, y, 0f)), 0.001f, place.ToString());

        Entity Prefab()
        {
            var prefab = Make();
            manager.AddComponent<Prefab>(prefab);
            manager.AddComponent<SpawnedBy>(prefab);
            manager.AddBuffer<LinkedEntityGroup>(prefab).Add(prefab);
            return prefab;
        }

        void SpawnWith(Entity holder, params SpawnsWith[] extras)
        {
            manager.AddComponent<WaitsForExtras>(holder);
            var list = manager.AddBuffer<SpawnsWith>(holder);
            foreach (var extra in extras) list.Add(extra);
        }

        [Test]
        public void WhatIsHeldMovesWithItsHolderAndStaysWhereItIsDropped()
        {
            var player = Make();
            var hand = MakePart(player, Hand);
            var sword = Make();
            Stand(player, 10f, 0f, 2f);
            Stand(hand, 1f, 0f);
            manager.AddComponentData(hand, new Parent { Value = player });
            Stand(sword, 10f, 6f);

            Attach(sword, hand);

            Assert.AreEqual(hand, manager.GetComponentData<Parent>(sword).Value);
            var held = manager.GetComponentData<LocalTransform>(sword);
            Near(0f, -2f, held.Position);
            Assert.AreEqual(0.5f, held.Scale, 0.001f);
            Stand(player, 20f, 0f, 2f);
            Attach(sword, Entity.Null);

            Assert.IsFalse(manager.HasComponent<Parent>(sword));
            Near(20f, 6f, manager.GetComponentData<LocalTransform>(sword).Position);
            Assert.AreEqual(1f, manager.GetComponentData<LocalTransform>(sword).Scale, 0.001f);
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
        public void PrefabSpawnsWithWhatItListsAndSoDoesWhatItLists()
        {
            Entity gem = Prefab(), sword = Prefab(), wolf = Make();
            Stand(sword, 0f, 0f, 3f);
            SpawnWith(sword, new SpawnsWith { Prefab = gem, Name = Grip, Rotation = quaternion.identity });
            var player = Make();
            var hand = MakePart(player, Hand);
            Stand(player, 5f, 5f);
            Stand(hand, 1f, 0f);
            Aim(player, wolf);
            SpawnWith(player, new SpawnsWith { Prefab = sword, In = Path(Hand), Name = Grip, Position = new float3(0f, 7f, 0f), Rotation = quaternion.identity });

            Link();
            Link();

            var made = Go(player, Path(Hand, Grip));
            Assert.AreNotEqual(Entity.Null, made);
            Assert.AreNotEqual(sword, made);
            Assert.AreEqual(1, manager.GetBuffer<AddedPart>(hand).Length);
            var targets = manager.GetComponentData<Targets>(made);
            Assert.AreEqual(player, targets.Owner);
            Assert.AreEqual(player, targets.Source);
            Assert.AreEqual(wolf, Go(made, TargetRole.Target));
            Near(0f, 7f, manager.GetComponentData<LocalTransform>(made).Position);
            Assert.AreEqual(3f, manager.GetComponentData<LocalTransform>(made).Scale);
            var inside = Go(made, Path(Grip));
            Assert.AreEqual(player, manager.GetComponentData<Targets>(inside).Owner);
            Assert.AreEqual(made, manager.GetComponentData<Targets>(inside).Source);

            var arrow = Make();
            manager.AddComponentData(arrow, new SpawnedBy { Spawner = made });
            Link();
            Assert.AreEqual(player, manager.GetComponentData<Targets>(arrow).Owner);
            Assert.AreEqual(wolf, manager.GetComponentData<Targets>(arrow).Target);
            manager.DestroyEntity(player);
            Assert.IsFalse(manager.Exists(made) || manager.Exists(inside));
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

        [Test]
        public void PrefabThatSpawnsWithItselfStops()
        {
            Entity egg = Prefab(), other = Prefab();
            SpawnWith(egg, new SpawnsWith { Prefab = other, Name = Grip, Rotation = quaternion.identity });
            SpawnWith(other, new SpawnsWith { Prefab = egg, Name = Grip, Rotation = quaternion.identity });
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("more than 8 deep"));
            manager.Instantiate(egg);

            Link();

            using var eggs = manager.CreateEntityQuery(ComponentType.ReadOnly<SpawnsWith>());
            Assert.AreEqual(9, eggs.CalculateEntityCount());
        }
    }
}
