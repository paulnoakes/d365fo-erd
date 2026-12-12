using System.Threading.Tasks;

namespace Waywo.Erd.Services
{
    /// <summary>Where an export goes: a file or the clipboard now, printing or a repository later.</summary>
    public interface IExportTarget
    {
        Task WriteTextAsync(string suggestedName, string text);
        Task WriteBytesAsync(string suggestedName, byte[] content);
    }
}
