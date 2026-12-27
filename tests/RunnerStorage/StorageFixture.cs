// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

internal sealed class StorageFixture : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("runner-storage-");
    internal AppConfig Config { get; }
    internal RunnerProfile Custom { get; } = new() { Id = RunnerIds.Custom, Name = "Custom", IsNew = false, GitUrl = "https://example.invalid/custom" };
    internal RunnerProfile Vodka { get; } = new() { Id = RunnerIds.Vodka, Name = "Vodka", IsNew = false };
    internal SharedSaves Shared { get; }
    internal RunnerStorageResolver Paths { get; }
    internal LaunchOptionsStore Options { get; } = new();
    internal RunnerStorageService Storage { get; }

    internal StorageFixture(string sharedFolder = "shared", RunnerProfile? extraProfile = null)
    {
        Config = new()
        {
            GameFolder = At("game"),
            CustomRunnersDir = At("runners"),
            CustomCacheDir = At("pipeline"),
            VodkaInstallDir = At("vodka"),
            VodkaRoot = At("vodka-data"),
            MiniXsFolder = At("mini")
        };
        Shared = new(At(sharedFolder));
        Paths = new(Config, At("home"), At("local"));
        var profiles = new List<RunnerProfile> { Custom, Vodka };
        if (extraProfile != null) profiles.Add(extraProfile);
        Storage = new(Config, Paths, new RunnerRegistry(profiles), Options, Shared, () => [], () => (null, null));
        Storage.ApplyLocations();
    }

    internal string At(params string[] parts) => Path.Combine([_root.FullName, .. parts]);

    internal string CommunityFolder => At("home", "CNF-Larp-Community");
    internal string MiniFolder => At("mini", "minixs");
    internal string FoxFolder => At("home", "AmericasLauncher", "foxhound");
    internal string CustomSource => At("runners", "sources", Custom.Id);
    internal string CustomRelease => At("runners", "releases", Custom.Id);

    internal static long TotalBytes(params string[] files) => files.Sum(path => new FileInfo(path).Length);

    internal string Put(string path, string content = "fixture")
    {
        var relative = Path.GetRelativePath(_root.FullName, path);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar))
            throw new InvalidOperationException($"Path outside storage fixture: {path}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    internal Task<MoveResult> MoveAsync(string id, string source, string selection,
        IProgress<(long Done, long Total)>? progress = null, PersistMovedLocation? persistLocation = null) =>
        Storage.MoveAsync(Storage.PlanMove(id, source, selection), progress, persistLocation);

    internal RemovalPlan Plan(string id, StorageTarget target)
    {
        var decision = Storage.PlanRemoval(new(id, target));
        if (!decision.Allowed) throw new Exception($"Blocked {id} {target} with {decision.Reason}");
        return decision.Plan!;
    }

    public void Dispose()
    {
        // Each scenario runs in this console process with its own configured paths.
        RunnerService.Linked.Clear();
        RunnerService.CustomCacheRoot = RunnerService.CustomRunnersRoot = "";
        RunnerService.VodkaRoot = RunnerService.VodkaInstallDir = "";
        MiniXsService.LinkedDir = MiniXsService.BaseFolder = "";
        _root.Delete(true);
    }

    internal static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception(scenario);
        Console.WriteLine("Passed " + scenario);
    }

    internal static void Refused(MoveBlockReason reason, Action action, string scenario) =>
        Refused(ex => ex is MoveBlockedException blocked && blocked.Reason == reason, action, scenario);

    internal static Task Refused(MoveBlockReason reason, Func<Task> action, string scenario) =>
        Refused(ex => ex is MoveBlockedException blocked && blocked.Reason == reason, action, scenario);

    // Both the save lease and the Vodka rollback wrap the original Windows sharing violation.
    internal static bool IsSharingViolation(IOException error) =>
        error.InnerException is IOException { HResult: unchecked((int)0x80070020) };

    internal static bool IsSharedTarget(IOException error) => error is SharedSaves.ProtectedTargetException;

    internal static void Refused(Func<IOException, bool> expected, Action action, string scenario)
    {
        try { action(); }
        catch (IOException ex) when (expected(ex)) { Console.WriteLine("Passed " + scenario); return; }
        throw new Exception("Allowed " + scenario);
    }

    internal static async Task Refused(Func<IOException, bool> expected, Func<Task> action, string scenario)
    {
        try { await action(); }
        catch (IOException ex) when (expected(ex)) { Console.WriteLine("Passed " + scenario); return; }
        throw new Exception("Allowed " + scenario);
    }
}
