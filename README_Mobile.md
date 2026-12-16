# UnrealSharp Mobile (Android and iOS)

This fork adds Android and iOS support for arm64 with both Mono and CoreCLR. Desktop platforms keep the upstream runtime host, with the shared loading, hot-reload and Cook fixes described below.

Current mobile testing is mainly on UE 5.9 with the Pal3.Unreal project.

- Build, packaging and runtime selection: this document.
- Porting approach for future upstream updates: [MOBILE_PORTING_GUIDE.md](MOBILE_PORTING_GUIDE.md) (Chinese).
- Current implementation map, patch rationale and validation boundaries: [MOBILE_REVIEW.txt](MOBILE_REVIEW.txt) (Chinese).

## Runtime selection

Packaged Android and iOS targets default to Mono. Set `DotNetRuntime=CoreCLR` in the `[UnrealSharp]` section of `Config/Android/AndroidEngine.ini` or `Config/IOS/IOSEngine.ini` to select CoreCLR for a platform. The editor target defaults to CoreCLR; set `DotNetRuntimeEditor` in the same section to override it (for example, `Mono` for debugging).

### Mono editor hot reload

The Mono editor defaults to JIT and full assembly reloads. Launch the editor with `-DotNetInterp` to use Mono's interpreter and enable in-place method updates. This switch is editor-only and currently applies to Mono. Use a JIT session for performance measurements. Packaged runtimes keep their platform settings.

The first change may require a full reload to establish a baseline. For a subsequent method-body change, verify the returned value through a running caller. A successful `MetadataUpdater.ApplyUpdate` alone can leave JIT-compiled callers executing the previous method body.

## Prerequisites

Populate `Source/ThirdParty/DotNetRuntimeSDK` at the pinned submodule revision and provide the matching arm64 payload for your target and runtime. Existing local payloads can be reused. The SDK supplies the .NET 10 Mono or .NET 11 CoreCLR runtime and BCL. The managed projects target `net10.0` for both.

## Building and packaging

Build the native Game target to generate its bindings, then publish managed assemblies for the same platform and configuration before building and staging the package. Run this Unreal AutomationTool command with the paths for your project.

```text
RunUAT PackageProjectMobile -ScriptDir=<UnrealSharp>/Build/Scripts -Project=<Game.uproject> -TargetPlatform=Android -UEBuildConfig=Development
```

Use `-TargetPlatform=IOS` for iOS and add `-TargetArchitecture=IOSSimulator` for simulator assemblies. The publisher copies the BCL for the selected backend and architecture into the same temporary directory as the application, then replaces `Content/Managed/Android` or `Content/Managed/IOS`. The device and simulator share the latter output, so republish when switching.

UE 5.9 UAT reads this plugin's platform Game.ini and scans the matching UFS directory at staging time. After a managed-only change, republish and restage the package using the existing native target and bindings. Rebuild native code for changes to the backend, SDK, target architecture or native interfaces. UBT remains responsible for native linkage, JNI helpers and embedded frameworks.

Mobile publishing selects framework-dependent `android-arm64`, `ios-arm64` or `iossimulator-arm64` assets. Native NuGet files require UE native-library staging and iOS signing. After a UE module supplies those files, use `ExcludeAssets="native"` on the corresponding `PackageReference`. The publish command reports unintegrated native assets before replacing a working managed output.

## Validation status

This branch incorporates upstream `main` through `2c1d078d` and pins DotNetRuntimeSDK at `00a8e50`. The device matrix below records the original 2026-11-19 validation with SDK `0fcd948f`.

The 2026-11-19 validation used a separate SharpDemo project copy (the Pal3.Unreal game project) and the local UE 5.9 engine and completed the following checks.

| Target | Runtime | Native build | Managed publish | Signed package | Device startup |
|---|---|---|---|---|---|
| Android arm64 | Mono | Passed | Passed | Passed | Passed |
| Android arm64 | CoreCLR | Passed | Passed | Passed | Passed |
| iOS arm64 | Mono | Passed | Passed | Passed | Passed |
| iOS arm64 | CoreCLR | Passed | Passed | Passed | Passed |

All 29 source-generator tests passed, including source and external-metadata struct layout regressions. Offline fixtures also covered runtime bootstrap, explicit assembly paths, layout marshalling, cache paths, concurrent builds, RID selection, reference resolution and interrupted-publish recovery.

Both runtimes reached PAL3 Gameplay and emitted SMOKE PASS on a Xiaomi 24122RKC7C Android phone and an iPad Air 7 with iPadOS 27.2.1. After isolating the mobile implementation, all four combinations were republished, rebuilt, signed and installed again, reusing the existing cooked game assets. The Android CoreCLR run also advanced from the menu into the opening cutscene and video.

The verification copy supplied two optional UGP callback stubs required by the local engine checkout and used file-based cooking after its Zen store connection failed; these are not general deployment requirements.

Two later fixes were validated without publishing new mobile packages:

- 2026-11-24 (standard loading and hot reload): 15 loader/project checks, a Mac native build, editor reload of both game frontends, scene/save/GC regression, standard Android/iOS managed publication, a full Mac Cook rebuilding dirty C#, and nonzero exit codes for failed C# compilation.
- 2026-11-25 (hosted and cold-cache Cook): three cold-cache Cook entry points, C# rebuilds in both probe projects, and compilation-failure exit codes.

Neither produced a fresh APK or IPA; mobile CoreCLR, Shipping/R8 and endurance were not re-run.

Known limitations:

- The 2026-11-19 device results predate the 2026-11-24/25 fixes; no fresh mobile package or device run has been validated since.
- The existing Mono iOS CoreLib AOT object carries an iOS 26.5 deployment marker, which produces a warning when linking the project's iOS 17.0 target. Compatibility with older devices requires a device check.
- Mobile testing is currently mainly on UE 5.9 with Pal3.Unreal; UE 5.6 to 5.8 remain untested.
- The results cover the executed startup and gameplay paths, not full gameplay, long-running stability or all devices. Unverified areas are listed in [MOBILE_REVIEW.txt](MOBILE_REVIEW.txt).

## Maintaining the port

Mobile build synchronization, publishing, managed entry points, assembly resolution and interpreter ABI generation live in `BuildSolution_Mobile.cs`, `PackageProject_Mobile.cs`, `Main_Mobile.cs`, `PluginLoadContext_Mobile.cs` and `NativeCallbacksWrapperGenerator_Mobile.cs`. These are partial classes of the original types, so command names and managed entry-point signatures stay unchanged. `UnrealSharp.Mobile.targets` contains the published-reference override. The original files retain the calls needed to connect these implementations.

Each native runtime implements its own startup and shutdown in `CSDotNetRuntimeHost_Mono.cpp` or `CSDotNetRuntimeHost_MobileCoreClr.cpp`. The desktop host retains the upstream implementation behind a compilation guard. Shared alignment, container ABI, engine compatibility, loading, hot-reload and Cook fixes remain at their responsible call sites. When updating upstream, review the small hooks and these shared fixes as well as changes to the methods used by the partial files.

Native parameter temporaries reserve alignment padding for the actual parameter types: Mono interpreter `stackalloc` only guarantees 8-byte alignment, while a reflected `FTransform` requires 16. UFunction `MinAlignment` can report 1, so the bridge computes the maximum alignment of the actual parameters instead. Both generators and native property/struct temporaries then align the usable pointer before initialization.

Upstream `main` has since advanced to `2efa04da` (2026-11-28); this branch has not merged it.

Update this document and the review together with the code. When upstream covers a patch, remove the corresponding notes here and in [MOBILE_REVIEW.txt](MOBILE_REVIEW.txt).
