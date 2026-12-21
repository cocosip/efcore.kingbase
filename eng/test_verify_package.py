import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from verify_package import (  # noqa: E402
    EXPECTED_ID,
    EXPECTED_VERSION,
    PackageVerificationError,
    validate_package,
)


def nuspec(version: str = EXPECTED_VERSION, extra: str = "", dependency: str | None = None) -> str:
    dependencies = dependency if dependency is not None else """
        <dependency id="KingbaseConnector" version="[0.2.0,0.3.0)" />
        <dependency id="Microsoft.EntityFrameworkCore" version="[10.0.0,11.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Relational" version="[10.0.0,11.0.0)" />"""
    return f"""<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>{EXPECTED_ID}</id>
    <version>{version}</version>
    <readme>README.md</readme>
    <dependencies>
      <group targetFramework="net10.0">{dependencies}{extra}</group>
    </dependencies>
  </metadata>
</package>"""


README = "KingbaseCompatibilityMode: PostgreSql Oracle MySql SqlServer"


def write_package(path: Path, **overrides: str | None) -> Path:
    entries = {
        "_rels/.rels": b"<Relationships />",
        "[Content_Types].xml": b"<Types />",
        f"{EXPECTED_ID}.nuspec": nuspec(**{k: v for k, v in overrides.items() if k in ("version", "extra", "dependency")}).encode(),
        "README.md": overrides.get("readme", README).encode(),
        "lib/net10.0/Kingbase.EntityFrameworkCore.dll": b"MZ" + b"\0" * 64,
        "lib/net10.0/Kingbase.EntityFrameworkCore.xml": (
            overrides.get("xml") or "<doc>KingbaseCompatibilityMode " + "x" * 120 + "</doc>"
        ).encode(),
        "package/services/metadata/core-properties/core.psmdcp": b"<core />",
    }
    for key, value in overrides.items():
        if key.startswith("extra_file:"):
            entries[key.split(":", 1)[1]] = value.encode() if isinstance(value, str) else value
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as archive:
        for name, data in entries.items():
            archive.writestr(name, data)
    return path


class VerifyPackageTests(unittest.TestCase):
    def test_accepts_contract_package(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            package = write_package(Path(directory) / "candidate.nupkg")
            self.assertIn("Package verification passed", validate_package(package))

    def assert_rejected(self, path: Path, fragment: str) -> None:
        with self.assertRaises(PackageVerificationError) as raised:
            validate_package(path)
        self.assertIn(fragment, str(raised.exception))

    def test_rejects_version_mismatch(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            self.assert_rejected(write_package(Path(directory) / "bad.nupkg", version="10.0.1"), "version")

    def test_rejects_design_dependency(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            bad_dependency = """
        <dependency id="KingbaseConnector" version="[0.2.0,0.3.0)" />
        <dependency id="Microsoft.EntityFrameworkCore" version="[10.0.0,11.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Relational" version="[10.0.0,11.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Design" version="[10.0.0,11.0.0)" />"""
            self.assert_rejected(
                write_package(Path(directory) / "bad.nupkg", dependency=bad_dependency),
                "dependencies",
            )

    def test_rejects_unexpected_runtimeconfig(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            package = write_package(
                Path(directory) / "bad.nupkg",
                **{"extra_file:lib/net10.0/Kingbase.EntityFrameworkCore.runtimeconfig.json": "{}"},
            )
            self.assert_rejected(package, "unexpected lib entries")

    def test_rejects_missing_readme(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            package = write_package(Path(directory) / "bad.nupkg")
            with zipfile.ZipFile(package) as archive:
                entries = {name: archive.read(name) for name in archive.namelist() if name != "README.md"}
            with zipfile.ZipFile(package, "w", zipfile.ZIP_DEFLATED) as archive:
                for name, data in entries.items():
                    archive.writestr(name, data)
            self.assert_rejected(package, "missing required package entries")

    def test_rejects_wrong_corrupt_or_missing_package(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            missing = Path(directory) / "missing.nupkg"
            self.assert_rejected(missing, "package not found")
            corrupt = Path(directory) / "corrupt.nupkg"
            corrupt.write_bytes(b"not a zip")
            self.assert_rejected(corrupt, "invalid zip package")


if __name__ == "__main__":
    unittest.main()
