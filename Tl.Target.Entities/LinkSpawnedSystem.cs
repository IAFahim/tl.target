using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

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
        ComponentLookup<Targets> targets;
        ComponentLookup<SpawnedBy> spawnedBy;
        ComponentLookup<PartOf> parts;
        ComponentLookup<AimOnSpawn> aims;
        ComponentLookup<PrefabTargets> prefabs;
        EntityStorageInfoLookup alive;

        public SpawnLinker(ref SystemState state)
        {
            justSpawned = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Targets>().WithAllRW<SpawnedBy>().Build(ref state);
            targets = state.GetComponentLookup<Targets>(false);
            spawnedBy = state.GetComponentLookup<SpawnedBy>(false);
            parts = state.GetComponentLookup<PartOf>(true);
            aims = state.GetComponentLookup<AimOnSpawn>(true);
            prefabs = state.GetComponentLookup<PrefabTargets>(true);
            alive = state.GetEntityStorageInfoLookup();
            state.RequireForUpdate(justSpawned);
        }

        public void LinkAll(ref SystemState state)
        {
            if (justSpawned.IsEmpty) return;
            state.CompleteDependency();
            targets.Update(ref state);
            spawnedBy.Update(ref state);
            parts.Update(ref state);
            aims.Update(ref state);
            prefabs.Update(ref state);
            alive.Update(ref state);
            var spawned = justSpawned.ToEntityArray(Allocator.TempJob);
            new LinkJob { Spawned = spawned, Targets = targets, SpawnedBy = spawnedBy, Parts = parts, Aims = aims, Prefabs = prefabs, Alive = alive }.Run();
            spawned.Dispose();
        }

        [BurstCompile]
        struct LinkJob : IJob
        {
            [ReadOnly] public NativeArray<Entity> Spawned;
            public ComponentLookup<Targets> Targets;
            public ComponentLookup<SpawnedBy> SpawnedBy;
            [ReadOnly] public ComponentLookup<PartOf> Parts;
            [ReadOnly] public ComponentLookup<AimOnSpawn> Aims;
            [ReadOnly] public ComponentLookup<PrefabTargets> Prefabs;
            [ReadOnly] public EntityStorageInfoLookup Alive;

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
                if (Lives(spawn.NewTarget)) linked.Target = spawn.NewTarget;
                else if (!Lives(linked.Target))
                {
                    var aim = Aims.TryGetComponent(entity, out var chosen) ? chosen.At : TargetRole.Target;
                    Find(spawn.Spawner, aim, out linked.Target);
                }
                if (!Lives(linked.Custom)) Find(spawn.Spawner, TargetRole.Custom, out linked.Custom);
                Targets[entity] = linked;
            }

            void LinkWholeFirst(Entity spawner)
            {
                for (var level = 0; level < TargetLookup.MostLevels && Lives(spawner); level++)
                {
                    if (!Parts.TryGetComponent(spawner, out var partOf) || !Lives(partOf.Whole)) break;
                    spawner = partOf.Whole;
                }
                if (Lives(spawner)) Link(spawner);
            }

            Entity OwnerOfWhatItSpawns(Entity spawner)
            {
                var gone = Entity.Null;
                var part = spawner;
                for (var level = 0; level <= TargetLookup.MostLevels && Lives(part); level++)
                {
                    if (Targets.TryGetComponent(part, out var stored) && stored.Owner != Entity.Null)
                    {
                        if (Lives(stored.Owner)) return stored.Owner;
                        if (gone == Entity.Null) gone = stored.Owner;
                    }
                    if (!Parts.TryGetComponent(part, out var partOf) || partOf.Whole == Entity.Null) break;
                    part = partOf.Whole;
                }
                return gone != Entity.Null ? gone : part;
            }

            bool Lives(Entity entity) => TargetLookup.Lives(in Alive, entity);

            bool Find(Entity self, TargetRole role, out Entity found)
                => TargetLookup.TryGet(in Targets, in Parts, in Alive, self, role, out found);
        }
    }
}
