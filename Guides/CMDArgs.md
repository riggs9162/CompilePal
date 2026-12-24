# Command Line Arguments

The valid command line arguments that can be passed to Compile Pal are:

#### `--game <game configuration name>`

Launches Compile Pal with the game configuration passed in. Game configuration must match the name of the game configuration being selected.

#### `--add <map path>`

Adds a map to the map select box. Filepath must end with vmf, vmm, vmx, or bsp.

#### `<map path>`

Adds a map to the map select box when it is given on its own, without `--add`. Windows passes a map this way when it is dropped on the program or opened with it. The file must exist and end with vmf, vmm, vmx, or bsp.

#### `--wipe`

Clears map select box. Does not effect maps added by command line.
