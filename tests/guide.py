#!/usr/bin/env python3
"""Compile every example of Guide.md against the library beside it. Usage: guide.py FOLDER

FOLDER is new or empty, outside the repository. A short example goes into a method that has the names the guide uses.
Compiling writes bin and obj, so run this in a copy of the repository.
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
PROJECT = '''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <OutputType>WinExe</OutputType>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
    <!-- An example can leave out what it does not use. -->
    <NoWarn>CS0168;CS0219;CS8321;CS8618;CS8892</NoWarn>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include="{library}"/></ItemGroup>
</Project>
'''
SHORT = '''using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;
public class Short
{{
    private readonly SidePanel details = new();
    private readonly Button tryKey = new(), unload = new(), reviewButton = new(), open = new();
    private readonly PasswordBox password = new();
    private readonly AppStarted app = null!;
    private readonly AppShell shell = null!;
    private readonly StackPanel Details = new(), Steps = new();
    private readonly RowState state = new();
    private readonly string[] selected = ["a"], matching = ["a"];
    private IEnumerable<Control> Vaults() => [];
{methods}}}
'''
PAGE = '''<UserControl x:Class="Page" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:j="clr-namespace:Jsy.Desktop;assembly=JSY.Desktop.Wpf">
  <UserControl.Resources><ResourceDictionary Source="/JSY.Desktop.Wpf;component/Controls.xaml"/></UserControl.Resources>
{page}</UserControl>
'''


def main():
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    folder = pathlib.Path(sys.argv[1]).resolve()
    if folder.exists() and any(folder.iterdir()):
        raise SystemExit(f'{folder} is not empty')
    folder.mkdir(parents=True, exist_ok=True)
    guide = (ROOT / 'Guide.md').read_text(encoding='utf-8')
    code = re.findall(r'```csharp\n(.*?)```', guide, re.S)
    pages = [page for page in re.findall(r'```xml\n(.*?)```', guide, re.S) if 'j:' in page]
    whole = [example for example in code if example.startswith('using ')]
    short = [example for example in code if not example.startswith('using ')]
    (folder / 'Guide.csproj').write_text(PROJECT.format(library=ROOT / 'JSY.Desktop.Wpf/JSY.Desktop.Wpf.csproj'), encoding='utf-8')
    for i, example in enumerate(whole):
        (folder / f'Whole{i}.cs').write_text(example, encoding='utf-8')
    methods = ''.join(f'    async Task Example{i}()\n    {{\n        await Task.Yield();\n{example}\n    }}\n' for i, example in enumerate(short))
    (folder / 'Short.cs').write_text(SHORT.format(methods=methods), encoding='utf-8')
    if pages:
        (folder / 'Page.xaml').write_text(PAGE.format(page=pages[0]), encoding='utf-8')
    print(f'{len(whole)} whole and {len(short)} short examples', flush=True)
    raise SystemExit(subprocess.run(['dotnet', 'build', str(folder), '-c', 'Release', '-v', 'q', '-nologo'], stdin=subprocess.DEVNULL).returncode)


if __name__ == '__main__':
    main()
