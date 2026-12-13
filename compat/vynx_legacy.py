#!/usr/bin/env python3
"""Vynx: a Python-backed language, source converter, and interactive runtime.

Copyright (c) 2026 Vynx Project. All rights reserved.
"""
from __future__ import annotations

import argparse
import ast
import codeop
import importlib.abc
import importlib.util
import json
import os
import re
import sys
import traceback
from pathlib import Path
from types import ModuleType

_site_packages = os.environ.get("VYNX_SITE_PACKAGES")
if _site_packages and Path(_site_packages).is_dir():
    sys.path.insert(0, _site_packages)


class _VynxLoader(importlib.abc.Loader):
    def __init__(self, path: Path, is_package: bool):
        self.path = path
        self.is_package = is_package

    def create_module(self, spec):
        return None

    def exec_module(self, module):
        source = self.path.read_text(encoding="utf-8-sig")
        translated = compile_vynx(source, str(self.path))
        module.__file__ = str(self.path)
        exec(compile(translated, str(self.path), "exec"), module.__dict__)


class _VynxFinder(importlib.abc.MetaPathFinder):
    def find_spec(self, fullname, path=None, target=None):
        relative = Path(*fullname.split("."))
        roots = [Path(item) for item in os.environ.get("VYNX_NATIVE_PACKAGES", "").split(os.pathsep) if item]
        roots.append(Path.cwd())
        seen = set()
        for root in roots:
            try:
                root = root.resolve()
                if root in seen:
                    continue
                seen.add(root)
                module_file = root / relative.with_suffix(".vx")
                if module_file.is_file():
                    return importlib.util.spec_from_file_location(fullname, module_file, loader=_VynxLoader(module_file, False))
                package_dir = root / relative
                init_file = package_dir / "__init__.vx"
                entry_file = package_dir / "main.vx"
                manifest = package_dir / "Vynx.Package.json"
                if manifest.is_file():
                    try:
                        entry_name = json.loads(manifest.read_text(encoding="utf-8")).get("entry", "main.vx")
                        entry_file = package_dir / entry_name
                    except (OSError, ValueError, TypeError):
                        pass
                selected = init_file if init_file.is_file() else entry_file if entry_file.is_file() else None
                if selected is not None and selected.is_file():
                    return importlib.util.spec_from_file_location(
                        fullname, selected, loader=_VynxLoader(selected, True), submodule_search_locations=[str(package_dir)]
                    )
            except OSError:
                continue
        return None


_text_module = ModuleType("text")
_text_module.upper = lambda value: str(value).upper()
_text_module.lower = lambda value: str(value).lower()
_text_module.trim = lambda value: str(value).strip()
_text_module.split = lambda value, separator=None: str(value).split(separator)
_text_module.join = lambda values, separator="": str(separator).join(map(str, values))
_text_module.contains = lambda value, item: str(item) in str(value)
sys.modules.setdefault("text", _text_module)
sys.meta_path.insert(0, _VynxFinder())

VERSION = "0.5.1"
COPYRIGHT = "Copyright (c) 2026 Vynx Project. All rights reserved."


class VynxError(Exception):
    pass


def _convert_line(line: str, lineno: int = 1) -> str:
    if not line.strip() or line.lstrip().startswith("#"):
        return line
    indent = line[:len(line) - len(line.lstrip())]
    s = line.strip()
    m = re.fullmatch(r"say\s+(.+)", s)
    if m:
        return indent + "print(" + m.group(1) + ")"
    m = re.fullmatch(r"let\s+([A-Za-z_]\w*)\s*=\s*(.+)", s)
    if m:
        return indent + f"{m.group(1)} = {m.group(2)}"
    m = re.fullmatch(r"ask\s+([A-Za-z_]\w*)\s*=\s*(.+?)\s+as\s+(number|int|float|text|string)", s)
    if m:
        typ = {"number": "float", "int": "int", "float": "float", "text": "str", "string": "str"}[m.group(3)]
        return indent + f"{m.group(1)} = {typ}(input({m.group(2)}))"
    m = re.fullmatch(r"ask\s+([A-Za-z_]\w*)\s*=\s*(.+)", s)
    if m:
        return indent + f"{m.group(1)} = input({m.group(2)})"
    m = re.fullmatch(r"repeat\s+(.+?)\s+times\s*:", s)
    if m:
        return indent + f"for _vx_i in range(int({m.group(1)})):"
    m = re.fullmatch(r"use\s+([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)", s)
    if m:
        return indent + "import " + m.group(1)
    m = re.fullmatch(r"(?:func|agent|tool)\s+([A-Za-z_]\w*)\s*\((.*?)\)\s*:", s)
    if m:
        return indent + f"def {m.group(1)}({m.group(2)}):"
    return line


