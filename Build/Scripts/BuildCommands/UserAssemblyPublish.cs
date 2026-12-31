using System;
using System.IO;
using System.Linq;
using AutomationTool;
using UnrealSharp.Automation.Utilities;
using UnrealSharp.Shared;

namespace UnrealSharp.Automation.BuildCommands;

// UnrealSharp Mobile: incremental MSBuild cleanup can delete referenced glue from a shared PublishDir.
// Publish user assemblies in isolation, then install the manifest last.
internal static class UserAssemblyPublish
{
    internal static void Run(string solution, string loadOrder, string output, Action<string> publish)
    {
        string glue = Path.Combine(output, AssemblyUtilities.MakeLoadOrderFileName(LoadOrderUtilities.GlueLoadOrderName));
        if (loadOrder != LoadOrderUtilities.UserLoadOrderName || !File.Exists(glue))
        {
            publish(output);
            return;
        }

        string staging = Path.Combine(solution, "Publish", Guid.NewGuid().ToString("N"));
        try
        {
            publish(staging);
            CopyUserPublish(staging, output, glue);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void CopyUserPublish(string source, string destination, string glueManifest)
    {
        string userManifest = AssemblyUtilities.MakeLoadOrderFileName(LoadOrderUtilities.UserLoadOrderName);
        string sourceManifest = Path.Combine(source, userManifest);
        var glueAssemblies = AssemblyUtilities.ReadLoadOrder(glueManifest).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var userAssemblies = AssemblyUtilities.ReadLoadOrder(sourceManifest);
        foreach (string name in userAssemblies)
        {
            if (glueAssemblies.Contains(name))
            {
                throw new AutomationException($"Managed user assembly '{name}' conflicts with a generated glue assembly.");
            }
        }

        var protectedFiles = glueAssemblies.SelectMany(name =>
            new[] { name + ".dll", name + ".pdb", name + ".deps.json", name + ".runtimeconfig.json" })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        protectedFiles.Add(Path.GetFileName(glueManifest));
        protectedFiles.Add(userManifest);
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (protectedFiles.Contains(relative))
            {
                continue;
            }
            string target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        File.Copy(sourceManifest, Path.Combine(destination, userManifest), overwrite: true);
    }
}
