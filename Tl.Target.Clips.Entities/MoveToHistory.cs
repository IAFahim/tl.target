using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Tl.Targeting.Clips
{
    [InternalBufferCapacity(0)]
    public struct MoveToRun : IBufferElementData
    {
        public Entity Held;
        public RouteMemory Memory;
        public float3 LastPlace;
        public uint Clip;
        public ushort Within;
        public byte Copy;
        public Holding Holding;
        public bool KnowsPlace;
        public bool Ended;

        internal readonly ulong Id => (ulong)Clip << 8 | Copy;
    }

    public enum Holding : byte
    {
        Nobody = 0,
        Someone = 1,
        Over = 2
    }

    [InternalBufferCapacity(0)]
    struct MoveToRunBefore : IBufferElementData
    {
        public MoveToRun Run;
    }

    [InternalBufferCapacity(0)]
    struct MoveToPast : IBufferElementData
    {
        public float3 Was;
        public uint Clip;
        public ushort Within;
        public byte Copy;
        public MoveToChange What;

        public readonly ulong Id => (ulong)Clip << 8 | Copy;
    }

    enum MoveToChange : byte
    {
        Moved = 0,
        Saw = 1,
        SawFirst = 2,
        Picked = 3,
        Began = 4,
        BeganAgain = 5
    }

    struct MoveToPlace : IComponentData
    {
        public float3 Position;
        public bool IsNew;
    }

    struct MoveToHistory
    {
        const int MostRuns = 32;
        const int MostPast = 800;
        const int LeftOutAtOnce = 200;

        public DynamicBuffer<MoveToRun> Runs;
        public DynamicBuffer<MoveToRunBefore> Before;
        public DynamicBuffer<MoveToPast> Past;

        public static ComponentTypeSet Parts => new ComponentTypeSet(ComponentType.ReadWrite<MoveToRunBefore>(), ComponentType.ReadWrite<MoveToPast>(), ComponentType.ReadWrite<MoveToPlace>(), ComponentType.ReadWrite<MoveToRun>());

        public int Begin(in MoveToOrder order, ref FixedList64Bytes<ulong> used)
        {
            var clip = order.Key;
            var at = order.Begins ? -1 : FindGoingOn(clip, order.First - 1, ref used);
            if (at < 0) at = Start(clip, order.Within);
            used.Add(Runs[at].Id);
            return at;
        }

        public void Go(int at, in MoveToRun old, in MoveToRun run, int first)
        {
            Runs[at] = run;
            if (old.Within >= first) return;
            if (run.Holding != old.Holding || run.Held != old.Held || !run.Memory.Equals(old.Memory))
            {
                Keep(old);
                Add(run, MoveToChange.Picked, default);
            }
            else if (run.KnowsPlace != old.KnowsPlace) Add(run, MoveToChange.SawFirst, default);
            else if (!run.LastPlace.Equals(old.LastPlace)) Add(run, MoveToChange.Saw, old.LastPlace);
        }

        public void Add(in MoveToRun run, MoveToChange what, float3 was)
        {
            if (Past.Length == MostPast) Past.RemoveRange(0, LeftOutAtOnce);
            Past.Add(new MoveToPast { Was = was, Clip = run.Clip, Copy = run.Copy, Within = run.Within, What = what });
        }

        public void Undo(in MoveToOrders orders, ref MoveToPlace place)
        {
            var isDone = 0;
            while (true)
            {
                var goals = default(FixedList128Bytes<Goal>);
                var used = default(FixedList64Bytes<ulong>);
                for (var i = 0; i < orders.Count; i++)
                {
                    var order = orders[i];
                    if (!order.Backward || (isDone & 1 << i) != 0) continue;
                    var at = FindGoingOn(order.Key, order.First, ref used);
                    if (at < 0) continue;
                    isDone |= 1 << i;
                    used.Add(Runs[at].Id);
                    goals.Add(new Goal { Run = Runs[at].Id, Within = order.Within });
                }
                if (goals.Length == 0) return;
                Undo(ref goals, ref place);
            }
        }

        struct Goal
        {
            public ulong Run;
            public int Within;
        }

        void Undo(ref FixedList128Bytes<Goal> goals, ref MoveToPlace place)
        {
            var isCovered = false;
            for (var i = Past.Length - 1; i >= 0 && goals.Length > 0; i--)
            {
                var change = Past[i];
                var goal = IndexOf(goals, change.Id);
                if (goal >= 0 && change.Within < goals[goal].Within)
                {
                    Reach(goals[goal]);
                    goals.RemoveAt(goal);
                    goal = -1;
                }
                if (goal < 0)
                {
                    isCovered |= change.What == MoveToChange.Moved;
                    continue;
                }
                Past.RemoveAt(i);
                if (change.What == MoveToChange.Moved)
                {
                    if (!isCovered) place = new MoveToPlace { Position = change.Was, IsNew = true };
                    continue;
                }
                Undo(change);
                if (change.What >= MoveToChange.Began) goals.RemoveAt(goal);
            }
            foreach (var goal in goals) Reach(goal);
        }

        void Undo(in MoveToPast change)
        {
            var at = Find(change.Id);
            var run = Runs[at];
            switch (change.What)
            {
                case MoveToChange.Saw:
                    run.LastPlace = change.Was;
                    break;
                case MoveToChange.SawFirst:
                    (run.LastPlace, run.KnowsPlace) = (default, false);
                    break;
                case MoveToChange.Picked:
                    if (TryTakeBack(change.Id, out var picked)) run = picked;
                    break;
                case MoveToChange.BeganAgain when TryTakeBack(change.Id, out var earlier):
                    run = earlier;
                    break;
                default:
                    Runs.RemoveAt(at);
                    return;
            }
            Runs[at] = run;
        }

        void Reach(in Goal goal)
        {
            var at = Find(goal.Run);
            var run = Runs[at];
            if (goal.Within == 0)
            {
                Runs.RemoveAt(at);
                return;
            }
            (run.Within, run.Ended) = ((ushort)(goal.Within - 1), false);
            Runs[at] = run;
        }

        int Start(uint clip, ushort within)
        {
            var run = new MoveToRun { Clip = clip, Within = within };
            for (var i = Runs.Length - 1; i >= 0; i--)
            {
                if (Runs[i].Clip != clip || !Runs[i].Ended) continue;
                run.Copy = Runs[i].Copy;
                Keep(Runs[i]);
                Add(run, MoveToChange.BeganAgain, default);
                Runs[i] = run;
                return i;
            }
            if (Runs.Length == MostRuns) Runs.RemoveAt(0);
            while (Find(run.Id) >= 0) run.Copy++;
            Add(run, MoveToChange.Began, default);
            return Runs.Add(run);
        }

        void Keep(in MoveToRun run)
        {
            if (Before.Length == MostRuns) Before.RemoveAt(0);
            Before.Add(new MoveToRunBefore { Run = run });
        }

        bool TryTakeBack(ulong id, out MoveToRun run)
        {
            for (var i = Before.Length - 1; i >= 0; i--)
            {
                run = Before[i].Run;
                if (run.Id != id) continue;
                Before.RemoveAt(i);
                return true;
            }
            run = default;
            return false;
        }

        int FindGoingOn(uint clip, int within, ref FixedList64Bytes<ulong> used)
        {
            for (var i = Runs.Length - 1; i >= 0; i--)
                if (Runs[i].Clip == clip && Runs[i].Within == within && !used.Contains(Runs[i].Id)) return i;
            return -1;
        }

        int Find(ulong id)
        {
            for (var i = 0; i < Runs.Length; i++)
                if (Runs[i].Id == id) return i;
            return -1;
        }

        static int IndexOf(in FixedList128Bytes<Goal> goals, ulong run)
        {
            for (var i = 0; i < goals.Length; i++)
                if (goals[i].Run == run) return i;
            return -1;
        }
    }
}