def compile_vynx(source: str, filename: str = "<string>") -> str:
    output = "\n".join(_convert_line(line, i) for i, line in enumerate(source.splitlines(), 1))
    if source.endswith("\n"):
        output += "\n"
    try:
        ast.parse(output, filename=filename)
    except SyntaxError as e:
        raise VynxError(f"{filename}:{e.lineno}:{e.offset}: {e.msg}") from e
    return output


def _py_line_to_vynx(line: str) -> str:
    if not line.strip() or line.lstrip().startswith("#"):
        return line
    indent = line[:len(line) - len(line.lstrip())]
    s = line.strip()
    m = re.fullmatch(r"print\((.*)\)", s)
    if m:
        return indent + "say " + m.group(1)
    m = re.fullmatch(r"import\s+([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)", s)
    if m:
        return indent + "use " + m.group(1)
    m = re.fullmatch(r"for\s+([A-Za-z_]\w*)\s+in\s+range\(int\((.+)\)\):", s)
    if m and m.group(1) == "_vx_i":
        return indent + "repeat " + m.group(2) + " times:"
    m = re.fullmatch(r"def\s+([A-Za-z_]\w*)\((.*?)\):", s)
    if m:
        return indent + f"func {m.group(1)}({m.group(2)}):"
    m = re.fullmatch(r"([A-Za-z_]\w*)\s*=\s*(?!=)(.+)", s)
    if m and not s.startswith(("if ", "while ", "elif ", "with ", "class ")):
        return indent + f"let {m.group(1)} = {m.group(2)}"
    return line


def convert_python(source: str, filename: str = "<string>") -> str:
    try:
        ast.parse(source, filename=filename)
    except SyntaxError as e:
        raise VynxError(f"{filename}:{e.lineno}:{e.offset}: {e.msg}") from e
    result = "\n".join(_py_line_to_vynx(line) for line in source.splitlines())
    return result + ("\n" if source.endswith("\n") else "")


def run_file(path: Path, output: Path | None = None, script_args: list[str] | None = None) -> int:
    try:
        source = path.read_text(encoding="utf-8-sig")
    except OSError as e:
        print(f"Vynx: {e}", file=sys.stderr)
        return 2
    try:
        py_source = compile_vynx(source, str(path))
        if output:
            output.write_text(py_source, encoding="utf-8")
            print(f"Compiled {path} -> {output}")
            return 0
        code = compile(py_source, str(path), "exec")
        if str(path.parent) not in sys.path:
            sys.path.insert(0, str(path.parent))
        sys.argv = [str(path), *(script_args or [])]
        namespace = {"__name__": "__main__", "__file__": str(path)}
        exec(code, namespace)
        return 0
    except VynxError as e:
        print(f"Vynx compile error: {e}", file=sys.stderr)
        return 2
    except SystemExit as e:
        return int(e.code) if isinstance(e.code, int) else 0
    except Exception:
        traceback.print_exc()
        return 1


