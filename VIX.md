# Vix packages

Vix installs Vynx-native packages from the built-in catalog, a local folder, a
`.vxpkg` archive, or an HTTPS URL ending in `.vxpkg`.

The first compatibility package in the catalog is `save-thread-result`:

```powershell
vix install save-thread-result
```

It provides `ThreadWithResult`, which runs a Vynx function on a background
thread and exposes its return value through `.result`. The old import style is
supported:

```text
from save_thread_result import ThreadWithResult

func add(left, right):
    return left + right

worker = ThreadWithResult(target=add, args=(20, 22), kwargs={})
worker.start()
worker.join()
say worker.result
```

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
vix uninstall text-tools
```

Vix uses `.vynxvm` in the current project by default. Select another environment
with `VYNX_ENV` or `--env <path>`. Installed modules are available to
`vynx run` from that project or to `vynx vm run` with an explicit environment.
