namespace TimeMachine.Core;

/// <summary>Maps a live path such as C:\Users\me\Documents to the same place inside a snapshot.</summary>
public static class SnapshotPaths
{
    /// <summary>
    /// The snapshot path for <paramref name="livePath"/>, or null when the path is not on the snapshot's volume or is not a plain absolute path.
    /// Relative segments ("." and "..") are rejected rather than resolved, so a crafted path can never step outside the snapshot.
    /// </summary>
    public static string? Map(Snapshot snapshot, string livePath)
    {
        var rel = RelativeToVolume(snapshot.Volume, livePath);
        if (rel is null) return null;
        var root = snapshot.DeviceObject.TrimEnd('\\');
        return rel.Length == 0 ? root + "\\" : root + "\\" + rel;
    }

    /// <summary>The path below the volume root ("" for the root itself), or null if <paramref name="livePath"/> is not on that volume.</summary>
    public static string? RelativeToVolume(string volume, string livePath)
    {
        if (string.IsNullOrWhiteSpace(livePath) || string.IsNullOrWhiteSpace(volume)) return null;
        var p = livePath.Replace('/', '\\');
        var v = volume.Replace('/', '\\').TrimEnd('\\');
        if (p.StartsWith(@"\\", StringComparison.Ordinal)) return null; // UNC and \\?\ paths are not live volume paths
        if (!p.StartsWith(v, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = p[v.Length..];
        if (rest.Length > 0 && rest[0] != '\\') return null; // "C:\" volume must not match "C:x"
        rest = rest.Trim('\\');
        if (rest.Length == 0) return "";
        var parts = rest.Split('\\');
        foreach (var part in parts)
        {
            if (part.Length == 0 || part == "." || part == "..") return null;
            if (part.IndexOfAny(BadChars) >= 0) return null;
        }
        return string.Join('\\', parts);
    }

    /// <summary>The volume root for a live path: "C:\" for "C:\Users\me". Null for anything that is not a drive-letter path.</summary>
    public static string? VolumeOf(string livePath)
    {
        if (livePath.Length < 2 || livePath[1] != ':' || !char.IsAsciiLetter(livePath[0])) return null;
        if (livePath.Length > 2 && livePath[2] != '\\' && livePath[2] != '/') return null;
        return char.ToUpperInvariant(livePath[0]) + @":\";
    }

    private static readonly char[] BadChars = ['<', '>', ':', '"', '|', '?', '*', '\0'];
}
