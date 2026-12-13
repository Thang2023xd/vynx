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

The repository includes self-contained Windows applications in `dist` after
running `build_all.bat`. The applications do not need the SDK on the target
computer.

```powershell
cd path\to\your-project
& "path\to\vynx-suite\dist\vynx.exe" vm create
& "path\to\vynx-suite\dist\vix.exe" list
& "path\to\vynx-suite\dist\vynx.exe" vm run .vynxvm .\main.vx
```

VynxVM creates an isolated `.vynxvm` folder in the project. Vix manages Vynx
packages in that same environment.

## Commands

```text
vynx.exe run <file.vx> [arguments]
vynx.exe check <file.vx>
vynx.exe -c <code>
vynx.exe vm create [path]
vynx.exe vm info [path]
vynx.exe vm run <environment> <file.vx> [arguments]
vynx.exe vm install <environment> <package-source>
vix.exe install <folder|file.vxpkg|https-url>
vix.exe list
vix.exe remove <package-name>
vix.exe pack <package-folder> [-o file.vxpkg]
```

Vix packages are folders with `Vynx.Package.json` and a `.vx` entry file, or
`.vxpkg` archives. See [VIX.md](VIX.md) and [VENXVM.md](VENXVM.md).

## Build

On Windows with the .NET 8 SDK, run `build_all.bat`. It builds `vynx.exe` and
`vix.exe` as self-contained single files with separate icons, then copies the
required .NET notices into `dist\licenses`. See [BUILD_EXE.md](BUILD_EXE.md).

The project uses the MIT License. Third-party runtime notices are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
