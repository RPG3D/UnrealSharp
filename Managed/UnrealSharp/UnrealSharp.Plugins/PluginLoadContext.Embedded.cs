using System.Reflection;

namespace UnrealSharp.Plugins;

public partial class PluginLoadContext
{
    private readonly string? _pluginDirectory;

    internal PluginLoadContext(string pluginName, string assemblyPath, bool isCollectible) : base(pluginName, isCollectible)
    {
        _pluginDirectory = Path.GetDirectoryName(assemblyPath);
    }

    private Assembly? ResolveEmbeddedAssembly(AssemblyName name, out string? path)
    {
        path = null;
        if (string.IsNullOrEmpty(name.Name) || _pluginDirectory == null || Path.GetFileName(name.Name) != name.Name)
        {
            return null;
        }

        string candidate = Path.Combine(_pluginDirectory, name.Name + ".dll");
        if (!File.Exists(candidate))
        {
            // Let Default use TPA or the Mono preload hook for UFS-only files.
            return null;
        }
        if (!IsCollectible)
        {
            try
            {
                // Resolve once in Default so the upstream loader shares the same assembly identity.
                return Default.LoadFromAssemblyName(name);
            }
            catch (FileNotFoundException)
            {
                // Private dependencies outside the staged set can use the caller's directory.
            }
        }
        path = candidate;
        return null;
    }
}
