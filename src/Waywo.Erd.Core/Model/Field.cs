namespace Waywo.Erd.Model
{
    public class Field
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public KeyType KeyType { get; set; } = KeyType.None;
        public bool IsMandatory { get; set; }
        public bool IsClustered { get; set; }

        /// <summary>True when the field comes from a table extension.</summary>
        public bool IsExtension { get; set; }

        public bool IsKey => KeyType == KeyType.Primary || KeyType == KeyType.Surrogate;
    }
}
