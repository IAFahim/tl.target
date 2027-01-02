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

    [TlKind(Accepts = KindEntries.Pulses)]
    public struct SetTargetKind
    {
        public static void Combine(ref SetTargetOrders total, in SetTargetOrders next) => total.Add(next);

        public static void Apply(in SetTargetOrders total, ref SetTargetNow now) => now.Orders.Add(total);
    }

    [TlState]
    public partial struct SetTargetNow
    {
        public SetTargetOrders Orders;
    }
}
