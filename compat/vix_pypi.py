"""PyPI bridge used by the Vix command line."""
from __future__ import annotations

import os
import re
import sys
from importlib import metadata
from pathlib import Path


def _pip_main(args: list[str]) -> int:
    try:
        from pip._internal.cli.main import main as pip_main
    except ImportError as exc:
        print(f"Vix: package engine is unavailable: {exc}", file=sys.stderr)
        return 1
    return int(pip_main(args) or 0)


def _target() -> Path:
    value = os.environ.get("VYNX_SITE_PACKAGES")
    if not value:
        raise RuntimeError("Vix did not receive a project environment")
    path = Path(value).resolve()
    path.mkdir(parents=True, exist_ok=True)
    return path


def _normalize(name: str) -> str:
    return re.sub(r"[-_.]+", "-", name).lower()


def _uninstall(target: Path, names: list[str]) -> int:
    yes = any(name in {"-y", "--yes"} for name in names)
    wanted = [_normalize(re.split(r"[<>=!~\[]", item, maxsplit=1)[0])
              for item in names if not item.startswith("-")]
    if not wanted:
        print("Usage: vix uninstall [-y] <package> [...]", file=sys.stderr)
        return 2

    found: dict[str, metadata.Distribution] = {}
    for dist in metadata.distributions(path=[str(target)]):
        name = dist.metadata.get("Name")
        if name and _normalize(name) in wanted:
            found[_normalize(name)] = dist
    missing = [name for name in wanted if name not in found]
    if missing:
        for name in missing:
            print(f"WARNING: Skipping {name} as it is not installed.")
        if not found:
            return 1

    selected = list(found.items())
    if not yes:
        names_text = ", ".join(dist.metadata.get("Name", key) for key, dist in selected)
        answer = input(f"Uninstall {names_text}? [y/N] ").strip().lower()
        if answer not in {"y", "yes"}:
            print("Canceled")
            return 1

    root = target.resolve()
    for normalized, dist in selected:
        removed = 0
        for item in dist.files or ():
            candidate = Path(dist.locate_file(item)).resolve()
            try:
                candidate.relative_to(root)
            except ValueError:
                continue
            if candidate.is_file() or candidate.is_symlink():
                candidate.unlink(missing_ok=True)
                removed += 1
            parent = candidate.parent
            while parent != root:
                try:
                    parent.rmdir()
                except OSError:
                    break
                parent = parent.parent
        print(f"Successfully uninstalled {dist.metadata.get('Name', normalized)} ({dist.version}) ({removed} files)")
    return 0


def main(argv: list[str] | None = None) -> int:
    args = list(sys.argv[1:] if argv is None else argv)
    if not args or args[0] in {"-h", "--help", "help"}:
        print("Vix - Vynx package manager")
        print("Usage: vix <install|uninstall|list|show|freeze|pip-command> [arguments]")
        print("Packages are resolved from PyPI by default.")
        return _pip_main(["--help"] if not args else ["--help", *args[1:]])

    if os.environ.get("VYNX_USE_ENV_PIP") == "1":
        return _pip_main(args)

    try:
        target = _target()
    except OSError as exc:
        print(f"Vix: {exc}", file=sys.stderr)
        return 1

    os.environ["PIP_DISABLE_PIP_VERSION_CHECK"] = "1"
    os.environ["PYTHONPATH"] = str(target) + os.pathsep + os.environ.get("PYTHONPATH", "")
    sys.path.insert(0, str(target))
    command, rest = args[0], args[1:]
    if command == "install":
        if not rest:
            print("Usage: vix install <package-spec> [...]", file=sys.stderr)
            return 2
        if any(value in {"--target", "-t"} for value in rest):
            print("Vix selects the project environment automatically; remove --target.", file=sys.stderr)
            return 2
        return _pip_main(["install", *rest, "--target", str(target), "--upgrade-strategy", "only-if-needed"])
    if command in {"remove", "uninstall"}:
        return _uninstall(target, rest)
    if command == "list":
        return _pip_main(["list", "--path", str(target), *rest])
    if command == "freeze":
        return _pip_main(["freeze", "--path", str(target), *rest])
    return _pip_main(args)


if __name__ == "__main__":
    raise SystemExit(main())
