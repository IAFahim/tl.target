using System;

namespace Tl.Targeting
{
    [Serializable]
    public struct Route : IEquatable<Route>
    {
        public const int MostSteps = 4;
        public const ushort FirstName = 16;
        public const ushort FirstGlobalName = 0x8000;

        public ulong Steps;

        public static Route To(TargetRole role) => To((ushort)role);

        public static Route To(ushort step) => new Route { Steps = step };

        public readonly Route Then(TargetRole role) => Then((ushort)role);

        public readonly Route Then(ushort step)
        {
            if (step == 0) throw new ArgumentException("Self can't follow another step. Use Me.", nameof(step));
            if (Count == MostSteps) throw new InvalidOperationException("A route has at most 4 steps.");
            return new Route { Steps = Steps | (ulong)step << 16 * Count };
        }

        public readonly int Count
        {
            get
            {
                var count = 0;
                for (var rest = Steps; rest != 0; rest >>= 16) count++;
                return count;
            }
        }

        public readonly Route Before(int index) => index >= MostSteps ? this : new Route { Steps = Steps & (1ul << 16 * index) - 1 };

        public readonly ushort this[int index] => (ushort)(Steps >> 16 * index);

        public readonly bool IsSelf => Steps == 0;

        public readonly bool IsAimed
        {
            get
            {
                for (var rest = Steps; rest != 0; rest >>= 16)
                {
                    var step = (ushort)rest;
                    if (step == (ushort)TargetRole.Target || step == (ushort)TargetRole.Custom) return true;
                }
                return false;
            }
        }

        public readonly bool EndsInMe => Steps != 0 && this[Count - 1] == (ushort)TargetRole.Me;

        public readonly bool IsValid
        {
            get
            {
                for (var rest = Steps; rest != 0; rest >>= 16)
                {
                    var step = (ushort)rest;
                    if (step == 0 || step > (ushort)TargetRole.Me && step < FirstName) return false;
                }
                return true;
            }
        }

        public static implicit operator Route(TargetRole role) => To(role);

        public static bool operator ==(Route left, Route right) => left.Steps == right.Steps;

        public static bool operator !=(Route left, Route right) => left.Steps != right.Steps;

        public readonly bool Equals(Route other) => Steps == other.Steps;

        public override readonly bool Equals(object other) => other is Route route && Equals(route);

        public override readonly int GetHashCode() => Steps.GetHashCode();
    }

    public enum Take : byte
    {
        Follow = 0,
        Lock = 1
    }

    [Serializable]
    public struct Choice
    {
        public Route Route;
        public Route Else;
        public Take Take;

        public readonly Route First => Route.IsSelf ? Route.To(TargetRole.Target) : Route;
    }

    public enum Answer : byte
    {
        Empty = 0,
        Found = 1,
        Lost = 2
    }
}
