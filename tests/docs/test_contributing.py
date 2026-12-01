"""Keep CONTRIBUTING.md in step with CI and the repository layout.

A contributor guide that lists stale commands is worse than none, so these
checks fail when CI gains a command or the repo gains a service that the guide
does not mention.
"""

import re
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]
GUIDE_PATH = ROOT / "CONTRIBUTING.md"
CI_PATH = ROOT / ".github" / "workflows" / "ci.yml"
OPENING_FENCE = re.compile(r"^ {0,3}(?P<fence>`{3,}|~{3,})")


def normalize(text: str) -> str:
    return " ".join(text.split())


def parse_run_commands(workflow: str) -> list[str]:
    """Return every shell command in the workflow's `steps[].run` values.

    The workflow is parsed as YAML, so comments, quoting, and block scalars
    follow YAML rules. A multi-line `run` yields one command per line; a
    folded (`>`) scalar has already been joined into one line by YAML.
    """
    document = yaml.safe_load(workflow) or {}
    commands: list[str] = []
    for job in (document.get("jobs") or {}).values():
        for step in (job or {}).get("steps") or []:
            run = step.get("run") if isinstance(step, dict) else None
            if isinstance(run, str):
                commands.extend(line.strip() for line in run.splitlines() if line.strip())
    return commands


def documented_commands(guide: str) -> set[str]:
    """Return the normalized lines inside fenced code blocks of the guide.

    Follows CommonMark fences: a block opened by N backticks or tildes closes
    only on a line of at least N of the same character and nothing else.
    """
    documented: set[str] = set()
    open_fence: str | None = None
    for line in guide.splitlines():
        if open_fence is None:
            match = OPENING_FENCE.match(line)
            if match:
                open_fence = match.group("fence")
            continue
        closing = re.fullmatch(r" {0,3}(?P<fence>`+|~+)\s*", line)
        if closing and closing.group("fence")[0] == open_fence[0] and len(closing.group("fence")) >= len(open_fence):
            open_fence = None
        elif line.strip():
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
                "jobs:",
                "  web:",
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

    def test_yaml_comments_are_not_part_of_the_command(self) -> None:
        workflow = "\n".join(
            [
                "jobs:",
                "  gateway:",
                "    steps:",
                "      - run: go test ./... # run gateway tests",
                "      - run: 'echo \"#not-a-comment\"'",
            ]
        )
        self.assertEqual(parse_run_commands(workflow), ["go test ./...", 'echo "#not-a-comment"'])

    def test_fence_closes_only_on_a_matching_fence(self) -> None:
        guide = "\n".join(
            [
                "````markdown",
                "```",
                "inside the outer fence",
                "````",
                "make lint",
                "~~~sh",
                "````",
                "go test ./...",
                "~~~",
                "npm ci",
            ]
        )
        documented = documented_commands(guide)
        self.assertIn("inside the outer fence", documented)
        self.assertIn("go test ./...", documented)
        self.assertNotIn("make lint", documented)
        self.assertNotIn("npm ci", documented)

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
