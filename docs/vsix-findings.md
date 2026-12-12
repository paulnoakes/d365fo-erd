# VSIX spike findings (2026-12-12)

Checked in the VS 2022 (17.14) experimental instance, D365FO tools 7.0.8199.32.

| Question | Result |
|---|---|
| Does the package load and register its commands? | Yes. The commands are under Extensions > D365FO ER Diagram. Their names are `D365FOERDiagram.New`, `.ForActiveTable`, `.Open` and `.Diagnostics`. |
| Do the D365 assemblies resolve from our VSIX folder? | Yes. The `AssemblyResolve` handler returns the loaded D365 assemblies. The VSIX does not include any D365 DLLs. |
| Can a standard package reach the metadata service? | Yes, after `IVsShell.LoadPackage` for the D365 configuration package. `CurrentMetadataProvider` took 4.0 s on first use and read 19,228 table names. |
| WebView2 | Uses VS's own `Microsoft.Web.WebView2.Core` 1.0.2903.40 and runtime 158. The virtual host `erd.viewer.local` serves the viewer from the extension folder. |
| Bridge, both ways | Messages pass both ways (ready, theme, status, catalog, load, addOutward, addInward). The catalog is 595 KB (19,228 tables, 185 models) and arrives in under 50 ms. |
| Outward from CustTable | Gives 71 tables and 198 relations in 4 s. |
| Inward on CustGroup, first time | The relation index builds in the background in 3 min 10 s, with progress in the status bar. VS stays responsive. The result has 121 tables and 560 relations. |

## Notes
- A command takes arguments only with `<CommandFlag>AllowParams</CommandFlag>`. Without it, DTE gives "does not accept arguments".
- A button that is placed in a second menu gets that menu's prefix (`View.D365FOERDiagram.New`). So each command is placed only under our submenu, and the submenu has the canonical name `D365FOERDiagram`.
- `ReferencePackagesPaths` can repeat `ModelStoreFolder`, so the metadata roots are de-duplicated.
- `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` is not passed to VS's WebView2. For automated tests, put a port number in `%LOCALAPPDATA%\Waywo\Erd\webview-debug-port.txt`. This opens the DevTools protocol on 127.0.0.1. Without the file nothing changes.
- The D365 tools add-in hooks (`IDesignerMenu`, `IMainMenu`) are not used. This is a standard VS extension. "ER Diagram for Active Table" reads the table name from Solution Explorer, the active document path, or the window caption.

## How to test without the UI
- `scratchpad/start-exp.ps1` starts `devenv /rootsuffix Exp` with a file open, which skips the start window.
- DTE from the Running Object Table: `ExecuteCommand("D365FOERDiagram.New", "CustTable")` and `ExecuteCommand("D365FOERDiagram.Diagnostics", "<report file>")`.
- `%LOCALAPPDATA%\Waywo\Erd\erd.log` logs every bridge message.
- The DevTools protocol (`/json/list`, then `Runtime.evaluate`) can click buttons in the viewer.

## End-to-end check with the real viewer
- VS's dark theme reaches the viewer and is used in exported images.
- Outward from CustTable, then Inward on CustGroup: 121 tables and 560 relations, with no overlapping tables. The relation index loads from the cache in 1.4 s.
- PNG export: 16,000 x 11,807 px (it is capped at 16,000 px on the long side). SVG export works.
- Save as `.erd.json`, then `D365FOERDiagram.Open <file>`: the positions are the same as before and no re-layout happens.
- "Open in designer" opens `CustGroup.xml` in the D365 element designer (editor `{7dcb09ff-...}` from the D365 tools' `DevToolsCustom.pkgdef`). It does not open in the XML editor.
- "ER Diagram for Active Table" with the CustGroup designer active opens a CustGroup diagram.
- "Add all tables in model" (AccountsPayableMobile) takes 1 s.
- In test mode (the debug port file exists), save and image export messages can name a file, so tests need no dialog. The viewer has `window.erd` (`state`, `exportSvg`, `exportPng`, `save`, `send`) for tests that use the DevTools protocol.
