using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Transforms;

namespace Tl.Targeting
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(BeginSimulationEntityCommandBufferSystem))]
    [UpdateBefore(typeof(FixedStepSimulationSystemGroup))]
    public partial struct LinkSpawnedSystem : ISystem
    {
        SpawnLinker linker;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => linker = new SpawnLinker(ref state);

        [BurstCompile]
        public void OnUpdate(ref SystemState state) => linker.LinkAll(ref state);
    }

    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(BeginFixedStepSimulationEntityCommandBufferSystem))]
    public partial struct LinkSpawnedAtStepStartSystem : ISystem
    {
        SpawnLinker linker;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => linker = new SpawnLinker(ref state);

        [BurstCompile]
        public void OnUpdate(ref SystemState state) => linker.LinkAll(ref state);
    }

    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(EndFixedStepSimulationEntityCommandBufferSystem))]
    public partial struct LinkSpawnedAtStepEndSystem : ISystem
    {
        SpawnLinker linker;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => linker = new SpawnLinker(ref state);

        [BurstCompile]
        public void OnUpdate(ref SystemState state) => linker.LinkAll(ref state);
    }

    [BurstCompile]
    struct SpawnLinker
    {
        EntityQuery justSpawned;
        EntityQuery toAttach;
        EntityQuery toFill;
        EntityQuery named;
        ComponentLookup<Targets> targets;
        ComponentLookup<SpawnedBy> spawnedBy;
        ComponentLookup<AimOnSpawn> aims;
        ComponentLookup<PrefabTargets> prefabs;
        RouteWalker walker;

        public SpawnLinker(ref SystemState state)
        {
            justSpawned = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Targets>().WithAllRW<SpawnedBy>().Build(ref state);
            toAttach = new EntityQueryBuilder(Allocator.Temp).WithAllRW<AttachTo>().Build(ref state);
            toFill = new EntityQueryBuilder(Allocator.Temp).WithAll<SpawnsWith, Targets>().WithAllRW<WaitsForExtras>().Build(ref state);
            named = new EntityQueryBuilder(Allocator.Temp).WithAll<GlobalName>().Build(ref state);
            targets = state.GetComponentLookup<Targets>(false);
            spawnedBy = state.GetComponentLookup<SpawnedBy>(false);
            aims = state.GetComponentLookup<AimOnSpawn>(true);
            prefabs = state.GetComponentLookup<PrefabTargets>(true);
            walker = new RouteWalker(ref state);
        }

        public void LinkAll(ref SystemState state)
        {
            if (!named.IsEmptyIgnoreFilter) GlobalNames.Refresh(ref state, named);
            if (!justSpawned.IsEmpty) LinkSpawned(ref state);
            for (var inside = 0; !toFill.IsEmpty; inside++) SpawnExtras(ref state, inside < TlSpawnsWith.MostInsideEachOther);
            if (!toAttach.IsEmpty) AttachAll(ref state);
        }

        void LinkSpawned(ref SystemState state)
        {
            state.CompleteDependency();
            targets.Update(ref state);
            spawnedBy.Update(ref state);
            aims.Update(ref state);
            prefabs.Update(ref state);
            walker.Update(ref state);
            var spawned = justSpawned.ToEntityArray(Allocator.TempJob);
            new LinkJob { Spawned = spawned, Targets = targets, SpawnedBy = spawnedBy, Aims = aims, Prefabs = prefabs, Walker = walker }.Run();
            spawned.Dispose();
        }

        void SpawnExtras(ref SystemState state, bool isAllowed)
        {
            var manager = state.EntityManager;
            state.CompleteDependency();
            var things = toFill.ToEntityArray(Allocator.Temp);
            foreach (var thing in things) manager.SetComponentEnabled<WaitsForExtras>(thing, false);
            if (!isAllowed) UnityEngine.Debug.LogError("Tl Targets: things spawn with things that spawn with things, more than 8 deep. Check that no prefab spawns with itself.");
            else
                foreach (var thing in things)
                {
                    var extras = manager.GetBuffer<SpawnsWith>(thing, true).ToNativeArray(Allocator.Temp);
                    foreach (var extra in extras) SpawnExtra(ref state, thing, extra);
                    extras.Dispose();
                }
            things.Dispose();
        }

        void SpawnExtra(ref SystemState state, Entity self, SpawnsWith extra)
        {
            var manager = state.EntityManager;
            if (!manager.Exists(extra.Prefab)) return;
            targets.Update(ref state);
            walker.Update(ref state);
            if (walker.Walk(in targets, self, extra.In, out var holder) != Answer.Found)
            {
                UnityEngine.Debug.LogError("Tl Targets: something spawns with an extra, but the object that should hold it was not found.");
                return;
            }
            var made = manager.Instantiate(extra.Prefab);
            Parts.Attach(manager, made, holder, extra.Name);
            if (manager.HasComponent<Targets>(made))
            {
                var linked = manager.GetComponentData<Targets>(made);
                linked.Source = self;
                manager.SetComponentData(made, linked);
            }
            if (manager.HasComponent<SpawnedBy>(made)) manager.SetComponentEnabled<SpawnedBy>(made, false);
            if (!manager.HasComponent<LocalTransform>(made) || !manager.HasComponent<Parent>(made)) return;
            var place = manager.GetComponentData<LocalTransform>(extra.Prefab);
            place.Position = extra.Position;
            place.Rotation = extra.Rotation;
            manager.SetComponentData(made, place);
        }

        void AttachAll(ref SystemState state)
        {
            var manager = state.EntityManager;
            var things = toAttach.ToEntityArray(Allocator.Temp);
            foreach (var thing in things)
            {
                var to = manager.GetComponentData<AttachTo>(thing);
                manager.SetComponentEnabled<AttachTo>(thing, false);
                if (to.Holder == Entity.Null) Parts.Detach(manager, thing);
                else Parts.Attach(manager, thing, to.Holder, to.Name);
            }
            things.Dispose();
        }

        [BurstCompile]
        struct LinkJob : IJob
        {
            [ReadOnly] public NativeArray<Entity> Spawned;
            public ComponentLookup<Targets> Targets;
            public ComponentLookup<SpawnedBy> SpawnedBy;
            [ReadOnly] public ComponentLookup<AimOnSpawn> Aims;
            [ReadOnly] public ComponentLookup<PrefabTargets> Prefabs;
            public RouteWalker Walker;

            public void Execute()
            {
                foreach (var entity in Spawned)
                    Link(entity);
            }

            void Link(Entity entity)
            {
                if (!Targets.HasComponent(entity) || !SpawnedBy.HasComponent(entity) || !SpawnedBy.IsComponentEnabled(entity)) return;
                SpawnedBy.SetComponentEnabled(entity, false);
                var spawn = SpawnedBy[entity];
                if (spawn.Spawner == Entity.Null) return;
                LinkWholeFirst(spawn.Spawner);

                var linked = Targets[entity];
                if (Prefabs.TryGetComponent(entity, out var prefab))
                {
                    linked.Target = prefab.Target;
                    linked.Custom = prefab.Custom;
                }
                linked.Owner = OwnerOfWhatItSpawns(spawn.Spawner);
                linked.Source = spawn.Spawner;
                if (Walker.Exists(spawn.NewTarget)) linked.Target = spawn.NewTarget;
                else if (!Walker.Exists(linked.Target))
                {
                    var aim = Aims.TryGetComponent(entity, out var chosen) ? chosen.At : TargetRole.Target;
                    Walker.TryGet(in Targets, spawn.Spawner, aim, out linked.Target);
                }
                if (!Walker.Exists(linked.Custom)) Walker.TryGet(in Targets, spawn.Spawner, TargetRole.Custom, out linked.Custom);
                Targets[entity] = linked;
            }

            void LinkWholeFirst(Entity spawner)
            {
                for (var level = 0; level < RouteWalker.MostLevels && Walker.Exists(spawner); level++)
                {
                    if (!Walker.TryGetWhole(spawner, out var whole)) break;
                    spawner = whole;
                }
                if (Walker.Exists(spawner)) Link(spawner);
            }

            Entity OwnerOfWhatItSpawns(Entity spawner)
            {
                for (var level = 0; level <= RouteWalker.MostLevels && Walker.Exists(spawner); level++)
                {
                    if (Targets.TryGetComponent(spawner, out var stored) && stored.Owner != Entity.Null) return stored.Owner;
                    if (!Walker.TryGetWhole(spawner, out var whole)) break;
                    spawner = whole;
                }
                return spawner;
            }
        }
    }
}
