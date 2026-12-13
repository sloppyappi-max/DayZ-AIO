namespace DayZAIO.Core;

/// <summary>
/// Removing folders the app made, the way Windows needs it: a folder is first moved aside next to itself, which fails
/// (and nothing is deleted) while a program such as DayZ, DayZ Server or DayZ Tools has a file in it open, so a folder
/// is never left half deleted. Read-only files are deleted too, short locks (an antivirus scan, a program that has
/// just been closed) are waited out, and links are removed without touching what they point to.
/// </summary>
public static class SafeFiles
{
    /// <summary>The ending of a folder moved aside to be deleted (removed again the next time if it couldn't be).</summary>
    public const string AsideMark = ".dzaio-old-";

    /// <summary>
    /// Deletes a folder and everything in it, or throws an <see cref="IOException"/> saying which program to close
    /// (inUse, or a general message) when a file in it is open, with the folder left as it was.
    /// </summary>
    public static void DeleteFolder(string path, string? inUse = null)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        CleanLeftovers(full);
        if (!Directory.Exists(full)) return;
        var info = new DirectoryInfo(full);
        if (IsLink(info)) { info.Delete(); return; } // the link, not its target
        if (Path.GetPathRoot(full) == full + Path.DirectorySeparatorChar || Path.GetPathRoot(full) == full)
            throw new IOException($"{full} is a whole drive: it is never deleted.");
        var aside = full + AsideMark + Guid.NewGuid().ToString("N")[..8];
        Exception? last = null;
        for (int k = 0; k < 6; k++)
        {
            try { Directory.Move(full, aside); last = null; break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                last = e;
                if (!Directory.Exists(full)) return;
                Thread.Sleep(150 * (k + 1));
            }
        }
        if (last != null)
            throw new IOException(inUse ?? $"{full} couldn't be replaced because a program has a file in it open. Close DayZ, DayZ Server, DayZ Tools or a window showing that folder, then try again.", last);
        TryDelete(aside, 4); // what is left is removed the next time
    }

    /// <summary>Deletes a folder if it can (for the app's own temporary folders). True when it's gone.</summary>
    public static bool TryDeleteFolder(string path, int attempts = 5)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (!Directory.Exists(full)) return true;
            var info = new DirectoryInfo(full);
            if (IsLink(info)) { info.Delete(); return true; }
            return TryDelete(full, attempts);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a file or folder is a link (a symbolic link or a junction) rather than a real one. Only those: OneDrive
    /// marks every file and folder it syncs (a Documents folder backed up to OneDrive, as Windows 11 sets up) as a
    /// reparse point as well, and those are real. When it can't be told, it counts as a link, so it's never followed.
    /// </summary>
    public static bool IsLink(FileSystemInfo info)
    {
        try { return info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget != null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Removes folders that <see cref="DeleteFolder"/> moved aside and couldn't delete at the time (only this folder's).</summary>
    public static void CleanLeftovers(string path)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var parent = Path.GetDirectoryName(full);
            if (parent == null || !Directory.Exists(parent)) return;
            foreach (var d in Directory.EnumerateDirectories(parent, Path.GetFileName(full) + AsideMark + "*"))
                TryDelete(d, 1);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    private static bool TryDelete(string dir, int attempts)
    {
        for (int k = 0; k < attempts; k++)
        {
            try
            {
                if (!Directory.Exists(dir)) return true;
                if (k > 0) ClearReadOnly(dir);
                Directory.Delete(dir, true); // .NET removes links inside without following them
                return true;
            }
            catch (UnauthorizedAccessException) { ClearReadOnly(dir); }
            catch (IOException) { }
            if (k + 1 < attempts) Thread.Sleep(200 * (k + 1));
        }
        return !Directory.Exists(dir);
    }

    // read-only files and folders made deletable, all the way down, but never through a link (what it points to isn't ours)
    private static void ClearReadOnly(string dir)
    {
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        var todo = new Stack<DirectoryInfo>();
        todo.Push(new DirectoryInfo(dir));
        while (todo.Count > 0)
        {
            var d = todo.Pop();
            try
            {
                if (d.Attributes.HasFlag(FileAttributes.ReadOnly)) d.Attributes &= ~FileAttributes.ReadOnly;
                foreach (var e in d.EnumerateFileSystemInfos("*", opts).ToList())
                {
                    if (IsLink(e)) continue;
                    if (e is DirectoryInfo sub) todo.Push(sub);
                    else if (e.Attributes.HasFlag(FileAttributes.ReadOnly)) e.Attributes &= ~FileAttributes.ReadOnly;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>
/// Files and folders a job puts in someone else's folder for a while (a DayZ or DayZ Server folder): each gets a name
/// of its own for this run, only things that weren't there are made, and <see cref="Clean"/> removes exactly those,
/// never anything that was there before.
/// </summary>
public sealed class TempItems
{
    private readonly List<string> _folders = new(), _files = new(), _ensured = new();
    private readonly HashSet<string> _keep = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>This run's mark in the names (letters and digits only, so it fits mission and config names).</summary>
    public string Id { get; } = DateTime.Now.ToString("yyMMddHHmmss") + Guid.NewGuid().ToString("N")[..4];

    public IReadOnlyList<string> Folders => _folders;
    public IReadOnlyList<string> Files => _files;

    /// <summary>Makes a new folder (it must not exist yet).</summary>
    public string NewFolder(string parent, string name)
    {
        var p = Path.Combine(parent, name);
        if (Directory.Exists(p) || File.Exists(p)) throw new IOException($"{p} is already there, so it was left alone.");
        Directory.CreateDirectory(p);
        _folders.Add(p);
        return p;
    }

    /// <summary>Writes a new file (it must not exist yet).</summary>
    public string NewFile(string parent, string name, string text)
    {
        var p = Path.Combine(parent, name);
        if (Directory.Exists(p) || File.Exists(p)) throw new IOException($"{p} is already there, so it was left alone.");
        using (var f = new FileStream(p, FileMode.CreateNew, FileAccess.Write)) using (var w = new StreamWriter(f)) w.Write(text);
        _files.Add(p);
        return p;
    }

    /// <summary>A folder that has to exist: made if it wasn't there (and then removed again if it's empty at the end).</summary>
    public string EnsureFolder(string path)
    {
        if (!Directory.Exists(path)) { Directory.CreateDirectory(path); _ensured.Add(path); }
        return path;
    }

    /// <summary>Leaves this one when cleaning (a server's logs after something went wrong).</summary>
    public void Keep(string path) => _keep.Add(Path.GetFullPath(path));

    /// <summary>Removes what this run made (what can't be removed now, because a program still has it open, stays).</summary>
    public void Clean(int attempts = 8)
    {
        foreach (var f in _files)
            if (!_keep.Contains(Path.GetFullPath(f)))
                try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        for (int i = _folders.Count - 1; i >= 0; i--)
            if (!_keep.Contains(Path.GetFullPath(_folders[i]))) SafeFiles.TryDeleteFolder(_folders[i], attempts);
        for (int i = _ensured.Count - 1; i >= 0; i--)
            try { if (Directory.Exists(_ensured[i]) && !Directory.EnumerateFileSystemEntries(_ensured[i]).Any()) Directory.Delete(_ensured[i]); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
