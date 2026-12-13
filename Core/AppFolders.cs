namespace DayZAIO.Core;

/// <summary>
/// The app was called DayZ Mod Maker before version 2.8. Its folders had that name, and they hold things that must not
/// be lost (the signing key, settings, downloads, the editor's autosave), so the first start under the new name moves
/// them across. If the move can't happen (the old version is still open, or both folders exist), the old folder is used.
/// </summary>
public static class AppFolders
{
    public const string OldName = "DayZModMaker", OldDocuments = "DayZ Mod Maker";

    /// <summary>parent\name, after moving parent\oldName there if only the old one exists.</summary>
    public static string Pick(string parent, string name, string oldName)
    {
        var now = Path.Combine(parent, name);
        var old = Path.Combine(parent, oldName);
        if (Directory.Exists(now) || !Directory.Exists(old)) return now;
        try
        {
            Directory.Move(old, now);
            return now;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return old;
        }
    }

    /// <summary>parent\name, or parent\oldName when only the old one exists (for folders the user's files and paths are in, which aren't moved).</summary>
    public static string Keep(string parent, string name, string oldName)
    {
        var now = Path.Combine(parent, name);
        var old = Path.Combine(parent, oldName);
        return !Directory.Exists(now) && Directory.Exists(old) ? old : now;
    }
}
