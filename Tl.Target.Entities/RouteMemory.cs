using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace Tl.Targeting
{
    public struct TargetVersion : IComponentData
    {
        public uint Value;
        internal uint More;

        internal ulong Whole
        {
            readonly get => (ulong)More << 32 | Value;
            set => (More, Value) = ((uint)(value >> 32), (uint)value);
        }

        internal static ulong Mix(ulong into, ulong value)
        {
            into = (into ^ value) * 0x9E3779B97F4A7C15ul;
            return into ^ into >> 32;
        }

        internal static ulong Mix(ulong into, Entity entity) => Mix(into, (ulong)(uint)entity.Version << 32 | (uint)entity.Index);
    }

    public struct RouteMemory : System.IEquatable<RouteMemory>
    {
        internal const int Most = 4;

        Entity first;
        Entity second;
        Entity third;
        Entity fourth;
        internal Entity Found;
        internal Route Route;
        public uint Sum;
        internal uint More;
        public byte Count;

        public readonly bool RequiresTargetableForLock => Route.IsSelf || Route.IsAimed;

        internal ulong Whole
        {
            readonly get => (ulong)More << 32 | Sum;
            set => (More, Sum) = ((uint)(value >> 32), (uint)value);
        }

        public readonly bool Equals(RouteMemory other)
            => first == other.first && second == other.second && third == other.third && fourth == other.fourth && Found == other.Found && Route == other.Route && Whole == other.Whole && Count == other.Count;

        internal readonly Entity this[int index] => index switch
        {
            0 => first,
            1 => second,
            2 => third,
            _ => fourth
        };

        internal void Add(Entity entity)
        {
            switch (Count++)
            {
                case 0: first = entity; break;
                case 1: second = entity; break;
                case 2: third = entity; break;
                default: fourth = entity; break;
            }
        }
    }

    interface IPath
    {
        bool IsWanted { get; }
        void Read(Entity entity);
        void CannotRemember();
    }

    struct NoPath : IPath
    {
        public readonly bool IsWanted => false;
        public void Read(Entity entity) { }
        public void CannotRemember() { }
    }

    struct Path : IPath
    {
        public RouteMemory Memory;
        public bool IsTooHard;

        public readonly bool IsWanted => !IsTooHard;

        public void Read(Entity entity)
        {
            for (var i = 0; i < Memory.Count; i++)
                if (Memory[i] == entity) return;
            if (Memory.Count == RouteMemory.Most) IsTooHard = true;
            else Memory.Add(entity);
        }

        public void CannotRemember() => IsTooHard = true;
    }

    public struct TargetVersions
    {
        EntityQuery without;
        EntityQuery all;
        ComponentTypeHandle<TargetVersion> versions;
        ComponentTypeHandle<Targets> targets;
        ComponentTypeHandle<PartOf> parts;
        ComponentTypeHandle<Untargetable> untargetable;
        BufferTypeHandle<FixedPart> fixedParts;
        BufferTypeHandle<AddedPart> addedParts;
        EntityTypeHandle entities;
        ComponentTypeHandle<Disabled> disabled;
        uint seen;

        public TargetVersions(ref SystemState state)
        {
            const EntityQueryOptions Hidden = EntityQueryOptions.IncludeDisabledEntities;
            without = new EntityQueryBuilder(Allocator.Temp).WithAny<Targets, PartOf>().WithNone<TargetVersion>().WithOptions(Hidden).Build(ref state);
            all = new EntityQueryBuilder(Allocator.Temp).WithAllRW<TargetVersion>().WithOptions(Hidden).Build(ref state);
            versions = state.GetComponentTypeHandle<TargetVersion>(false);
            targets = state.GetComponentTypeHandle<Targets>(true);
            parts = state.GetComponentTypeHandle<PartOf>(true);
            untargetable = state.GetComponentTypeHandle<Untargetable>(true);
            fixedParts = state.GetBufferTypeHandle<FixedPart>(true);
            addedParts = state.GetBufferTypeHandle<AddedPart>(true);
            entities = state.GetEntityTypeHandle();
            disabled = state.GetComponentTypeHandle<Disabled>(true);
            seen = 0;
        }

        public void AddMissing(ref SystemState state)
        {
            if (!without.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<TargetVersion>(without);
        }

        public JobHandle RaiseChanged(ref SystemState state, JobHandle after)
        {
            versions.Update(ref state);
            targets.Update(ref state);
            parts.Update(ref state);
            untargetable.Update(ref state);
            fixedParts.Update(ref state);
            addedParts.Update(ref state);
            entities.Update(ref state);
            disabled.Update(ref state);
            var since = seen;
            seen = state.GlobalSystemVersion - 1;
            return new RaiseJob { Versions = versions, Targets = targets, Parts = parts, Untargetable = untargetable, FixedParts = fixedParts, AddedParts = addedParts, Entities = entities, Disabled = disabled, Since = since }.ScheduleParallel(all, after);
        }

        [BurstCompile]
        struct RaiseJob : IJobChunk
        {
            public ComponentTypeHandle<TargetVersion> Versions;
            [ReadOnly] public ComponentTypeHandle<Targets> Targets;
            [ReadOnly] public ComponentTypeHandle<PartOf> Parts;
            [ReadOnly] public ComponentTypeHandle<Untargetable> Untargetable;
            [ReadOnly] public BufferTypeHandle<FixedPart> FixedParts;
            [ReadOnly] public BufferTypeHandle<AddedPart> AddedParts;
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<Disabled> Disabled;
            public uint Since;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (!chunk.DidOrderChange(Since) && !chunk.DidChange(ref Targets, Since) && !chunk.DidChange(ref Parts, Since) && !chunk.DidChange(ref Untargetable, Since)
                    && !chunk.DidChange(ref FixedParts, Since) && !chunk.DidChange(ref AddedParts, Since)) return;
                var entities = chunk.GetNativeArray(Entities);
                var targets = chunk.GetNativeArray(ref Targets);
                var parts = chunk.GetNativeArray(ref Parts);
                var fixedParts = chunk.GetBufferAccessorRO(ref FixedParts);
                var addedParts = chunk.GetBufferAccessorRO(ref AddedParts);
                var canHide = chunk.Has(ref Untargetable);
                var isDisabled = chunk.Has(ref Disabled) ? 2ul : 1ul;
                var versions = chunk.GetNativeArray(ref Versions);
                for (var row = 0; row < versions.Length; row++)
                {
                    var sum = TargetVersion.Mix(isDisabled, entities[row]);
                    if (targets.Length != 0) sum = Add(sum, targets[row]);
                    if (parts.Length != 0) sum = TargetVersion.Mix(sum, parts[row].Whole);
                    if (canHide && chunk.IsComponentEnabled(ref Untargetable, row)) sum = TargetVersion.Mix(sum, 3ul);
                    if (fixedParts.Length != 0)
                        foreach (var part in fixedParts[row]) sum = TargetVersion.Mix(TargetVersion.Mix(sum, part.Is), part.Name | (part.Detached ? 1ul << 33 : 0ul));
                    if (addedParts.Length != 0)
                        foreach (var part in addedParts[row]) sum = TargetVersion.Mix(TargetVersion.Mix(sum, part.Is), part.Name | 1ul << 32);
                    versions[row] = new TargetVersion { Whole = sum };
                }
            }

            static ulong Add(ulong sum, in Targets targets)
                => TargetVersion.Mix(TargetVersion.Mix(TargetVersion.Mix(TargetVersion.Mix(sum, targets.Owner), targets.Source), targets.Target), targets.Custom);
        }
    }
}
