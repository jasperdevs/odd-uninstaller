using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OddUninstaller.Engine;

/// <summary>
/// Compares the names of apps and folders. Names are compared whole, never by a piece: "Opera" has nothing to do with
/// "operations", and "Foo" is not "Foo Studio".
/// </summary>
public static partial class Names
{
    [GeneratedRegex(@"\(\s*(?:(?:x86|x64|arm64|64[- ]?bit|32[- ]?bit|(?:current )?user|machine|remove only|[a-z]{2}(?:[-_][a-z]{2})?|v?\d[\d.]*)(?:[\s,]+|(?=\))))+\)", RegexOptions.IgnoreCase)]
    private static partial Regex Bracketed();
    [GeneratedRegex(@"(?<=\s|^)(v|ver\.?|version|release|build)?\s*\d+(\.\d+)+([-+.][\w.]+)?(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionNumber();
    [GeneratedRegex(@"\s+-\s+(x86|x64|arm64|[a-z]{2}-[a-z]{2})$|\s+(x86|x64|arm64|64-bit|32-bit)$", RegexOptions.IgnoreCase)]
    private static partial Regex Architecture();
    [GeneratedRegex(@"[,.]?\s+(inc|llc|ltd|limited|corp|corporation|co|company|gmbh|ag|bv|b\.v|s\.?a|s\.?r\.?l|s\.?r\.?o|oy|ab|as|pty|foundation|software|technologies|technology|team|project|developers|contributors|authors)\.?(?=$|[\s,])", RegexOptions.IgnoreCase)]
    private static partial Regex CompanyForm();

    /// <summary>The name without version, processor and the like: "Foo 1.2.3 (x64)" is "Foo".</summary>
    public static string WithoutVersion(string name)
    {
        string result = Bracketed().Replace(name, " ");
        result = VersionNumber().Replace(result, " ");
        result = Architecture().Replace(result.Trim(), "");
        result = string.Join(' ', result.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '-', ',', '.');
        return result.Length > 0 ? result : name.Trim();
    }

    /// <summary>Letters and digits only, small: how two names are compared.</summary>
    public static string Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";
        var key = new StringBuilder(name.Length);
        // Windows allows names with half a letter in them, which can't be brought into one form.
        try { name = name.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { }
        // In Hindi and others the vowels are marks on the letters, and without them different words are the same.
        foreach (char c in name)
            if (char.IsLetterOrDigit(c) || c is '+' or '#' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
                key.Append(char.ToLowerInvariant(c));
        return key.ToString();
    }

    public static string AppKey(string name) => Key(WithoutVersion(name));

    /// <summary>"Mozilla Corporation" and "Mozilla" are the same publisher.</summary>
    public static string PublisherKey(string? publisher) => string.IsNullOrWhiteSpace(publisher) ? "" : Key(CompanyForm().Replace(CompanyForm().Replace(publisher.Trim(), ""), ""));

    internal static bool IsSharedOrPublisher(string name, string? publisher) => Protection.IsSharedName(name) || Key(name) == Key(publisher) || PublisherKey(name) == PublisherKey(publisher);

    /// <summary>Whether two names are the same app or company.</summary>
    public static bool Same(string a, string b) => Key(a) is { Length: > 0 } key && key == Key(b);

    /// <summary>The names one after another, word by word: "Foo Bar" begins with "Foo", and "Foobar" does not.</summary>
    public static bool BeginsWithWords(string text, string words)
    {
        var a = Words(text);
        var b = Words(words);
        return b.Length > 0 && a.Length > b.Length && a.AsSpan(0, b.Length).SequenceEqual(b);
    }

    /// <summary>Whether those words are somewhere in a longer name: "Firefox" is in "Firefox Developer Edition".</summary>
    public static bool ContainsWords(string text, string words)
    {
        var a = Words(text);
        var b = Words(words);
        return b.Length > 0 && a.Length > b.Length && Enumerable.Range(0, a.Length - b.Length + 1).Any(i => a.AsSpan(i, b.Length).SequenceEqual(b));
    }

    private static string[] Words(string text) => [.. WordPattern().Matches(text).Select(match => match.Value.ToLowerInvariant())];

    [GeneratedRegex(@"[\p{L}\p{N}\p{M}]+")]
    private static partial Regex WordPattern();

    /// <summary>
    /// Words that say nothing about whose folder it is. An app that is really called "Player" keeps its settings where
    /// ten others could too, so such a name is never enough to be sure.
    /// </summary>
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "app", "apps", "application", "applications", "data", "appdata", "bin", "lib", "libs", "library", "common", "commonfiles", "shared", "share", "cache", "caches", "code",
        "config", "configuration", "settings", "preferences", "user", "users", "default", "local", "roaming", "temp", "tmp", "logs", "log", "files", "file", "folder", "documents", "document", "docs", "downloads", "download",
        "desktop", "pictures", "photos", "photo", "music", "videos", "video", "movies", "media", "games", "game", "saves", "backup", "backups", "projects", "project", "work", "workspace", "home",
        "update", "updater", "updates", "install", "installer", "installers", "setup", "uninstall", "uninstaller", "launcher", "helper", "service", "services", "server", "client", "agent", "manager", "tools", "tool", "utility", "utilities",
        "driver", "drivers", "software", "program", "programs", "system", "system32", "windows", "microsoft", "network", "browser", "player", "editor", "viewer", "reader", "notes", "mail", "calendar", "calculator", "chat", "terminal", "console", "studio", "center", "control",
        "runtime", "runtimes", "framework", "sdk", "core", "main", "test", "tests", "demo", "sample", "new", "old", "free", "pro", "plus", "lite", "portable", "python", "java", "node", "nodejs", "npm", "electron", "chrome", "chromium", "qt", "gtk", "dotnet", "vlc_",
        "packages", "package", "plugins", "plugin", "extensions", "modules", "assets", "resources", "fonts", "icons", "themes", "templates", "web", "http", "crashdumps", "crashreports", "mime", "autostart", "systemd", "pulse", "dconf", "keyrings", "recent", "trash",
    };

    /// <summary>Whether the name alone can only mean this one app.</summary>
    public static bool IsDistinctive(string name)
    {
        string key = Key(name);
        // Two Chinese or Japanese characters are a whole name.
        bool ideographs = key.Any(c => c >= 0x2E80);
        return key.Length >= (ideographs ? 2 : 4) && !Common.Contains(key) && !key.All(char.IsDigit);
    }
}
