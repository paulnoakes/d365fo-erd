using Waywo.Erd.Diagrams;

namespace Waywo.Erd.Services
{
    /// <summary>Where diagrams are kept. Files now; a shared repository can implement this later.</summary>
    public interface IDiagramStore
    {
        Diagram Load(string location);
        void Save(string location, Diagram diagram);
    }
}
