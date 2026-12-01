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
# Lines that are only shell syntax: bare keywords, and `for`/`case` headers.
SHELL_SYNTAX_ONLY = re.compile(r"^(?:then|else|fi|do|done|esac|;;|for\s+\S+\s+in\s+[^;]*;\s*do|case\s+.*\s+in)$")
# `if`/`elif`/`while`/`until` headers: the condition is a real command.
SHELL_CONDITION = re.compile(r"^(?:if|elif|while|until)\s+(?:!\s+)?(?P<condition>.+?);\s*(?:then|do)$")
OPENING_FENCE = re.compile(r"^ {0,3}(?P<fence>`{3,}|~{3,})")


def normalize(text: str) -> str:
    return " ".join(text.split())


FROM_DIRECTORY = re.compile(r"\(from (?:the repository root|`(?P<directory>[^`]+)`)\)")


def normalize_directory(directory: str | None) -> str:
    """Repository-relative directory with no trailing slash; "" is the root."""
    return (directory or "").strip().strip("/")


def default_working_directory(scope: dict) -> str | None:
    """`defaults.run.working-directory` of a workflow or job mapping."""
    return ((scope.get("defaults") or {}).get("run") or {}).get("working-directory")


def checks_section(guide: str) -> str:
    """Text of the '## Running the checks' section."""
    return section(guide, "Running the checks")


def section(guide: str, heading: str) -> str:
    """Text under '## <heading>' up to the next '## ' heading outside a code block."""
    lines: list[str] = []
    inside = False
    open_fence: str | None = None
    for line in guide.splitlines():
        if open_fence is None and line.startswith("## "):
            inside = line.strip() == f"## {heading}"
            continue
        if open_fence is None:
            match = OPENING_FENCE.match(line)
            if match:
                open_fence = match.group("fence")
        elif is_closing_fence(line, open_fence):
            open_fence = None
        if inside:
            lines.append(line)
    return "\n".join(lines)


def is_closing_fence(line: str, open_fence: str) -> bool:
    closing = re.fullmatch(r" {0,3}(?P<fence>`+|~+)\s*", line)
    return bool(
        closing and closing.group("fence")[0] == open_fence[0] and len(closing.group("fence")) >= len(open_fence)
    )


def parse_run_steps(workflow: str) -> list[tuple[str, str]]:
    """Return (working directory, command) for every `steps[].run` command.

    The workflow is parsed as YAML, so comments, quoting, and block scalars
    follow YAML rules. A multi-line `run` yields one command per line; a
    folded (`>`) scalar has already been joined into one line by YAML. The
    directory is the step's `working-directory`, else the job's
    `defaults.run.working-directory`, else the workflow's
    `defaults.run.working-directory`, else the repository root ("").
    """
    document = yaml.safe_load(workflow) or {}
    workflow_directory = default_working_directory(document)
    steps: list[tuple[str, str]] = []
    for job in (document.get("jobs") or {}).values():
        job = job or {}
        job_directory = default_working_directory(job) or workflow_directory
        for step in job.get("steps") or []:
            run = step.get("run") if isinstance(step, dict) else None
            if not isinstance(run, str):
                continue
            directory = normalize_directory(step.get("working-directory") or job_directory)
            steps.extend((directory, command) for command in shell_commands(run))
    return steps


def parse_run_commands(workflow: str) -> list[str]:
    return [command for _, command in parse_run_steps(workflow)]


def documented_steps(guide: str) -> set[tuple[str | None, str]]:
    """Return (directory, normalized line) for lines inside fenced code blocks.

    The directory comes from the last prose line before the block: "(from
    `dir/`)" gives that directory, "(from the repository root)" gives "", and
    any other prose line gives None, which matches no CI step.

    Follows CommonMark fences: a block opened by N backticks or tildes closes
    only on a line of at least N of the same character and nothing else.
    """
    documented: set[tuple[str | None, str]] = set()
    directory: str | None = None
    open_fence: str | None = None
    block: list[str] = []
    for line in guide.splitlines():
        if open_fence is None:
            match = OPENING_FENCE.match(line)
            if match:
                open_fence = match.group("fence")
                block = []
            elif line.strip():
                context = FROM_DIRECTORY.search(line)
                directory = normalize_directory(context.group("directory")) if context else None
            continue
        if is_closing_fence(line, open_fence):
            open_fence = None
            documented.update((directory, command) for command in shell_commands("\n".join(block)))
        else:
            block.append(line)
    if open_fence is not None:
        documented.update((directory, command) for command in shell_commands("\n".join(block)))
    return documented


