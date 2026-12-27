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

    public struct SetTargetOrders
    {
        public const int Most = 4;

        public int Count;
        SetTargetClip first;
        SetTargetClip second;
        SetTargetClip third;
        SetTargetClip fourth;

        public readonly SetTargetClip this[int index] => index switch
        {
            0 => first,
            1 => second,
            2 => third,
            _ => fourth
        };

        public void Add(in SetTargetClip order)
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

    public struct SetTargetTrack : ITlTrack<SetTargetClip>
    {
        [Pulse(typeof(SetTargetKind), On = ClipEvent.Start)]
        public static SetTargetOrders Order(in TlFrame<SetTargetClip> frame)
        {
            var orders = default(SetTargetOrders);
            if (!frame.IsBackward) orders.Add(frame.Clip);
            return orders;
        }
    }

    [TlKind(Accepts = KindEntries.Pulses)]
    public struct SetTargetKind
    {
        public static void Combine(ref SetTargetOrders total, in SetTargetOrders next)
        {
            for (var i = 0; i < next.Count; i++) total.Add(next[i]);
        }

        public static void Apply(in SetTargetOrders total, ref SetTargetNow now) => now.Orders = total;
    }

    [TlState]
    public partial struct SetTargetNow
    {
        public SetTargetOrders Orders;
    }
}
