import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from verify_release import ReleaseVerificationError, validate_release  # noqa: E402


class FakeResult:
    def __init__(self, returncode: int, stderr: str = "") -> None:
        self.returncode = returncode
        self.stderr = stderr


class VerifyReleaseTests(unittest.TestCase):
    def test_accepts_matching_stable_tag_and_branch(self) -> None:
        calls = []
        def runner(arguments, **kwargs):
            calls.append(arguments)
            return FakeResult(0)
        message = validate_release(
            "v10.0.0", "10.0.0", "efcore/10.0", "abc123", "origin/efcore/10.0", runner
        )
        self.assertIn("Release verification passed", message)
        self.assertEqual(["git", "merge-base", "--is-ancestor", "abc123", "origin/efcore/10.0"], calls[0])

    def assert_rejected(self, **arguments: str) -> None:
        with self.assertRaises(ReleaseVerificationError):
            validate_release(**arguments)

    def test_rejects_tag_or_version_mismatch(self) -> None:
        self.assert_rejected(tag="v10.0.1", version="10.0.0", branch="efcore/10.0")
        self.assert_rejected(tag="v10.0.0", version="10.0.1", branch="efcore/10.0")

    def test_rejects_non_stable_versions(self) -> None:
        for version in ("10.0.0-preview.1", "v10.0.0", "10.0", "10.0.0.0"):
            self.assert_rejected(tag=f"v{version}", version=version, branch="efcore/10.0")

    def test_rejects_wrong_branch(self) -> None:
        self.assert_rejected(tag="v10.0.0", version="10.0.0", branch="master")
        self.assert_rejected(tag="v10.0.0", version="10.0.0", branch="efcore/9.0")

    def test_rejects_commit_not_on_branch_or_git_failure(self) -> None:
        for result in (FakeResult(1), FakeResult(128, "git failed")):
            with self.subTest(result=result.returncode), self.assertRaises(ReleaseVerificationError):
                validate_release(
                    "v10.0.0", "10.0.0", "efcore/10.0", "abc123", "origin/efcore/10.0",
                    lambda *args, **kwargs: result,
                )


if __name__ == "__main__":
    unittest.main()
