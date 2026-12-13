using System.IO;
using System.Reflection;

namespace DayZAIO.Desktop;

/// <summary>Unpacks the editor UI that is embedded in the .exe, once per build of the app.</summary>
internal static class UiFiles
{
    /// <summary>
    /// The content security policy of the app's copy of the page: scripts and styles come only from the app's own files
    /// (no inline scripts, no code from the internet), and the page may only read the app's files, the 3D editor's map
    /// files and the Real-world map page's map tiles: OpenFreeMap's street map, and the satellite pictures and heights,
    /// which come through the app (https://tiles.dayzaio, see MapTiles). The street map's helper (a worker) is one of the
    /// app's files too. A bug that let text from a map search or a project file into the page as HTML can't run code.
    /// The browser version (index.html opened on its own) doesn't have it, as browsers treat files on disk differently.
    /// </summary>
    internal const string Csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: blob: https://tiles.dayzaio https://tiles.openfreemap.org; " +
        "connect-src 'self' https://map3d.dayzaio https://tiles.dayzaio https://tiles.openfreemap.org; font-src 'self'; " +
        "object-src 'none'; frame-src 'none'; worker-src 'self'; base-uri 'none'; form-action 'none'";

    /// <summary>index.html with the content security policy right after its charset.</summary>
    internal static string WithCsp(string html)
    {
        var meta = $"<meta http-equiv=\"Content-Security-Policy\" content=\"{Csp}\">";
        const string charset = "<meta charset=\"utf-8\">";
        var at = html.IndexOf(charset, StringComparison.OrdinalIgnoreCase);
        if (at >= 0) return html.Insert(at + charset.Length, "\n" + meta);
        at = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
        if (at < 0) throw new InvalidDataException("The app's page has no <head>.");
        return html.Insert(at + "<head>".Length, "\n" + meta);
    }

    public static string Extract(string root)
    {
        var asm = Assembly.GetExecutingAssembly();
        var build = asm.ManifestModule.ModuleVersionId.ToString("N");
        var target = Path.Combine(root, build);
        var marker = Path.Combine(target, ".complete");
        if (!File.Exists(marker))
        {
            Core.SafeFiles.TryDeleteFolder(target); // files that stay are written over
            foreach (var name in asm.GetManifestResourceNames())
            {
                var rel = name.Replace('\\', '/');
                if (!rel.StartsWith("ui/", StringComparison.Ordinal)) continue;
                var dest = Path.GetFullPath(Path.Combine(target, rel[3..]));
                if (!dest.StartsWith(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                using var src = asm.GetManifestResourceStream(name)!;
                if (rel == "ui/index.html")
                {
                    using var reader = new StreamReader(src);
                    File.WriteAllText(dest, WithCsp(reader.ReadToEnd()));
                    continue;
                }
                using var fs = File.Create(dest);
                src.CopyTo(fs);
            }
            File.WriteAllText(marker, DateTime.Now.ToString("O"));
        }
        // remove UI folders left by older versions of the app
        foreach (var old in Directory.GetDirectories(root))
        {
            if (string.Equals(old, target, StringComparison.OrdinalIgnoreCase)) continue;
            Core.SafeFiles.TryDeleteFolder(old, 1);
        }
        return target;
    }
}
