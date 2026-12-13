# Contributing

Bug reports, documentation improvements, language examples, and code changes
are welcome. For a large change, open an issue first so its scope can be agreed
on before implementation.

## Pull requests

1. Fork the repository and create a focused branch.
2. Keep changes limited to one topic and update documentation when behavior or
   commands change.
3. Describe the reason for the change, its user-visible effect, and how you
   checked it.
4. Link any related issue and include examples for language syntax changes.

## Building

The runtime targets .NET 8. On Windows, run `build_all.bat` to build both
self-contained executables. For a compile-only check, run:

```powershell
dotnet build Vynx.csproj -c Release
```

Do not commit generated `bin`, `obj`, `build`, or `dist` output unless a change
explicitly concerns a published binary. Keep package examples small and avoid
including credentials or private data.

By contributing, you agree that your contribution is provided under the
repository's MIT License.
