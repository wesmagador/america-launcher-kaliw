// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>Manage > Move Runner folder for Vodka Continued: its build, data, cache, mods and runtime files move together.</summary>
public partial class MainWindow
{
    private async void MoveVodkaContinuedFolder()
    {
        if (!CanChangeVodkaFolder() || _launchCts != null) return;
        const string title = "Vodka Continued";
        var source = RunnerService.VodkaContinuedRoot;
        if (!Directory.Exists(source))
        {
            LocBox.Show("Vodka Continued is not installed in " + source + ".", title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var picked = PickFolder("Choose the new location for the Vodka Continued folder", Path.GetDirectoryName(source) ?? source);
        if (picked == null || !CanChangeVodkaFolder()) return;
        picked = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picked));
        // The runner always gets a folder of its own: uninstalling deletes it, so it must not hold other files.
        var target = Path.GetFileName(picked).Equals("vodka-continued", StringComparison.OrdinalIgnoreCase)
            ? picked : Path.Combine(picked, "vodka-continued");
        if (target.Equals(source, StringComparison.OrdinalIgnoreCase)) return;

        var (win, progress) = CreateMoveProgressDialog("Move Vodka Continued folder", "Moving Vodka Continued: {0}% ({1} of {2})");
        _vodkaMoving = true;
        var finished = false;
        win.Closing += (_, e) => { if (!finished) e.Cancel = true; };
        string? leftover = null;
        async Task MoveAsync()
        {
            await Task.Yield();
            try
            {
                await Task.Run(() => FolderTransfer.Move(source, target, progress, FolderTransfer.Measure(source), allowEmpty: true));
            }
            catch (FolderTransfer.LeftoverException ex) { leftover = ex.Message; }   // the new folder is complete
            finally
            {
                finished = true;
                win.Close();
            }
        }

        try
        {
            using var lease = _sharedSaves.BeginPrivateMutation();
            var work = MoveAsync();
            win.ShowDialog();
            await work;
            UseVodkaContinuedFolder(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or AggregateException)
        {
            LocBox.Show("Could not move the Vodka Continued folder: " + ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally
        {
            _vodkaMoving = false;
            RefreshVodkaFolders();
        }

        LocBox.Show("The Vodka Continued folder was moved to: " + target + (leftover == null ? "" : "\n\n" + leftover),
            title, MessageBoxButton.OK, leftover == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // The data, cache and mods variables follow the folder by themselves. Paths the player typed are rewritten.
    private void UseVodkaContinuedFolder(string source, string target)
    {
        var standard = target.Equals(RunnerService.DefaultVodkaContinuedRoot, StringComparison.OrdinalIgnoreCase);
        _config.VodkaContinuedDir = RunnerService.VodkaContinuedDir = standard ? "" : target;

        if (_launchStore.Get(RunnerIds.VodkaContinued) is { } options)
        {
            string Moved(string value) => FolderRelocation.Rewrite(
                FolderRelocation.Rewrite(value, source, target), @"%LOCALAPPDATA%\vodka-continued", target);
            _launchStore.Set(RunnerIds.VodkaContinued, new RunnerLaunchOptions
            {
                Env = options.Env.ToDictionary(pair => pair.Key, pair => Moved(pair.Value), StringComparer.OrdinalIgnoreCase),
                ExtraArgs = Moved(options.ExtraArgs)
            });
            if (_launchStore.Save() is { } problem) _runnerLogs.Get(RunnerIds.VodkaContinued).Write("[!!] " + problem);
            LoadLaunchOptionsEditor();
        }
        _configService.SaveOrThrow(_config);
    }
}
