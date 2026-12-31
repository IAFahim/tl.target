using System.Collections.Generic;
using UnityEngine;

namespace Tl.Targeting
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Targets")]
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TlTargets : MonoBehaviour
    {
        [Tooltip("Who this object belongs to. An arrow belongs to the archer. Filled in when it is spawned.")]
        public GameObject Owner;

        [Tooltip("What created this object. For an arrow shot from a turret, the turret. Filled in when it is spawned.")]
        public GameObject Source;

        [Tooltip("Who this object is aimed at. Leave it empty to let Aim At decide when it is spawned.")]
        public GameObject Target;

        [Tooltip("One extra object with a meaning you choose. Leave it empty to take the spawner's.")]
        public GameObject Custom;

        [Tooltip("Who to aim at when this is spawned, seen from the spawner. Target: whoever the spawner aims at. Self: the spawner. None: nobody.")]
        public TargetRole AimAt = TargetRole.Target;

        [Tooltip("What this part is called, such as Hand or Grip, so that a route can find it. A global name can be found from anywhere.")]
        public TargetName Name;

        [Tooltip("Nobody can aim at this object now. For a corpse or a stealthed player.")]
        public bool Untargetable;

        [Tooltip("When what holds this dies, let go of it first, so that it stays in the world. For a sword that a killed enemy leaves behind.")]
        public bool DropOnDeath;

        [SerializeField, HideInInspector] bool linkedBefore;
        [SerializeField, HideInInspector] GameObject prefabTarget;
        [SerializeField, HideInInspector] GameObject prefabCustom;

        static readonly Dictionary<ushort, TlTargets> globals = new Dictionary<ushort, TlTargets>();
        static readonly List<TlTargets> below = new List<TlTargets>();
        static int attached;

        int attachedAt;
        ushort registeredGlobal;

        public TlTargets Whole => transform.parent != null ? transform.parent.GetComponentInParent<TlTargets>(true) : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetGlobals()
        {
            globals.Clear();
            attached = 0;
        }

        void OnEnable()
        {
            var isGlobal = Name != null && Name.IsGlobal;
            if (!isGlobal && registeredGlobal == 0) return;
#if UNITY_EDITOR
            if (UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene)) return;
#endif
            var currentGlobal = isGlobal ? Name.Step : (ushort)0;
            if (registeredGlobal != 0 && registeredGlobal != currentGlobal)
            {
                if (globals.TryGetValue(registeredGlobal, out var registered) && registered == this) globals.Remove(registeredGlobal);
                registeredGlobal = 0;
            }
            if (!isGlobal) return;
            if (globals.TryGetValue(Name.Step, out var other) && other != null && other != this
                && (IsThere(other.gameObject, true) || other.Name != null && other.Name.IsGlobal && other.Name.Step == Name.Step))
                Debug.LogError($"Tl Targets: {name} and {other.name} both have the global name {Name.name}. Routes find {other.name}.", this);
            else
            {
                globals[Name.Step] = this;
                registeredGlobal = Name.Step;
            }
        }

        public bool TryGet(Route route, out GameObject found)
        {
            if (Walk(route, out found) == Answer.Found) return true;
            found = null;
            return false;
        }

        public static bool TryGet(GameObject self, Route route, out GameObject found)
        {
            if (Walk(self, route, out found) == Answer.Found) return true;
            found = null;
            return false;
        }

        public Answer Walk(Route route, out GameObject found) => Walk(gameObject, route, out found);

        public static Answer Walk(GameObject self, Route route, out GameObject found)
        {
            found = self;
            if (self == null) return Answer.Lost;
            var aimed = false;
            for (var index = 0; index < route.Count; index++)
            {
                var step = route[index];
                aimed |= step == (ushort)TargetRole.Target || step == (ushort)TargetRole.Custom;
                var answer = Hop(found, step, out found);
                if (answer != Answer.Found) return answer;
            }
            return aimed && found != self && IsUntargetable(found) ? Answer.Lost : Answer.Found;
        }

        public bool TryChoose(Choice choice, out GameObject found) => TryChoose(gameObject, choice, out found);

        public static bool TryChoose(GameObject self, Choice choice, out GameObject found)
            => TryChoose(self, choice, out found, out _);

        public static bool TryChoose(GameObject self, Choice choice, out GameObject found, out Route selected)
        {
            selected = choice.First;
            if (TryGet(self, selected, out found)) return true;
            selected = choice.Else;
            if (!selected.IsSelf && TryGet(self, selected, out found) && (found != self || selected.EndsInMe)) return true;
            selected = default;
            found = null;
            return false;
        }

        public void SpawnedBy(TlTargets spawner, GameObject newTarget = null)
        {
            if (linkedBefore)
            {
                Target = prefabTarget;
                Custom = prefabCustom;
            }
            else
            {
                prefabTarget = Target;
                prefabCustom = Custom;
                linkedBefore = true;
            }
            Owner = spawner.OwnerOfWhatItSpawns();
            Source = spawner.gameObject;
            if (newTarget != null) Target = newTarget;
            else if (Target == null && spawner.TryGet(AimAt, out var aimedAt)) Target = aimedAt;
            if (Custom == null && spawner.TryGet(TargetRole.Custom, out var custom)) Custom = custom;
        }

        public bool Attach(TlTargets thing, TargetName grip = null)
        {
            if (thing == null || transform.IsChildOf(thing.transform)) return false;
            thing.transform.SetParent(transform, true);
            thing.Owner = OwnerOfWhatItSpawns();
            if (grip != null) thing.Name = grip;
            thing.attachedAt = ++attached;
            return true;
        }

        public void Detach()
        {
            transform.SetParent(null, true);
            attachedAt = 0;
        }

        public void Despawn()
        {
            DropWhatStays();
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        public void DropWhatStays()
        {
            var staying = new List<TlTargets>();
            GetComponentsInChildren(true, below);
            foreach (var part in below)
                if (part != this && part.DropOnDeath && !IsHeldBySomethingThatStays(part)) staying.Add(part);
            below.Clear();
            foreach (var part in staying) part.Detach();
        }

        bool IsHeldBySomethingThatStays(TlTargets part)
        {
            for (var above = part.Whole; above != this; above = above.Whole)
                if (above.DropOnDeath) return true;
            return false;
        }

        static Answer Hop(GameObject from, ushort step, out GameObject found)
        {
            found = from;
            if (step == (ushort)TargetRole.Me) return Answer.Found;
            if (step >= Route.FirstGlobalName)
            {
                found = null;
                if (!globals.TryGetValue(step, out var known)) return Answer.Empty;
                if (known == null) return Answer.Lost;
                found = known.gameObject;
                return IsThere(found, true) ? Answer.Found : Answer.Lost;
            }
            if (step >= Route.FirstName)
            {
                for (var part = from.GetComponent<TlTargets>(); part != null; part = part.Whole)
                {
                    var answer = part.Named(step, from, out found);
                    if (answer != Answer.Empty) return answer;
                }
                found = null;
                return Answer.Empty;
            }
            TlTargets top = null;
            for (var part = from.GetComponent<TlTargets>(); part != null; part = part.Whole)
            {
                top = part;
                var stored = part.Stored((TargetRole)step);
                if (stored == null && !WasDestroyed(stored)) continue;
                found = stored;
                return IsThere(stored, !IsIdentity(step)) ? Answer.Found : Answer.Lost;
            }
            var topIs = top != null ? top.gameObject : from;
            if (step == (ushort)TargetRole.Whole)
            {
                found = topIs;
                return Answer.Found;
            }
            found = IsIdentity(step) && topIs != from ? topIs : null;
            return found != null ? Answer.Found : Answer.Empty;
        }

        Answer Named(ushort name, GameObject asker, out GameObject found)
        {
            found = null;
            TlTargets best = null;
            var known = false;
            GetComponentsInChildren(true, below);
            foreach (var part in below)
            {
                if (part.Name == null || part.Name.Step != name || part == this || part.gameObject == asker || part.Whole != this) continue;
                known = true;
                if (IsThere(part.gameObject, true) && (best == null || part.attachedAt > best.attachedAt)) best = part;
            }
            below.Clear();
            if (best == null) return known ? Answer.Lost : Answer.Empty;
            found = best.gameObject;
            return Answer.Found;
        }

        GameObject OwnerOfWhatItSpawns()
        {
            for (var part = this;; part = part.Whole)
            {
                if (part.Owner != null || WasDestroyed(part.Owner)) return part.Owner;
                if (part.Whole == null) return part.gameObject;
            }
        }

        static bool IsIdentity(ushort step) => step == (ushort)TargetRole.Owner || step == (ushort)TargetRole.Source;

        static bool IsThere(GameObject named, bool andActive) => named != null && (!andActive || named.activeInHierarchy);

        public static bool IsUntargetable(GameObject found)
        {
            for (var part = found.GetComponent<TlTargets>(); part != null; part = part.Whole)
                if (part.Untargetable) return true;
            return false;
        }

        static bool WasDestroyed(GameObject named) => named is object && named == null && named.GetEntityId() != default(EntityId);

        public void Store(TargetRole role, GameObject named)
        {
            switch (role)
            {
                case TargetRole.Owner: Owner = named; break;
                case TargetRole.Source: Source = named; break;
                case TargetRole.Target: Target = named; break;
                case TargetRole.Custom: Custom = named; break;
            }
        }

        public GameObject Stored(TargetRole role) => role switch
        {
            TargetRole.Owner => Owner,
            TargetRole.Source => Source,
            TargetRole.Target => Target,
            TargetRole.Custom => Custom,
            _ => null
        };
    }
}
