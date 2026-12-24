using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using CompilePalX.Configuration;

namespace CompilePalX;

/// <summary>Everything the main window does with dragged files and dragged rows.</summary>
public partial class MainWindow
{
    /// <summary>
    /// Decides whether files hovering anywhere over the window can be queued, and says so on the map queue.
    /// </summary>
    private void MapQueue_DropQuery(object sender, FileDropEventArgs e)
    {
        if (IsCompiling)
        {
            e.Accepted = false;
            e.Message = "Maps can be added once the compile has finished";
            return;
        }

        List<string> maps = MapQueue.FindMaps(e.Paths);
        int fresh = maps.Count(map => !MapQueue.IsQueued(map));
        e.Accepted = maps.Count > 0;
        e.Message = fresh switch
        {
            0 when maps.Count == 0 => "No map files here (.vmf, .vmm, .vmx or .bsp)",
            0 => "Already in the queue. Drop to select it",
            1 => "Drop to add this map to the queue",
            _ => $"Drop to add {fresh} maps to the queue",
        };
    }

    private void MapQueue_Dropped(object sender, FileDropEventArgs e)
    {
        e.Handled = true;
        if (!IsCompiling)
            AddMaps(MapQueue.FindMaps(e.Paths));
    }

    /// <summary>Queues map files, selects the newest one and reports the outcome in the status line.</summary>
    private void AddMaps(IReadOnlyList<string> files)
    {
        if (files.Count == 0)
            return;

        MapQueueResult result = MapQueue.Add(files, ConfigurationManager.CurrentPreset);
        if (result.Focus != null)
        {
            MapListBox.SelectedItem = result.Focus;
            MapListBox.ScrollIntoView(result.Focus);
        }
        CompileStatusText.Text = result.Describe();
    }
}
