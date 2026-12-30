"""Pack the Galleries, check the packages and write the checksums. Usage: release.py [win-x64] [win-arm64] [--like FOLDER]

A build that is not released yet has its number in JsyBuild, for example rc.1.build.7.
With --like it stops unless every file is the one of the tested build in FOLDER. Only the names and the number of the build may differ.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import sys
import xml.etree.ElementTree as ET
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


# The number that Windows reads in a program file to know its processor.
RUNTIMES = {"win-x64": 0x8664, "win-arm64": 0xAA64}


def version():
    return ET.parse("Directory.Build.props").findtext("./PropertyGroup/Version", "")


def contents(path, number="", release=""):
    """What is inside a package or ZIP. NuGet gives two files a new name in every package, and one of them says when it was made.
    With a number, the files that name a build name the release instead."""
    with ZipFile(path) as archive:
        return {name: hashlib.sha256(archive.read(name).replace(number.encode(), release.encode()) if number and name.endswith((".nuspec", ".csproj")) else archive.read(name)).hexdigest()
                for name in archive.namelist() if name != "_rels/.rels" and not name.startswith("package/")}


def compare(files, release, folder):
    tested = {re.fullmatch(r"JSY\.Desktop\.Wpf\.(.+)\.nupkg", path.name)[1] for path in folder.glob("JSY.Desktop.Wpf.*.nupkg")}
    if len(tested) != 1:
        raise SystemExit(f"{folder} has to hold one tested build")
    number = tested.pop()
    for path in files:
        before, now = contents(folder / path.name.replace(release, number), number, release), contents(path)
        other = sorted(name for name in before.keys() | now.keys() if before.get(name) != now.get(name))
        if other:
            raise SystemExit(f"{path.name} is not the tested one: {', '.join(other[:5])}")
    print(f"The same files as {number}")


def machine(program):
    header = program.read_bytes()[:4096]
    return struct.unpack_from("<H", header, struct.unpack_from("<I", header, 60)[0] + 4)[0]


def notices(target):
    assets = json.loads(Path("JSY.Desktop.Gallery/obj/project.assets.json").read_text(encoding="utf-8-sig"))
    packages = {key.lower().split("/")[0]: item["path"]
                for key, item in assets["libraries"].items() if item["type"] == "package"}
    for framework in assets["project"]["frameworks"].values():
        for item in framework.get("downloadDependencies", []):
            name = item["name"].lower()
            packages[name] = name + "/" + item["version"].strip("[]").split(",")[0]

    def notice(package, filename):
        for folder in assets["packageFolders"]:
            path = Path(folder) / packages[package] / filename
            if path.is_file():
                return path
        raise SystemExit(f"Missing {filename} from {package}")

    runtime = "microsoft.netcore.app.runtime." + target
    return {
        "LICENSE.txt": Path("LICENSE"),
        "OFL.txt": Path("JSY.Desktop.Wpf/Fonts/OFL.txt"),
        "Runtime.txt": notice(runtime, "LICENSE.TXT"),
        "Runtime-notices.txt": notice(runtime, "THIRD-PARTY-NOTICES.TXT"),
        "WPF.txt": notice("microsoft.windowsdesktop.app.runtime." + target, "LICENSE"),
    }


def main():
    arguments = sys.argv[1:]
    like = Path(arguments.pop(arguments.index("--like") + 1)) if "--like" in arguments[:-1] else None
    targets = [argument for argument in arguments if argument != "--like"] or list(RUNTIMES)
    if not set(targets) <= set(RUNTIMES):
        raise SystemExit("Choose " + " or ".join(RUNTIMES))
    release = version()
    if not re.fullmatch(r"\d+\.\d+\.\d+", release):
        raise SystemExit("Check the version in Directory.Build.props")
    if set(re.findall(r"JSY[.-]Desktop[.-](?:Wpf|Gallery)[.-](\d+\.\d+\.\d+)", Path("README.md").read_text(encoding="utf-8"))) != {release}:
        raise SystemExit("README.md names another version")
    build = os.environ.get("JsyBuild", "")
    if build and not re.fullmatch(r"rc\.\d+\.build\.\d+", build):
        raise SystemExit("JsyBuild has a form like rc.1.build.7")
    release += "-" + build if build else ""
    output = Path("artifacts")
    packages = []
    for name in ("JSY.Desktop.Administrator", "JSY.Desktop.Wpf", "JSY.Desktop.Testing", "JSY.Desktop.Templates"):
        packages.append(output / f"{name}.{release}.nupkg")
        with ZipFile(packages[-1]) as archive:
            spec = ET.fromstring(archive.read(f"{name}.nuspec"))
            if spec.findtext(".//{*}version") != release or archive.testzip() is not None:
                raise SystemExit(f"Invalid package or version of {name}")
            # Each package takes exactly this build of the others, and a new application does too.
            named = [item.get("version") for item in spec.iterfind(".//{*}dependency") if item.get("id").startswith("JSY.")]
            named += [found for file in archive.namelist() if file.endswith(".csproj") for found in re.findall(r'"JSY\.[^"]+" Version="([^"]+)"', archive.read(file).decode())]
            if set(named) != ({f"[{release}]"} if name != "JSY.Desktop.Administrator" else set()):
                raise SystemExit(f"{name} accepts another build: {named}")
    top, exe = "jsy-desktop-gallery/", "JSY Desktop Gallery.exe"
    galleries = []
    for target in targets:
        # Everything that dotnet publish wrote goes into the ZIP, in one folder: the program, App with every other file, and an empty Data.
        folder = output / target
        if not folder.is_dir() or {path.name for path in folder.iterdir()} != {exe, "App", "Data"} or any((folder / "Data").iterdir()):
            raise SystemExit(f"{folder} has to hold {exe}, App and an empty Data, and nothing else")
        entries = {top + path.relative_to(folder).as_posix(): path for path in sorted(folder.rglob("*")) if not path.is_dir()}
        entries.update({f"{top}App/Licences/{name}": path for name, path in notices(target).items()})
        for path in entries.values():
            if path.is_symlink() or not path.is_file() or not path.stat().st_size:
                raise SystemExit(f"Missing or invalid Gallery input {path.name} for {target}")
        if machine(entries[top + exe]) != RUNTIMES[target]:
            raise SystemExit(f"The Gallery in {target} is built for another processor")
        gallery = output / f"JSY-Desktop-Gallery-{release}-{target}.zip"
        with ZipFile(gallery, "w", compression=ZIP_DEFLATED) as archive:
            archive.writestr(ZipInfo(top + "Data/"), b"")
            for name, path in entries.items():
                archive.write(path, name)
        with ZipFile(gallery) as archive:
            if archive.namelist() != [top + "Data/", *entries] or any(archive.read(k) != p.read_bytes() for k, p in entries.items()):
                raise SystemExit("Gallery archive differs from the published build")
        galleries.append(gallery)
    lines = [f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}\n" for path in (*packages, *galleries)]
    (output / "SHA256SUMS.txt").write_bytes("".join(lines).encode("ascii"))
    print("".join(lines), end="")
    if like:
        compare((*packages, *galleries), release, like)


if __name__ == "__main__":
    main()
