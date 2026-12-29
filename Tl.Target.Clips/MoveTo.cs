using System.ComponentModel;

[assembly: Tl.Unity.TlMenuEntries]

namespace Tl.Targeting.Clips
{
    [TlClip("Target/Move To")]
    public struct MoveToClip
    {
        [Description("Who to move to. Follow asks again on every tick. Lock stays with the first one found.")]
        public Choice To;

        [DefaultValue(5f), Description("Units per second.")]
        public float Speed;

        [DefaultValue(1f), Description("Stops at this distance.")]
        public float StopAt;

        [Description("When the target is gone or hidden, keep going to the place where it was last seen.")]
        public bool FinishAtLastPlace;
    }

    public struct MoveToOrder
    {
        public Route Route;
        public Route Else;
        public float Speed;
        public float StopAt;
        public ushort Track;
        public ushort ClipStart;
        public ushort First;
        public ushort Within;
        public Take Take;
        public bool FinishAtLastPlace;
        public bool Backward;
        public bool Begins;
        public bool Ends;

        public readonly uint Key => ClipKey.Of(Choice, Track, ClipStart, FinishAtLastPlace ? 1ul : 0ul);

        public readonly Choice Choice => new Choice { Route = Route, Else = Else, Take = Take };
    }

    public struct MoveToOrders
    {
        public const int Most = 4;

        public int Count;
        MoveToOrder first;
        MoveToOrder second;
        MoveToOrder third;
        MoveToOrder fourth;

        public MoveToOrder this[int index]
        {
            readonly get => index switch
            {
                0 => first,
                1 => second,
                2 => third,
                _ => fourth
            };
            private set
            {
                switch (index)
                {
                    case 0: first = value; break;
                    case 1: second = value; break;
                    case 2: third = value; break;
                    default: fourth = value; break;
                }
            }
        }

        public void Add(in MoveToOrder order)
        {
            if (Count < Most) this[Count++] = order;
        }

        public void GoOn(in MoveToOrders next)
        {
            var before = Count;
            for (var i = 0; i < next.Count; i++)
                if (!TryGoOn(next[i], before)) Add(next[i]);
        }

        bool TryGoOn(in MoveToOrder next, int before)
        {
            for (var i = 0; i < before; i++)
            {
                var order = this[i];
                if (next.Begins || order.Backward != next.Backward || next.Within != order.Within + (next.Backward ? -1 : 1) || order.Key != next.Key) continue;
                (order.Within, order.Ends) = (next.Within, next.Ends);
                this[i] = order;
                return true;
            }
            return false;
        }
    }

    public struct MoveToTrack : ITlTrack<MoveToClip>
    {
        [Feeds(typeof(MoveToKind))]
        public static MoveToOrders Order(in TlFrame<MoveToClip> frame)
        {
            var orders = default(MoveToOrders);
            orders.Add(new MoveToOrder
            {
                Route = frame.Clip.To.Route,
                Else = frame.Clip.To.Else,
                Take = frame.Clip.To.Take,
                Speed = frame.Clip.Speed,
                StopAt = frame.Clip.StopAt,
                FinishAtLastPlace = frame.Clip.FinishAtLastPlace,
                Backward = frame.IsBackward,
                Begins = !frame.IsBackward && (frame.WithinClip == 0 || frame.Has(FrameFlags.Synthetic)),
                Ends = frame.WithinClip + 1 == frame.ClipLength,
                Track = frame.TrackIndex,
                ClipStart = (ushort)(frame.Tick - frame.WithinClip),
                First = frame.WithinClip,
                Within = frame.WithinClip
            });
            return orders;
        }
    }

    [TlKind]
    public struct MoveToKind
    {
        public static void Combine(ref MoveToOrders total, in MoveToOrders next)
        {
            for (var i = 0; i < next.Count; i++) total.Add(next[i]);
        }

        public static void Apply(in MoveToOrders total, ref MoveToNow now) => now.Orders.GoOn(total);
    }

    [TlState]
    public partial struct MoveToNow
    {
        public MoveToOrders Orders;
    }
}
