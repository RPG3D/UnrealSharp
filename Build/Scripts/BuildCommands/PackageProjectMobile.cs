using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AutomationTool;
using EpicGames.Core;
using UnrealBuildTool;
using UnrealSharp.Automation.Utilities;
using UnrealSharp.Shared;

namespace UnrealSharp.Automation.BuildCommands;

[Help("Publishes managed assemblies for Android or iOS before running BuildCookRun.")]
[Help("TargetPlatform=<Platform>", "Android or IOS. Defaults to Android.")]
[Help("TargetArchitecture=<Architecture>", "Arm64 or IOSSimulator. Defaults to Arm64.")]
[Help("UETargetType=<TargetType>", "Game, Client or Server. Defaults to Game.")]
[Help("UEBuildConfig=<Config>", "Target build configuration. Defaults to Development.")]
[Help("UserParams", "Additional arguments for the user solution publish.")]
public sealed class PackageProjectMobile : PackageProject
{
    public override void ExecuteBuild()
    {
        string PlatformName = ParseOptionalStringParam("TargetPlatform") ?? "Android";
        UnrealTargetPlatform Platform = UnrealTargetPlatform.Parse(PlatformName);
        if (Platform != UnrealTargetPlatform.Android && Platform != UnrealTargetPlatform.IOS)
        {
            throw new AutomationException("PackageProjectMobile supports Android and IOS. Received {0}.", Platform);
        }

        UnrealArch Architecture = UnrealArch.Parse(ParseOptionalStringParam("TargetArchitecture") ?? "arm64");
        if (Architecture != UnrealArch.Arm64 && !(Platform == UnrealTargetPlatform.IOS && Architecture == UnrealArch.IOSSimulator))
        {
            throw new AutomationException("The mobile runtime SDK supports Arm64 devices and IOSSimulator.");
        }
        if (ParseParam("NativeAOT"))
        {
            throw new AutomationException("Mobile publishing requires the selected SDK runtime.");
        }

        TargetType Type = Enum.Parse<TargetType>(ParseOptionalStringParam("UETargetType") ?? "Game", ignoreCase: true);
        if (Type is not (TargetType.Game or TargetType.Client or TargetType.Server))
        {
            throw new AutomationException("A packaged mobile target must be Game, Client or Server.");
        }

        UnrealTargetConfiguration Configuration = Enum.Parse<UnrealTargetConfiguration>(
            ParseOptionalStringParam("UEBuildConfig") ?? "Development", ignoreCase: true);
        string ContentDirectory = Path.Combine(this.GetProjectRootFolder(), "Content", "Managed");
        string Destination = Path.Combine(ContentDirectory, Platform == UnrealTargetPlatform.Android ? "Android" : "IOS");
        string PublishDirectory = Path.Combine(this.GetUnrealSharpIntermediateDirectory(), "Publish");
        Directory.CreateDirectory(PublishDirectory);
        using FileStream PublishLock = File.Open(Path.Combine(PublishDirectory, "Mobile.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        string backup = Path.Combine(PublishDirectory, Platform + ".previous");
        Directory.CreateDirectory(ContentDirectory);
        RecoverPreviousPublish(Destination, backup);

        string runtime = ResolveRuntimeDirectory(Platform, Architecture);
        DotNetSdkUtilities.CopyGlobalJson(this);
        string work = Path.Combine(PublishDirectory, Path.GetRandomFileName());
        string output = Path.Combine(work, "Managed");
        Directory.CreateDirectory(output);
        try
        {
            PackagingOptions options = new(Destination, Type, Configuration, Platform, Architecture, false, ParseParamValues("UserParams"));
            PublishManagedCode(options, output);
            ValidateManagedOutput(output);
            File.Delete(Path.Combine(output, "UnrealSharp.xml"));
            foreach (string file in Directory.EnumerateFiles(runtime))
            {
                if (Path.GetExtension(file) is ".dll" or ".pdb")
                {
                    File.Copy(file, Path.Combine(output, Path.GetFileName(file)), overwrite: true);
                }
            }

            if (Directory.Exists(Destination))
            {
                Directory.Move(Destination, backup);
            }
            try
            {
                Directory.Move(output, Destination);
            }
            catch
            {
                RecoverPreviousPublish(Destination, backup);
                throw;
            }
            CleanBuildArtifacts(backup);
            LoggerUtilities.LogUnrealSharpInfo($"Published {runtime} and managed assemblies to {Destination}.");
        }
        finally
        {
            CleanBuildArtifacts(work);
        }
    }

    private static void RecoverPreviousPublish(string destination, string backup)
    {
        if (!Directory.Exists(backup))
        {
            return;
        }
        // A crash can leave an empty or BCL-only staging directory at the destination.
        if (File.Exists(Path.Combine(destination, "UnrealSharp.Plugins.dll")) &&
            File.Exists(Path.Combine(destination, "System.Private.CoreLib.dll")) &&
            File.Exists(Path.Combine(destination, BuildUtilities.UnrealSharpBuildFlagFileName)))
        {
            CleanBuildArtifacts(backup);
            return;
        }
        CleanBuildArtifacts(destination);
        Directory.Move(backup, destination);
    }

    private string ResolveRuntimeDirectory(UnrealTargetPlatform platform, UnrealArch architecture)
    {
        var project = new DirectoryReference(this.GetProjectRootFolder());
        ConfigHierarchy config = ConfigCache.ReadHierarchy(ConfigHierarchyType.Engine, project, platform);
        bool coreClr = config.GetString("UnrealSharp", "DotNetRuntime", out string runtime)
            && string.Equals(runtime, "CoreCLR", StringComparison.OrdinalIgnoreCase);
        string backend = coreClr ? "CoreCLR" : "Mono";
        string target = architecture == UnrealArch.IOSSimulator ? "IOSSimulator" : platform.ToString();
        string sdk = Path.Combine(this.GetUnrealSharpRootFolder(), "Source", "ThirdParty", "DotNetRuntimeSDK", backend, target);
        string payload = Path.Combine(sdk, "arm64");
        if (!coreClr && !Directory.Exists(Path.Combine(payload, "lib")) && !Directory.Exists(Path.Combine(payload, "runtime")))
        {
            payload = sdk; // Match the flat Mono layout accepted by the SDK rules.
        }

        string directory = Path.Combine(payload, "runtime");
        string coreLib = Path.Combine(directory, "System.Private.CoreLib.dll");
        if (!File.Exists(coreLib))
        {
            throw new AutomationException("Missing {0} CoreLib for {1} in {2}.", backend, target, directory);
        }
        int expectedMajor = coreClr ? 11 : 10;
        if (System.Reflection.AssemblyName.GetAssemblyName(coreLib).Version?.Major != expectedMajor)
        {
            throw new AutomationException("Expected .NET {0} for {1} at {2}.", expectedMajor, backend, coreLib);
        }
        return directory;
    }

    protected override void BuildBindingsSolution(IList<string> arguments, UnrealTargetConfiguration buildConfig, string publishFolder)
    {
        // The analyzers execute on the build host. Keep their output independent of the target RID.
        string bindings = Path.Combine(this.GetUnrealSharpRootFolder(), "Managed", "UnrealSharp");
        string tools = Path.Combine(Path.GetDirectoryName(publishFolder)!, "Tools");
        string output = $"-p:BaseOutputPath={tools}{Path.DirectorySeparatorChar}";
        BuildCommands.BuildSolution.RunBuild(
            [Path.Combine(bindings, "UnrealSharp.GlueGenerator", "UnrealSharp.GlueGenerator"),
             Path.Combine(bindings, "UnrealSharp.CodeFixer"),
             Path.Combine(bindings, "UnrealSharp.SourceGenerators")],
            buildConfig, publish: false, ["-p:UseDefaultOutputPath=true", output]);

        base.BuildBindingsSolution([.. arguments, output], buildConfig, publishFolder);
        string analyzers = Path.Combine(tools, buildConfig.GetDotNetBuildConfiguration(), "netstandard2.0");
        arguments.Add($"-p:UnrealSharpAnalyzerDirectory={analyzers}");
        arguments.Add($"-p:UnrealSharpPublishedReferenceDirectory={publishFolder}");
    }

    protected override void BuildUserSolution(string publishFolder, IList<string> buildArguments, PackagingOptions options)
    {
        string manifest = Path.Combine(publishFolder, AssemblyUtilities.MakeLoadOrderFileName(LoadOrderUtilities.GlueLoadOrderName));
        if (File.Exists(manifest))
        {
            string names = string.Join("|", AssemblyUtilities.ReadLoadOrder(manifest));
            buildArguments.Add($"-p:UnrealSharpPublishedGlueAssemblies={names}");
        }
        buildArguments.Add("--artifacts-path");
        buildArguments.Add(Path.Combine(Path.GetDirectoryName(publishFolder)!, "User"));
        base.BuildUserSolution(publishFolder, buildArguments, options);
    }

    private static void ValidateManagedOutput(string directory)
    {
        if (!File.Exists(Path.Combine(directory, "UnrealSharp.Plugins.dll")) ||
            File.Exists(Path.Combine(directory, "System.Private.CoreLib.dll")))
        {
            throw new AutomationException("Expected a framework-dependent publish containing UnrealSharp.Plugins.dll at {0}.", directory);
        }
        var native = GetNativeAssets(directory);
        if (native.Count > 0)
        {
            throw new AutomationException("Stage native assets through UE and exclude them from NuGet publish: {0}.",
                string.Join(", ", native.Select(Path.GetFileName)));
        }
    }

    private static HashSet<string> GetNativeAssets(string directory)
    {
        HashSet<string> Assets = Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".so" or ".dylib" or ".a")
            .ToHashSet(StringComparer.Ordinal);
        foreach (string Manifest in Directory.GetFiles(directory, "*.deps.json"))
        {
            using JsonDocument Document = JsonDocument.Parse(File.ReadAllText(Manifest));
            if (!Document.RootElement.TryGetProperty("targets", out JsonElement Targets))
            {
                continue;
            }

            foreach (JsonProperty Target in Targets.EnumerateObject())
            {
                foreach (JsonProperty Library in Target.Value.EnumerateObject())
                {
                    if (Library.Value.TryGetProperty("native", out JsonElement Native))
                    {
                        Assets.UnionWith(Native.EnumerateObject().Select(asset => asset.Name));
                    }

                    if (Library.Value.TryGetProperty("runtimeTargets", out JsonElement RuntimeTargets))
                    {
                        foreach (JsonProperty Asset in RuntimeTargets.EnumerateObject())
                        {
                            if (Asset.Value.TryGetProperty("assetType", out JsonElement Type) && Type.GetString() == "native")
                            {
                                Assets.Add(Asset.Name);
                            }
                        }
                    }
                }
            }
        }
        return Assets;
    }
}
