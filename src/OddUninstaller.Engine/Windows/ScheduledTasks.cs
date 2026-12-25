using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OddUninstaller.Engine.Windows;

/// <summary>One task of the Task Scheduler, with everything it says so that it can be made again.</summary>
public sealed record ScheduledTask(string Name, IReadOnlyList<string> Programs, string Xml);

public static class ScheduledTasks
{
    public static async Task<IReadOnlyList<ScheduledTask>> ListAsync(ICommands commands, CancellationToken stop)
    {
        var answer = await commands.RunAsync("schtasks", ["/query", "/xml", "ONE"], stop, TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        return answer.Ok ? Parse(answer.Output) : [];
    }

    /// <summary>The name of each task is in a comment in front of it.</summary>
    internal static IReadOnlyList<ScheduledTask> Parse(string text)
    {
        var tasks = new List<ScheduledTask>();
        try
        {
            int start = text.IndexOf("<Tasks", StringComparison.Ordinal);
            if (start < 0)
                return tasks;
            string? name = null;
            foreach (var node in XElement.Parse(text[start..]).Nodes())
            {
                if (node is XComment comment)
                    name = comment.Value.Trim();
                else if (node is XElement task && name is ['\\', _, ..])
                {
                    // Letters the console can't show became question marks. Then the name is not certain.
                    if (!name.Contains('?') && !name.Contains('\uFFFD') && !name.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase))
                        tasks.Add(new ScheduledTask(name, [.. task.Descendants().Where(element => element.Name.LocalName == "Command").Select(element => element.Value.Trim().Trim('"'))], task.ToString()));
                    name = null;
                }
            }
        }
        catch (XmlException) { }
        return tasks;
    }

    public static async Task<string?> DeleteAsync(ICommands commands, string name, CancellationToken stop)
    {
        var answer = await commands.RunAsync("schtasks", ["/delete", "/tn", name, "/f"], stop).ConfigureAwait(false);
        return answer.Ok ? null : answer.Error.Trim();
    }

    public static async Task<string?> CreateAsync(ICommands commands, string name, string xml, CancellationToken stop)
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            await File.WriteAllTextAsync(file, xml, Encoding.Unicode, stop).ConfigureAwait(false);
            var answer = await commands.RunAsync("schtasks", ["/create", "/tn", name, "/xml", file], stop).ConfigureAwait(false);
            return answer.Ok ? null : answer.Error.Trim();
        }
        finally
        {
            File.Delete(file);
        }
    }
}
