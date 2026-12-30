using Unity.Collections;
using Unity.Entities;

namespace Tl.Targeting
{
    public static class Parts
    {
        public static bool Attach(EntityManager manager, Entity thing, Entity holder, ushort name)
        {
            if (!manager.Exists(thing) || !manager.Exists(holder) || !CanHold(manager, holder, thing)) return false;
            Detach(manager, thing);
            if (manager.HasComponent<Targets>(thing))
            {
                var targets = manager.GetComponentData<Targets>(thing);
                targets.Owner = OwnerOf(manager, holder);
                manager.SetComponentData(thing, targets);
            }
            if (!manager.HasComponent<PartOf>(thing)) manager.AddComponent<PartOf>(thing);
            manager.SetComponentData(thing, new PartOf { Whole = holder });
            SetFixedPartDetached(manager, holder, thing, false);
            if (!manager.HasBuffer<AddedPart>(holder)) manager.AddBuffer<AddedPart>(holder);
            var added = manager.GetBuffer<AddedPart>(holder);
            for (var i = added.Length - 1; i >= 0; i--)
                if (!manager.Exists(added[i].Is)) added.RemoveAt(i);
            added.Add(new AddedPart { Is = thing, Name = name });
            Carry(manager, thing, holder);
            return true;
        }

        public static void Detach(EntityManager manager, Entity thing)
        {
            if (!manager.Exists(thing) || !manager.HasComponent<PartOf>(thing)) return;
            var holder = manager.GetComponentData<PartOf>(thing).Whole;
            LetGo(manager, thing, holder);
            manager.SetComponentData(thing, default(PartOf));
            if (!manager.Exists(holder)) return;
            SetFixedPartDetached(manager, holder, thing, true);
            if (!manager.HasBuffer<AddedPart>(holder)) return;
            var added = manager.GetBuffer<AddedPart>(holder);
            for (var i = added.Length - 1; i >= 0; i--)
                if (added[i].Is == thing) added.RemoveAt(i);
        }

        static void SetFixedPartDetached(EntityManager manager, Entity holder, Entity thing, bool detached)
        {
            if (!manager.HasBuffer<FixedPart>(holder)) return;
            var parts = manager.GetBuffer<FixedPart>(holder);
            for (var i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Is != thing || part.Detached == detached) continue;
                part.Detached = detached;
                parts[i] = part;
            }
        }

        public static void DropWhatStays(EntityManager manager, Entity dying)
        {
            if (!manager.Exists(dying) || !manager.HasBuffer<LinkedEntityGroup>(dying)) return;
            var staying = new NativeList<Entity>(Allocator.Temp);
            foreach (var part in WithIt(manager, dying))
                if (part != dying && manager.Exists(part) && manager.HasComponent<DropOnDeath>(part) && IsHeldOnlyBy(manager, dying, part)) staying.Add(part);
            foreach (var part in staying) Detach(manager, part);
            staying.Dispose();
        }

        static bool IsHeldOnlyBy(EntityManager manager, Entity dying, Entity part)
        {
            for (var level = 0; level < RouteWalker.MostLevels; level++)
            {
                if (!TryGetWhole(manager, part, out part)) return false;
                if (part == dying) return true;
                if (manager.HasComponent<DropOnDeath>(part)) return false;
            }
            return false;
        }

        static void Carry(EntityManager manager, Entity thing, Entity holder)
        {
            var withIt = WithIt(manager, thing);
            for (var level = 0; level <= RouteWalker.MostLevels; level++)
            {
                if (!manager.HasBuffer<LinkedEntityGroup>(holder)) manager.AddBuffer<LinkedEntityGroup>(holder).Add(holder);
                var group = manager.GetBuffer<LinkedEntityGroup>(holder);
                foreach (var one in withIt) group.Add(one);
                if (!TryGetWhole(manager, holder, out holder)) break;
            }
            withIt.Dispose();
        }

        static void LetGo(EntityManager manager, Entity thing, Entity holder)
        {
            if (!manager.Exists(holder)) return;
            var withIt = new NativeList<Entity>(Allocator.Temp);
            withIt.Add(thing);
            if (manager.HasBuffer<LinkedEntityGroup>(thing))
            {
                var own = manager.GetBuffer<LinkedEntityGroup>(thing, true);
                for (var i = 0; i < own.Length; i++)
                    if (own[i].Value != thing) withIt.Add(own[i].Value);
            }
            var known = withIt.Length;
            var above = holder;
            for (var level = 0; level <= RouteWalker.MostLevels; level++)
            {
                if (manager.HasBuffer<LinkedEntityGroup>(above))
                {
                    var group = manager.GetBuffer<LinkedEntityGroup>(above, true);
                    for (var i = 1; i < group.Length; i++)
                        if (IsInside(manager, thing, group[i].Value)) AddOnce(ref withIt, group[i].Value);
                }
                if (!TryGetWhole(manager, above, out above)) break;
            }
            for (var i = 1; i < withIt.Length; i++)
            {
                var member = withIt[i];
                if (!IsInside(manager, thing, member) || !manager.HasBuffer<LinkedEntityGroup>(member)) continue;
                var group = manager.GetBuffer<LinkedEntityGroup>(member, true);
                for (var j = 1; j < group.Length; j++)
                {
                    var child = group[j].Value;
                    if (manager.Exists(child) && (!manager.HasComponent<PartOf>(child) || IsInside(manager, thing, child)))
                        AddOnce(ref withIt, child);
                }
            }
            if (withIt.Length > known)
            {
                if (!manager.HasBuffer<LinkedEntityGroup>(thing)) manager.AddBuffer<LinkedEntityGroup>(thing).Add(thing);
                var own = manager.GetBuffer<LinkedEntityGroup>(thing);
                for (var i = known; i < withIt.Length; i++) own.Add(withIt[i]);
            }
            for (var level = 0; level <= RouteWalker.MostLevels; level++)
            {
                if (manager.HasBuffer<LinkedEntityGroup>(holder)) Remove(manager.GetBuffer<LinkedEntityGroup>(holder), withIt.AsArray());
                if (!TryGetWhole(manager, holder, out holder)) break;
            }
            withIt.Dispose();
        }

