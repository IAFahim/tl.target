using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace Tl.Targeting
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(BeginSimulationEntityCommandBufferSystem))]
    public partial struct LinkSpawnedSystem : ISystem
    {
        EntityQuery justSpawned;
        ComponentLookup<Targets> targets;
        ComponentLookup<SpawnedBy> spawnedBy;
        ComponentLookup<PartOf> parts;
        ComponentLookup<AimOnSpawn> aims;
        EntityStorageInfoLookup alive;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            justSpawned = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Targets>().WithAllRW<SpawnedBy>().Build(ref state);
            targets = state.GetComponentLookup<Targets>(false);
            spawnedBy = state.GetComponentLookup<SpawnedBy>(false);
            parts = state.GetComponentLookup<PartOf>(true);
            aims = state.GetComponentLookup<AimOnSpawn>(true);
            alive = state.GetEntityStorageInfoLookup();
            state.RequireForUpdate(justSpawned);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            targets.Update(ref state);
            spawnedBy.Update(ref state);
            parts.Update(ref state);
            aims.Update(ref state);
            alive.Update(ref state);
            var spawned = justSpawned.ToEntityArray(Allocator.TempJob);
            new LinkJob { Spawned = spawned, Targets = targets, SpawnedBy = spawnedBy, Parts = parts, Aims = aims, Alive = alive }.Run();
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
                if (!TargetLookup.Lives(in Alive, spawn.Spawner)) return;
                LinkWholeFirst(spawn.Spawner);

                var linked = Targets[entity];
                linked.Owner = Find(spawn.Spawner, TargetRole.Owner, out var owner) ? owner : spawn.Spawner;
                linked.Source = spawn.Spawner;
                if (TargetLookup.Lives(in Alive, spawn.NewTarget)) linked.Target = spawn.NewTarget;
                else if (!TargetLookup.Lives(in Alive, linked.Target))
                {
                    var aim = Aims.TryGetComponent(entity, out var chosen) ? chosen.At : TargetRole.Target;
                    Find(spawn.Spawner, aim, out linked.Target);
                }
                if (!TargetLookup.Lives(in Alive, linked.Custom)) Find(spawn.Spawner, TargetRole.Custom, out linked.Custom);
                Targets[entity] = linked;
            }

            void LinkWholeFirst(Entity spawner)
            {
                while (Parts.TryGetComponent(spawner, out var partOf) && TargetLookup.Lives(in Alive, partOf.Whole))
                    spawner = partOf.Whole;
                Link(spawner);
            }

            bool Find(Entity self, TargetRole role, out Entity found)
                => TargetLookup.TryGet(in Targets, in Parts, in Alive, self, role, out found);
        }
    }
}
