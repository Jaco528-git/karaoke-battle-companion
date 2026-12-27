"""Build the Windows desktop companion. Never modifies the supplied installation."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent


def manifest(base):
    if not (base / "App/karaoke_battle.exe").is_file():
        raise ValueError("Select the root containing App and Shared")
    entries = []
    for name in ["App", "Shared/models", "Shared/sidecars", "Shared/cuda_pack"]:
        for item in sorted((base / name).rglob("*")):
            if not item.is_file() or item.name.startswith(".") or ".baiduyun." in item.name:
                continue
            size = item.stat().st_size
            # The launcher verifies the exact application and the presence and size of model files.
            digest = hashlib.sha256(item.read_bytes()).hexdigest() if name == "App" else "-"
            entries.append(f"{size}|{item.relative_to(base)}|{digest}")
    return "\n".join(entries)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--layout", type=Path, help="Also build a launcher for a trusted, fully synced layout")
    ap.add_argument("--csc", help="Full path to .NET Framework or Visual Studio csc.exe")
    args = ap.parse_args()
    if os.name != "nt":
        raise SystemExit("Requires Windows x64")
    framework = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
    dotnet = shutil.which("dotnet")
    sdk = []
    if dotnet and not args.csc:
        for line in subprocess.check_output([dotnet, "--list-sdks"], text=True).splitlines():
            version, sep, base = line.partition(" [")
            if sep:
                dll = Path(base.rstrip("]")) / version / "Roslyn/bincore/csc.dll"
                if dll.is_file():
                    sdk.append(dll)
    if sdk:
        compiler = [dotnet, str(sdk[-1]), "/noconfig", "/nostdlib+", "/lib:"+str(framework),
                    "/r:mscorlib.dll", "/r:System.dll", "/r:System.Core.dll", "/r:System.Xml.dll",
                    "/r:System.Web.dll", "/r:System.Data.dll"]
    else:
        compiler = [args.csc or shutil.which("csc.exe") or str(framework / "csc.exe")]
    dist = HERE / "dist"
    dist.mkdir(exist_ok=True)
    flags = compiler + ["/nologo", "/utf8output", "/target:winexe", "/platform:x64", "/codepage:65001", "/optimize+",
             "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll"]
    subprocess.run(flags + ["/win32icon:Studio.ico", "/lib:"+str(framework / "WPF"), "/r:WindowsBase.dll", "/r:System.Xaml.dll",
                            "/r:PresentationCore.dll", "/r:PresentationFramework.dll", "/r:System.Web.Extensions.dll", "/out:dist\\K歌助手.exe",
                            "Audio.cs", "Engine.cs", "Lyrics.cs", "MainWindow.cs", "Controls.cs",
                            "LibraryView.cs", "MediaPreview.cs", "Actions.cs"], cwd=HERE, check=True)
    if args.layout:
        with tempfile.TemporaryDirectory() as tmp:
            index = Path(tmp) / "check.txt"
            index.write_text(manifest(args.layout.resolve()), encoding="utf8")
            subprocess.run(flags + ["/r:Microsoft.CSharp.dll", "/resource:"+str(index)+",check.txt",
                                    "/out:dist\\启动简中版.exe", "Launcher.cs"], cwd=HERE, check=True)
    print("Output:", dist)


if __name__ == "__main__":
    main()
