using System.IO.Enumeration;
using Bytropolis.Core.Model;

namespace Bytropolis.Core.Rules;

public enum FolderKind { Ordinary, Regenerable, Temporary }

/// <param name="TextKey">Ne olduğunu ve silinirse ne olacağını anlatan metnin anahtarı.</param>
public readonly record struct FolderRule(FolderKind Kind, string TextKey);

/// <summary>Geliştirici çıktıları (B10) ve bilinen önbellekler (B11). Emin olunmayan klasör listede yoktur.</summary>
public sealed class FolderRules
{
    private static readonly Dictionary<string, (string Key, string[] Beside)> Outputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["node_modules"] = ("rule.node", ["package.json"]),
        ["bin"] = ("rule.dotnet", ["*.csproj", "*.vbproj", "*.fsproj"]),
        ["obj"] = ("rule.dotnet", ["*.csproj", "*.vbproj", "*.fsproj"]),
        [".gradle"] = ("rule.gradle", ["build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts"]),
        ["build"] = ("rule.gradle", ["build.gradle", "build.gradle.kts"]),
        [".venv"] = ("rule.python", ["requirements.txt", "pyproject.toml", "setup.py"]),
        ["venv"] = ("rule.python", ["requirements.txt", "pyproject.toml", "setup.py"]),
        ["__pycache__"] = ("rule.pycache", ["*.py"]),
        ["target"] = ("rule.target", ["Cargo.toml", "pom.xml"]),
        [".next"] = ("rule.next", ["package.json"]),
        [".dart_tool"] = ("rule.dart", ["pubspec.yaml"]),
        ["Pods"] = ("rule.pods", ["Podfile"]),
    };

    private readonly Dictionary<string, string> _caches = new(StringComparer.OrdinalIgnoreCase);

    public FolderRules(KnownLocations at)
    {
        void Add(string path, string key) => _caches[path] = key;
        Add(at.Temp, "rule.temp");
        Add(at.LocalAppData + @"\Temp", "rule.temp");
        Add(at.LocalAppData + @"\CrashDumps", "rule.crash");
        Add(at.LocalAppData + @"\D3DSCache", "rule.shader");
        Add(at.LocalAppData + @"\NVIDIA\DXCache", "rule.shader");
        Add(at.LocalAppData + @"\AMD\DxCache", "rule.shader");
        Add(at.LocalAppData + @"\Microsoft\Windows\INetCache", "rule.web");
        Add(at.LocalAppData + @"\npm-cache", "rule.packages");
        Add(at.LocalAppData + @"\Yarn\Cache", "rule.packages");
        Add(at.LocalAppData + @"\pip\Cache", "rule.packages");
        Add(at.LocalAppData + @"\NuGet\v3-cache", "rule.packages");
        Add(at.Profile + @"\.nuget\packages", "rule.packages");
        Add(at.Profile + @"\.gradle\caches", "rule.packages");
        foreach (var browser in new[] { @"\Google\Chrome\User Data\Default", @"\Microsoft\Edge\User Data\Default", @"\BraveSoftware\Brave-Browser\User Data\Default" })
        {
            Add(at.LocalAppData + browser + @"\Cache", "rule.browser");
            Add(at.LocalAppData + browser + @"\Code Cache", "rule.browser");
        }
    }

    /// <summary>Yalnız klasörün kendisine bakar, üst klasörlere bakmaz.</summary>
    public FolderRule Classify(DiskTree tree, int id)
    {
        if (!tree.IsDirectory(id) || id == DiskTree.Root) return default;
        if (Outputs.TryGetValue(tree.Name(id), out var o))
        {
            foreach (var c in tree.Children(tree.Parent(id)))
            {
                if (tree.IsDirectory(c)) continue;
                foreach (var p in o.Beside)
                    if (FileSystemName.MatchesSimpleExpression(p, tree.Name(c))) return new(FolderKind.Regenerable, o.Key);
            }
        }
        return CacheRule(tree.PathOf(id));
    }

    public FolderRule CacheRule(string path) =>
        _caches.TryGetValue(path, out var key) ? new(FolderKind.Temporary, key) : default;

    /// <summary>Yol bilinen bir önbelleğin içinde mi?</summary>
    public bool IsInsideCache(string path)
    {
        for (var p = path; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if (_caches.ContainsKey(p)) return true;
        return false;
    }
}

/// <summary>Yoldan dosyanın hangi uygulamaya ait olduğunu çıkarır (B5). Bilemezse null.</summary>
public sealed class AppOwner(KnownLocations at)
{
    public string? Of(string path)
    {
        foreach (var p in at.ProgramFolders)
            if (Next(path, p) is { } name)
                return name.Equals("Common Files", StringComparison.OrdinalIgnoreCase) || name.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)
                    ? Next(path, p + "\\" + name)?.Split('_')[0] : name;
        var steam = path.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
        if (steam >= 0) return path[(steam + 18)..].Split('\\')[0];
        foreach (var root in new[] { at.LocalAppData, at.RoamingAppData })
        {
            var name = Next(path, root);
            if (name is null) continue;
            if (name.Equals("Programs", StringComparison.OrdinalIgnoreCase)) return Next(path, root + "\\Programs");
            if (name.Equals("Packages", StringComparison.OrdinalIgnoreCase)) return Next(path, root + "\\Packages")?.Split('_')[0];
            return name.Equals("Temp", StringComparison.OrdinalIgnoreCase) || name.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) ? null : name;
        }
        return null;
    }

    /// <summary>Kökün altındaki ilk klasörün adı. Dosya doğrudan kökteyse null.</summary>
    private static string? Next(string path, string root)
    {
        if (path.Length <= root.Length + 1 || path[root.Length] != '\\' || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        var end = path.IndexOf('\\', root.Length + 1);
        return end < 0 ? null : path[(root.Length + 1)..end];
    }
}
