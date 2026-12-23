# Offline integration test for the .NET SDK build/publish contract. No UE install required.
# Run with pwsh -File Build/Tests/Test-ManagedLayout.ps1
$ErrorActionPreference = 'Stop'
$plugin = (Resolve-Path "$PSScriptRoot/../..").Path
$temp = [IO.Path]::GetTempPath()
$name = "UnrealSharp Layout " + [guid]::NewGuid()
$root = Join-Path $temp $name

function Invoke-TestBuild([string[]] $Arguments) {
    & dotnet @Arguments -v:q -p:NuGetAudit=false "--source" "$root/feed"
    if ($LASTEXITCODE) { throw "dotnet failed: $Arguments" }
}

function Assert-File([string] $RelativePath, [bool] $Expected = $true) {
    if ((Test-Path -LiteralPath "$root/$RelativePath" -PathType Leaf) -ne $Expected) {
        throw "Unexpected output: $RelativePath (expected present: $Expected)"
    }
}

try {
    foreach ($folder in 'feed', 'Host', 'Script/Module', 'Script/Tools', 'Script/Nested/Module') {
        [void][IO.Directory]::CreateDirectory("$root/$folder")
    }
    $project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>'
    Set-Content "$root/Host/UnrealSharp.csproj" $project
    Invoke-TestBuild @('build', "$root/Host/UnrealSharp.csproj", '-o', "$root/host-bin")

    $props = [Security.SecurityElement]::Escape("$plugin/UnrealSharp.Managed.props")
    $template = Get-Content -Raw -LiteralPath "$plugin/Templates/Directory.Build.props.template"
    Set-Content "$root/Script/Directory.Build.props" $template.Replace('{PROJECT_ROOT}', '..').Replace('{MANAGED_PROPS}', $props)
    $module = "$root/Script/Module/Module.csproj"
    $reference = '<Reference Include="UnrealSharp" HintPath="../../host-bin/UnrealSharp.dll" />'
    Set-Content $module $project.Replace('</Project>', "<ItemGroup>$reference</ItemGroup></Project>")
    Invoke-TestBuild @('publish', $module, '-c', 'Release', '-o', "$root/editor", '-p:UnrealSharpUsePluginRuntime=true')
    Assert-File 'editor/Module.dll'
    Assert-File 'editor/UnrealSharp.dll' $false
    Assert-File 'Intermediate/UnrealSharp/Managed/Module/bin/Release/net10.0/Module.dll'
    Assert-File 'Intermediate/UnrealSharp/Managed/Module/bin/Release/net10.0/UnrealSharp.dll' $false
    Assert-File 'Script/Module/obj/project.assets.json' $false
    Invoke-TestBuild @('publish', $module, '-c', 'Release', '-o', "$root/standalone")
    Assert-File 'standalone/UnrealSharp.dll'

    $explicit = $reference.Replace('<Reference ', '<Reference Private="true" ')
    Set-Content $module $project.Replace('</Project>', "<ItemGroup>$explicit</ItemGroup></Project>")
    Invoke-TestBuild @('publish', $module, '-c', 'Release', '-o', "$root/explicit", '-p:UnrealSharpUsePluginRuntime=true')
    Assert-File 'explicit/UnrealSharp.dll'

    # A helper library under Script still needs ordinary SDK CopyLocal behavior.
    Set-Content "$root/Script/Nested/Module/Module.csproj" $project
    $dependency = '<ProjectReference Include="../Nested/Module/Module.csproj" />'
    Set-Content "$root/Script/Tools/Tools.csproj" $project.Replace('</Project>', "<ItemGroup>$dependency</ItemGroup></Project>")
    Invoke-TestBuild @('build', "$root/Script/Tools/Tools.csproj", '-c', 'Release')
    Assert-File 'Intermediate/UnrealSharp/Managed/Tools/bin/Release/net10.0/Module.dll'
    Assert-File 'Intermediate/UnrealSharp/Managed/Nested/Module/Module/obj/project.assets.json'
    Write-Host 'Managed layout checks passed.'
}
finally {
    if (Test-Path -LiteralPath $root) {
        $created = Get-Item -LiteralPath $root
        if ($created.FullName -eq [IO.Path]::GetFullPath((Join-Path $temp $name)) -and !$created.LinkType) {
            Remove-Item -LiteralPath $created.FullName -Recurse -Force
        }
    }
}
