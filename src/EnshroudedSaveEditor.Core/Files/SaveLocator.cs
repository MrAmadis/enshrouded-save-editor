using System.Text.RegularExpressions;
using EnshroudedSaveEditor.Core.Container;
using EnshroudedSaveEditor.Core.Records;
using Microsoft.Win32;

namespace EnshroudedSaveEditor.Core.Files;

public enum CharacterStatus { Ok, Damaged, Unsupported }

public sealed record CharacterInfo(
    string Path, string FileName, int SlotIndex, string Name, int Level, uint Xp,
    uint Revision, DateTimeOffset SavedAt, CharacterStatus Status, string? StatusMessage);

public static class SupportedVersions
{
    public const ushort Container = 2;

    /// <summary>
    /// The data versions each section is read in. The game update of December 2026 (build 1321983) moved
    /// <c>character_data</c> from 3 to 4 and <c>player_character</c> from 5 to 6; a character keeps the old versions
    /// until the updated game saves it.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<uint>> Sections { get; } = new Dictionary<string, IReadOnlyList<uint>>
    {
        ["character_data"] = [3, 4],
        ["player_character"] = [5, 6],
        ["player_knowledge"] = [100],
        ["voiceover"] = [1],
        ["fogofwar"] = [1],
    };

    public static string Expected(IReadOnlyList<uint> versions) => string.Join(" or ", versions);
}

/// <summary>Finds and summarises character saves. Strictly read-only.</summary>
public sealed partial class SaveLocator
{
    const string AppId = "1203620";

    [GeneratedRegex(@"^character(\d+)\.ksd$")]
    private static partial Regex CharacterFile();

    public static IReadOnlyList<string> DefaultRoots()
    {
        var roots = new List<string>();
        try
        {
            var users = System.IO.Path.Combine(SteamPath(), "userdata");
            if (Directory.Exists(users))
                foreach (var u in Directory.EnumerateDirectories(users))
                {
                    var remote = System.IO.Path.Combine(u, AppId, "remote");
                    if (Directory.Exists(remote)) roots.Add(remote);
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        try
        {
            var profile = Environment.GetEnvironmentVariable("USERPROFILE");
            if (!string.IsNullOrEmpty(profile))
            {
                var sg = System.IO.Path.Combine(profile, "Saved Games", "Enshrouded");
                if (Directory.Exists(sg) && Directory.EnumerateFiles(sg, "character*.ksd").Any())
                    roots.Add(sg);

                // Local (non-Steam) characters: Saved Games\keen games\Enshrouded\<profile>, e.g. "default".
                var keen = System.IO.Path.Combine(profile, "Saved Games", "keen games", "Enshrouded");
                if (Directory.Exists(keen))
                    foreach (var d in Directory.EnumerateDirectories(keen))
                        if (Directory.EnumerateFiles(d, "character*.ksd").Any())
                            roots.Add(d);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return roots;
    }

    static string SteamPath()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                if (key?.GetValue("SteamPath") is string s && s.Length > 0)
                    return s.Replace('/', '\\');
            }
            catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        }
        return @"C:\Program Files (x86)\Steam";
    }

    public IReadOnlyList<CharacterInfo> Scan(string root)
    {
        if (!Directory.Exists(root)) return Array.Empty<CharacterInfo>();
        var result = new List<CharacterInfo>();
        foreach (var path in Directory.EnumerateFiles(root, "*.ksd"))
        {
            var name = System.IO.Path.GetFileName(path);
            if (!CharacterFile().IsMatch(name)) continue;
            result.Add(Inspect(path, name));
        }
        return result
            .OrderByDescending(c => c.SavedAt)
            .ThenBy(c => c.FileName, StringComparer.Ordinal)
            .ToList();
    }

    static CharacterInfo Inspect(string path, string fileName)
    {
        CharacterInfo Fail(CharacterStatus s, string msg, KsdFile? f = null) =>
            new(path, fileName, -1, "", 0, 0, f?.Revision ?? 0, f?.SavedAt ?? DateTimeOffset.MinValue, s, msg);

        KsdFile file;
        try { file = KsdFile.Parse(File.ReadAllBytes(path)); }
        catch (Exception e)
        { return Fail(CharacterStatus.Damaged, e.Message); }

        try
        {
            if (file.Version != SupportedVersions.Container)
                return Fail(CharacterStatus.Unsupported, $"Unsupported container version {file.Version}.", file);

            foreach (var secName in SupportedVersions.Sections.Keys)
            {
                var s = file.Find(secName);
                if (s is null)
                {
                    // Optional sections (e.g. voiceover) are absent from some saves.
                    if (secName is "character_data" or "player_character")
                        return Fail(CharacterStatus.Damaged, $"Missing section '{secName}'.", file);
                    continue;
                }
                if (!s.ChecksumValid) return Fail(CharacterStatus.Damaged, $"Checksum mismatch in section '{secName}'.", file);
            }
            foreach (var (secName, versions) in SupportedVersions.Sections)
            {
                var s = file.Find(secName);
                if (s is not null && !versions.Contains(s.DataVersion))
                    return Fail(CharacterStatus.Unsupported,
                        $"Section '{secName}' has unsupported data version {s.DataVersion} (expected {SupportedVersions.Expected(versions)}).", file);
            }

            var cd = CharacterData.Parse(file["character_data"].GetData());
            var pcSection = file["player_character"];
            var pc = PlayerCharacter.Parse(pcSection.GetData(), _ => false, pcSection.DataVersion);
            return new CharacterInfo(path, fileName, cd.SlotIndex, cd.Name, (int)pc.Level, pc.Xp,
                file.Revision, file.SavedAt, CharacterStatus.Ok, null);
        }
        catch (UnsupportedLayoutException e) { return Fail(CharacterStatus.Unsupported, e.Message, file); }
        catch (Exception e)
        { return Fail(CharacterStatus.Damaged, e.Message, file); }
    }
}
