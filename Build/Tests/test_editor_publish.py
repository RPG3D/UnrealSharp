"""Check the MSBuild runtime selection offline, without an engine installation."""

from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr


def test_editor_publish():
    targets = Path(__file__).resolve().parents[2] / "UnrealSharp.Mobile.targets"
    project = ('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
               '<TargetFramework>net10.0</TargetFramework></PropertyGroup>')
    with tempfile.TemporaryDirectory(prefix="UnrealSharp publish ") as folder:
        root = Path(folder)
        feed = root / "feed"
        feed.mkdir()

        def build(verb, source, output, *options):
            subprocess.run(["dotnet", verb, str(source), "-o", str(root / output),
                            "--source", str(feed), "-p:NuGetAudit=false", "-v:q", *options],
                           cwd=root, check=True)

        for name in ("host", "target"):
            src = root / name
            src.mkdir()
            (src / "UnrealSharp.csproj").write_text(project + "</Project>")
            (src / "Runtime.cs").write_text(f'public class Runtime {{ public const string Origin = "{name}"; }}')
            build("build", src, name + "-out")

        src = root / "module"
        src.mkdir()
        game = src / "Game.csproj"
        reference = '<Reference Include="UnrealSharp" HintPath="../host-out/UnrealSharp.dll" />'
        module = project + f'<Import Project={quoteattr(str(targets))}/><ItemGroup>{reference}</ItemGroup></Project>'
        game.write_text(module, encoding="utf-8")
        (src / "Game.cs").write_text("public class Game { public const string Origin = Runtime.Origin; }")
        editor = "-p:UnrealSharpUsePluginRuntime=true"
        build("publish", src, "editor", editor)
        assert (root / "editor/Game.dll").exists()
        assert not (root / "editor/UnrealSharp.dll").exists()
        build("publish", src, "standalone")
        assert (root / "standalone/UnrealSharp.dll").exists()
        build("publish", src, "mobile", editor, f"-p:UnrealSharpPublishedReferenceDirectory={root / 'target-out'}")
        assert (root / "mobile/UnrealSharp.dll").read_bytes() == (root / "target-out/UnrealSharp.dll").read_bytes()
        game.write_text(module.replace("<Reference ", '<Reference Private="true" '), encoding="utf-8")
        build("publish", src, "explicit", editor)
        assert (root / "explicit/UnrealSharp.dll").exists()


if __name__ == "__main__":
    test_editor_publish()
    print("Editor, standalone, mobile and explicit copy checks passed.")
