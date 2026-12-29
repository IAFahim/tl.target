using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting
{
    public struct TargetLookup
    {
        [ReadOnly] ComponentLookup<Targets> targets;
        [ReadOnly] ComponentLookup<TargetVersion> versions;
        RouteWalker walker;

        public TargetLookup(ref SystemState state)
        {
            versions = state.GetComponentLookup<TargetVersion>(true);
            targets = state.GetComponentLookup<Targets>(true);
            walker = new RouteWalker(ref state);
        }

        public void Update(ref SystemState state)
        {
            targets.Update(ref state);
            versions.Update(ref state);
            walker.Update(ref state);
        }

        public readonly Answer Walk(Entity self, Route route, out Entity found) => walker.Walk(in targets, self, route, out found);

        public readonly bool TryGet(Entity self, Route route, out Entity found) => walker.TryGet(in targets, self, route, out found);

        public readonly bool TryChoose(Entity self, Choice choice, out Entity found)
        {
            return TryGet(self, choice.First, out found) || TryElse(self, choice, out found);
        }

        public readonly bool TryChooseForLock(Entity self, Choice choice, ref RouteMemory memory, out Entity found)
        {
            memory = default;
            var selected = choice.First;
            if (!TryGet(self, selected, out found))
            {
                if (!TryElse(self, choice, out found)) return false;
                selected = choice.Else;
            }
            memory.Route = selected;
            return true;
        }

        readonly bool TryElse(Entity self, Choice choice, out Entity found)
        {
            found = Entity.Null;
            if (choice.Else.IsSelf || !TryGet(self, choice.Else, out found)) return false;
            if (found != self || choice.Else.EndsInMe) return true;
            found = Entity.Null;
            return false;
        }

        public readonly bool TryChoose(Entity self, Choice choice, ref RouteMemory memory, out Entity found)
        {
            if (memory.Count != 0 && memory[0] == self && memory.Route == choice.First && TrySum(in memory, out var sum) && sum == memory.Whole)
            {
                found = memory.Found;
                return true;
            }
            var path = default(Path);
            if (walker.Walk(in targets, self, choice.First, out found, ref path) == Answer.Found)
            {
                memory = path.IsTooHard ? default : path.Memory;
                memory.Found = found;
                memory.Route = choice.First;
                if (memory.Count != 0 && TrySum(in memory, out var now)) memory.Whole = now;
                else memory = default;
                return true;
            }
            memory = default;
            return TryElse(self, choice, out found);
        }

        readonly bool TrySum(in RouteMemory memory, out ulong sum)
        {
            sum = 0;
            for (var i = 0; i < memory.Count; i++)
            {
                if (!versions.TryGetComponent(memory[i], out var version)) return false;
                sum += version.Whole;
            }
            return true;
        }

        public readonly bool Lives(Entity entity) => walker.Lives(entity);

        public readonly bool IsUntargetable(Entity entity) => walker.IsUntargetable(entity);
    }

    struct RouteWalker
    {
        public const int MostLevels = 16;

        [ReadOnly] ComponentLookup<PartOf> parts;
        [ReadOnly] BufferLookup<FixedPart> fixedParts;
        [ReadOnly] BufferLookup<AddedPart> addedParts;
        [ReadOnly] ComponentLookup<Untargetable> untargetable;
        [ReadOnly] ComponentLookup<Disabled> disabled;
        [ReadOnly] BufferLookup<GlobalTarget> globals;
        [ReadOnly] ComponentLookup<GlobalName> globalNames;
        [ReadOnly] EntityStorageInfoLookup existing;
        Entity globalHolder;

        public RouteWalker(ref SystemState state)
        {
            parts = state.GetComponentLookup<PartOf>(true);
            fixedParts = state.GetBufferLookup<FixedPart>(true);
            addedParts = state.GetBufferLookup<AddedPart>(true);
            untargetable = state.GetComponentLookup<Untargetable>(true);
            disabled = state.GetComponentLookup<Disabled>(true);
            globals = state.GetBufferLookup<GlobalTarget>(true);
            globalNames = state.GetComponentLookup<GlobalName>(true);
            existing = state.GetEntityStorageInfoLookup();
            globalHolder = Entity.Null;
            Holders(ref state);
        }

        public void Update(ref SystemState state)
        {
            parts.Update(ref state);
            fixedParts.Update(ref state);
            addedParts.Update(ref state);
            untargetable.Update(ref state);
            disabled.Update(ref state);
            globals.Update(ref state);
            globalNames.Update(ref state);
            existing.Update(ref state);
            var holders = Holders(ref state);
            globalHolder = holders.IsEmptyIgnoreFilter ? Entity.Null : holders.GetSingletonEntity();
        }

        public static EntityQuery Holders(ref SystemState state)
            => new EntityQueryBuilder(Allocator.Temp).WithAll<GlobalTarget>().Build(ref state);

        public readonly bool Exists(Entity entity) => entity != Entity.Null && existing.Exists(entity);

        public readonly bool Lives(Entity entity)
        {
            for (var level = 0; level <= MostLevels; level++)
            {
                if (!Exists(entity) || disabled.HasComponent(entity)) return false;
                if (!TryGetWhole(entity, out var whole)) return true;
                entity = whole;
            }
            return false;
        }

        public readonly bool TryGetWhole(Entity part, out Entity whole)
        {
            whole = parts.TryGetComponent(part, out var partOf) ? partOf.Whole : Entity.Null;
            return whole != Entity.Null;
        }

        public readonly bool TryGet(in ComponentLookup<Targets> targets, Entity self, Route route, out Entity found)
        {
            if (Walk(in targets, self, route, out found) == Answer.Found) return true;
            found = Entity.Null;
            return false;
        }

        public readonly Answer Walk(in ComponentLookup<Targets> targets, Entity self, Route route, out Entity found)
        {
            var path = default(NoPath);
            return Walk(in targets, self, route, out found, ref path);
        }

        public readonly Answer Walk<TPath>(in ComponentLookup<Targets> targets, Entity self, Route route, out Entity found, ref TPath path) where TPath : struct, IPath
        {
            found = self;
            if (!Lives(self)) return Answer.Lost;
            ReadUp(self, ref path);
            var aimed = false;
            for (var rest = route.Steps; rest != 0; rest >>= 16)
            {
                var step = (ushort)rest;
                aimed |= step == (ushort)TargetRole.Target || step == (ushort)TargetRole.Custom;
                var answer = Hop(in targets, found, step, out found, ref path);
                if (answer != Answer.Found) return answer;
                ReadUp(found, ref path);
            }
            return aimed && found != self && IsUntargetable(found) ? Answer.Lost : Answer.Found;
        }

        readonly void ReadUp<TPath>(Entity entity, ref TPath path) where TPath : struct, IPath
        {
            if (!path.IsWanted) return;
            path.Read(entity);
            while (TryGetWhole(entity, out entity)) path.Read(entity);
        }

        readonly Answer Hop<TPath>(in ComponentLookup<Targets> targets, Entity from, ushort step, out Entity found, ref TPath path) where TPath : struct, IPath
        {
            found = from;
            if (step == (ushort)TargetRole.Me) return Answer.Found;
            if (step == (ushort)TargetRole.Whole)
            {
                while (TryGetWhole(found, out var above)) found = above;
                return Answer.Found;
            }
            if (step >= Route.FirstGlobalName)
            {
                path.CannotRemember();
                return Global(step, out found);
            }
            var part = from;
            while (true)
            {
                if (step >= Route.FirstName)
                {
                    var answer = Named(part, step, from, out found, ref path);
                    if (answer != Answer.Empty) return answer;
                }
                else
                {
                    found = targets.TryGetComponent(part, out var stored) ? stored.Stored((TargetRole)step) : Entity.Null;
                    if (found != Entity.Null) return Lives(found) ? Answer.Found : Answer.Lost;
                }
                if (!TryGetWhole(part, out var whole)) break;
                part = whole;
            }
            var isIdentity = step == (ushort)TargetRole.Owner || step == (ushort)TargetRole.Source;
            found = isIdentity && part != from ? part : Entity.Null;
            return found != Entity.Null ? Answer.Found : Answer.Empty;
        }

        readonly Answer Global(ushort name, out Entity found)
        {
            found = Entity.Null;
            if (globalHolder == Entity.Null || !globals.TryGetBuffer(globalHolder, out var known)) return Answer.Empty;
            for (var i = 0; i < known.Length; i++)
            {
                if (known[i].Name != name) continue;
                found = known[i].Is;
                return Lives(found) && globalNames.TryGetComponent(found, out var current) && current.Name == name
                    ? Answer.Found : Answer.Lost;
            }
            return Answer.Empty;
        }

        readonly Answer Named<TPath>(Entity holder, ushort name, Entity asker, out Entity found, ref TPath path) where TPath : struct, IPath
        {
            found = Entity.Null;
            var answer = Answer.Empty;
            if (addedParts.TryGetBuffer(holder, out var added))
                for (var i = added.Length - 1; i >= 0 && answer != Answer.Found; i--)
                    if (added[i].Name == name) Consider(holder, added[i].Is, asker, ref found, ref answer, ref path);
            if (fixedParts.TryGetBuffer(holder, out var baked))
                for (var i = 0; i < baked.Length && answer != Answer.Found; i++)
                    if (!baked[i].Detached && baked[i].Name == name) Consider(holder, baked[i].Is, asker, ref found, ref answer, ref path);
            return answer;
        }

        readonly void Consider<TPath>(Entity holder, Entity part, Entity asker, ref Entity found, ref Answer answer, ref TPath path) where TPath : struct, IPath
        {
            if (part == asker) return;
            if (Exists(part) && (!TryGetWhole(part, out var whole) || whole != holder))
            {
                path.CannotRemember();
                return;
            }
            answer = Lives(part) ? Answer.Found : Answer.Lost;
            if (answer == Answer.Lost) path.CannotRemember();
            found = part;
        }

        public readonly bool IsUntargetable(Entity entity)
        {
            do
            {
                if (untargetable.HasComponent(entity) && untargetable.IsComponentEnabled(entity)) return true;
            }
            while (TryGetWhole(entity, out entity));
            return false;
        }
    }
}
