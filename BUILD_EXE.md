# Build the suite

1. Install the .NET 8 SDK on Windows.
2. Run `build_all.bat` from this folder to build the C# executables.
3. GitHub Actions builds the compatibility engines, adds their notices, and creates the complete setup package.

The runtime applications are single-file executables and do not need a build
toolchain on the computer where they run.

To make the Windows setup wizard locally, assemble a Python Build Standalone
runtime into `dist\internal\runtime`, copy `compat\vynx_legacy.py` and
`compat\vix_pypi.py` into `dist\internal`, install NSIS 3.13, and then run:

```powershell
Set-Location installer
makensis /DAppVersion=0.7.0 vynx.nsi
```

This writes `dist\setup.exe`. GitHub Actions builds the same installer for each
push and attaches it to releases created from `v*` tags.
