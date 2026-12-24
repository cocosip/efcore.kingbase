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

SOURCE_REVISION = "a" * 40


def nuspec(
    version: str = EXPECTED_VERSION,
    extra: str = "",
    dependency: str | None = None,
    revision: str | None = SOURCE_REVISION,
) -> str:
    dependencies = dependency if dependency is not None else """
        <dependency id="KingbaseConnector" version="0.2.1" />
        <dependency id="Microsoft.EntityFrameworkCore" version="[8.0.0,9.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Relational" version="[8.0.0,9.0.0)" />
        <dependency id="Microsoft.Extensions.Caching.Memory" version="8.0.1" />"""
    repository = f'<repository type="git" commit="{revision}" />' if revision is not None else ""
    return f"""<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>{EXPECTED_ID}</id>
    <version>{version}</version>
    <readme>README.md</readme>
    {repository}
    <dependencies>
      <group targetFramework="net8.0">{dependencies}{extra}</group>
    </dependencies>
  </metadata>
</package>"""


README = "KingbaseCompatibilityMode: PostgreSql Oracle MySql SqlServer"


def write_package(path: Path, **overrides: str | None) -> Path:
    nuspec_overrides = {
        key: value
        for key, value in overrides.items()
        if key in ("version", "extra", "dependency", "revision")
    }
    entries = {
        "_rels/.rels": b"<Relationships />",
        "[Content_Types].xml": b"<Types />",
        f"{EXPECTED_ID}.nuspec": nuspec(**nuspec_overrides).encode(),
        "README.md": overrides.get("readme", README).encode(),
        "lib/net8.0/Kingbase.EntityFrameworkCore.dll": b"MZ" + b"\0" * 64,
        "lib/net8.0/Kingbase.EntityFrameworkCore.xml": (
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
            self.assertIn(
                "Package verification passed",
                validate_package(package, expected_source_revision=SOURCE_REVISION),
            )

    def test_accepts_ci_version_with_matching_source_revision(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            package = write_package(
                Path(directory) / "candidate.nupkg",
                version=f"{EXPECTED_VERSION}-ci.42.1",
            )
            self.assertIn(
                "Package verification passed",
                validate_package(
                    package,
                    expected_version=f"{EXPECTED_VERSION}-ci.42.1",
                    expected_source_revision=SOURCE_REVISION,
                ),
            )

    def assert_rejected(self, path: Path, fragment: str) -> None:
        with self.assertRaises(PackageVerificationError) as raised:
            validate_package(path)
        self.assertIn(fragment, str(raised.exception))

    def test_rejects_version_mismatch(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            self.assert_rejected(write_package(Path(directory) / "bad.nupkg", version="8.0.1"), "version")

    def test_rejects_source_revision_mismatch_missing_or_malformed(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            wrong = write_package(Path(directory) / "wrong.nupkg", revision="b" * 40)
            with self.assertRaises(PackageVerificationError) as raised:
                validate_package(wrong, expected_source_revision=SOURCE_REVISION)
            self.assertIn("source revision", str(raised.exception))
            missing = write_package(Path(directory) / "missing.nupkg", revision=None)
            with self.assertRaises(PackageVerificationError) as raised:
                validate_package(missing, expected_source_revision=SOURCE_REVISION)
            self.assertIn("source revision", str(raised.exception))
            good = write_package(Path(directory) / "good.nupkg")
            with self.assertRaises(PackageVerificationError) as raised:
                validate_package(good, expected_source_revision="not-a-commit")
            self.assertIn("invalid expected source revision", str(raised.exception))

    def test_rejects_design_dependency(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            bad_dependency = """
        <dependency id="KingbaseConnector" version="0.2.1" />
        <dependency id="Microsoft.EntityFrameworkCore" version="[8.0.0,9.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Relational" version="[8.0.0,9.0.0)" />
        <dependency id="Microsoft.EntityFrameworkCore.Design" version="[8.0.0,9.0.0)" />"""
            self.assert_rejected(
                write_package(Path(directory) / "bad.nupkg", dependency=bad_dependency),
                "dependencies",
            )

    def test_rejects_unexpected_runtimeconfig(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            package = write_package(
                Path(directory) / "bad.nupkg",
                **{"extra_file:lib/net8.0/Kingbase.EntityFrameworkCore.runtimeconfig.json": "{}"},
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
