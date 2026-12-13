# D365FO ER Diagram

Entity relationship diagrams of Dynamics 365 Finance and Operations (D365FO) tables, in a window inside Visual Studio.

> "ER" here means *entity relationship*. It is not related to Electronic Reporting.

![The diagram window in Visual Studio](images/viewer.png)

## What it does
- Reads tables, fields, keys and relations from the D365FO metadata that Visual Studio uses, including table extensions.
- Adds one table, the tables it points at (outward), the tables that point at it (inward), or all tables in a model.
- Draws each relation from field to field, with a crow's foot on the "many" side.
- Makes the layout automatically. You can drag tables, and the diagram keeps their positions.
- Shows keys only, standard fields or all fields.
- Saves diagrams as `*.erd.json` files that you can keep in source control.
- Exports to SVG, PNG, DBML (for dbdiagram.io) and Azure DevOps wiki markdown.
- Opens a table in the D365FO table designer from the diagram.
- Follows the light or dark Visual Studio theme.

## Requirements
- Visual Studio 2022 (17.x) or 2026 (18.x), 64-bit.
- The Dynamics 365 Finance and Operations development tools for Visual Studio.

## Use
Go to **Extensions > D365FO ER Diagram > New ER Diagram** (`Ctrl+Shift+Alt+E`), type a table name in the side panel, and select **Add table**. Right-click a table to add its inward or outward tables.

The first time you add inward tables, the extension reads the relations of all tables. This takes about 3 minutes in the background. Later sessions load the result in about 2 seconds.

## Licence
[Functional Source License 1.1, MIT Future License](https://github.com/paulnoakes/d365fo-erd/blob/main/LICENSE.md). You can use the extension for your own work, your company's work and client work. You cannot use the code in a competing commercial product.
