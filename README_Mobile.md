# UnrealSharp Mobile

Mobile20261231 builds on official [UnrealSharp main at 5d53b9fd](https://github.com/UnrealSharp/UnrealSharp/commit/5d53b9fd). The port supports arm64 Android and iOS with Mono or CoreCLR. See [porting guide](MOBILE_PORTING_GUIDE.md) and [implementation and validation notes](MOBILE_REVIEW.txt).

## Runtime and project setup

Initialize the DotNetRuntimeSDK submodule at the recorded revision and populate the selected SDK payload using its README. The SDK supplies Mono .NET 10 or CoreCLR .NET 11. Game assemblies target net10.0 with either runtime. Android and iOS default to Mono. For CoreCLR set the following in Config/Android/AndroidEngine.ini or Config/IOS/IOSEngine.ini.

```ini
[UnrealSharp]
DotNetRuntime=CoreCLR
```

The editor defaults to desktop CoreCLR. Use DotNetRuntimeEditor=Mono in the same section to select Mono. The Mono editor uses JIT and assembly reloads by default. The -DotNetInterp switch enables interpreter-based method updates.

UE-facing C# libraries should import UnrealSharp.Shared.props and explicitly reference the generated glue they use. A project with an explicit reference graph can set bAutoAddGlueReferences=False under [UnrealSharp.Build]. Plain .NET libraries can keep their usual SDK configuration.

## Build and publish

Build the native Game target for the intended architecture and configuration so UHT generates matching bindings. Then run the following before staging.

```text
RunUAT PackageProjectMobile -ScriptsForProject=<Game.uproject> -Project=<Game.uproject> -ScriptDir=<UnrealSharp>/Build/Scripts -TargetPlatform=Android -TargetArchitecture=arm64 -UETargetType=Game -UEBuildConfig=Development
```

Use -TargetPlatform=IOS for a device and add -TargetArchitecture=IOSSimulator in place of arm64 for the simulator. Both use Content/Managed/IOS. Republish when switching architectures. Android uses Content/Managed/Android. The platform Game.ini collects the corresponding directory as UFS during staging.

Publish again after managed changes. Rebuild native code and regenerate assemblies together after changes to the runtime, SDK or bindings. Native NuGet assets require UE staging and signing. Set ExcludeAssets="native" only when a UE module already provides those files.

## Upgrade notes

Recompile modules that call the low-level FScriptSet API. The native property now owns hashing, comparison, construction and destruction. Regenerate bindings for both editor and game before using existing projects.
