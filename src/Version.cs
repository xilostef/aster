// The one place that holds the version. Aster, Setup and tools\release.ps1 all read it from here.
[assembly: System.Reflection.AssemblyVersion(Build.Full)]
[assembly: System.Reflection.AssemblyFileVersion(Build.Full)]
static class Build
{
    public const string Version = "1.4";
    // Always four parts.
    public const string Full = "1.4.0.0";
}
