using Tl.Testing;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Tl.Targeting.Clips.Tests
{
    static class TargetClipsGoBack
    {
        static Entity Thing(Stage stage, string name, float3 at, float scale)
        {
            var thing = stage.Spawn(name, typeof(Targets), typeof(LocalTransform), typeof(LocalToWorld));
            stage.Entities.SetComponentData(thing, LocalTransform.FromPositionRotationScale(at, quaternion.Euler(at), scale));
            return thing;
        }

        static (Entity Near, Entity Far) Scene(Stage stage)
        {
            var near = Thing(stage, "Near", new float3(1.3f, 2.1f, 3.7f), 0.3f);
            var far = Thing(stage, "Far", new float3(17.1f, 0.3f, 11.9f), 1f);
            stage.Entities.AddComponent<LocalToWorld>(stage.Player);
            stage.Entities.SetComponentData(stage.Player, LocalTransform.FromPositionRotationScale(new float3(3.1f, 4.7f, 5.9f), quaternion.Euler(1f, 2f, 3f), 2f));
            stage.Entities.AddComponentData(stage.Player, new Targets { Target = near, Custom = far });
            stage.Entities.SetComponentData(near, new Targets { Target = far, Custom = stage.Player });
            stage.Keep(buffer => buffer.KeepTargets());
            return (near, far);
        }

        static MoveToClip Go(TargetRole to, Take take = Take.Lock, bool finish = false, float speed = 37f, float stopAt = 0.7f)
            => new MoveToClip { To = new Choice { Route = Route.To(to), Take = take }, Speed = speed, StopAt = stopAt, FinishAtLastPlace = finish };

        static SetTargetClip Set(Route to, StoredRole role = StoredRole.Target, Route on = default)
            => new SetTargetClip { To = new Choice { Route = to }, Role = role, On = on };

        [GoesBack(typeof(SetTargetClip), typeof(Targets))]
        static void SetTarget(Stage stage)
        {
            Scene(stage);
            stage.Play(Set(Route.To(TargetRole.Custom)));
        }

        [GoesBack(typeof(SetTargetClip), typeof(Targets))]
        static void ClearATargetOnSomeoneElse(Stage stage)
        {
            Scene(stage);
            stage.Play(Set(Route.To(TargetRole.None), StoredRole.Custom, Route.To(TargetRole.Target)));
        }

        [GoesBack(typeof(SetTargetClip), typeof(Targets))]
        static void SetOneTargetAgainAndAgain(Stage stage)
        {
            Scene(stage);
            stage.Play(Set(Route.To(TargetRole.Custom)), 3, 4).Play(Set(Route.To(TargetRole.Self)), 5, 4).Play(Set(Route.To(TargetRole.None)), 5, 1).Play(Set(Route.To(TargetRole.Target).Then(TargetRole.Target), StoredRole.Custom), 7, 1);
        }

        [GoesBack(typeof(MoveToClip), typeof(LocalTransform))]
        static void MoveTo(Stage stage)
        {
            Scene(stage);
            stage.Play(Go(TargetRole.Custom));
        }

        [GoesBack(typeof(MoveToClip), typeof(LocalTransform))]
        static void MoveToAndArrive(Stage stage)
        {
            Scene(stage);
            stage.Play(Go(TargetRole.Target, finish: true, speed: 91f));
        }

        [GoesBack(typeof(MoveToClip), typeof(LocalTransform))]
        static void TwoMovesAtOnce(Stage stage)
        {
            Scene(stage);
            stage.Play(Go(TargetRole.Custom, Take.Follow, true), 2, 9).Play(Go(TargetRole.Target, speed: 11f), 5, 4);
        }

        [GoesBack(typeof(MoveToClip), typeof(LocalTransform), typeof(Targets))]
        static void MoveToATargetThatChanges(Stage stage)
        {
            Scene(stage);
            stage.Play(Go(TargetRole.Target, Take.Follow, true), 2, 10).Play(Set(Route.To(TargetRole.Custom)), 5, 1).Play(Set(Route.To(TargetRole.None)), 8, 1);
        }

        [GoesBack(typeof(MoveToClip), typeof(LocalTransform))]
        static void MoveInATurnedParent(Stage stage)
        {
            var (near, _) = Scene(stage);
            stage.Entities.AddComponentData(stage.Player, new Parent { Value = near });
            stage.Play(Go(TargetRole.Custom));
        }
    }
}
