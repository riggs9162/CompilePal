using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MahApps.Metro.Controls.Dialogs;

namespace CompilePalX;

/// <summary>Lets a game's bin folder, or the game configuration file in it, be dropped on the game selector to add its games.</summary>
public partial class LaunchWindow
{
    /// <summary>
    /// Works out which bin folder a dropped path stands for. A folder counts when it holds GameConfig.txt or
    /// hammerplusplus/hammerplusplus_gameconfig.txt. A GameConfig.txt file stands for the folder it sits in, and a
    /// hammerplusplus_gameconfig.txt file stands for the folder above the hammerplusplus folder it sits in.
    /// </summary>
    /// <returns>The bin folder, or null when the path does not lead to one or the disk cannot be read.</returns>
    private static string? FindBinFolder(string path)
    {
        try
        {
            if (Directory.Exists(path))
                return IsBinFolder(path) ? path : null;

            if (!File.Exists(path))
                return null;

            string? folder = Path.GetDirectoryName(path);
            string fileName = Path.GetFileName(path);
            string? binFolder = null;
            if (string.Equals(fileName, "GameConfig.txt", StringComparison.OrdinalIgnoreCase))
                binFolder = folder;
            else if (string.Equals(fileName, "hammerplusplus_gameconfig.txt", StringComparison.OrdinalIgnoreCase))
                binFolder = Path.GetDirectoryName(folder);

            return binFolder != null && IsBinFolder(binFolder) ? binFolder : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Whether a folder holds the game configuration file Hammer reads, or the Hammer++ copy of it.</summary>
    private static bool IsBinFolder(string folder) =>
        File.Exists(Path.Combine(folder, "GameConfig.txt")) ||
        File.Exists(Path.Combine(folder, "hammerplusplus", "hammerplusplus_gameconfig.txt"));

    /// <summary>Two configurations are the same game when their names and game folders match, ignoring case.</summary>
    private static bool IsSameGame(GameConfiguration first, GameConfiguration second) =>
        string.Equals(first.Name ?? "", second.Name ?? "", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(first.GameFolder ?? "", second.GameFolder ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>Accepts a drag when the first dropped path is a bin folder or a game configuration file, and says what dropping it does.</summary>
    private void GameConfig_DropQuery(object sender, FileDropEventArgs e)
    {
        e.Accepted = e.Paths.Count > 0 && FindBinFolder(e.Paths[0]) != null;
        e.Message = e.Accepted
            ? "Drop to add the games set up in this folder"
            : "Drop a game's bin folder, the one that holds GameConfig.txt";
    }

    /// <summary>
    /// Reads the games set up in a dropped bin folder and lists the ones that are not in the game selector yet.
    /// Nothing is launched by a drop.
    /// </summary>
    private void GameConfig_Dropped(object sender, FileDropEventArgs e)
    {
        e.Handled = true;

        string? binFolder = e.Paths.Count > 0 ? FindBinFolder(e.Paths[0]) : null;
        if (binFolder == null)
            return;

        List<GameConfiguration> parsed;
        try
        {
            parsed = GameConfigurationParser.Parse(binFolder);
        }
        catch (Exception exception)
        {
            ExceptionHandler.LogException(exception, false);
            this.ShowMessageAsync("Could not read the game configuration", "The game configuration in that folder could not be read. Launch Hammer for the game once so it writes a fresh one, then try again.");
            return;
        }

        List<GameConfiguration> configurations = GameConfigurationManager.GameConfigurations;
        int added = 0;
        foreach (GameConfiguration configuration in parsed)
        {
            if (configurations.Any(existing => IsSameGame(existing, configuration)))
                continue;

            configurations.Add(configuration);
            added++;
        }

        if (added > 0)
            GameConfigurationManager.SaveGameConfigurations();
        else
            this.ShowMessageAsync("Nothing to add", "Every game set up in that folder is already in the list.");

        GameGrid.ItemsSource = null;
        GameGrid.ItemsSource = GameConfigurationManager.GameConfigurations;
        RefreshGameConfigurationList();
    }
}
