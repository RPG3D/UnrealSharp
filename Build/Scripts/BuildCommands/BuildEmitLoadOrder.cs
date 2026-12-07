using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutomationTool;
using UnrealBuildTool;
using UnrealSharp.Automation.Utilities;
using UnrealSharp.Shared;

namespace UnrealSharp.Automation.BuildCommands;

[Help("Builds the solution and emits a JSON file with the load order of the assemblies.")]
[Help("SolutionDirectory=<Path>", "Path to the solution to build.")]
[Help("LoadOrderName=<Name>", "Name for the emitted load order file, without extension.")]
[Help("OutputPath=<Path>", "Output path for the build output and emitted load order.")]
[Help("TargetConfiguration=<Config>", "The build configuration (Debug, DebugGame, Development, Shipping, etc.).")]
[Help("clp=<Args>", "Optional CLP arguments to pass to the build process.")]
[Help("ExtraArguments=<Arg>+<Arg>", "Additional arguments forwarded to dotnet build/publish.")]
[Help("IsCollectible=<true/false>", "Whether the emitted assemblies should be marked as collectible. Defaults to false when omitted.")]
[Help("Priority=<Number>", "Optional priority for the emitted load order. Higher priority load orders will be loaded first.")]
[Help("Projects=<Path>+<Path>", "Optional list of project files to include in the load order. If not specified, all projects in the solution will be included.")]
public class BuildEmitLoadOrder : BuildCommand
{
    private const string GlueProjectSuffix = ".Glue";

    public override void ExecuteBuild()
    {
        string SolutionPath = ParseRequiredStringParam("SolutionDirectory");
        UnrealTargetConfiguration TargetConfiguration = ParseRequiredEnumParamEnum<UnrealTargetConfiguration>("TargetConfiguration");
        string OutputPath = ParseRequiredStringParam("OutputPath");
        string LoadOrderName = ParseRequiredStringParam("LoadOrderName");
        string[] Projects = ParseParamValues("Projects");

        LoadOrderOptions Options = new LoadOrderOptions
        {
            Collectible = ParseParamBool("IsCollectible"),
            Priority = ParseParamInt("Priority")
        };

        string? SharedBuildRoot = string.IsNullOrEmpty(ParseOptionalStringParam("Project")) ? null : this.GetUnrealSharpRootFolder();
        string GlueManifest = Path.Combine(OutputPath, AssemblyUtilities.MakeLoadOrderFileName(LoadOrderUtilities.GlueLoadOrderName));
        bool IsolatePublish = LoadOrderName == LoadOrderUtilities.UserLoadOrderName && File.Exists(GlueManifest);
        // Incremental publish can delete previously copied references. Keep
        // its output away from the glue DLLs still in use by other projects.
        string PublishPath = IsolatePublish
            ? Path.Combine(SolutionPath, "Publish", Guid.NewGuid().ToString("N"))
            : OutputPath;
        try
        {
            BuildCommands.BuildSolution.RunBuild(SolutionPath, TargetConfiguration, publish: true,
                BuildSolutionArguments(PublishPath), SharedBuildRoot);
            EmitLoadOrder(Projects, LoadOrderName, PublishPath, Options);
            if (IsolatePublish)
            {
                CopyUserPublish(PublishPath, OutputPath, GlueManifest);
            }
        }
        finally
        {
            if (IsolatePublish && Directory.Exists(PublishPath))
            {
                Directory.Delete(PublishPath, recursive: true);
            }
        }
        if (LoadOrderName == LoadOrderUtilities.UserLoadOrderName)
        {
            AddLaunchSettings(this, Projects);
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
    
    public static void EmitLoadOrder(IEnumerable<string> projectFiles, string loadOrderName, string outputPath, LoadOrderOptions options)
    {
        LoadOrderUtilities.TryEmitLoadOrder(projectFiles, outputPath, loadOrderName, options);
    }

    private List<string> BuildSolutionArguments(string outputPath)
    {
        List<string> Arguments = new List<string>
        {
            $"-p:PublishDir={outputPath}"
        };

        string[] Clp = ParseParamValues("clp");
        if (Clp.Length > 0)
        {
            Arguments.Add($"-clp:{string.Join(';', Clp)}");
        }

        string[] ForwardedArguments = ParseParamValues("ExtraArguments");
        if (ForwardedArguments.Length > 0)
        {
            Arguments.AddRange(ForwardedArguments);
        }

        return Arguments;
    }

    private static void AddLaunchSettings(BuildCommand buildCommand, IEnumerable<string> projectPaths)
    {
        ArgumentNullException.ThrowIfNull(buildCommand);

        foreach (string ProjectPath in projectPaths)
        {
            FileInfo ProjectFile = new FileInfo(ProjectPath);
            DirectoryInfo? ProjectDirectory = ProjectFile.Directory;
            if (ProjectDirectory is null)
            {
                LoggerUtilities.LogUnrealSharpWarning($"Skipping launch-settings for {ProjectFile.FullName}: parent directory is null.");
                continue;
            }

            if (ProjectDirectory.Name.EndsWith(GlueProjectSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            LaunchSettingsScaffolding.EnsureProjectLaunchSettings(buildCommand, ProjectDirectory.Name);
        }
    }
}