def shell_commands(script: str) -> list[str]:
    """Split a script into normalized commands, joining `\\` line continuations.

    Comment lines and lines that are only shell syntax (bare keywords, `for`
    and `case` headers) are skipped. An `if`/`while` header contributes its
    condition as a command unless it is a `[ ... ]`/`test` check. Any other
    line, including a one-line conditional, is kept whole, so a command
    cannot hide inside control flow.
    """
    commands: list[str] = []
    pending = ""
    for line in script.splitlines():
        stripped = line.strip()
        if not pending:
            if stripped.startswith("#") or SHELL_SYNTAX_ONLY.match(stripped):
                continue
            header = SHELL_CONDITION.match(stripped)
            if header:
                condition = header.group("condition")
                # `[ ... ]` and `test` are checks, not commands a guide documents.
                if not re.match(r"^(?:\[|test\s)", condition):
                    commands.append(normalize(condition))
                continue
        if stripped.endswith("\\"):
            pending += stripped[:-1] + " "
            continue
        command = normalize(pending + stripped)
        pending = ""
        if command:
            commands.append(command)
    if pending.strip():
        commands.append(normalize(pending))
    return commands


def documented_commands(guide: str) -> set[str]:
    return {command for _, command in documented_steps(guide)}


def ci_steps() -> list[tuple[str, str]]:
    return parse_run_steps(CI_PATH.read_text(encoding="utf-8"))


