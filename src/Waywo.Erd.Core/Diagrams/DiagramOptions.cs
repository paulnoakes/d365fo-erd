namespace Waywo.Erd.Diagrams
{
    public enum FieldMode
    {
        /// <summary>Only keys and fields used by relations in the diagram.</summary>
        Keys,
        /// <summary>Keys plus all standard (non-extension) fields.</summary>
        Standard,
        /// <summary>Every field, extension fields included.</summary>
        All
    }

    public class DiagramOptions
    {
        public FieldMode FieldMode { get; set; } = FieldMode.Keys;

        /// <summary>Show base types (String, Long, Enum...) instead of EDT and enum names.</summary>
        public bool SimplifyTypes { get; set; }

        /// <summary>Leave out staging tables and non-regular tables (TempDB, InMemory).</summary>
        public bool IgnoreStaging { get; set; } = true;

        public bool IgnoreSelfReferences { get; set; }

        /// <summary>Sort mandatory fields first and mark them as not null.</summary>
        public bool MarkMandatory { get; set; }

        public bool IncludeStandardFields => FieldMode != FieldMode.Keys;
        public bool IncludeExtensionFields => FieldMode == FieldMode.All;

        public DiagramOptions Clone() => (DiagramOptions)MemberwiseClone();
    }
}
