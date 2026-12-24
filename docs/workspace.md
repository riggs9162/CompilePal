# Compile workspace

CompilePal++ 029.4 replaces the separate configuration and output tabs with a persistent map queue, preset list, compile stages, option inspector, and output panel. Drag the dividers to change panel sizes. Existing preset files keep their format; opening the option catalog does not add arguments to a preset.

## Drag and drop

Files and folders dragged from Explorer can be dropped in several places.

- Drop map files (.vmf, .vmm, .vmx, or .bsp) on the window to add them to the queue. Several files at once work. Options and path boxes that take a path, and the CUSTOM program list, keep what is dropped on them for themselves, so aim beside them.
- Drop a folder to queue the map sources directly inside it. If the folder holds no sources, its compiled .bsp maps are queued instead. Subfolders are not searched.
- A map that is already queued is not added twice. If every dropped map is already queued, the first one is selected instead.
- While you drag, the queue is highlighted. It says how many new maps will be added, or why the drop is not possible. Maps cannot be added while a compile is running.
- Drag a map up or down in the queue to change the compile order. With a map selected in the queue, **Alt+Up** and **Alt+Down** move it the same way and **Delete** removes it.
- Drop a file on an option that takes a file, or a folder on an option that takes a folder, to switch that option on and fill in its path. Path boxes take drops directly too. The option says what it takes while you hover.
- In the CUSTOM stage, drop programs on the program list to add them.
- In Game & tools, drop a folder on a folder field (Game Folder, Bin Folder, Map Folder, SDK Map Folder) or an .exe on a program field. Drop the Tools++ folder on any other part of that window to set VBSP, VVIS, VRAD and BSPZip together.
- In the game selector, drop a game's bin folder (the one that holds Hammer's GameConfig.txt) to add its game profiles.
- Dropping a map on CompilePal++ itself, or opening a map with it, starts the program with that map queued.

Windows does not allow drops from a normal Explorer window into a program that runs as administrator. If drops are refused everywhere, run CompilePal++ normally.

## Configure stages without writing commands

Select a stage to see its available options. Check an option to enable it, then enter its value if needed. File and folder options include a browse button. Unchecking an option removes it from the selected preset. The argument preview updates as you edit. The map and game placeholders are expanded when compilation starts.

Search matches option names, command flags, descriptions, and warnings. Use **Ctrl+K** to focus the search. Enabled options appear first when selecting a stage. Repeatable options have **Add another value**. **Custom argument** remains available for advanced flags, plugins, and future compiler versions.

The bundled catalog covers the 93 VBSP++, 14 VVIS++, and 101 VRAD++ options printed by the September 15, 2026 Tools++ binaries, combined with CompilePal's existing definitions. Duplicate flags retain their original preset names for compatibility. REPACK exposes the relevant BSPZIP++ thread and verbosity controls; its compression operation and map operand remain managed by the stage. PACK and other built-in stages expose their own CompilePal options, not arbitrary BSPZIP operations.

Tools++-only additions appear when the corresponding executable is named `vbsp++.exe`, `vvis++.exe`, `vrad++.exe`, or `bspzip++.exe`. Already-enabled options remain visible when switching tools so they cannot disappear silently from a preset. The `-game` option is displayed as managed by the app. The catalog is a versioned reference, not live introspection or a guarantee that every flag is supported by every game or later binary. Existing game compatibility warnings are retained.

## Settings

Open the **cogwheel** to choose:

- **System**, **Dark**, or **Light** appearance. System follows Windows' app theme and listens for preference changes while open. It does not change Windows settings.
- Compact option spacing.
- Remembered window and panel sizes.
- Log text size from 10 to 20.
- Automatic scrolling when already at the end of the output.
- The existing compile completion sound and advanced error-cache settings.

Appearance and layout preferences are per Windows user, stored in `%LocalAppData%/CompilePal++/workspace.json`. General compiler settings keep the existing `Settings.json` location. Cancel closes Settings without applying the edited controls.

## Compile feedback

**Check tools** inspects included maps, their presets, relevant executable paths, empty option values, PACK and cubemap stage ordering relative to REPACK, and presets that run both cubemap stages. The same checks appear before starting a compile if they find issues. They are advisory: custom workflows can choose **Compile anyway**. They do not launch tools, validate compiler versions, inspect all content dependencies, or parse custom-program command lines.

Stages report running, finished duration, stopped, or failed status. The footer reports overall completion or an incomplete compile. Output remains visible while configuring stages. **Ctrl+F** focuses output search. The warnings/errors view includes detected diagnostic messages and text containing warning, error, or failed. Filtering leaves the original log and clickable diagnostic links intact; return to the unfiltered view to use those links. **Copy log** copies the complete log.

## Validation and limits

The workspace regression project loads the production WPF controls in an isolated fixture. It covers argument editing, repeated values, all captured compiler flags, stock-tool filtering, preset save/reload, log filtering, theme resources, bounded preferences, and custom-program controls. Content renderings were inspected at 1240 by 820 and 1000 by 680. These are WPF layout renderings, not a full desktop interaction test.

Native folder dialogs, live Windows theme-change notifications, every monitor/DPI combination, and a complete graphical Publish run remain manual checks. The [Tools++ runtime limitations](toolsplusplus-validation.md) still apply, including the unverified real in-game CUBEMAPS step and external VBSPInfo/VPK dependencies.

## Build checks

```powershell
dotnet run --project Workspace.Tests/Workspace.Tests.csproj -c Release -r win-x64 -- CompilePalX artifacts/ui-checks
```

The tests use temporary synthetic profiles and presets. They do not load the user's installation or run map compilers.
