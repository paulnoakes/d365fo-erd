# d365fo-erd: entity relationship diagrams for D365FO in Visual Studio

**D365FO ER Diagram** is a Visual Studio extension. It draws entity relationship diagrams of Dynamics 365 Finance and Operations (D365FO) tables in a window inside Visual Studio.

![The diagram window in Visual Studio](docs/images/viewer.png)

## What it does
- Reads tables, fields, keys and relations from the D365FO metadata that Visual Studio uses. Table extensions and their fields are included.
- Adds tables one at a time, or:
  - the tables that a table points at (outward relations),
  - the tables that point at a table (inward relations),
  - the tables that relate to two or more tables in the diagram,
  - all tables in a model. The model list shows display names, for example "Application Suite (Foundation)".
- Shows keys only, standard fields, or all fields. Extension fields are in italics.
- Draws each relation from field to field, with a crow's foot on the "many" side.
- Makes the layout automatically. You can drag tables, and the diagram keeps their positions.
- Ignores staging and temporary tables and self references, if you want.
- Saves diagrams as `*.erd.json` files. You can keep these files in source control.
- Exports to SVG, PNG, [DBML](https://dbml.dbdiagram.io/home/) (for [dbdiagram.io](https://dbdiagram.io/d)) and Azure DevOps wiki markdown.
- Opens a table in the D365FO table designer from the diagram.
- Uses the light or dark colours of the Visual Studio theme.

## Requirements
- Visual Studio 2022 (17.x) or Visual Studio 2026 (18.x), 64-bit.
- The Dynamics 365 Finance and Operations development tools for Visual Studio.
- The WebView2 runtime. Windows and Visual Studio usually install it.

## Install
From the [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=waywo.D365FOERDiagram):
1. In Visual Studio, select **Extensions > Manage Extensions**.
2. Search for "D365FO ER Diagram" and select **Install**.
3. Close Visual Studio to finish the installation.

Visual Studio updates the extension when a new version is on the Marketplace.

Or install the file:
1. Download `Waywo.Erd.Vsix.vsix` from the [releases page](https://github.com/paulnoakes/d365fo-erd/releases).
2. Close Visual Studio.
3. Double-click the `.vsix` file and follow the installer.

To remove the extension, use **Extensions > Manage Extensions** in Visual Studio.

## Use
The commands are on **Extensions > D365FO ER Diagram**:

| Command | What it does |
|---|---|
| New ER Diagram (`Ctrl+Shift+Alt+E`) | Opens an empty diagram window. |
| ER Diagram for Active Table | Opens a diagram for the table in the active designer, or the table you selected in Solution Explorer. |
| Open ER Diagram... | Opens a saved `*.erd.json` file. |
| Diagnostics | Shows the metadata, WebView2 and relation index status. Use it when something does not work. |

In the diagram window:
- Type a table name in the side panel and select **Add table**.
- Right-click a table to add its inward or outward tables, remove it, or open it in the designer.
- Drag the background to pan. Use the mouse wheel to zoom. **F** fits the diagram to the window.
- Select tables with Shift or Ctrl and press **Delete** to remove them.
- **Ctrl+S** saves the diagram.

The commands also accept arguments in the Command Window, for example `D365FOERDiagram.New CustTable` or `D365FOERDiagram.Open C:\Diagrams\Customers.erd.json`.

### Inward relations and the relation index
To find the tables that point at a table, the extension must read the relations of all tables one time. On a standard environment this takes about 3 minutes. It runs in the background, and the status bar shows the progress. The result is kept in `%LOCALAPPDATA%\Waywo\Erd`. In later sessions it loads in about 2 seconds, and only the changed tables are read again.

## Build
You need Visual Studio 2022 or 2026 with the "Visual Studio extension development" workload, the D365FO development tools, and Node.js 20 or later.

```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe" d365fo-erd.sln -restore -p:Configuration=Release
```

- The build finds the D365FO tools assemblies in the Visual Studio extensions folder. To use a different folder, set `-p:D365ToolsPath=<folder>`.
- The VSIX build also builds the viewer (`npm ci` and `npm run build` in `viewer/`).
- Press F5 on `Waywo.Erd.Vsix` to start the Visual Studio experimental instance with the extension.

### Projects
| Folder | Contents |
|---|---|
| `src/Waywo.Erd.Core` | The model, the diagram rules, the exporters and the `.erd.json` format. It has no D365FO or Visual Studio references. |
| `src/Waywo.Erd.D365` | Reads tables and relations from the D365FO metadata provider, and keeps the relation index. |
| `src/Waywo.Erd.Vsix` | The Visual Studio package, the commands and the WebView2 tool window. |
| `viewer` | The diagram viewer: TypeScript, SVG and [ELK](https://eclipse.dev/elk/) for the layout. |
| `tests` | NUnit tests. `Waywo.Erd.D365.Tests` needs a D365FO environment. |

### Work on the viewer in a browser
```powershell
cd viewer
npm ci
npm run build
python -m http.server 5317 --directory dist
```
Then open `http://localhost:5317`. Outside Visual Studio, the viewer shows `viewer/sample/sample-diagram.json`. To make the sample again from your environment, run the `WriteSample` test in `Waywo.Erd.D365.Tests`.

## Publish to the Visual Studio Marketplace
The files for the Marketplace listing are in `marketplace/`:
- `publishManifest.json`: the publisher ID, the internal name, the categories and the overview page.
- `overview.md`: the text of the Marketplace page. The script makes it from this README each time it runs: the introduction and the sections "What it does", "Requirements", "Use" and "Licence". Edit this README, not `overview.md`. To make only the overview, run `.\marketplace\Publish-Marketplace.ps1 -OverviewOnly`.
- `Publish-Marketplace.ps1`: builds the Release VSIX, checks the manifests and publishes.

Before the first publish:
1. Create a publisher at https://marketplace.visualstudio.com/manage. Put its ID in `publishManifest.json` (`"publisher"`). Its display name must be the same as `Publisher="..."` in `source.extension.vsixmanifest`.
2. Create an Azure DevOps personal access token with "All accessible organizations" and the scope **Marketplace > Manage**.

Then run:
```powershell
.\marketplace\Publish-Marketplace.ps1 -Check
$env:VSMARKETPLACE_PAT = '<token>'
.\marketplace\Publish-Marketplace.ps1
```
`-Check` builds and checks, but does not publish. Before each new release, increase `Version` in `source.extension.vsixmanifest`.

VsixPublisher 17.14 stops at start with a `System.Memory` load error, because its binding redirects do not match the DLLs it ships. The script runs a copy of it with corrected redirects, in `%LOCALAPPDATA%\Waywo\Erd\VsixPublisher`.

## History
Version 1 was a D365FO add-in DLL. It made DBML or wiki text from a dialog, and you pasted the DBML into dbdiagram.io to see the diagram. Version 2 is a standard Visual Studio extension with its own diagram window. It keeps the same rules for which tables and relations to add.

## Licence
d365fo-erd uses the [Functional Source License, version 1.1, MIT Future License](LICENSE.md) (FSL-1.1-MIT). This is a "Fair Source" licence:
- You can use, change and share the code, for your own work, for your company's internal work, and for professional services to clients.
- You cannot use the code to offer a commercial product or service that competes with d365fo-erd.
- Two years after each version is released, that version is also available under the MIT licence.

The viewer includes [elkjs](https://github.com/kieler/elkjs) without changes, under the Eclipse Public License 2.0. Its licence is in the viewer folder of the extension.
