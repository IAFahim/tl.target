using System.ComponentModel;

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
        public ushort Within;
        public Take Take;
        public bool FinishAtLastPlace;
        public bool Backward;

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

        public readonly MoveToOrder this[int index] => index switch
        {
            0 => first,
            1 => second,
            2 => third,
            _ => fourth
        };

        public void Add(in MoveToOrder order)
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
                Track = frame.TrackIndex,
                ClipStart = (ushort)(frame.Tick - frame.WithinClip),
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

        public static void Apply(in MoveToOrders total, ref MoveToNow now) => now.Orders = total;

        public static void Idle(ref MoveToNow now) => now.Orders.Count = 0;
    }

    [TlState]
    public partial struct MoveToNow
    {
        public MoveToOrders Orders;
    }
}