def repl() -> int:
    """Interactive Vynx prompt; statements run in the same persistent namespace."""
    namespace = {"__name__": "__main__", "__file__": "<vynx-repl>"}
    buffer: list[str] = []
    print(f"Vynx {VERSION} interactive shell | {COPYRIGHT}")
    print("Type Vynx/Python-compatible statements; use exit() or Ctrl-Z then Enter to quit.")
    while True:
        try:
            line = input("... " if buffer else "vx> ")
        except EOFError:
            if buffer:
                print("\nVynx: incomplete input discarded", file=sys.stderr)
            print()
            return 0
        if not buffer and line.strip() in {"exit", "quit"}:
            return 0
        if not buffer and not line.strip():
            continue
        buffer.append(line)
        translated = "\n".join(_convert_line(item, i + 1) for i, item in enumerate(buffer))
        try:
            compiled = codeop.compile_command(translated, "<vynx-repl>", "exec")
        except (SyntaxError, OverflowError, ValueError) as e:
            print(f"Vynx syntax error: {e}", file=sys.stderr)
            buffer.clear()
            continue
        if compiled is None:
            continue
        try:
            exec(compiled, namespace)
        except SystemExit as e:
            if e.code not in (None, 0):
                print(f"SystemExit: {e.code}", file=sys.stderr)
        except Exception:
            traceback.print_exc()
        buffer.clear()


def main(argv=None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    # Keep VenxVM's argument parser in control of its own subcommands/options.
    if argv and argv[0] == "vm":
        from venxvm.core_integration import handle_vm_command
        return handle_vm_command(argv[1:])
    parser = argparse.ArgumentParser(prog="vynx", description="Vynx language runtime and Python converter")
    parser.add_argument("--version", action="version", version=f"Vynx {VERSION}\n{COPYRIGHT}")
    parser.add_argument("-c", "--command", help="execute Vynx code directly without creating a source file")
    sub = parser.add_subparsers(dest="cmd")
    r = sub.add_parser("run", help="compile and run a .vx file in memory")
    r.add_argument("source", type=Path)
    r.add_argument("script_args", nargs=argparse.REMAINDER)
    b = sub.add_parser("build", help="compile .vx into .py")
    b.add_argument("source", type=Path)
    b.add_argument("-o", "--output", type=Path)
    k = sub.add_parser("check", help="check Vynx/Python-compatible syntax")
    k.add_argument("source", type=Path)
    c = sub.add_parser("convert", help="convert Python source to Vynx syntax")
    c.add_argument("source", type=Path)
    c.add_argument("-o", "--output", type=Path)
    d = sub.add_parser("decompile", help="convert Vynx syntax back to Python source")
    d.add_argument("source", type=Path)
    d.add_argument("-o", "--output", type=Path)
    args = parser.parse_args(argv)
    try:
        if args.command is not None:
            compiled = compile(compile_vynx(args.command, "<command>"), "<command>", "exec")
            exec(compiled, {"__name__": "__main__", "__file__": "<command>"})
            return 0
        if args.cmd is None:
            return repl()
        if args.cmd == "run":
            return run_file(args.source, script_args=args.script_args)
        if args.cmd == "build":
            return run_file(args.source, args.output or args.source.with_suffix(".py"))
        if args.cmd == "check":
            compile_vynx(args.source.read_text(encoding="utf-8-sig"), str(args.source))
            print(f"Vynx: syntax is valid ({args.source})")
            return 0
        if args.cmd == "convert":
            src = args.source.read_text(encoding="utf-8-sig")
            result = convert_python(src, str(args.source))
            out = args.output or args.source.with_suffix(".vx")
            out.write_text(result, encoding="utf-8")
            print(f"Converted {args.source} -> {out}")
            return 0
        if args.cmd == "decompile":
            src = args.source.read_text(encoding="utf-8-sig")
            result = compile_vynx(src, str(args.source))
            out = args.output or args.source.with_suffix(".py")
            out.write_text(result, encoding="utf-8")
            print(f"Converted {args.source} -> {out}")
            return 0
    except (OSError, VynxError) as e:
        print(f"Vynx: {e}", file=sys.stderr)
        return 2
    except Exception:
        traceback.print_exc()
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
