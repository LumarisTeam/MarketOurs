#!/usr/bin/env python3
"""Unit tests for scripts/verify_m0_trx.py using Python standard library unittest."""

from __future__ import annotations

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from typing import Iterable, List, Optional, Tuple
from xml.sax.saxutils import escape

SCRIPTS_DIR = Path(__file__).resolve().parent
if str(SCRIPTS_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIR))

import verify_m0_trx as verifier  # noqa: E402


def _split_canonical(canonical_name: str) -> Tuple[str, str]:
    paren_idx = canonical_name.find("(")
    prefix = canonical_name[:paren_idx] if paren_idx != -1 else canonical_name
    dot_idx = prefix.rfind(".")
    if dot_idx == -1:
        raise ValueError(f"Invalid canonical test name: {canonical_name}")
    class_name = canonical_name[:dot_idx]
    test_name = canonical_name[dot_idx + 1 :]
    return class_name, test_name


def _build_synthetic_trx(
    entries: Iterable[Tuple[str, str, Optional[str]]],
    *,
    summary_outcome: str = "Completed",
    override_counters: Optional[dict] = None,
    include_definitions: bool = True,
    duplicate_result_for_first: bool = False,
) -> str:
    """Build a synthetic VSTest TRX XML string.

    Each entry is (canonical_name, outcome, optional_custom_test_id).
    """
    entry_list: List[Tuple[str, str, str]] = []
    for idx, (canonical, outcome, custom_id) in enumerate(entries, start=1):
        tid = custom_id or f"00000000-0000-0000-0000-{idx:012d}"
        entry_list.append((canonical, outcome, tid))

    total = len(entry_list) + (1 if duplicate_result_for_first and entry_list else 0)
    passed = sum(1 for _, o, _ in entry_list if o == "Passed")
    failed = sum(1 for _, o, _ in entry_list if o == "Failed")
    not_executed = sum(1 for _, o, _ in entry_list if o == "NotExecuted")
    inconclusive = sum(1 for _, o, _ in entry_list if o == "Inconclusive")
    executed = total - not_executed

    counters = {
        "total": total,
        "executed": executed,
        "passed": passed,
        "failed": failed,
        "error": 0,
        "timeout": 0,
        "aborted": 0,
        "inconclusive": inconclusive,
        "passedButRunAborted": 0,
        "notRunnable": 0,
        "notExecuted": not_executed,
        "disconnected": 0,
        "warning": 0,
        "completed": 0,
        "inProgress": 0,
        "pending": 0,
    }
    if override_counters:
        counters.update(override_counters)

    counter_attrs = " ".join(f'{k}="{v}"' for k, v in counters.items())

    def_lines: List[str] = []
    res_lines: List[str] = []
    for idx, (canonical, outcome, tid) in enumerate(entry_list, start=1):
        class_name, test_name = _split_canonical(canonical)
        esc_class = escape(class_name, {'"': "&quot;"})
        esc_name = escape(test_name, {'"': "&quot;"})
        exec_id = f"11111111-1111-1111-1111-{idx:012d}"

        if include_definitions:
            def_lines.append(
                f'    <UnitTest name="{esc_name}" id="{tid}">\n'
                f'      <Execution id="{exec_id}" />\n'
                f'      <TestMethod codeBase="MarketOurs.Test.dll" '
                f'className="{esc_class}" name="{esc_name}" />\n'
                f"    </UnitTest>"
            )

        res_lines.append(
            f'    <UnitTestResult executionId="{exec_id}" testId="{tid}" '
            f'testName="{esc_name}" outcome="{escape(outcome)}" />'
        )

    if duplicate_result_for_first and entry_list:
        canonical, outcome, tid = entry_list[0]
        _, test_name = _split_canonical(canonical)
        esc_name = escape(test_name, {'"': "&quot;"})
        res_lines.append(
            f'    <UnitTestResult executionId="22222222-2222-2222-2222-000000000001" '
            f'testId="{tid}" testName="{esc_name}" outcome="{escape(outcome)}" />'
        )

    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        f'<TestRun id="aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" xmlns="{verifier.VSTEST_NS}">\n'
        f'  <Results>\n'
        + "\n".join(res_lines)
        + "\n  </Results>\n"
        + "  <TestDefinitions>\n"
        + "\n".join(def_lines)
        + "\n  </TestDefinitions>\n"
        + f'  <ResultSummary outcome="{escape(summary_outcome)}">\n'
        + f"    <Counters {counter_attrs} />\n"
        + "  </ResultSummary>\n"
        + "</TestRun>\n"
    )


