using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Tl.Targeting.Editor
{
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TargetNames : AssetPostprocessor
    {
        public const int Most = Route.FirstGlobalName - Route.FirstName;

        static List<TargetName> all;

        public static IReadOnlyList<TargetName> All
        {
            get
            {
                if (all != null && !all.Contains(null)) return all;
                all = new List<TargetName>();
                foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(TargetName).FullName))
                    if (AssetDatabase.LoadAssetAtPath<TargetName>(AssetDatabase.GUIDToAssetPath(guid)) is TargetName name && name != null) all.Add(name);
                all.Sort((left, right) => string.CompareOrdinal(left.name, right.name));
                return all;
            }
        }

        public static TargetName Of(ushort step)
        {
            foreach (var name in All)
                if (name.Step == step) return name;
            return null;
        }

        public static ushort FreeNumber(string guid, ICollection<ushort> taken)
        {
            var hash = 2166136261u;
            foreach (var letter in guid) hash = (hash ^ letter) * 16777619u;
            for (var i = 0; i < Most; i++)
            {
                var number = (ushort)((hash + i) % Most + 1);
                if (!taken.Contains(number)) return number;
            }
            throw new InvalidOperationException($"Tl Targets: all {Most} target names are in use.");
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            var changed = new List<string>();
            foreach (var path in imported)
                if (path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(TargetName)) changed.Add(path);
            if (changed.Count == 0 && deleted.Length == 0 && moved.Length == 0) return;
            all = null;
            if (changed.Count == 0) return;
            var taken = new HashSet<ushort>();
            foreach (var name in All)
                if (!changed.Contains(AssetDatabase.GetAssetPath(name))) taken.Add(name.Number);
            changed.Sort((left, right) => string.CompareOrdinal(AssetDatabase.AssetPathToGUID(left), AssetDatabase.AssetPathToGUID(right)));
            foreach (var path in changed)
            {
                var name = AssetDatabase.LoadAssetAtPath<TargetName>(path);
                if (name == null || name.Number != 0 && taken.Add(name.Number)) continue;
                var number = FreeNumber(AssetDatabase.AssetPathToGUID(path), taken);
                taken.Add(number);
                using var serialized = new SerializedObject(name);
                serialized.FindProperty("number").intValue = number;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(name);
            }
        }
    }
}