def ci_commands() -> list[str]:
    return [command for _, command in ci_steps()]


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
        self.assertTrue(ci_commands(), "no run commands parsed from ci.yml")

    def test_guide_lists_no_command_that_ci_does_not_run(self) -> None:
        ci = {(directory, normalize(command)) for directory, command in ci_steps()}
        listed = documented_steps(checks_section(GUIDE_PATH.read_text(encoding="utf-8")))
        # Guards against a renamed heading or emptied section making this check vacuous.
        self.assertTrue(listed, "'## Running the checks' is missing or lists no commands")
        for directory, command in sorted(listed, key=str):
            with self.subTest(directory=directory, command=command):
                self.assertIn(
                    (directory, command),
                    ci,
                    f"CONTRIBUTING.md 'Running the checks' lists {command!r} (directory {directory!r}), "
                    "which CI does not run there",
                )

    def test_guide_documents_every_ci_command(self) -> None:
        documented = documented_steps(checks_section(GUIDE_PATH.read_text(encoding="utf-8")))
        for directory, command in ci_steps():
            where = f"`{directory}/`" if directory else "the repository root"
            with self.subTest(directory=directory, command=command):
                self.assertIn(
                    (directory, normalize(command)),
                    documented,
                    f"CONTRIBUTING.md has no code-block line for CI command {command!r} run from {where}",
                )

    def test_guide_names_every_app_and_service(self) -> None:
        inventory = section(GUIDE_PATH.read_text(encoding="utf-8"), "Where things live")
        self.assertTrue(inventory, "'## Where things live' is missing")
        for directory in component_directories():
            with self.subTest(directory=directory):
                self.assertIn(
                    directory, inventory, f"CONTRIBUTING.md 'Where things live' does not list {directory}"
                )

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

    def test_backslash_continuations_form_one_command(self) -> None:
        workflow = "\n".join(
            [
                "jobs:",
                "  api:",
                "    steps:",
                "      - run: |",
                "          dotnet test \\",
                "            services/api.tests/PulseMesh.Api.Tests.csproj",
                "          echo done",
            ]
        )
        guide = "\n".join(
            [
                "API (from the repository root):",
                "```sh",
                "dotnet test \\",
                "  services/api.tests/PulseMesh.Api.Tests.csproj",
                "```",
            ]
        )
        self.assertEqual(
            parse_run_commands(workflow),
            ["dotnet test services/api.tests/PulseMesh.Api.Tests.csproj", "echo done"],
        )
        self.assertIn(("", "dotnet test services/api.tests/PulseMesh.Api.Tests.csproj"), documented_steps(guide))

    def test_shell_control_flow_lines_are_not_commands(self) -> None:
        script = "\n".join(
            [
                'if [ -f go.sum ]; then',
                "  go test ./...",
                "else",
                "  echo missing",
                "fi",
                "for d in a b; do",
                "  make -C $d",
                "done",
            ]
        )
        self.assertEqual(shell_commands(script), ["go test ./...", "echo missing", "make -C $d"])

    def test_control_flow_keeps_real_commands_and_one_liners(self) -> None:
        script = "\n".join(
            [
                "# a shell comment",
                "if ! cargo fmt --check; then",
                "  exit 1",
                "fi",
                "while make check; do",
                "  sleep 1",
                "done",
                "if [ -f go.sum ]; then go test ./...; fi",
            ]
        )
        self.assertEqual(
            shell_commands(script),
            [
                "cargo fmt --check",
                "exit 1",
                "make check",
                "sleep 1",
                "if [ -f go.sum ]; then go test ./...; fi",
            ],
        )

    def test_component_inventory_is_the_where_things_live_section(self) -> None:
        guide = "\n".join(
            [
                "## Where things live",
                "| `services/api/` | .NET |",
                "## Running the checks",
                "Gateway (from `services/live-gateway/`):",
            ]
        )
        inventory = section(guide, "Where things live")
        self.assertIn("services/api/", inventory)
        self.assertNotIn("services/live-gateway/", inventory)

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

    def test_run_steps_carry_their_working_directory(self) -> None:
        workflow = "\n".join(
            [
                "jobs:",
                "  web:",
                "    defaults:",
                "      run:",
                "        working-directory: apps/web",
                "    steps:",
                "      - run: npm ci",
                "      - run: go test ./...",
                "        working-directory: services/live-gateway/",
                "  root:",
                "    steps:",
                "      - run: docker compose config --quiet",
            ]
        )
        self.assertEqual(
            parse_run_steps(workflow),
            [
                ("apps/web", "npm ci"),
                ("services/live-gateway", "go test ./..."),
                ("", "docker compose config --quiet"),
            ],
        )

    def test_workflow_default_directory_applies_below_job_and_step_overrides(self) -> None:
        workflow = "\n".join(
            [
                "defaults:",
                "  run:",
                "    working-directory: apps/web",
                "jobs:",
                "  inherits:",
                "    steps:",
                "      - run: npm ci",
                "  job-override:",
                "    defaults:",
                "      run:",
                "        working-directory: services/ai",
                "    steps:",
                "      - run: pytest",
                "      - run: go test ./...",
                "        working-directory: services/live-gateway",
            ]
        )
        self.assertEqual(
            parse_run_steps(workflow),
            [
                ("apps/web", "npm ci"),
                ("services/ai", "pytest"),
                ("services/live-gateway", "go test ./..."),
            ],
        )

    def test_checks_section_stops_at_the_next_heading(self) -> None:
        guide = "\n".join(
            [
                "## Setup",
                "```sh",
                "outside before",
                "```",
                "## Running the checks",
                "Root (from the repository root):",
                "```sh",
                "npm ci",
                "```",
                "## Making a change",
                "```sh",
                "outside after",
                "```",
            ]
        )
        self.assertEqual(documented_steps(checks_section(guide)), {("", "npm ci")})

    def test_checks_section_ignores_headings_inside_code_blocks(self) -> None:
        guide = "\n".join(
            [
                "## Running the checks",
                "Root (from the repository root):",
                "```sh",
                "## a shell comment, not a heading",
                "npm ci",
                "```",
                "## Making a change",
            ]
        )
        self.assertIn(("", "npm ci"), documented_steps(checks_section(guide)))

    def test_documented_commands_take_the_directory_named_before_their_block(self) -> None:
        guide = "\n".join(
            [
                "Gateway (from `services/live-gateway/`):",
                "```sh",
                "go test ./...",
                "```",
                "Checks (from the repository root):",
                "```sh",
                "docker compose config --quiet",
                "```",
                "No directory stated:",
                "```sh",
                "npm ci",
                "```",
            ]
        )
        documented = documented_steps(guide)
        self.assertIn(("services/live-gateway", "go test ./..."), documented)
        self.assertNotIn(("", "go test ./..."), documented)
        self.assertIn(("", "docker compose config --quiet"), documented)
        self.assertEqual({directory for directory, command in documented if command == "npm ci"}, {None})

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
