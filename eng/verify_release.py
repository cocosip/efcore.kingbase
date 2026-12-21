#!/usr/bin/env python3
"""Validate stable release tag, manifest version, branch and commit ancestry."""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path
from typing import Callable

STABLE_VERSION = re.compile(r"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$")


class ReleaseVerificationError(Exception):
    """Raised when a release tag does not meet the stable branch contract."""


def validate_release(
    tag: str,
    version: str,
    branch: str,
    commit: str | None = None,
    branch_ref: str | None = None,
    runner: Callable[..., subprocess.CompletedProcess[str]] = subprocess.run,
) -> str:
    if not STABLE_VERSION.fullmatch(version):
        raise ReleaseVerificationError(f"Version '{version}' is not stable SemVer.")
    expected_tag = f"v{version}"
    if tag != expected_tag:
        raise ReleaseVerificationError(f"Tag '{tag}' does not match v{version}.")
    major = version.split(".", 1)[0]
    expected_branch = f"efcore/{major}.0"
    if branch != expected_branch:
        raise ReleaseVerificationError(
            f"Branch '{branch}' does not own stable version {version}; expected '{expected_branch}'."
        )
    if (commit is None) != (branch_ref is None):
        raise ReleaseVerificationError("Both --commit and --branch-ref are required for ancestry verification.")
    if commit is not None and branch_ref is not None:
        result = runner(
            ["git", "merge-base", "--is-ancestor", commit, branch_ref],
            capture_output=True,
            text=True,
        )
        if result.returncode == 1:
            raise ReleaseVerificationError(
                f"Tagged commit '{commit}' is not an ancestor of '{branch_ref}'."
            )
        if result.returncode != 0:
            raise ReleaseVerificationError(
                f"Could not verify commit ancestry against '{branch_ref}': {result.stderr.strip()}"
            )
    return f"Release verification passed: {tag}, {branch}."


def manifest_version(repository_root: Path) -> str:
    props = repository_root / "Directory.Build.props"
    match = re.search(r"<Version>([^<]+)</Version>", props.read_text(encoding="utf-8"))
    if match is None:
        raise ReleaseVerificationError(f"No <Version> found in {props}.")
    return match.group(1).strip()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--version")
    parser.add_argument("--branch", required=True)
    parser.add_argument("--commit")
    parser.add_argument("--branch-ref")
    arguments = parser.parse_args(argv)
    try:
        version = arguments.version or manifest_version(Path(__file__).resolve().parents[1])
        print(
            validate_release(
                arguments.tag,
                version,
                arguments.branch,
                arguments.commit,
                arguments.branch_ref,
            )
        )
    except ReleaseVerificationError as exception:
        print(f"Release verification failed: {exception}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
