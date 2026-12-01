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
RUN_LINE = re.compile(r"^(?P<indent>\s*)(?:-\s+)?run:\s*(?P<command>\S.*?)\s*$")
BLOCK_SCALAR = re.compile(r"^(?P<style>[|>])[+-]?$")
FENCE = re.compile(r"^\s*```")


def normalize(text: str) -> str:
    return " ".join(text.split())


def parse_run_commands(workflow: str) -> list[str]:
    """Return every shell command in the workflow's `run:` steps.

    Handles same-line commands and block scalars: `|` yields one command per
    line, and `>` folds its lines into a single command.
    """
    lines = workflow.splitlines()
    commands: list[str] = []
    index = 0
    while index < len(lines):
        match = RUN_LINE.match(lines[index])
        index += 1
        if not match:
            continue
        block = BLOCK_SCALAR.match(match.group("command"))
        if not block:
            commands.append(match.group("command"))
            continue
        key_column = match.group(0).index("run:")
        body: list[str] = []
        while index < len(lines) and (
            not lines[index].strip() or len(lines[index]) - len(lines[index].lstrip()) > key_column
        ):
            if lines[index].strip():
                body.append(lines[index].strip())
            index += 1
        if block.group("style") == ">":
            commands.append(" ".join(body))
        else:
            commands.extend(body)
    return commands


def documented_commands(guide: str) -> set[str]:
    """Return the normalized lines inside fenced code blocks of the guide."""
    documented: set[str] = set()
    inside = False
    for line in guide.splitlines():
        if FENCE.match(line):
            inside = not inside
        elif inside and line.strip():
            documented.add(normalize(line))
    return documented


def ci_commands() -> list[str]:
    return parse_run_commands(CI_PATH.read_text(encoding="utf-8"))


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
        documented = documented_commands(GUIDE_PATH.read_text(encoding="utf-8"))
        for command in ci_commands():
            with self.subTest(command=command):
                self.assertIn(
                    normalize(command),
                    documented,
                    f"CONTRIBUTING.md has no code-block line for CI command: {command}",
                )

    def test_guide_names_every_app_and_service(self) -> None:
        for directory in component_directories():
            with self.subTest(directory=directory):
                self.assertIn(directory, self.guide, f"CONTRIBUTING.md does not mention {directory}")

    def test_guide_links_the_roadmap_status(self) -> None:
        self.assertIn("docs/ROADMAP_STATUS.md", self.guide, "CONTRIBUTING.md must link docs/ROADMAP_STATUS.md")


class DriftCheckParserTests(unittest.TestCase):
    def test_block_scalar_run_steps_yield_each_command(self) -> None:
        workflow = "\n".join(
            [
                "    steps:",
                "      - run: npm ci",
                "      - run: |",
                "          make lint",
                "          make vet",
                "      - name: folded",
                "        run: >-",
                "          go test",
                "          ./...",
                "      - uses: actions/checkout@v4",
            ]
        )
        self.assertEqual(parse_run_commands(workflow), ["npm ci", "make lint", "make vet", "go test ./..."])

    def test_only_whole_fenced_lines_count_as_documented(self) -> None:
        guide = "\n".join(
            [
                "Run `npm test` in prose | table | cell |",
                "```sh",
                "python -m pytest services/ai/tests",
                "```",
            ]
        )
        documented = documented_commands(guide)
        self.assertIn("python -m pytest services/ai/tests", documented)
        self.assertNotIn("python -m pytest", documented)
        self.assertNotIn("npm test", documented)
        self.assertNotIn("|", documented)


if __name__ == "__main__":
    unittest.main()
