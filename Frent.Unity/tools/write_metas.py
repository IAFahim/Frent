#!/usr/bin/env python3
"""Writes the .meta files the two Unity packages lack, so that every checkout has the same asset GUIDs.

A new file's GUID is the MD5 of "<package>/<path in the package>". Existing .meta files are never touched, whoever wrote
them. Folders that Unity does not import (names ending in ~ or starting with .) and the DLLs that build-plugins.sh copies
are skipped.

    python3 Frent.Unity/tools/write_metas.py          write the missing ones
    python3 Frent.Unity/tools/write_metas.py --check  exit 1 when one is missing or has no asset any more
"""
import hashlib
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
TAIL = "  externalObjects: {}\n%s  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
SCRIPT = "  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n"
IMPORTERS = {
    ".cs": ("MonoImporter", SCRIPT),
    ".asmdef": ("AssemblyDefinitionImporter", ""),
    ".asmref": ("AssemblyDefinitionReferenceImporter", ""),
    ".md": ("TextScriptImporter", ""),
}


def skipped(path):
    return any(part.endswith("~") or part.startswith(".") for part in path.parts) or path.suffix == ".dll"


def meta(package, path):
    relative = path.relative_to(package).as_posix()
    guid = hashlib.md5(f"{package.name}/{relative}".encode()).hexdigest()
    head = f"fileFormatVersion: 2\nguid: {guid}\n"
    if path.is_dir():
        return head + "folderAsset: yes\nDefaultImporter:\n" + TAIL % ""
    if path.name == "package.json":
        return head + "PackageManifestImporter:\n" + TAIL % ""
    importer, extra = IMPORTERS.get(path.suffix, ("DefaultImporter", ""))
    return head + importer + ":\n" + TAIL % extra


def main():
    check = "--check" in sys.argv[1:]
    problems = 0
    for package in sorted(p for p in ROOT.glob("com.frent.*") if p.is_dir()):
        for path in sorted(package.rglob("*")):
            if skipped(path.relative_to(package)):
                continue
            if path.suffix == ".meta":
                asset = path.with_suffix("")
                if not asset.exists() and asset.suffix != ".dll":
                    print("no asset for", path.relative_to(ROOT))
                    problems += 1
                continue
            target = path.with_name(path.name + ".meta")
            if target.exists():
                continue
            problems += check
            print("missing" if check else "wrote", target.relative_to(ROOT))
            if not check:
                target.write_text(meta(package, path), newline="\n")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
