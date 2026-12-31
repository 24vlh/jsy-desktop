#!/usr/bin/env python3
"""Make what a test computer needs from the finished files of a version. Usage: kit.py FILES OUT [PACKAGES] [--arm64]

FILES has the four packages, the Galleries and SHA256SUMS.txt, as release.py leaves them in artifacts.
OUT gets two archives. Unpack both into one folder on the test computer and run complete.ps1 there.
  kit.zip     the checks, the Gallery, an application made with the template, and complete.ps1
  review.zip  the example application and the Gallery, with the pictures for a review
Everything in them uses the library of FILES through its packages, as another project does, and never the source beside this script.
PACKAGES is a package folder of NuGet. What does not come from JSY is linked from there and not fetched again.
The kit is for a computer with x64. With --arm64 it has the Gallery and the programs for ARM64.
"""
import hashlib
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
LEFT_OUT = shutil.ignore_patterns('.git', 'bin', 'obj', 'artifacts', '__pycache__')


def digest(data):
    return hashlib.sha256(data).hexdigest()


def replace(file, *pairs):
    """Every pair has to be there, so a change of the template or of a test is noticed here."""
    text = file.read_text(encoding='utf-8')
    for old, new in pairs:
        text, count = re.subn(old, new, text)
        if not count:
            raise SystemExit(f'{file.name} has no {old}')
    file.write_text(text, encoding='utf-8')


