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

    private void MapListBox_Reordered(object sender, ListReorderEventArgs e) => MoveMap(e.OldIndex, e.NewIndex);

    /// <summary>
    /// Alt+Up and Alt+Down move the selected map, so the compile order can be changed without a mouse, and
    /// Delete takes the selected map out of the queue.
    /// </summary>
    private void MapListBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Delete && e.OriginalSource is not System.Windows.Controls.Primitives.TextBoxBase)
        {
            e.Handled = true;
            RemoveMapButton_Click(sender, e);
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Alt)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is not (Key.Up or Key.Down))
            return;

        e.Handled = true;
        MoveMap(MapListBox.SelectedIndex, MapListBox.SelectedIndex + (key == Key.Up ? -1 : 1));
    }

    private void MoveMap(int from, int to)
    {
        var maps = CompilingManager.MapFiles;
        if (IsCompiling || from < 0 || from >= maps.Count || to < 0 || to >= maps.Count || from == to)
            return;

        Map map = maps[from];
        maps.Move(from, to);
        MapListBox.SelectedItem = map;
        SelectedMapIndex = MapListBox.SelectedIndex;
        MapListBox.ScrollIntoView(map);
    }

    /// <summary>
    /// Says what dropping on an option that takes a path does, and refuses the drop on the one option the
    /// program fills in by itself.
    /// </summary>
    private void OptionRow_DropQuery(object sender, FileDropEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not StageOption option)
            return;

        string kind = option.Input.ValueIsFolder ? "folder" : "file";
        if (!option.CanToggle)
        {
            e.Accepted = false;
            e.Message = "CompilePal++ fills in this option by itself";
        }
        else
        {
            e.Message = e.Accepted ? $"Drop to use this {kind} for {option.Name}" : $"{option.Name} takes a {kind}";
        }
    }

    /// <summary>
    /// A file or folder dropped on an option that takes a path switches the option on and fills in the path.
    /// </summary>
    private void OptionRow_Dropped(object sender, FileDropEventArgs e)
    {
        e.Handled = true;
        if (IsCompiling || (sender as FrameworkElement)?.DataContext is not StageOption option || !option.CanToggle)
            return;

        option.Enabled = true;
        option.Value = e.Paths[0];
    }

    /// <summary>Each file dropped on the custom program list becomes a new program to run.</summary>
    private void ProgramGrid_Dropped(object sender, FileDropEventArgs e)
    {
        e.Handled = true;
        if (IsCompiling || !processModeEnabled || selectedProcess == null || ConfigurationManager.CurrentPreset == null ||
            !selectedProcess.PresetDictionary.TryGetValue(ConfigurationManager.CurrentPreset, out var programs) ||
            selectedProcess.ParameterList.Count == 0)
            return;

        foreach (string path in e.Paths.Where(System.IO.File.Exists))
        {
            var program = (ConfigItem)selectedProcess.ParameterList[0].Clone();
            program.Value = path;
            programs.Add(program);
        }

        AnalyticsManager.ModifyPreset();
        UpdateParameterTextBox();
        OrderManager.UpdateOrder();
    }
}