        static bool IsInside(EntityManager manager, Entity thing, Entity part)
        {
            if (!manager.Exists(part)) return false;
            for (var level = 0; level < RouteWalker.MostLevels; level++)
            {
                if (!TryGetWhole(manager, part, out part)) return false;
                if (part == thing) return true;
            }
            return false;
        }

        static void AddOnce(ref NativeList<Entity> group, Entity member)
        {
            for (var i = 0; i < group.Length; i++)
                if (group[i] == member) return;
            group.Add(member);
        }

        static void Remove(DynamicBuffer<LinkedEntityGroup> group, NativeArray<Entity> gone)
        {
            for (var i = group.Length - 1; i > 0; i--)
                foreach (var one in gone)
                {
                    if (group[i].Value != one) continue;
                    group.RemoveAt(i);
                    break;
                }
        }

        static NativeArray<Entity> WithIt(EntityManager manager, Entity thing)
        {
            if (manager.HasBuffer<LinkedEntityGroup>(thing)) return manager.GetBuffer<LinkedEntityGroup>(thing, true).Reinterpret<Entity>().ToNativeArray(Allocator.Temp);
            var alone = new NativeArray<Entity>(1, Allocator.Temp);
            alone[0] = thing;
            return alone;
        }

        static bool CanHold(EntityManager manager, Entity holder, Entity thing)
        {
            for (var level = 0; level < RouteWalker.MostLevels; level++)
            {
                if (holder == thing) return false;
                if (!TryGetWhole(manager, holder, out holder)) return true;
            }
            return false;
        }

        static Entity OwnerOf(EntityManager manager, Entity holder)
        {
            for (var level = 0; level < RouteWalker.MostLevels; level++)
            {
                if (manager.HasComponent<Targets>(holder))
                {
                    var owner = manager.GetComponentData<Targets>(holder).Owner;
                    if (owner != Entity.Null) return owner;
                }
                if (!TryGetWhole(manager, holder, out var whole)) break;
                holder = whole;
            }
            return holder;
        }

        static bool TryGetWhole(EntityManager manager, Entity part, out Entity whole)
        {
            whole = manager.HasComponent<PartOf>(part) ? manager.GetComponentData<PartOf>(part).Whole : Entity.Null;
            return manager.Exists(whole);
        }
    }

    static class GlobalNames
    {
        public static void Refresh(ref SystemState state, EntityQuery named)
        {
            var manager = state.EntityManager;
            var holders = RouteWalker.Holders(ref state);
            if (holders.IsEmptyIgnoreFilter) manager.AddBuffer<GlobalTarget>(manager.CreateEntity());
            var holder = holders.GetSingletonEntity();
            var carriers = named.ToEntityArray(Allocator.Temp);
            var known = manager.GetBuffer<GlobalTarget>(holder, true);
            foreach (var carrier in carriers)
            {
                var name = manager.GetComponentData<GlobalName>(carrier).Name;
                var at = 0;
                while (at < known.Length && known[at].Name != name) at++;
                var isTaken = at < known.Length && manager.Exists(known[at].Is)
                    && manager.HasComponent<GlobalName>(known[at].Is) && manager.GetComponentData<GlobalName>(known[at].Is).Name == name;
                if (isTaken && (known[at].Is == carrier || known[at].Refused == carrier)) continue;
                var changed = manager.GetBuffer<GlobalTarget>(holder);
                if (at == known.Length) changed.Add(new GlobalTarget { Is = carrier, Name = name });
                else if (!isTaken) changed[at] = new GlobalTarget { Is = carrier, Name = name };
                else
                {
                    changed[at] = new GlobalTarget { Is = known[at].Is, Refused = carrier, Name = name };
                    UnityEngine.Debug.LogError("Tl Targets: two objects have the same global name. Routes find the first one.");
                }
                known = manager.GetBuffer<GlobalTarget>(holder, true);
            }
            carriers.Dispose();
        }
    }
}
