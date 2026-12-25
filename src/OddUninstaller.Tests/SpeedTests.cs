using System.Diagnostics;
using System.IO.Enumeration;
using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>
/// The limits here have a lot of room, for slow machines. They only notice when something got many times slower.
/// docs-internal/SPEED.md has the real numbers. It says how to print them with ODDUNINSTALLER_SPEED.
/// </summary>
public class SpeedTests(ITestOutputHelper output)
{
    /// <summary>How sizes were measured before Rust did it.</summary>
    private static long InCSharp(string folder) => Files.AllFiles(folder).Sum(file =>
    {
        try { return file.Length; }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    });

    /// <summary>The quickest way that .NET has: it takes the size from the list of the folder.</summary>
    private static long QuickestInCSharp(string folder) => new FileSystemEnumerable<long>(folder, static (ref FileSystemEntry entry) => entry.Length,
        new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
    {
        ShouldIncludePredicate = static (ref FileSystemEntry entry) => !entry.IsDirectory && (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        ShouldRecursePredicate = static (ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
    }.Sum();

    private static double Middle(int times, Action work)
    {
        var all = new List<double>();
        for (int i = 0; i < times; i++)
        {
            var time = Stopwatch.StartNew();
            work();
            all.Add(time.Elapsed.TotalMilliseconds);
        }

        return all.Order().ElementAt(times / 2);
    }

    [Fact]
    public void MeasuresAFolderAsBeforeAndNotSlowly()
    {
        using var system = new StandIn(SystemKind.Windows);
        string root = system.Make("many");
        for (int i = 0; i < 100; i++)
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, $"a{i % 7}", $"b{i}")).FullName;
            for (int j = 0; j < 20; j++)
                File.WriteAllBytes(Path.Combine(folder, $"{j}.bin"), new byte[i + j]);
        }

        Assert.Equal(InCSharp(root), Files.Size(root));
        double took = Middle(3, () => Files.Size(root));
        output.WriteLine($"2,000 files: {took:0.0} ms");
        Assert.True(took < 3000, $"{took} ms");
    }

    [Fact]
    public async Task FindsWhatBelongsToAnAppQuickly()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        // As many neighbors as on a PC that is used a lot.
        for (int i = 0; i < 400; i++)
        {
            Directory.CreateDirectory(demo.At($"home/me/AppData/Roaming/Vendor {i}/Tool {i}"));
            demo.Registry.Add($@"HKCU\Software\Vendor {i}\Tool {i}", ("Path", "x"));
        }

        var time = Stopwatch.StartNew();
        var installed = await demo.Engine.ListAsync();
        await demo.Engine.FindLeftoversAsync(await demo.Engine.RememberAsync(installed.Single(app => app.Name == "Inkwell")), installed);
        output.WriteLine($"list and leftovers: {time.ElapsedMilliseconds} ms");
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(15), time.Elapsed.ToString());
    }

    /// <summary>Only when it is asked to, with a folder: compares both ways on it. It reads and changes nothing.</summary>
    [Fact]
    public void ComparesBothWaysOfMeasuring()
    {
        string? folder = Environment.GetEnvironmentVariable("ODDUNINSTALLER_SPEED");
        Assert.SkipWhen(folder is null, "Set ODDUNINSTALLER_SPEED to a folder.");
        Files.Size(folder!);
        long before = InCSharp(folder!); // now everything has been read once
        double rust = Middle(5, () => Files.Size(folder!)), quickest = Middle(5, () => QuickestInCSharp(folder!)), csharp = Middle(3, () => InCSharp(folder!));
        output.WriteLine($"{Files.AllFiles(folder!).Count()} files, {Files.Size(folder!)} bytes ({before} and {QuickestInCSharp(folder!)} in C#). Rust {rust:0} ms, quickest C# {quickest:0} ms, C# before {csharp:0} ms");
    }
}
