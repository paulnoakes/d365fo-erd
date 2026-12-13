using System;

namespace Waywo.Erd.Vsix
{
    internal static class PackageIds
    {
        public const string PackageGuidString = "b6f4a2d1-6c3e-4f7a-9a51-3e0d9c8b7a42";
        public const string CommandSetGuidString = "e3a1c5f7-2b4d-4e6f-8a9c-1d3f5b7e9a20";
        public const string ToolWindowGuidString = "c8d2e4f6-1a3b-4c5d-9e7f-2a4b6c8d0e13";

        public static readonly Guid CommandSet = new Guid(CommandSetGuidString);

        public const int NewDiagram = 0x0100;
        public const int DiagramForActiveTable = 0x0101;
        public const int OpenDiagram = 0x0102;
        public const int Diagnostics = 0x0103;
    }
}
