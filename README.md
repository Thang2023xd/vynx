# Vynx

Vynx is a programming language designed for AI-authored agent programs. Its
small, readable syntax gives agents a consistent way to define tasks, tools,
and project code.

```text
tool clean_name(value):
    return text.lower(text.trim(value))

agent greet(name):
    say "Hello, " + clean_name(name)

greet("Vynx")
```

## Get started

The Windows installer includes the C# runtime and a compatibility engine based
on the earlier Vynx translator. The engines run without a separately installed
runtime. GitHub Actions packages the complete suite, including the PyPI bridge,
as `setup.exe`.

```powershell
cd path\to\your-project
& "path\to\vynx-suite\dist\vynx.exe" vm create
& "path\to\vynx-suite\dist\vix.exe" install requests
& "path\to\vynx-suite\dist\vynx.exe" vm run .vynxvm .\main.vx
```

VynxVM creates an isolated `.vynxvm` folder in the project. Vix installs PyPI
packages into that environment, and Vynx routes files using imports or syntax
outside the C# runtime's supported set to the compatibility engine. Both layers
read the same project packages.

## Commands

```text
vynx.exe run <file.vx> [arguments]
vynx.exe check <file.vx>
vynx.exe -c <code>
vynx.exe vm create [path]
vynx.exe vm info [path]
vynx.exe vm run <environment> <file.vx> [arguments]
vynx.exe vm install <environment> <package-source>
vix.exe install <package-name|folder|file.vxpkg>
vix.exe list
vix.exe uninstall <package-name>
vix.exe show <package-name>
vix.exe freeze
vix.exe pack <package-folder> [-o file.vxpkg]
```

Bare package names are resolved from PyPI. Vynx-native packages can also be
installed from folders with `Vynx.Package.json` and a `.vx` entry file, or from
`.vxpkg` archives. See [VIX.md](VIX.md) and [VENXVM.md](VENXVM.md).

## Older `.vx` files

The C# runtime handles the compact native syntax. The compatibility engine
handles earlier translator syntax and broader Python-compatible source, and
can import packages installed by Vix. Unsupported features of the host language
and platform-specific packages can still require changes to a project.

## Build

The C# executables can be built with the .NET 8 SDK using `build_all.bat`.
GitHub Actions also packages the compatibility engines and creates the full
Windows installer. See [BUILD_EXE.md](BUILD_EXE.md).

The project uses the MIT License except for the earlier Vynx compatibility
source, which retains its original license. Runtime notices are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

See [CONTRIBUTING.md](CONTRIBUTING.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md),
[SECURITY.md](SECURITY.md), and [SUPPORT.md](SUPPORT.md) for project policies.

## Continuous builds

GitHub Actions builds the Windows executables, compatibility engines and
`dist\setup.exe` on pushes and pull requests to `main`, then uploads a
`vynx-windows-x64` artifact. Pushing a `v*` tag also publishes `setup.exe` as a
GitHub Release asset.
