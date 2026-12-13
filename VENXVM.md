# VenxVM

VenxVM is built into `vynx.exe`. Each project uses an isolated `.vynxvm`
environment containing Vynx packages and packages installed by Vix.

```powershell
vynx.exe vm create
vynx.exe vm info
vynx.exe vm install .vynxvm .\packages\helper
vynx.exe vm run .vynxvm .\main.vx
```

The environment can be named explicitly with `vm create <path>`. Use that same
path with `vm run` and Vix's `--env` option. A regular `vynx run file.vx` uses
`.vynxvm` in the current project automatically when that environment exists.
