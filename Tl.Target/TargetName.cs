using UnityEngine;

namespace Tl.Targeting
{
    [CreateAssetMenu(menuName = "Tl/Target Name", fileName = "Hand")]
    public sealed class TargetName : ScriptableObject
    {
        [Tooltip("One object in the whole game has this name, such as the centre of the arena. Any route can find it. Decide this before you use the name in a route.")]
        [SerializeField] bool global;

        [SerializeField, HideInInspector] ushort number;

        public bool IsGlobal => global;

        public ushort Number => number;

        public ushort Step => number == 0 ? (ushort)0 : (ushort)(global ? Route.FirstGlobalName + number : Route.FirstName + number - 1);

        public static TargetName Make(ushort number, bool global = false)
        {
            var made = CreateInstance<TargetName>();
            made.number = number;
            made.global = global;
            return made;
        }
    }
}