class Kit:
    def __init__(self, files, work, packages, runtime):
        self.files, self.work, self.out, self.runtime = files, work, work / 'out', runtime
        self.check()
        self.build = next(files.glob('JSY.Desktop.Wpf.*.nupkg')).name.removeprefix('JSY.Desktop.Wpf.').removesuffix('.nupkg')
        self.libraries = {}
        for name in ('JSY.Desktop.Wpf', 'JSY.Desktop.Administrator'):
            with zipfile.ZipFile(files / f'{name}.{self.build}.nupkg') as package:
                self.libraries[name] = digest(package.read(next(file for file in package.namelist() if file.endswith(f'/{name}.dll'))))
        cache = work / 'packages'
        cache.mkdir(parents=True)
        for package in packages.iterdir() if packages else ():
            if package.is_dir() and not package.name.lower().startswith('jsy.'):
                shutil.copytree(package, cache / package.name, copy_function=os.link)
        # An empty place for the packages of JSY: NuGet keeps the first one that it saw with a number.
        self.environment = {**os.environ, 'NUGET_PACKAGES': str(cache)}
        (work / 'NuGet.Config').write_text(f'''<configuration>
  <packageSources><clear/><add key="files" value="{files}"/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources>
</configuration>
''', encoding='utf-8')
        self.dotnet('new', 'install', next(files.glob('JSY.Desktop.Templates.*.nupkg')), '--debug:custom-hive', work / 'hive')

    def check(self):
        for line in (self.files / 'SHA256SUMS.txt').read_text(encoding='ascii').splitlines():
            wanted, name = line.split()
            if digest((self.files / name).read_bytes()) != wanted:
                raise SystemExit(f'{name} is not the file of SHA256SUMS.txt')

    def dotnet(self, *arguments):
        done = subprocess.run(['dotnet', *map(str, arguments)], cwd=self.work, env=self.environment, stdin=subprocess.DEVNULL, capture_output=True, text=True)
        words = sorted({line.strip() for line in done.stdout.splitlines() + done.stderr.splitlines() if re.search(r'\b(error|warning)\b', line)})
        if words:
            print('\n'.join(words[:30]))
        if done.returncode:
            raise SystemExit(f'dotnet {arguments[0]} failed: {done.stdout[-600:] if not words else ""}')

    def compile(self, project, name, how='publish', *more, single=False):
        """A program that takes the packages in place of the projects beside it. In a single file the libraries can't be compared, and there the exact version in the project counts."""
        self.dotnet(how, project, '-c', 'Release', '-v', 'q', '-nologo', '-o', self.out / name, *more)
        for library, wanted in {} if single else self.libraries.items():
            if digest((self.out / name / f'{library}.dll').read_bytes()) != wanted:
                raise SystemExit(f'{name} has another {library}')
        print(name, flush=True)

    def source(self, name):
        folder = self.work / name
        # The files and the result can lie inside the repository too.
        inside = {self.files, self.work.parent}
        shutil.copytree(ROOT, folder, ignore=lambda place, names: LEFT_OUT(place, names) | {name for name in names if pathlib.Path(place, name) in inside})
        for project in ('Live', 'Pictures', 'Speed', 'Helper'):
            replace(folder / f'tests/{project}/{project}.csproj',
                    (r'<ProjectReference Include="\.\./\.\./JSY\.Desktop\.(Wpf|Testing|Administrator)/[^"]*" ?/>', rf'<PackageReference Include="JSY.Desktop.\1" Version="[{self.build}]"/>'),
                    (r'\s*<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>', ''))
            (folder / f'tests/{project}/packages.lock.json').unlink()
        return folder

    def application(self, name, accent):
        self.dotnet('new', 'jsy-desktop', '-n', 'FolderGuard', '-o', self.work / name, '--title', 'Folder Guard', '--accent', accent, '--debug:custom-hive', self.work / 'hive')
        return self.work / name

    def checks(self):
        source = self.source('checks')
        for project in ('Live', 'Pictures', 'Speed'):
            self.compile(source / f'tests/{project}', project.lower())
        replace(source / 'tests/Helper/Helper.csproj', ('<RuntimeIdentifier>win-x64<', f'<RuntimeIdentifier>{self.runtime}<'))
        self.compile(source / 'tests/Helper', 'helper', single=True)
        with zipfile.ZipFile(self.files / f'JSY-Desktop-Gallery-{self.build}-{self.runtime}.zip') as gallery:
            gallery.extractall(self.work / 'unpacked')
        (self.work / 'unpacked/jsy-desktop-gallery').rename(self.out / 'gallery')
        made = self.application('new', 'Teal')
        self.compile(made / 'FolderGuard.Tests', 'template', 'build', '-r', self.runtime)
        shutil.copy(made / '.github/desktop.ps1', self.out)
        # An application can bring .NET with it by itself. Its tests, which take the one that is installed, still have to build beside it.
        replace(made / 'FolderGuard/FolderGuard.csproj', (r'<SelfContained>false<', '<SelfContained>true<'))
        self.dotnet('build', made / 'FolderGuard.Tests', '-c', 'Release', '-v', 'q', '-nologo', '-o', self.work / 'carried')
        print('an application that brings .NET, with its tests', flush=True)
        for script in ('complete.ps1', 'portable.ps1', 'ordinary.ps1'):
            shutil.copy(ROOT / 'tests' / script, self.out)

    def review(self):
        example, made = ROOT / 'tests/Review/App', self.application('example', 'Rust')  # The colour of the Gallery, because both are one set.
        app, tests = made / 'FolderGuard', made / 'FolderGuard.Tests'
        shutil.rmtree(app / 'Help')
        shutil.rmtree(app / 'Words')
        shutil.copytree(example / 'Help', app / 'Help')
        shutil.copytree(example / 'Words', app / 'Words')
        for file, place in (('MainWindow.cs', app), ('Guard.cs', app), ('Record.cs', tests), ('Tests.cs', tests / 'Program.cs')):
            shutil.copy(example / file, place)
        replace(app / 'Program.cs', (r'new MainWindow\(app\)', 'new MainWindow(app, new SampleGuard())'))
        replace(app / 'FolderGuard.csproj', (r'<AssemblyName>[^<]*', '<AssemblyName>FolderGuard'))
        self.compile(tests, 'review-app', 'build', '-r', self.runtime)
        pictures = self.source('gallery') / 'tests/Pictures'
        (pictures / 'Program.cs').unlink()
        shutil.copytree(ROOT / 'tests/Review/Gallery/Words', pictures / 'Words')
        replace(pictures / 'Pictures.csproj', (r'(<EmbeddedResource Include=")', r'\1Words/*.json;'))
        for file in (*(ROOT / 'tests/Review/Gallery').glob('*.cs'), example / 'Record.cs'):
            shutil.copy(file, pictures)
        # With a program file of its own, because Windows shows the icon of the program that runs in the title of a question.
        self.compile(pictures, 'review-gallery', 'build', '-r', self.runtime, '--no-self-contained')

    def pack(self, target):
        # An empty folder counts too, such as Data of the Gallery.
        files = sorted(path for path in self.out.rglob('*') if path.is_file() or not any(path.iterdir()))
        with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=4) as archive:
            for file in files:
                archive.write(file, file.relative_to(self.out))
        shutil.rmtree(self.out)
        print(f'{target.name}: {len(files)} files, {target.stat().st_size // 1_000_000} MB', flush=True)


def main():
    given = [argument for argument in sys.argv[1:] if argument != '--arm64']
    if len(given) not in (2, 3):
        raise SystemExit(__doc__)
    files, out, *packages = (pathlib.Path(argument).resolve() for argument in given)
    out.mkdir(parents=True, exist_ok=True)
    # Beside the result, because linked packages have to lie on the same disk.
    with tempfile.TemporaryDirectory(dir=out, prefix='work-') as work:
        kit = Kit(files, pathlib.Path(work), packages[0] if packages else None, 'win-arm64' if '--arm64' in sys.argv else 'win-x64')
        kit.checks()
        kit.pack(out / 'kit.zip')
        kit.review()
        kit.pack(out / 'review.zip')
        print(f'Everything uses {kit.build} with the library {kit.libraries["JSY.Desktop.Wpf"]}')


if __name__ == '__main__':
    main()
