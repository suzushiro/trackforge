"""Build TrackForge with Windows .NET Framework and Python 3.10+."""
import os
from pathlib import Path
import subprocess
import sys
import zipfile

root = Path(__file__).resolve().parent
source = root / "src"
output = root / "outputs"
dependencies = root / "work" / "libs"
version = (root / "requirements.txt").read_text().strip().split("==")[1]
metadata = dependencies / f"mutagen-{version}.dist-info"
framework = Path(os.environ["WINDIR"]) / "Microsoft.NET" / "Framework64" / "v4.0.30319"

if not (metadata / "METADATA").exists():
    subprocess.run([
        sys.executable, "-m", "pip", "install", "--target", str(dependencies),
        "--upgrade", "--no-compile", "-r", str(root / "requirements.txt"),
    ], check=True)

output.mkdir(exist_ok=True)
exe = output / "TrackForge.exe"
helper = output / "TrackForgeTags.pyz"
subprocess.run([
    str(framework / "csc.exe"), "/nologo", "/codepage:65001", "/optimize+",
    "/target:winexe", f"/out:{exe}", f"/resource:{source / 'Main.xaml'},Main.xaml",
    f"/lib:{framework / 'WPF'}",
    "/r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,"
    "System.Windows.Forms.dll,System.Web.Extensions.dll",
    *map(str, sorted(source.glob("*.cs"))),
], check=True)

with zipfile.ZipFile(helper, "w", zipfile.ZIP_DEFLATED) as archive:
    archive.write(source / "__main__.py", "__main__.py")
    for module in sorted((dependencies / "mutagen").rglob("*.py")):
        archive.write(module, module.relative_to(dependencies))
    for file in [metadata / "METADATA", metadata / "licenses" / "COPYING"]:
        archive.write(file, file.relative_to(dependencies))

with zipfile.ZipFile(output / "TrackForge-Windows.zip", "w", zipfile.ZIP_DEFLATED) as archive:
    for file in [exe, helper, root / "README.md"]:
        archive.write(file, file.name)
    archive.write(metadata / "licenses" / "COPYING", "Mutagen-COPYING.txt")
print("Built", exe)
