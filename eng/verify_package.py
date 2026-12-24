#!/usr/bin/env python3
"""Verify the exact runtime contents and metadata of the Kingbase EF Core nupkg."""

from __future__ import annotations

import argparse
import re
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree

EXPECTED_ID = "Sharp.Kingbase.EntityFrameworkCore"
EXPECTED_VERSION = "8.0.0"
EXPECTED_TFM = "net8.0"
EXPECTED_DEPENDENCIES = {
    "KingbaseConnector": "0.2.1",
    "Microsoft.EntityFrameworkCore": "[8.0.0,9.0.0)",
    "Microsoft.EntityFrameworkCore.Relational": "[8.0.0,9.0.0)",
    "Microsoft.Extensions.Caching.Memory": "8.0.1",
}
MODES = ("PostgreSql", "Oracle", "MySql", "SqlServer")
SOURCE_REVISION = re.compile(r"^[0-9a-f]{40}$")


class PackageVerificationError(Exception):
    """Raised when the candidate package does not match the provider contract."""


def _require(condition: bool, message: str) -> None:
    if not condition:
        raise PackageVerificationError(message)


def validate_package(
    package_path: str | Path,
    expected_id: str = EXPECTED_ID,
    expected_version: str = EXPECTED_VERSION,
    expected_source_revision: str | None = None,
) -> str:
    path = Path(package_path)
    _require(path.is_file(), f"package not found: {path}")
    _require(path.suffix.lower() == ".nupkg", f"not a .nupkg file: {path}")
    if expected_source_revision is not None:
        _require(
            SOURCE_REVISION.fullmatch(expected_source_revision) is not None,
            f"invalid expected source revision: {expected_source_revision!r}",
        )

    try:
        archive = zipfile.ZipFile(path)
    except zipfile.BadZipFile as exception:
        raise PackageVerificationError(f"invalid zip package: {exception}") from exception

    with archive:
        _require(archive.testzip() is None, "package contains a corrupt zip entry")
        names = set(archive.namelist())
        nuspec_name = f"{expected_id}.nuspec"
        dll_name = f"lib/{EXPECTED_TFM}/Kingbase.EntityFrameworkCore.dll"
        xml_name = f"lib/{EXPECTED_TFM}/Kingbase.EntityFrameworkCore.xml"
        required = {
            "_rels/.rels",
            "[Content_Types].xml",
            nuspec_name,
            "README.md",
            dll_name,
            xml_name,
        }
        missing = sorted(required - names)
        _require(not missing, f"missing required package entries: {missing}")

        lib_entries = {name for name in names if name.startswith("lib/")}
        _require(
            lib_entries == {dll_name, xml_name},
            f"unexpected lib entries: {sorted(lib_entries - {dll_name, xml_name})}",
        )
        unexpected = sorted(
            name
            for name in names
            if name not in required
            and not (
                name.startswith("package/services/metadata/core-properties/")
                and name.endswith(".psmdcp")
            )
        )
        _require(not unexpected, f"unexpected package entries: {unexpected}")

        dll = archive.read(dll_name)
        xml = archive.read(xml_name)
        readme = archive.read("README.md").decode("utf-8")
        _require(dll.startswith(b"MZ"), "runtime assembly is not a PE file")
        _require(len(xml) > 100, "XML documentation file is empty")
        _require(
            b"KingbaseCompatibilityMode" in xml,
            "XML documentation does not describe the provider mode enum",
        )
        _require(
            "KingbaseCompatibilityMode" in readme
            and all(mode in readme for mode in MODES),
            "package README does not document the four explicit modes",
        )

        try:
            root = ElementTree.fromstring(archive.read(nuspec_name))
        except ElementTree.ParseError as exception:
            raise PackageVerificationError(f"invalid nuspec XML: {exception}") from exception
        namespace = root.tag.split("}", 1)[0] + "}" if root.tag.startswith("{") else ""
        metadata = root.find(f"{namespace}metadata")
        _require(metadata is not None, "nuspec has no metadata element")

        def text(name: str) -> str | None:
            element = metadata.find(f"{namespace}{name}")
            return element.text if element is not None else None

        _require(text("id") == expected_id, f"unexpected package id: {text('id')!r}")
        _require(
            text("version") == expected_version,
            f"unexpected package version: {text('version')!r}",
        )
        _require(text("readme") == "README.md", "nuspec must reference README.md")

        repository = metadata.find(f"{namespace}repository")
        actual_revision = repository.get("commit") if repository is not None else None
        if expected_source_revision is not None:
            _require(
                actual_revision == expected_source_revision,
                f"unexpected package source revision: {actual_revision!r} "
                f"(expected {expected_source_revision!r})",
            )

        groups = metadata.findall(
            f"{namespace}dependencies/{namespace}group"
        )
        direct = metadata.findall(
            f"{namespace}dependencies/{namespace}dependency"
        )
        if not groups and not direct:
            raise PackageVerificationError("nuspec has no dependency entries")
        if groups:
            _require(len(groups) == 1, "nuspec must contain one target-framework dependency group")
            _require(
                groups[0].get("targetFramework") == EXPECTED_TFM,
                f"unexpected dependency group TFM: {groups[0].get('targetFramework')!r}",
            )
            dependency_elements = groups[0].findall(f"{namespace}dependency")
        else:
            dependency_elements = direct

        dependencies = {
            element.get("id"): re.sub(r"\s+", "", element.get("version") or "")
            for element in dependency_elements
        }
        _require(
            dependencies == EXPECTED_DEPENDENCIES,
            f"unexpected dependencies: {dependencies}",
        )

    return (
        f"Package verification passed: {expected_id} {expected_version} "
        f"({EXPECTED_TFM}, {len(EXPECTED_DEPENDENCIES)} dependencies, {len(MODES)} modes)."
    )


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path)
    parser.add_argument("--id", default=EXPECTED_ID)
    parser.add_argument("--version", default=EXPECTED_VERSION)
    parser.add_argument(
        "--source-revision",
        help="Expected 40-character git commit recorded in nuspec repository metadata.",
    )
    arguments = parser.parse_args(argv)
    try:
        print(
            validate_package(
                arguments.package,
                arguments.id,
                arguments.version,
                arguments.source_revision,
            )
        )
    except PackageVerificationError as exception:
        print(f"Package verification failed: {exception}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
