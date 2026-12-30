using Tl.Unity;
using Unity.Entities;
using Unity.Transforms;

namespace Tl.Targeting.Clips
{
    public static class TargetRewind
    {
        public static TlRewindBuffer KeepTargets(this TlRewindBuffer buffer)
            => buffer.Keep<Targets>().Keep<SpawnedBy>().Keep<PartOf>().Keep<FixedPart>().Keep<AddedPart>().Keep<AttachTo>().Keep<Untargetable>().Keep<GlobalTarget>().Keep<SetTargetRun>().Keep<SetTargetChange>().Keep<MoveToRun>().Keep<MoveToRunBefore>().Keep<MoveToPast>().Keep<TargetVersion>().Keep<LocalTransform>().Keep<LinkedEntityGroup>();
    }
}
