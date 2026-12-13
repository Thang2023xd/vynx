# Vix package manager

Vix resolves regular package names from PyPI and installs them into the current
project's `.vynxvm` environment. Use familiar commands:

```powershell
vix install requests
vix install save-thread-result==0.1.1.post1
vix list
vix show requests
vix uninstall requests
vix freeze
```

Requirements files and pip install options are passed through:

```powershell
vix install -r requirements.txt
vix install "httpx>=0.27"
```

Installed packages are available through the compatibility engine, which
understands the earlier translator syntax and imports. For example:

```text
from save_thread_result import ThreadWithResult

func add(left, right):
    return left + right

worker = ThreadWithResult(target=add, args=(20, 22), kwargs={})
worker.start()
worker.join()
print(worker.result)
```

Vynx-native packages are also supported. A package folder contains an entry
file such as `main.vx`; Vix can create the manifest while packing, or you can
add `Vynx.Package.json` yourself:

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
with `VYNX_ENV` or `--env <path>`. Packages installed there are available to
`vynx run` from that project and to `vynx vm run` with an explicit environment.
