using System.Collections.Generic;

namespace Waywo.Erd.Viewer
{
    // Mirrors viewer/src/contract.ts. Keep the two in step.

    public class ViewerDiagram
    {
        public int Version { get; set; } = 1;
        public string Name { get; set; }
        public ViewerOptions Options { get; set; } = new ViewerOptions();
        public List<ViewerTable> Tables { get; set; } = new List<ViewerTable>();
        public List<ViewerRelation> Relations { get; set; } = new List<ViewerRelation>();
    }

    public class ViewerOptions
    {
        /// <summary>"keys", "standard" or "all".</summary>
        public string FieldMode { get; set; } = "keys";
        public bool IgnoreStaging { get; set; } = true;
        public bool IgnoreSelfReferences { get; set; }
        public bool SimplifyTypes { get; set; }
        public bool MarkMandatory { get; set; }
    }

    /// <summary>Names for the add-table box and the model picker.</summary>
    public class ViewerCatalog
    {
        public List<string> Tables { get; set; } = new List<string>();
        public List<string> Models { get; set; } = new List<string>();

        /// <summary>Model name -> display name, where they differ.</summary>
        public Dictionary<string, string> ModelLabels { get; set; } = new Dictionary<string, string>();
    }

    public class ViewerTable
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public string Description { get; set; }
        public string Model { get; set; }
        public Dictionary<string, string> Properties { get; set; } = new Dictionary<string, string>();
        public List<ViewerField> Fields { get; set; } = new List<ViewerField>();
        public ViewerPosition Position { get; set; }
    }

    public class ViewerField
    {
        public string Name { get; set; }
        public string Type { get; set; }

        /// <summary>"primary", "surrogate", "foreign" or "none".</summary>
        public string Key { get; set; }
        public bool Mandatory { get; set; }
        public bool Clustered { get; set; }
        public bool Extension { get; set; }
    }

    public class ViewerPosition
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    public class ViewerRelation
    {
        public string Name { get; set; }
        public ViewerEnd From { get; set; }
        public ViewerEnd To { get; set; }
        public bool Many { get; set; }
    }

    public class ViewerEnd
    {
        public string Table { get; set; }
        public string Field { get; set; }
    }

    /// <summary>A message from the viewer to the host. Only the members that fit the type are set.</summary>
    public class ViewerMessage
    {
        public string Type { get; set; }
        public string Table { get; set; }
        public List<string> Tables { get; set; }
        public Dictionary<string, ViewerPosition> Positions { get; set; }
        public string FieldMode { get; set; }
        public string Format { get; set; }
        public string Data { get; set; }

        /// <summary>Test automation only: a file to save or export to without a dialog. The host ignores it unless test mode is on.</summary>
        public string Path { get; set; }
        public string Model { get; set; }
        public ViewerOptions Options { get; set; }
    }

    public static class ViewerMessageTypes
    {
        // viewer -> host
        public const string Ready = "ready";
        public const string AddTable = "addTable";
        public const string AddInward = "addInward";
        public const string AddOutward = "addOutward";
        public const string AddRelated = "addRelated";
        public const string Remove = "remove";
        public const string OpenInDesigner = "openInDesigner";
        public const string PositionsChanged = "positionsChanged";
        public const string FieldModeChanged = "fieldModeChanged";
        public const string Export = "export";
        public const string RequestExport = "requestExport";
        public const string AddModel = "addModel";
        public const string Clear = "clear";
        public const string SetOptions = "setOptions";
        public const string Save = "save";
        public const string SaveAs = "saveAs";
        public const string Refresh = "refresh";
        public const string LogText = "log";         // {data}: a line for the support log

        // host -> viewer
        public const string Load = "load";           // {diagram}
        public const string Theme = "theme";         // {dark, colors}
        public const string Status = "status";       // {text, progress?}  progress 0..100, absent = no bar; text "" clears
        public const string Catalog = "catalog";     // {catalog}
        public const string Error = "error";         // {text}
    }
}
