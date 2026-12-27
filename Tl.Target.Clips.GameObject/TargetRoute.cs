using System;
using Tl.Unity;
using UnityEngine;

namespace Tl.Targeting.Clips
{
    [Serializable]
    public sealed class TargetRoute : TlTrackPick
    {
        [Tooltip("Who this track acts on, seen from the object that plays the timeline. It is looked up when the timeline starts.")]
        public Route To = TargetRole.Target;

        public override ulong Who => To.Steps;

        public override GameObject Find(GameObject player) => TlTargets.TryGet(player, To, out var found) ? found : null;
    }
}
