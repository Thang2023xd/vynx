# Third-party notices

The C# runtime, Vix front end and project files are licensed under the MIT
License in `LICENSE`. The earlier Vynx translator source in `compat/` retains
its original terms in `compat/LEGACY-LICENSE.txt`.

The self-contained Windows applications include the .NET runtime. The full
runtime license and third-party component notices are provided in
`licenses/dotnet/` and copied into `dist/licenses/` by `build_all.bat`.

The compatibility layer bundles CPython from Python Build Standalone and pip.
The runtime license and pip's bundled dependency notices are copied into
`dist/licenses/Python/` by the Windows CI workflow. Vix itself retains the MIT
notice at `compat/VIX-LICENSE.txt`. The `uv` utility downloads the runtime for
CI packaging and is not included in the installer.

The Windows setup wizard is built with NSIS 3.13. Its terms are available from
the [official NSIS license page](https://nsis.sourceforge.io/License).
