namespace OddUninstaller.Engine;

/// <summary>One command as the help, the completions and docs-internal/COMMANDS.md know it.</summary>
/// <param name="Options">With their names as in <see cref="CommandHelp.Options"/>.</param>
public sealed record Command(string Name, string Words, string About, string[] Options, string[] Examples);

public static class CommandHelp
{
    public const string Program = "odduninstaller";

    /// <summary>Every option. One that takes a value has it behind its name.</summary>
    public static readonly IReadOnlyDictionary<string, string> Options = new Dictionary<string, string>
    {
        ["--json"] = "write the result as JSON",
        ["--quiet"] = "only write what went wrong",
        ["--yes"] = "don't ask. Only what is certain is removed",
        ["--dry-run"] = "show what would happen, and change nothing",
        ["--silent"] = "ask the uninstallers to work without questions",
        ["--force"] = "leave out the app's own uninstaller, when it is broken",
        ["--end"] = "end an app that is open and doesn't close",
        ["--keep"] = "leave the leftovers where they are",
        ["--with PATH"] = "also remove this leftover, though it isn't certain",
        ["--without PATH"] = "keep this leftover",
        ["--sort ORDER"] = "name, size, installed, or used",
        ["--from SOURCE"] = "only apps from there, such as program, store, scoop, package, flatpak, or snap",
        ["--sizes"] = "measure apps that don't say how large they are",
        ["--check"] = "only look if there is a newer version",
        ["--help"] = "show how a command works",
        ["--version"] = "show the version",
    };

    public static readonly IReadOnlyList<Command> Commands =
    [
        new("list", "[TEXT]", "Lists what is installed. With a text, only apps and makers that have it in their name.", ["--sort ORDER", "--from SOURCE", "--sizes", "--json"], ["list", "list mail --json", "list --sizes --sort size"]),
        new("leftovers", "NAME...", "Shows what belongs to an app, and why. Changes nothing.", ["--json"], ["leftovers Inkwell", "leftovers Inkwell --json"]),
        new("remove", "NAME...", "Removes apps with their own uninstallers, and then what they leave behind. Shows it first, and asks.",
            ["--dry-run", "--yes", "--silent", "--force", "--end", "--keep", "--with PATH", "--without PATH", "--json", "--quiet"],
            ["remove Inkwell --dry-run", "remove Inkwell \"Kiln Editor\"", "remove \"Contoso *\" --yes", "remove C:\\Tools\\PixelPeek"]),
        new("history", "[ID]", "Lists what was removed, or shows one removal in full.", ["--json"], ["history", "history --json"]),
        new("undo", "[ID]", "Puts back what was removed last, or what an earlier removal took.", ["--yes", "--json", "--quiet"], ["undo", "undo 20261224-153000-ab12"]),
        new("forget", "ID...", "Takes removals out of the history. What they moved stays in the Recycle Bin or Trash.", ["--yes", "--quiet"], ["forget 20261224-153000-ab12"]),
        new("settings", "[NAME] [VALUE]", "Shows the settings, or changes one.", ["--json"], ["settings", "settings animations off"]),
        new("update", "", "Installs the newest version of OddUninstaller.", ["--check"], ["update", "update --check"]),
        new("news", "", "Shows what is new in this version.", [], ["news"]),
        new("open", "[PATH]", "Opens the window. With a path, it starts removing that app.", [], ["open"]),
        new("about", "", "Shows the version, the data folder, and where to get help.", ["--json"], ["about"]),
        new("completions", "SHELL", "Writes completions for powershell, bash, zsh, or fish.", [], ["completions powershell >> $PROFILE", "completions bash > ~/.local/share/bash-completion/completions/odduninstaller"]),
        new("help", "[COMMAND]", "Shows this, or how a command works.", [], ["help remove"]),
    ];

    public static Command? Find(string name) => Commands.FirstOrDefault(command => command.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string All()
    {
        int wide = Commands.Max(command => command.Name.Length + command.Words.Length) + 3;
        return $"""
            {Program} removes apps, and what they leave behind.

            {string.Join('\n', Commands.Select(command => $"  {(command.Name + " " + command.Words).PadRight(wide)}{command.About}"))}

            Names can have * and ? in them, and - reads them from a pipe, one on each line.
            Results go to the normal output, questions and problems to the error output.

            Exit codes: 0 done, 1 something did not work, 2 the command is wrong, 3 somebody said no, 130 stopped with Ctrl+C.

            {Program} help COMMAND shows the options and examples of a command.
            """;
    }

    public static string One(Command command)
    {
        var options = command.Options.Append("--help").ToList();
        int wide = options.Max(option => option.Length) + 3;
        return $"""
            {$"{Program} {command.Name} {command.Words}".TrimEnd()}

            {command.About}

            {string.Join('\n', options.Select(option => $"  {option.PadRight(wide)}{Options[option]}"))}

            Examples:
            {string.Join('\n', command.Examples.Select(example => $"  {Program} {example}"))}
            """;
    }

    /// <summary>The words that a shell offers after Tab.</summary>
    public static string? Completions(string shell)
    {
        string names = string.Join(' ', Commands.Select(command => command.Name));
        static string Of(Command command) => string.Join(' ', command.Options.Append("--help").Select(option => option.Split(' ')[0]));
        return shell.ToLowerInvariant() switch
        {
            "powershell" or "pwsh" => $$"""
                Register-ArgumentCompleter -Native -CommandName {{Program}} -ScriptBlock {
                    param($word, $line)
                    $options = @{
                {{string.Join('\n', Commands.Select(command => $"        '{command.Name}' = '{Of(command)}'"))}}
                    }
                    $words = @($line.CommandElements | ForEach-Object { "$_" })
                    $given = if ($words.Count -gt 2 -or ($words.Count -eq 2 -and -not $word)) { $options[$words[1]] } else { '{{names}}' }
                    "$given".Split(' ') | Where-Object { $_ -like "$word*" } | ForEach-Object { [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_) }
                }
                """,
            "bash" => $$"""
                _{{Program}}() {
                    local word=${COMP_WORDS[COMP_CWORD]} given='{{names}}'
                    if [ "$COMP_CWORD" -gt 1 ]; then
                        case ${COMP_WORDS[1]} in
                {{string.Join('\n', Commands.Select(command => $"            {command.Name}) given='{Of(command)}' ;;"))}}
                            *) given= ;;
                        esac
                    fi
                    COMPREPLY=($(compgen -W "$given" -- "$word"))
                }
                complete -F _{{Program}} {{Program}}
                """,
            "zsh" => $$"""
                #compdef {{Program}}
                _{{Program}}() {
                    if (( CURRENT == 2 )); then
                        compadd -- {{names}}
                        return
                    fi
                    case $words[2] in
                {{string.Join('\n', Commands.Select(command => $"        {command.Name}) compadd -- {Of(command)} ;;"))}}
                    esac
                }
                compdef _{{Program}} {{Program}}
                """,
            "fish" => string.Join('\n', Commands.Select(command => $"complete -c {Program} -f -n __fish_use_subcommand -a {command.Name} -d '{command.About.Replace("'", "\\'")}'")
                .Concat(Commands.SelectMany(command => command.Options.Append("--help").Select(option => $"complete -c {Program} -f -n '__fish_seen_subcommand_from {command.Name}' -l {option.Split(' ')[0][2..]}{(option.Contains(' ') ? " -r" : "")} -d '{Options[option].Replace("'", "\\'")}'")))),
            _ => null,
        };
    }
}
