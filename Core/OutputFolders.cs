namespace DayZAIO.Core;

/// <summary>
/// How the output folder (Documents\DayZ AIO unless the user picked another) is laid out:
/// Mods\&lt;mod&gt; for each built mod, Maps\&lt;map&gt; for each real-world map, Projects for saved projects, and a
/// "Read me.txt" saying what each one is. Before version 2.10 the builds sat at the top and the maps in "Real maps";
/// <see cref="Organize"/> moves them in. Anything that can't be moved (a file in it is open) is used where it is.
/// </summary>
public static class OutputFolders
{
    public const string Mods = "Mods", Maps = "Maps", Projects = "Projects", OldMaps = "Real maps", ReadMe = "Read me.txt";

    public static string ModsDir(string root) => Path.Combine(root, Mods);
    public static string ProjectsDir(string root) => Path.Combine(root, Projects);

    /// <summary>Maps\, or the old "Real maps" while it couldn't be moved.</summary>
    public static string MapsDir(string root)
    {
        var now = Path.Combine(root, Maps);
        var old = Path.Combine(root, OldMaps);
        return !Directory.Exists(now) && Directory.Exists(old) ? old : now;
    }

    /// <summary>A mod's build folder: Mods\mod, or the old root\mod while it couldn't be moved.</summary>
    public static string ModDir(string root, string mod)
    {
        var now = Path.Combine(root, Mods, mod);
        var old = Path.Combine(root, mod);
        return !Directory.Exists(now) && IsBuild(old, mod) ? old : now;
    }

    private static bool IsBuild(string dir, string mod) => Directory.Exists(Path.Combine(dir, "@" + mod));

    /// <summary>
    /// Makes the folders, moves builds and maps from where older versions put them, and writes "Read me.txt".
    /// <paramref name="appData"/> is the app's own folder (settings, signing key, downloads), named in the read-me.
    /// Returns a line for each thing moved. Never throws for a folder it couldn't move.
    /// </summary>
    public static List<string> Organize(string root, string appData)
    {
        var log = new List<string>();
        Directory.CreateDirectory(root);
        // an old build named like one of the new folders (a mod called "Mods" or "Maps") goes out of the way first
        foreach (var name in new[] { Mods, Maps })
        {
            var dir = Path.Combine(root, name);
            if (!IsBuild(dir, name)) continue;
            var aside = Path.Combine(root, name + " (mod)");
            if (Directory.Exists(aside) || !TryMove(dir, aside)) continue;
            Directory.CreateDirectory(Path.Combine(root, Mods));
            if (TryMove(aside, Path.Combine(root, Mods, name))) log.Add($"Moved the build of {name} into {Mods}.");
        }
        foreach (var dir in new[] { Mods, Maps, Projects }) Directory.CreateDirectory(Path.Combine(root, dir));

        // builds: root\<mod>\@<mod> → Mods\<mod>
        foreach (var dir in SafeDirs(root))
        {
            var name = Path.GetFileName(dir);
            if (name is Mods or Maps or Projects or OldMaps || !ModFiles.ValidModName(name) || !IsBuild(dir, name)) continue;
            var dest = Path.Combine(root, Mods, name);
            if (!Directory.Exists(dest) && TryMove(dir, dest)) log.Add($"Moved the build of {name} into {Mods}.");
        }

        // maps: "Real maps"\<map> → Maps\<map>
        var oldMaps = Path.Combine(root, OldMaps);
        if (Directory.Exists(oldMaps))
        {
            foreach (var dir in SafeDirs(oldMaps))
            {
                var dest = Path.Combine(root, Maps, Path.GetFileName(dir));
                if (!Directory.Exists(dest) && TryMove(dir, dest)) log.Add($"Moved the map {Path.GetFileName(dir)} into {Maps}.");
            }
            try { if (!Directory.EnumerateFileSystemEntries(oldMaps).Any()) Directory.Delete(oldMaps); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        try { File.WriteAllText(Path.Combine(root, ReadMe), ReadMeText(appData)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return log;
    }

    private static IEnumerable<string> SafeDirs(string dir)
    {
        try { return Directory.GetDirectories(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    private static bool TryMove(string from, string to)
    {
        try { Directory.Move(from, to); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } // in use: stays where it is
    }

    public static string ReadMeText(string appData) =>
        "DayZ AIO's folder\r\n" +
        "=================\r\n\r\n" +
        "Mods\\        One folder for each mod you build (Mods\\MyMod):\r\n" +
        "               @MyMod\\     the mod itself, ready for DayZ and your server (packed .pbo, keys)\r\n" +
        "               source\\     its editable files\r\n" +
        "               server\\     loot files and the rest for your server\r\n\r\n" +
        "Maps\\        One folder for each real-world map (Maps\\Tuzla): the map mod (@Tuzla), its source, the server\r\n" +
        "             mission, the 3D editor's changes and backups of the server's old copy of the mission.\r\n\r\n" +
        "Projects\\    Your saved projects (.dzmod). Double-click one to open it in DayZ AIO.\r\n\r\n" +
        "The app also keeps a few things of its own in\r\n" +
        "  " + appData + "\r\n" +
        "settings.json (your folders and choices), keys\\ (your signing key: keep a copy of it), map downloads\\\r\n" +
        "(heights and map data, so making a map again is quicker), settings backups\\ (mod settings before you\r\n" +
        "changed them) and dayz_buildings.json (the sizes of DayZ's buildings).\r\n\r\n" +
        "DayZ AIO writes this file again each time it starts.\r\n";
}
