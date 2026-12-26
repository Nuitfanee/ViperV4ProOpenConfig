// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original author: Qiye-Theideamaker
// Upstream co-author: loannes
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
[assembly: System.Reflection.AssemblyVersion(ViperConfig4.BuildInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(ViperConfig4.BuildInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(ViperConfig4.BuildInfo.Version)]

namespace ViperConfig4
{
    // Shared by the client and patch builder, independent of the firmware version.
    static class BuildInfo
    {
        public const string Version = "1.2.0";
        public const string ClientName = "ViperV4ProOpenConfig";
        public const string BuilderName = "PatchBuilder";
        public const string ExeSuffix = "-v" + Version + ".exe";
    }
}
