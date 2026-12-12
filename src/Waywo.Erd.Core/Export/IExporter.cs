using Waywo.Erd.Diagrams;
using Waywo.Erd.Model;

namespace Waywo.Erd.Export
{
    public interface IExporter
    {
        /// <summary>Short id, for example "dbml".</summary>
        string Format { get; }

        /// <summary>File extension including the dot, for example ".dbml".</summary>
        string FileExtension { get; }

        string Export(Diagram diagram, DataModel model);
    }
}
