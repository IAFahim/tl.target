namespace Tl.Targeting.Clips
{
    static class ClipKey
    {
        public static uint Of(in Choice to, ushort track, ushort clipStart, ulong rest)
        {
            var key = 2166136261u;
            Mix(ref key, to.Route.Steps);
            Mix(ref key, to.Else.Steps);
            Mix(ref key, track | (ulong)clipStart << 16 | (ulong)to.Take << 32);
            Mix(ref key, rest);
            return key;
        }

        static void Mix(ref uint key, ulong value) => key = ((key ^ (uint)value) * 16777619u ^ (uint)(value >> 32)) * 16777619u;
    }
}
