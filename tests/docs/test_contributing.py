"""Keep CONTRIBUTING.md in step with CI and the repository layout.

A contributor guide that lists stale commands is worse than none, so these
checks fail when CI gains a command or the repo gains a service that the guide
does not mention.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GUIDE_PATH = ROOT / "CONTRIBUTING.md"
CI_PATH = ROOT / ".github" / "workflows" / "ci.yml"
RUN_LINE = re.compile(r"^\s*-?\s*run:\s*(?P<command>\S.*?)\s*$")


def normalize(text: str) -> str:
    return " ".join(text.split())


def ci_commands() -> list[str]:
    commands = []
    for line in CI_PATH.read_text(encoding="utf-8").splitlines():
        match = RUN_LINE.match(line)
        if match:
            commands.append(match.group("command"))
    return commands


def component_directories() -> list[str]:
    return sorted(
        f"{parent}/{path.name}/"
        for parent in ("apps", "services")
        for path in (ROOT / parent).iterdir()
        if path.is_dir()
    )


class ContributingGuideTests(unittest.TestCase):
    longMessage = False

    def setUp(self) -> None:
        self.assertTrue(GUIDE_PATH.is_file(), "CONTRIBUTING.md must exist at the repository root")
        self.guide = normalize(GUIDE_PATH.read_text(encoding="utf-8"))

    def test_ci_commands_are_parsed(self) -> None:
        # Guards the parser itself: an empty list would make the next test pass vacuously.
        self.assertGreaterEqual(len(ci_commands()), 10)

    def test_guide_documents_every_ci_command(self) -> None:
        for command in ci_commands():
            with self.subTest(command=command):
                self.assertIn(
                    normalize(command), self.guide, f"CONTRIBUTING.md does not list CI command: {command}"
                )

    def test_guide_names_every_app_and_service(self) -> None:
        for directory in component_directories():
            with self.subTest(directory=directory):
                self.assertIn(directory, self.guide, f"CONTRIBUTING.md does not mention {directory}")

    def test_guide_links_the_roadmap_status(self) -> None:
        self.assertIn("docs/ROADMAP_STATUS.md", self.guide, "CONTRIBUTING.md must link docs/ROADMAP_STATUS.md")


if __name__ == "__main__":
    unittest.main()
