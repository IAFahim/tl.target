using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Tl.Unity;
using Tl.Unity.Editor;
using UnityEditor;
using UnityEngine;

public static class Target24MenuProbe
{
    static Dictionary<string, string> Sources()
    {
        var wanted = TlMenuStubFiles.Wanted();
        if (wanted.Count == 0)
            throw new InvalidOperationException("Tl menu probe: no generated menu types requested");
        foreach (var pair in wanted)
        {
            var path = Path.Combine(TlMenuStubFiles.Folder, "TlMenus", pair.Key);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(Encoding.UTF8.GetBytes(pair.Value)))
                throw new InvalidOperationException("Tl menu probe: missing or different source " + pair.Key);
        }
        return wanted;
    }

    static string Sha(string path)
    {
        using var hash = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static void ReportSources(Dictionary<string, string> wanted)
    {
        foreach (var pair in wanted.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (Path.GetFileName(pair.Key) != pair.Key || pair.Key.Contains("|"))
                throw new InvalidOperationException("Target24 menu probe: invalid source name");
            var path = Path.Combine(TlMenuStubFiles.Folder, "TlMenus", pair.Key);
            Debug.Log("TARGET24_MENU_FILE|" + pair.Key + "|" + Sha(path) + "|" + new FileInfo(path).Length);
        }
        var definition = Path.Combine(TlMenuStubFiles.Folder, "TlMenus", "Tl.Generated.Menus.Editor.asmdef");
        if (!File.Exists(definition))
            throw new InvalidOperationException("Target24 menu probe: no generated assembly definition");
        Debug.Log("TARGET24_MENU_ASMDEF|" + Sha(definition) + "|" + new FileInfo(definition).Length);
    }

    static void RequireIdle()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Tl menu probe: Editor compilation or import still in progress");
    }

    public static void Generate()
    {
        TlMenuStubFiles.Sync();
        var wanted = Sources();
        ReportSources(wanted);
        Debug.Log("TARGET24_MENU_PHASE|generated|" + wanted.Count);
    }

    public static void RequireReady()
    {
        RequireIdle();
        if (TlMenuStubFiles.Sync())
            throw new InvalidOperationException("Tl menu probe: sources changed after generation phase");
        RequireIdle();
        var wanted = Sources();
        var expected = new HashSet<string>(wanted.Keys.Select(key => "Tl.Generated." + Path.GetFileNameWithoutExtension(key)), StringComparer.Ordinal);
        var actual = new Dictionary<string, string>(StringComparer.Ordinal);
        var assemblies = new HashSet<System.Reflection.Assembly>();
        void Add(Type type, string kind)
        {
            if (type.IsAbstract || type.Namespace != "Tl.Generated" || type.Assembly.GetName().Name != "Tl.Generated.Menus.Editor")
                return;
            var name = type.FullName;
            if (string.IsNullOrEmpty(name) || actual.ContainsKey(name))
                throw new InvalidOperationException("Tl menu probe: duplicate or unnamed generated type " + name);
            actual.Add(name, kind);
            assemblies.Add(type.Assembly);
        }
        foreach (var type in TypeCache.GetTypesDerivedFrom<TlMenuTrack>())
            Add(type, "track");
        foreach (var type in TypeCache.GetTypesDerivedFrom<TlMenuMarker>())
            Add(type, "marker");
        if (!expected.SetEquals(actual.Keys))
            throw new InvalidOperationException("Tl menu probe: missing " + string.Join(", ", expected.Except(actual.Keys).OrderBy(name => name, StringComparer.Ordinal))
                + "; unexpected " + string.Join(", ", actual.Keys.Except(expected).OrderBy(name => name, StringComparer.Ordinal)));
        if (assemblies.Count != 1)
            throw new InvalidOperationException("Target24 menu probe: ambiguous generated assembly identity");
        ReportSources(wanted);
        foreach (var pair in actual.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            Debug.Log("TARGET24_MENU_TYPE|" + pair.Key + "|" + pair.Value);
        var loaded = assemblies.Single().GetLoadedAssemblyPath();
        if (string.IsNullOrEmpty(loaded))
            throw new InvalidOperationException("Unity did not report the actual generated menu assembly path");
        var location = Path.GetFullPath(loaded);
        if (!File.Exists(location) || location.Contains("|"))
            throw new InvalidOperationException("Target24 menu probe: actual assembly unavailable");
        Debug.Log("TARGET24_MENU_ASSEMBLY|Tl.Generated.Menus.Editor|" + Sha(location) + "|" + location);
        RequireIdle();
        Debug.Log("TARGET24_MENU_PHASE|ready|" + actual.Count);
    }
}
