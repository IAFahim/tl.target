using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Tl.Targeting.Editor
{
    [CustomPropertyDrawer(typeof(Route))]
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class RouteDrawer : PropertyDrawer
    {
        const float AddWidth = 20f;

        static readonly TargetRole[] Offered = { TargetRole.Target, TargetRole.Owner, TargetRole.Source, TargetRole.Custom, TargetRole.Whole };

        public static event Func<UnityEngine.Object, GameObject> FindSelf;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Height(property);

        public override void OnGUI(Rect area, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(area, label, property);
            Draw(area, property, label, "Self", TargetRole.Self, true);
            EditorGUI.EndProperty();
        }

        public static float Height(SerializedProperty route)
            => SelfOf(route) != null ? 2f * EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing : EditorGUIUtility.singleLineHeight;

        internal static void Draw(Rect area, SerializedProperty property, GUIContent label, string untouched, TargetRole untouchedMeans, bool startsAtSelf)
        {
            var steps = property.FindPropertyRelative(nameof(Route.Steps));
            var route = new Route { Steps = steps.ulongValue };
            var line = new Rect(area.x, area.y, area.width, EditorGUIUtility.singleLineHeight);
            var row = EditorGUI.PrefixLabel(line, label);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            if (steps.hasMultipleDifferentValues)
            {
                if (EditorGUI.DropdownButton(row, new GUIContent("Different"), FocusType.Keyboard)) Menu(steps, default, 0, untouched, startsAtSelf).DropDown(row);
            }
            else
            {
                var shown = Math.Max(1, route.Count);
                var last = route.Count == 0 ? (ushort)untouchedMeans : route[route.Count - 1];
                var canAdd = route.Count < Route.MostSteps && last != (ushort)TargetRole.None && last != (ushort)TargetRole.Self && last != (ushort)TargetRole.Me;
                var width = (row.width - (canAdd ? AddWidth : 0f)) / shown;
                for (var i = 0; i < shown; i++)
                {
                    var button = new Rect(row.x + i * width, row.y, width, row.height);
                    var text = route.Count == 0 ? untouched : NameOf(route[i]);
                    if (EditorGUI.DropdownButton(button, new GUIContent(text, "Click to change this step of the route."), FocusType.Keyboard)) Menu(steps, route, i, untouched, startsAtSelf).DropDown(button);
                }
                if (canAdd)
                {
                    var add = new Rect(row.xMax - AddWidth, row.y, AddWidth, row.height);
                    var from = route.Count == 0 ? Route.To(untouchedMeans) : route;
                    if (GUI.Button(add, new GUIContent("›", "Go one step further, such as from the target to its hand."), EditorStyles.miniButton)) Menu(steps, from, from.Count, untouched, startsAtSelf).DropDown(add);
                }
            }
            EditorGUI.indentLevel = indent;
            if (area.height <= line.height) return;
            var self = SelfOf(property);
            if (self == null || steps.hasMultipleDifferentValues) return;
            var below = new Rect(row.x, line.yMax + EditorGUIUtility.standardVerticalSpacing, row.width, EditorGUIUtility.singleLineHeight);
            var means = route.Count == 0 ? Route.To(untouchedMeans) : route;
            EditorGUI.LabelField(below, new GUIContent(Trail(self, means), "Where this route leads now."), EditorStyles.miniLabel);
        }

        public static string NameOf(ushort step)
        {
            if (step >= Route.FirstName)
            {
                var name = TargetNames.Of(step);
                return name != null ? name.name : "Missing name";
            }
            return (TargetRole)step switch
            {
                TargetRole.None => "Nobody",
                TargetRole.Me => "Self",
                var role => role.ToString()
            };
        }

        public static string Trail(GameObject self, Route route)
        {
            var text = new StringBuilder(self.name);
            if (route.Count == 1 && route.EndsInMe) return text.ToString();
            for (var count = 1; count <= route.Count; count++)
            {
                if (route[count - 1] == (ushort)TargetRole.Me) continue;
                var answer = TlTargets.Walk(self, route.Before(count), out var found);
                if (answer == Answer.Lost && count < route.Count && found != null && found.activeInHierarchy) answer = Answer.Found;
                text.Append(" › ").Append(answer switch
                {
                    Answer.Found => found.name,
                    Answer.Lost => found != null ? found.name + " (can't be found now)" : "gone",
                    _ => "nobody"
                });
                if (answer != Answer.Found) break;
            }
            return text.ToString();
        }

        internal static GameObject SelfOf(SerializedProperty property)
        {
            if (property.serializedObject.isEditingMultipleObjects) return null;
            var target = property.serializedObject.targetObject;
            if (target is Component component) return component.gameObject;
            if (FindSelf == null) return null;
            foreach (Func<UnityEngine.Object, GameObject> find in FindSelf.GetInvocationList())
                if (find(target) is GameObject self && self != null) return self;
            return null;
        }

        static GenericMenu Menu(SerializedProperty steps, Route route, int index, string untouched, bool startsAtSelf)
        {
            var menu = new GenericMenu();
            var current = index < route.Count ? route[index] : (ushort)0;
            if (index == 0)
            {
                Offer(menu, untouched, route.IsSelf && !steps.hasMultipleDifferentValues, steps, default);
                menu.AddSeparator("");
                if (!startsAtSelf) Offer(menu, "Self", current == (ushort)TargetRole.Me, steps, TargetRole.Me);
            }
            foreach (var role in Offered) Offer(menu, role.ToString(), current == (ushort)role, steps, With(route, index, (ushort)role));
            if (index == 0 && untouched != "Nobody") Offer(menu, "Nobody", current == (ushort)TargetRole.None, steps, TargetRole.None);
            var same = new HashSet<string>();
            foreach (var name in TargetNames.All)
            {
                if (name.Number == 0) continue;
                var text = (name.IsGlobal ? "Global Name/" : "Name/") + name.name.Replace('/', '-');
                if (!same.Add(text)) text += " (" + name.Number + ")";
                Offer(menu, text, current == name.Step, steps, With(route, index, name.Step));
            }
            if (index > 0 && index < route.Count)
            {
                menu.AddSeparator("");
                Offer(menu, "Remove From Here", false, steps, route.Before(index));
            }
            return menu;
        }

        static Route With(Route route, int index, ushort step)
        {
            var shift = 16 * index;
            return new Route { Steps = route.Steps & ~(0xFFFFul << shift) | (ulong)step << shift };
        }

        static void Offer(GenericMenu menu, string text, bool on, SerializedProperty steps, Route route)
        {
            var owner = steps.serializedObject.targetObjects;
            var path = steps.propertyPath;
            menu.AddItem(new GUIContent(text), on, () =>
            {
                using var serialized = new SerializedObject(owner);
                serialized.FindProperty(path).ulongValue = route.Steps;
                serialized.ApplyModifiedProperties();
            });
        }
    }

    [CustomPropertyDrawer(typeof(Choice))]
    public sealed class ChoiceDrawer : PropertyDrawer
    {
        static float Gap => EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var other = property.FindPropertyRelative(nameof(Choice.Else));
            return RouteDrawer.Height(property.FindPropertyRelative(nameof(Choice.Route)))
                + Gap + (IsEmpty(other) ? EditorGUIUtility.singleLineHeight : RouteDrawer.Height(other))
                + Gap + EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect area, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(area, label, property);
            var route = property.FindPropertyRelative(nameof(Choice.Route));
            var other = property.FindPropertyRelative(nameof(Choice.Else));
            var first = new Rect(area.x, area.y, area.width, RouteDrawer.Height(route));
            RouteDrawer.Draw(first, route, label, "Target", TargetRole.Target, false);
            EditorGUI.indentLevel++;
            var second = new Rect(area.x, first.yMax + Gap, area.width, IsEmpty(other) ? EditorGUIUtility.singleLineHeight : RouteDrawer.Height(other));
            RouteDrawer.Draw(second, other, new GUIContent("Else", "Who to take when the route above finds nobody."), "Nobody", TargetRole.None, false);
            var third = new Rect(area.x, second.yMax + Gap, area.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(third, property.FindPropertyRelative(nameof(Choice.Take)), new GUIContent("Take", "Follow asks again on every tick. Lock stays with the first one found."));
            EditorGUI.indentLevel--;
            EditorGUI.EndProperty();
        }

        static bool IsEmpty(SerializedProperty route)
        {
            var steps = route.FindPropertyRelative(nameof(Route.Steps));
            return !steps.hasMultipleDifferentValues && steps.ulongValue == 0;
        }
    }
}
