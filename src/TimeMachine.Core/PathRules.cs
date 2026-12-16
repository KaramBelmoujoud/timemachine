namespace TimeMachine.Core;

/// <summary>Path checks shared by the store and the app. Case-insensitive, accepts both slash kinds.</summary>
public static class PathRules
{
    private static readonly char[] Seps = ['\\', '/'];

    /// <summary>The drive root for a Windows path: "C:\" for "C:\Users\me". Null for anything that is not a drive-letter path.</summary>
    public static string? VolumeOf(string path)
    {
        if (path.Length < 2 || path[1] != ':' || !char.IsAsciiLetter(path[0])) return null;
        if (path.Length > 2 && path[2] != '\\' && path[2] != '/') return null;
        return char.ToUpperInvariant(path[0]) + @":\";
    }

    /// <summary>"a/b/c" style relative path of <paramref name="path"/> under <paramref name="root"/>; "" for the root itself; null when it is not inside.</summary>
    public static string? RelativeTo(string root, string path)
    {
        var r = Trim(root).Replace('/', '\\');
        var p = Trim(path).Replace('/', '\\');
        if (p.Length == r.Length) return string.Equals(p, r, StringComparison.OrdinalIgnoreCase) ? "" : null;
        if (p.Length < r.Length || !p.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return null;
        if (p[r.Length] != '\\') return null;
        var rest = p[(r.Length + 1)..];
        var parts = rest.Split('\\');
        if (parts.Any(x => x.Length == 0 || x == "." || x == "..")) return null;
        return string.Join('/', parts);
    }

    public static bool IsInside(string root, string path) => RelativeTo(root, path) is not null;

    /// <summary>Joins a "a/b" relative path onto a folder with the platform's separator.</summary>
    public static string Join(string folder, string rel) => rel.Length == 0 ? folder : Path.Combine([folder, .. rel.Split('/')]);

    /// <summary>The parent of a "a/b/c" relative path ("" for a top-level item).</summary>
    public static string ParentOf(string rel) => rel.LastIndexOf('/') is var i and >= 0 ? rel[..i] : "";

    public static string NameOf(string rel) => rel[(rel.LastIndexOf('/') + 1)..];

    private static string Trim(string p) => p.Length > 3 ? p.TrimEnd(Seps) : p.Length == 3 && p[1] == ':' ? p[..2] : p.TrimEnd(Seps) is { Length: > 0 } t ? t : p;
}
