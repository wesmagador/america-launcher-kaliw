// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

using static StorageFixture;

internal static partial class StorageChecks
{
    internal static async Task ExecutablePlanChanges()
    {
        using var f = new StorageFixture();
        var source = f.Config.DarnerFolder = f.Config.GameFolder;
        var exe = f.Config.LauncherInstalledDarnerExe = f.Put(f.At("game", "darner.exe"));
        var target = Directory.CreateDirectory(f.At("picked")).FullName;
        var to = Path.Combine(target, "darner.exe");
        var plan = f.Storage.PlanMove(RunnerIds.Darner, source, target);
        Check(plan.Source.Path == source && plan.Destination == target && plan.DestinationExe == to
            && File.Exists(exe) && !File.Exists(to) && f.Config.DarnerFolder == source, "EXE planning has no side effects");

        var same = f.Storage.PlanMove(RunnerIds.Darner, source, source);
        await f.Storage.MoveAsync(same, persistLocation: _ => throw new Exception("Unexpected save"));
        Check(same.IsNoOp && File.Exists(exe) && f.Config.LauncherInstalledDarnerExe == exe, "same EXE location does not publish");

        f.Config.DarnerFolder = target;
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(plan), "active folder changed after planning");
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(same), "stale no-op is revalidated");
        f.Config.DarnerFolder = source;
        f.Config.LauncherInstalledDarnerExe = "";
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(plan), "recorded EXE ownership changed");
        f.Config.LauncherInstalledDarnerExe = exe;
        f.Config.PlayerRunnerFolders.Add(source);
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(plan), "EXE became player-owned");
        f.Config.PlayerRunnerFolders.Clear();
        File.Delete(exe);
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(plan), "source EXE disappeared");
        var missing = f.Storage.PlanMove(RunnerIds.Darner, source, target);
        f.Put(exe);
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(missing), "source EXE appeared");
        f.Put(to);
        await Refused(MoveBlockReason.DestinationOccupied, () => f.Storage.MoveAsync(plan), "destination EXE appeared");
        Check(File.Exists(exe) && File.Exists(to) && f.Config.DarnerFolder == source
            && f.Config.LauncherInstalledDarnerExe == exe, "rejected plans preserve both files and ownership");
    }

    internal static async Task FolderPlanChanges()
    {
        using var f = new StorageFixture();
        var parent = Directory.CreateDirectory(f.At("picked")).FullName;
        var source = f.Config.CnfCommunityFolder = f.At("renamed");
        var file = f.Put(Path.Combine(source, "bin", "larp.exe"));
        var plan = f.Storage.PlanMove(RunnerIds.CnfCommunity, source, parent);
        var target = Path.Combine(parent, "CNF-Larp-Community");
        Check(plan.Destination == target && !Directory.Exists(target) && File.Exists(file)
            && f.Config.CnfCommunityFolder == source, "CNF planning derives the default name without changing the installation");
        var conflict = f.Put(Path.Combine(target, "bin", "larp.exe"), "other installation");
        await Refused(MoveBlockReason.DestinationOccupied, () => f.Storage.MoveAsync(plan),
            "CNF destination became occupied");
        Check(File.ReadAllText(file) == "fixture" && File.ReadAllText(conflict) == "other installation"
            && f.Config.CnfCommunityFolder == source, "CNF collision preserves both installations and the active folder");

        var mini = f.Storage.PlanMove(RunnerIds.MiniXs, f.MiniFolder, parent);
        Check(mini.Destination == Path.Combine(parent, "minixs"), "MiniXS plan adds its child folder");
        f.Put(Path.Combine(f.MiniFolder, "MiniXS.exe"));
        await Refused(MoveBlockReason.Changed, () => f.Storage.MoveAsync(mini), "MiniXS appeared after planning");

        var fox = f.Put(Path.Combine(f.FoxFolder, "Foxhound.exe"));
        var other = f.Put(Path.Combine(f.FoxFolder, "another.dll"));
        var contents = f.Storage.PlanMove(RunnerIds.FoxHound, f.FoxFolder, parent);
        f.Put(Path.Combine(parent, Path.GetFileName(fox)));
        await Refused(MoveBlockReason.DestinationOccupied, () => f.Storage.MoveAsync(contents),
            "FoxHound collision after planning");
        Check(File.Exists(fox) && File.Exists(other) && !File.Exists(Path.Combine(parent, "another.dll"))
            && f.Config.FoxHoundFolder == "", "late collision preserves the FoxHound installation");
    }

    internal static async Task MovePublicationFailure()
    {
        using var f = new StorageFixture();
        var root = f.At("vodka");
        var file = f.Put(Path.Combine(root, "vodka.exe"));
        var target = Directory.CreateDirectory(f.At("picked")).FullName;
        var plan = f.Storage.PlanMove(RunnerIds.Vodka, root, target);
        var journal = f.Put(target + ".install.json");
        await Refused(MoveBlockReason.PendingUpdate, () => f.Storage.MoveAsync(plan),
            "release swap began after planning");
        File.Delete(journal);
        var saveFailure = new IOException("Save failed");
        await Refused(ex => ReferenceEquals(ex, saveFailure), () => f.Storage.MoveAsync(plan, persistLocation: _ => throw saveFailure),
            "publication failure is reported");
        Check(!File.Exists(file) && File.Exists(Path.Combine(target, "vodka.exe"))
            && RunnerService.VodkaReleaseDir == target && f.Config.VodkaInstallDir == target,
            "publication failure does not roll back a completed transfer");
        using var lease = f.Shared.Lock();
    }
}
