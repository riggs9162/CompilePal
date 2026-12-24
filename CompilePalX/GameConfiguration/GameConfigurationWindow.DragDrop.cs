using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CompilePalX;

/// <summary>Drag and drop for the Game and tools window: a dropped Tools++ folder fills in the suite of compilers.</summary>
public partial class GameConfigurationWindow
{
    /// <summary>
    /// Accepts a folder dropped on the window outside the path fields when it holds the Tools++ compilers,
    /// and says so while it hovers.
    /// </summary>
    private void ToolsFolder_DropQuery(object sender, FileDropEventArgs e)
    {
        if (e.Paths.Count == 0 || !ToolsPlusPlusPaths.TrySelectSuite(e.Paths[0], out _, out _))
        {
            e.Accepted = false;
            e.Message = "This folder does not hold the Tools++ compilers";
            return;
        }

        e.Accepted = true;
        e.Message = FileDrop.GetCaption((DependencyObject)sender);
    }

    /// <summary>Uses a dropped Tools++ folder the same way the Select Tools++ folder button does.</summary>
    private void ToolsFolder_Dropped(object sender, FileDropEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not GameConfiguration config || e.Paths.Count == 0 ||
            !ToolsPlusPlusPaths.TrySelectSuite(e.Paths[0], out var paths, out _))
            return;

        CommitFieldBeingEdited();
        ApplyToolsPlusPlus(config, paths);
    }

    /// <summary>
    /// Saves what is typed in the field that has the keyboard. A field normally saves when the keyboard
    /// leaves it, which a drop never causes, and applying the Tools++ folder reloads every field.
    /// </summary>
    private static void CommitFieldBeingEdited()
    {
        if (Keyboard.FocusedElement is not TextBox field)
            return;

        field.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        (field.TemplatedParent as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
