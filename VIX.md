# Vix package format

Vix installs project packages from a local folder, a `.vxpkg` archive, or an
HTTPS URL ending in `.vxpkg`.

A package folder contains an entry file such as `main.vx`. Vix can create the
manifest while packing, or you can add `Vynx.Package.json` yourself:

```json
{
  "name": "text-tools",
  "version": "1.0.0",
  "entry": "main.vx"
}
```

```powershell
vix pack .\examples\text-tools -o .\text-tools.vxpkg
vix install .\text-tools.vxpkg
vix list
vix remove text-tools
```

Vix uses `.vynxvm` in the current project by default. Select another environment
with `VYNX_ENV` or `--env <path>`.
