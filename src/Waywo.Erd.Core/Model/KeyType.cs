namespace Waywo.Erd.Model
{
    /// <summary>Key role of a field. The order is the sort order used by the exporters.</summary>
    public enum KeyType
    {
        Surrogate,
        Primary,
        Foreign,
        None
    }
}