class VerifyM0TrxTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.tmp_dir = Path(self._tmp.name)

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def _write(self, filename: str, content: str) -> Path:
        path = self.tmp_dir / filename
        path.write_text(content, encoding="utf-8")
        return path

    def test_valid_complete_m0_trx_passes(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        # Extra unrelated passing test is allowed as long as all required tests pass
        entries.append(("MarketOurs.Test.Unit.ExtraPassingTest.ShouldPass", "Passed", None))
        trx = self._write("valid.trx", _build_synthetic_trx(entries))

        report = verifier.verify_trx_file(trx)
        self.assertTrue(report.passed, msg=f"Unexpected errors: {report.errors}")
        self.assertEqual(report.matched_required_count, len(verifier.ALL_REQUIRED_M0_TESTS))
        self.assertEqual(report.total_results, len(entries))

    def test_empty_file_fails(self) -> None:
        trx = self._write("empty.trx", "")
        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("empty" in err.lower() for err in report.errors))

    def test_zero_results_trx_fails(self) -> None:
        trx = self._write("zero.trx", _build_synthetic_trx([]))
        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("total" in err.lower() or "no <unittest" in err.lower() for err in report.errors))

    def test_unknown_outcome_fails_closed(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        entries[0] = (entries[0][0], "CustomUnknownOutcome", None)
        trx = self._write("unknown_outcome.trx", _build_synthetic_trx(entries))

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("Unknown outcome" in err for err in report.errors))

    def test_missing_real_container_tests_fails(self) -> None:
        # Simulates running only unit tests via --filter (omitting MultiSchoolEnvironmentIntegrationTests)
        unit_only = [
            (name, "Passed", None)
            for name in verifier.ALL_REQUIRED_M0_TESTS
            if name not in verifier.REQUIRED_REAL_CONTAINER_TESTS
        ]
        trx = self._write("unit_only.trx", _build_synthetic_trx(unit_only))

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        for real_test in verifier.REQUIRED_REAL_CONTAINER_TESTS:
            self.assertTrue(
                any(real_test in err for err in report.errors),
                msg=f"Expected missing real container test error for {real_test}, got {report.errors}",
            )

    def test_missing_parameterized_variant_fails(self) -> None:
        missing_variant = verifier.REQUIRED_V01_PARAMETERIZED_VARIANTS[-1]
        entries = [
            (name, "Passed", None)
            for name in verifier.ALL_REQUIRED_M0_TESTS
            if name != missing_variant
        ]
        trx = self._write("missing_variant.trx", _build_synthetic_trx(entries))

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any(missing_variant in err for err in report.errors))

    def test_forged_pass_counters_fails(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        # Forged counters claim more total/passed than actual UnitTestResult nodes
        trx = self._write(
            "forged_counters.trx",
            _build_synthetic_trx(
                entries,
                override_counters={
                    "total": len(entries) + 5,
                    "executed": len(entries) + 5,
                    "passed": len(entries) + 5,
                },
            ),
        )

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("Forged or mismatched" in err for err in report.errors))

    def test_skipped_or_not_executed_test_fails(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        entries[-1] = (entries[-1][0], "NotExecuted", None)
        trx = self._write("skipped.trx", _build_synthetic_trx(entries))

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("did not pass" in err or "notExecuted" in err for err in report.errors))

    def test_inconclusive_test_fails(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        entries[1] = (entries[1][0], "Inconclusive", None)
        trx = self._write("inconclusive.trx", _build_synthetic_trx(entries))

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("Inconclusive" in err or "inconclusive" in err for err in report.errors))

    def test_duplicate_test_result_fails(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        trx = self._write(
            "duplicate.trx",
            _build_synthetic_trx(entries, duplicate_result_for_first=True),
        )

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("Duplicate" in err for err in report.errors))

    def test_dangling_test_definition_fails(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        trx = self._write(
            "no_defs.trx",
            _build_synthetic_trx(entries, include_definitions=False),
        )

        report = verifier.verify_trx_file(trx)
        self.assertFalse(report.passed)
        self.assertTrue(any("TestDefinitions" in err for err in report.errors))

    def test_cli_exit_codes(self) -> None:
        entries = [(name, "Passed", None) for name in verifier.ALL_REQUIRED_M0_TESTS]
        valid_trx = self._write("cli_valid.trx", _build_synthetic_trx(entries))
        invalid_trx = self._write("cli_invalid.trx", _build_synthetic_trx(entries[:-1]))

        ok = subprocess.run(
            [sys.executable, str(SCRIPTS_DIR / "verify_m0_trx.py"), str(valid_trx)],
            capture_output=True,
            text=True,
            check=False,
        )
        self.assertEqual(ok.returncode, 0, msg=ok.stdout + ok.stderr)

        bad = subprocess.run(
            [sys.executable, str(SCRIPTS_DIR / "verify_m0_trx.py"), str(invalid_trx)],
            capture_output=True,
            text=True,
            check=False,
        )
        self.assertEqual(bad.returncode, 1, msg=bad.stdout + bad.stderr)

        bad_args = subprocess.run(
            [sys.executable, str(SCRIPTS_DIR / "verify_m0_trx.py")],
            capture_output=True,
            text=True,
            check=False,
        )
        self.assertEqual(bad_args.returncode, 2)


if __name__ == "__main__":
    unittest.main()
