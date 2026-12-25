namespace OddUninstaller.Engine.Linux;

/// <summary>A .desktop file: how Linux knows the name, the icon and the command of an app.</summary>
public sealed record DesktopEntry(string Path, string Name, string? Exec, string? Icon, bool Hidden)
{
    public static DesktopEntry? Read(string path)
    {
        try
        {
            string? name = null, exec = null, icon = null;
            bool hidden = false, inside = false, isApp = true;
            foreach (var raw in File.ReadLines(path).Take(2000))
            {
                string line = raw.Trim();
                if (line.StartsWith('['))
                {
                    if (inside)
                        break;
                    inside = line == "[Desktop Entry]";
                    continue;
                }

                int at = line.IndexOf('=');
                if (!inside || at <= 0)
                    continue;
                string value = line[(at + 1)..].Trim();
                switch (line[..at].TrimEnd())
                {
                    case "Name": name = value; break;
                    case "Exec": exec = value; break;
                    case "Icon": icon = value; break;
                    case "Type": isApp = value == "Application"; break;
                    case "NoDisplay" or "Hidden": hidden |= value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                }
            }

            return name is null || !isApp ? null : new DesktopEntry(path, name, exec, icon, hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The program it starts, without its arguments, "env" and variables.</summary>
    public string? Program
    {
        get
        {
            foreach (var word in Words(Exec ?? ""))
                if (word is not ("env" or "/usr/bin/env") && !(word.IndexOf('=') is > 0 and var at && word.IndexOf('/') is var slash && (slash < 0 || slash > at)))
                    return word;
            return null;
        }
    }

    /// <summary>The same as a full path, or null for a name that is looked for in PATH.</summary>
    public string? ProgramPath => Program is { } program && System.IO.Path.IsPathFullyQualified(program) ? System.IO.Path.GetFullPath(program) : null;

    public static IEnumerable<string> Words(string command)
    {
        var word = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        for (int i = 0; i < command.Length; i++)
        {
            char c = command[i];
            if (c == '\\' && i + 1 < command.Length)
            {
                word.Append(command[++i]);
                any = true;
            }
            else if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                    yield return word.ToString();
                word.Clear();
                any = false;
            }
            else
            {
                word.Append(c);
                any = true;
            }
        }

        if (any)
            yield return word.ToString();
    }
}
