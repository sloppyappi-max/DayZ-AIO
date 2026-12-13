using System.Security.Cryptography;

namespace DayZAIO.Core;

/// <summary>
/// The keys the app signs mods with: a pair per mod (name.biprivatekey, kept here only, and name.bikey, which servers
/// get). A server only accepts a mod signed with the key whose .bikey it has, so a mod has to keep the same key for
/// good. Keys made under the app's old name (DayZ Mod Maker, %AppData%\DayZModMaker\keys) are merged into the folder
/// in use, never deleted.
/// </summary>
public static class SigningKeys
{
    public const string PrivateExt = ".biprivatekey", PublicExt = ".bikey";
    private const string SeenFile = "merged-keys.txt";

    /// <summary>The keys folder in use.</summary>
    public static string Folder => Path.Combine(AppSettings.DefaultFolder, "keys");

    /// <summary>The app's other key folders: its old name's (or the new name's, when the old folder is still in use).</summary>
    public static List<string> OtherFolders(string keysDir)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new[] { AppFolders.OldName, "DayZAIO" }.Select(n => Path.Combine(appData, n, "keys"))
            .Where(d => !Same(d, keysDir)).ToList();
    }

    public sealed record MergeResult(List<string> Copied, List<string> Warnings);

    /// <summary>
    /// Copies every key pair that is only in another folder into keysDir (nothing there is deleted or overwritten).
    /// A mod with different keys in two folders gives a warning: the key whose .bikey the server has (serverKeysDir)
    /// is used, else the one already in keysDir; the other pair is kept beside it as name.biprivatekey.other-N.
    /// A warning is given once (keysDir\merged-keys.txt remembers it).
    /// </summary>
    public static MergeResult Merge(string keysDir, IEnumerable<string> otherDirs, string? serverKeysDir = null)
    {
        var copied = new List<string>();
        var warnings = new List<string>();
        foreach (var other in otherDirs)
        {
            if (Same(other, keysDir) || !Directory.Exists(other)) continue;
            string[] privs;
            try { privs = Directory.GetFiles(other, "*" + PrivateExt); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var otherPriv in privs)
            {
                var mod = Path.GetFileNameWithoutExtension(otherPriv);
                var otherPub = Path.Combine(other, mod + PublicExt);
                var priv = Path.Combine(keysDir, mod + PrivateExt);
                var pub = Path.Combine(keysDir, mod + PublicExt);
                Directory.CreateDirectory(keysDir);
                if (!File.Exists(priv))
                {
                    if (File.Exists(pub) && File.Exists(otherPub) && !SameBytes(pub, otherPub)) File.Move(pub, Aside(pub));
                    File.Copy(otherPriv, priv);
                    if (File.Exists(otherPub)) File.Copy(otherPub, pub, overwrite: true);
                    copied.Add(mod);
                    continue;
                }
                if (SameBytes(priv, otherPriv)) continue;

                // two different keys for one mod: report it once
                var mark = $"{mod}|{Hash(otherPriv)}";
                var seenPath = Path.Combine(keysDir, SeenFile);
                var seen = File.Exists(seenPath) ? File.ReadAllLines(seenPath) : Array.Empty<string>();
                if (seen.Contains(mark, StringComparer.OrdinalIgnoreCase)) continue;
                var serverPub = serverKeysDir == null ? null : Path.Combine(serverKeysDir, mod + PublicExt);
                bool serverHasOther = serverPub != null && File.Exists(serverPub) && File.Exists(otherPub) && SameBytes(serverPub, otherPub);
                bool serverHasMine = serverPub != null && File.Exists(serverPub) && File.Exists(pub) && SameBytes(serverPub, pub);
                if (serverHasOther && !serverHasMine)
                {
                    var keptPriv = Aside(priv);
                    File.Move(priv, keptPriv);
                    if (File.Exists(pub)) File.Move(pub, Aside(pub));
                    File.Copy(otherPriv, priv);
                    if (File.Exists(otherPub)) File.Copy(otherPub, pub, overwrite: true);
                    warnings.Add($"Two different signing keys were found for {mod}. The one your DayZ Server has the {mod}.bikey of (from {other}) is used from now on; " +
                                 $"the other one is kept as {Path.GetFileName(keptPriv)} in {keysDir}. Build and sign {mod} again.");
                }
                else
                {
                    var keptPriv = Aside(priv);
                    File.Copy(otherPriv, keptPriv);
                    if (File.Exists(otherPub)) File.Copy(otherPub, Aside(pub));
                    warnings.Add($"Two different signing keys were found for {mod} (in {keysDir} and in {other}). The app keeps using the one in {keysDir}" +
                                 (serverHasMine ? ", which your DayZ Server has" : "") + $"; the other is kept there as {Path.GetFileName(keptPriv)}. " +
                                 $"If a server says {mod}'s signature doesn't match, give it the {mod}.bikey from {keysDir} (Install to server does that).");
                }
                File.AppendAllLines(seenPath, new[] { mark });
            }
        }
        return new MergeResult(copied, warnings);
    }

    /// <summary>A free name next to a key file: name.ext.other-1, -2, …</summary>
    private static string Aside(string file)
    {
        for (int k = 1; ; k++)
        {
            var p = $"{file}.other-{k}";
            if (!File.Exists(p)) return p;
        }
    }

    private static bool SameBytes(string a, string b) => File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    private static string Hash(string f) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))[..16];
    private static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
}
