using System.ComponentModel;

namespace Tl.Targeting.Clips
{
    [TlClip("Target/Set Target")]
    public struct SetTargetClip
    {
        [Description("The new target. If nobody is found, the old one stays. Pick None to clear it.")]
        public Choice To;

        [Description("Whose target changes. Self is the object this clip acts on.")]
        public Route On;

        [DefaultValue(StoredRole.Target), Description("Which role changes.")]
        public StoredRole Role;
    }

    public enum StoredRole : byte
    {
        Owner = TargetRole.Owner,
        Source = TargetRole.Source,
        Target = TargetRole.Target,
        Custom = TargetRole.Custom
    }

    public struct SetTargetOrder
    {
        public SetTargetClip Clip;
        public ushort Track;
        public ushort ClipStart;
        public bool Backward;

        public readonly uint Key => ClipKey.Of(Clip.To, Track, ClipStart, Clip.On.Steps ^ (ulong)Clip.Role << 60);
    }

    public struct SetTargetOrders
    {
        public const int Most = 4;

        public int Count;
        SetTargetOrder first;
        SetTargetOrder second;
        SetTargetOrder third;
        SetTargetOrder fourth;

        public readonly SetTargetOrder this[int index] => index switch
        {
            0 => first,
            1 => second,
            2 => third,
            _ => fourth
        };

        public void Add(in SetTargetOrder order)
        {
            switch (Count)
            {
                case 0: first = order; break;
                case 1: second = order; break;
                case 2: third = order; break;
                case 3: fourth = order; break;
                default: return;
            }
            Count++;
        }

        public void Add(in SetTargetOrders orders)
        {
            for (var i = 0; i < orders.Count; i++) Add(orders[i]);
        }
    }

    public struct SetTargetTrack : ITlTrack<SetTargetClip>
    {
        [Pulse(typeof(SetTargetKind), On = ClipEvent.Start)]
        public static SetTargetOrders Order(in TlFrame<SetTargetClip> frame)
        {
            var orders = default(SetTargetOrders);
            orders.Add(new SetTargetOrder { Clip = frame.Clip, Track = frame.TrackIndex, ClipStart = (ushort)(frame.Tick - frame.WithinClip), Backward = frame.IsBackward });
            return orders;
        }
    }

    [TlKind(Accepts = KindEntries.Pulses, Mode = KindMode.Each)]
    public struct SetTargetKind
    {
        public static void Combine(ref SetTargetOrders total, in SetTargetOrders next) => total.Add(next);

        public static void Apply(in SetTargetOrders total, ref SetTargetNow now) => now.Add(total);
    }

    [TlState]
    public partial struct SetTargetNow
    {
        public SetTargetOrders Orders;
        ulong repeatedLow;
        ulong repeatedHigh;
        internal uint TailRepeats;
        internal byte RepeatCount;
        bool overflowClosed;

        internal int RepeatAt(int at)
            => at < 32 ? (int)(repeatedLow >> (at * 2) & 3) : (int)(repeatedHigh >> ((at - 32) * 2) & 3);

        internal void Add(in SetTargetOrders next)
        {
            for (var i = 0; i < next.Count; i++)
            {
                var order = next[i];
                if (Orders.Count < SetTargetOrders.Most)
                {
                    Orders.Add(order);
                    continue;
                }
                if (overflowClosed) continue;
                for (var template = 0; template < SetTargetOrders.Most; template++)
                {
                    if (!Same(in order, Orders[template])) continue;
                    if (RepeatCount < 64)
                    {
                        if (RepeatCount < 32) repeatedLow |= (ulong)template << (RepeatCount * 2);
                        else repeatedHigh |= (ulong)template << ((RepeatCount - 32) * 2);
                        RepeatCount++;
                    }
                    else if (template == RepeatAt(63) && TailRepeats != uint.MaxValue) TailRepeats++;
                    else overflowClosed = true;
                    break;
                }
            }
        }

        static bool Same(in SetTargetOrder a, in SetTargetOrder b)
            => a.Track == b.Track && a.ClipStart == b.ClipStart && a.Backward == b.Backward
                && a.Clip.On == b.Clip.On && a.Clip.Role == b.Clip.Role
                && a.Clip.To.Route == b.Clip.To.Route && a.Clip.To.Else == b.Clip.To.Else && a.Clip.To.Take == b.Clip.To.Take;
    }
}
