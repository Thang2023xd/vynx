# Build the suite

1. Install the .NET 8 SDK on Windows.
2. Run `build_all.bat` from this folder.
3. The two self-contained applications and legal notices are written to `dist`.

The runtime applications are single-file executables and do not need a build
toolchain on the computer where they run.

To make the Windows setup wizard locally, install NSIS 3.13, build the
executables first, then run:

```powershell
makensis /DAppVersion=0.6.0 installer\vynx.nsi
```

This writes `dist\setup.exe`. GitHub Actions builds the same installer for each
push and attaches it to releases created from `v*` tags.
