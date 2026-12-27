#!/usr/bin/env python3
"""Strict M0 TRX verification gate (Python 3 standard library only).

Usage:
    python3 scripts/verify_m0_trx.py <path-to-trx>

Validates:
1. Valid VSTest TRX XML with ResultSummary, Counters, TestDefinitions, and Results.
2. Non-empty results; Counters match actual UnitTestResult records (blocks forged counts).
3. Zero failed, skipped/NotExecuted, inconclusive, timeout, aborted, error, or unknown outcomes.
4. Zero duplicate testIds, duplicate canonical test names, or dangling TestDefinitions links.
5. All fixed M0 required tests (V01 unit + parameterized variants, V02 baseline, V03 fixture,
   and real ephemeral Testcontainers tests in MultiSchoolEnvironmentIntegrationTests) executed
   and passed.
"""

from __future__ import annotations

import json
import sys
import xml.etree.ElementTree as ET
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Set, Tuple

VSTEST_NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"

KNOWN_OUTCOMES: Set[str] = {
    "Passed",
    "Failed",
    "NotExecuted",
    "Inconclusive",
    "Timeout",
    "Aborted",
    "Error",
    "PassedButRunAborted",
    "NotRunnable",
    "Disconnected",
    "Warning",
    "Completed",
    "InProgress",
    "Pending",
}

NON_EXECUTED_OUTCOMES: Set[str] = {
    "NotExecuted",
    "NotRunnable",
    "Pending",
    "Disconnected",
    "InProgress",
}

ZERO_REQUIRED_COUNTERS: Tuple[str, ...] = (
    "failed",
    "error",
    "timeout",
    "aborted",
    "inconclusive",
    "passedButRunAborted",
    "notRunnable",
    "notExecuted",
    "disconnected",
    "inProgress",
    "pending",
)

# Fixed M0 required test manifest (never derived from TRX contents).
REQUIRED_V01_UNIT_TESTS: Tuple[str, ...] = (
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_DockerUnavailable_InDevelopmentMode_IgnoresWithDistinctDiagnostic",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_DockerUnavailable_InStrictMode_FailsWithDistinctDiagnostic",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_DatabaseMigrationFailed_InBothModes_AlwaysFailsDistinctFromDockerUnavailable",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_RedisUnavailable_And_ParadeDbExtensionMissing_AlwaysFailWithDistinctDiagnostics",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_ReadyEnvironment_AllowsExecutionAndPreservesContainerMetadata",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_ContradictoryAndUnknownStates_FailClosedInBothModes",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_ReadyWithMissingOrInvalidMetadata_FailsClosedInBothModes",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_Enforce_HandlesKnownActionsAndFailsClosedOnUnknownAction",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_RequiredTestExecutionGate_RejectsMissingSkippedFailedAndZeroExecuted",
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_RequiredTestExecutionGate_RejectsUnknownOutcomeInconclusiveAndDuplicates",
)

REQUIRED_V01_PARAMETERIZED_BASE = (
    "MarketOurs.Test.MultiSchool.IntegrationGateTests.V01_StrictGateFlagParser_HandlesExpectedValues"
)

REQUIRED_V01_PARAMETERIZED_VARIANTS: Tuple[str, ...] = (
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("1",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("true",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("TRUE",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("yes",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("0",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("false",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("no",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("NO",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("   ",False)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("on",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("strict",True)',
    f'{REQUIRED_V01_PARAMETERIZED_BASE}("invalid-value",True)',
)

REQUIRED_V02_TESTS: Tuple[str, ...] = (
    "MarketOurs.Test.MultiSchool.LegacyBaselineTests.V02_SyntheticLegacySqlite_UsesRealMigrations_NotEnsureCreated",
    "MarketOurs.Test.MultiSchool.LegacyBaselineTests.V02_SyntheticLegacySqlite_BackupAndRestore_ReconcilesAllTablesKeysAndRelationships",
    "MarketOurs.Test.MultiSchool.LegacyBaselineTests.V02_SyntheticLegacySqlite_IsDeterministicAcrossRepeatedGenerations",
)

REQUIRED_V03_TESTS: Tuple[str, ...] = (
    "MarketOurs.Test.MultiSchool.DualSchoolFixtureTests.V03_DualSchoolFixture_DefinesCanonicalSchoolPoliciesAndHonestM1Boundary",
    "MarketOurs.Test.MultiSchool.DualSchoolFixtureTests.V03_DualSchoolFixture_EnforcesIdentityMappingAndTestMdDataCounts",
    "MarketOurs.Test.MultiSchool.DualSchoolFixtureTests.V03_DualSchoolFixture_ResetAndPublicPilotBCopy_LeaveZeroCrossTestResidue",
    "MarketOurs.Test.MultiSchool.DualSchoolFixtureTests.V03_SimulatedExternalServices_HandleEmailPushOAuthAndReviewOffline",
)

REQUIRED_REAL_CONTAINER_TESTS: Tuple[str, ...] = (
    "MarketOurs.Test.Integration.MultiSchoolEnvironmentIntegrationTests.V01_RealEphemeralContainers_RecordValidVersionsRandomPortsAndMigrations",
    "MarketOurs.Test.Integration.MultiSchoolEnvironmentIntegrationTests.V01_RealEphemeralPostgresAndRedis_VerifyLiveConnectivityAndParadeDbExtension",
)

ALL_REQUIRED_M0_TESTS: Tuple[str, ...] = (
    REQUIRED_V01_UNIT_TESTS
    + REQUIRED_V01_PARAMETERIZED_VARIANTS
    + REQUIRED_V02_TESTS
    + REQUIRED_V03_TESTS
    + REQUIRED_REAL_CONTAINER_TESTS
)


@dataclass
class VerificationReport:
    passed: bool
    trx_path: str
    total_results: int = 0
    passed_results: int = 0
    required_count: int = len(ALL_REQUIRED_M0_TESTS)
    matched_required_count: int = 0
    errors: List[str] = field(default_factory=list)

    def to_dict(self) -> Dict[str, object]:
        return {
            "passed": self.passed,
            "trxPath": self.trx_path,
            "totalResults": self.total_results,
            "passedResults": self.passed_results,
            "requiredCount": self.required_count,
            "matchedRequiredCount": self.matched_required_count,
            "errors": self.errors,
        }


def _split_tag(tag: str) -> Tuple[str, str]:
    if tag.startswith("{"):
        end = tag.find("}")
        if end != -1:
            return tag[1:end], tag[end + 1 :]
    return "", tag


def _q(ns: str, name: str) -> str:
    return f"{{{ns}}}{name}" if ns else name


def _parse_int_attr(elem: ET.Element, attr: str, errors: List[str]) -> Optional[int]:
    raw = elem.attrib.get(attr)
    if raw is None or raw.strip() == "":
        errors.append(f"Counters missing required attribute '{attr}'.")
        return None
    try:
        value = int(raw.strip())
    except ValueError:
        errors.append(f"Counters attribute '{attr}' is not a valid integer: {raw!r}.")
        return None
    if value < 0:
        errors.append(f"Counters attribute '{attr}' cannot be negative: {value}.")
        return None
    return value


def verify_trx_file(
    trx_path: Path,
    required_tests: Sequence[str] = ALL_REQUIRED_M0_TESTS,
) -> VerificationReport:
    report = VerificationReport(
        passed=False,
        trx_path=str(trx_path),
        required_count=len(required_tests),
    )
    errors = report.errors

    if not trx_path.exists() or not trx_path.is_file():
        errors.append(f"TRX file does not exist or is not a file: {trx_path}")
        return report

    if trx_path.stat().st_size == 0:
        errors.append(f"TRX file is empty: {trx_path}")
        return report

    try:
        tree = ET.parse(trx_path)
    except ET.ParseError as exc:
        errors.append(f"Failed to parse TRX XML: {exc}")
        return report

    root = tree.getroot()
    ns, local_root = _split_tag(root.tag)
    if local_root != "TestRun":
        errors.append(f"Unexpected TRX root element: {root.tag!r} (expected 'TestRun').")
        return report
    if ns not in ("", VSTEST_NS):
        errors.append(f"Unexpected TRX XML namespace: {ns!r}.")
        return report

    # 1. Validate ResultSummary and Counters
    result_summary = root.find(_q(ns, "ResultSummary"))
    if result_summary is None:
        errors.append("Missing <ResultSummary> element.")
        return report

    summary_outcome = (result_summary.attrib.get("outcome") or "").strip()
    if summary_outcome != "Completed":
        errors.append(
            f"ResultSummary outcome must be 'Completed', observed {summary_outcome!r}."
        )

    counters_elem = result_summary.find(_q(ns, "Counters"))
    if counters_elem is None:
        errors.append("Missing <Counters> element inside <ResultSummary>.")
        return report

    total_counter = _parse_int_attr(counters_elem, "total", errors)
    executed_counter = _parse_int_attr(counters_elem, "executed", errors)
    passed_counter = _parse_int_attr(counters_elem, "passed", errors)

    for counter_name in ZERO_REQUIRED_COUNTERS:
        raw_val = counters_elem.attrib.get(counter_name)
        if raw_val is not None:
            val = _parse_int_attr(counters_elem, counter_name, errors)
            if val is not None and val != 0:
                errors.append(f"Counters '{counter_name}' must be 0, observed {val}.")

    if total_counter is not None and total_counter <= 0:
        errors.append(f"Counters 'total' must be > 0, observed {total_counter}.")
    if executed_counter is not None and executed_counter <= 0:
        errors.append(f"Counters 'executed' must be > 0, observed {executed_counter}.")
    if passed_counter is not None and passed_counter <= 0:
        errors.append(f"Counters 'passed' must be > 0, observed {passed_counter}.")
    if (
        total_counter is not None
        and executed_counter is not None
        and executed_counter != total_counter
    ):
        errors.append(
            f"Counters mismatch: executed ({executed_counter}) != total ({total_counter})."
        )
    if (
        total_counter is not None
        and passed_counter is not None
        and passed_counter != total_counter
    ):
        errors.append(
            f"Counters mismatch: passed ({passed_counter}) != total ({total_counter})."
        )

    # 2. Parse TestDefinitions
    test_defs_elem = root.find(_q(ns, "TestDefinitions"))
    if test_defs_elem is None:
        errors.append("Missing <TestDefinitions> element.")
        return report

    definitions: Dict[str, Tuple[str, str, str]] = {}
    for unit_test in test_defs_elem.findall(_q(ns, "UnitTest")):
        test_id = (unit_test.attrib.get("id") or "").strip()
        unit_name = (unit_test.attrib.get("name") or "").strip()
        if not test_id:
            errors.append("Found <UnitTest> definition with missing 'id'.")
            continue
        if test_id in definitions:
            errors.append(f"Duplicate <UnitTest> definition id: {test_id}.")
            continue

        test_method = unit_test.find(_q(ns, "TestMethod"))
        if test_method is None:
            errors.append(f"<UnitTest id={test_id!r}> is missing <TestMethod>.")
            continue

        class_name = (test_method.attrib.get("className") or "").strip()
        method_name = (test_method.attrib.get("name") or "").strip()
        if not class_name or not method_name:
            errors.append(
                f"<UnitTest id={test_id!r}> has empty className ({class_name!r}) or method name ({method_name!r})."
            )
            continue

        definitions[test_id] = (class_name, method_name, unit_name)

    if not definitions:
        errors.append("No <UnitTest> definitions found in <TestDefinitions>.")
        return report

    # 3. Parse Results and cross-check against TestDefinitions & Counters
    results_elem = root.find(_q(ns, "Results"))
    if results_elem is None:
        errors.append("Missing <Results> element.")
        return report

    unit_results = results_elem.findall(_q(ns, "UnitTestResult"))
    if not unit_results:
        errors.append("No <UnitTestResult> entries found in <Results>.")
        return report

    seen_test_ids: Set[str] = set()
    observed_canonical: Dict[str, str] = {}
    actual_passed = 0
    actual_executed = 0

    for idx, res in enumerate(unit_results):
        test_id = (res.attrib.get("testId") or "").strip()
        test_name = (res.attrib.get("testName") or "").strip()
        outcome = (res.attrib.get("outcome") or "").strip()

        if not test_id:
            errors.append(f"UnitTestResult[{idx}] missing 'testId'.")
            continue
        if not test_name:
            errors.append(f"UnitTestResult[{idx}] (testId={test_id!r}) missing 'testName'.")
            continue

        if test_id in seen_test_ids:
            errors.append(f"Duplicate UnitTestResult for testId={test_id!r} ({test_name}).")
            continue
        seen_test_ids.add(test_id)

        if test_id not in definitions:
            errors.append(
                f"UnitTestResult testId={test_id!r} ({test_name}) has no matching <TestDefinitions>/<UnitTest>."
            )
            continue

        class_name, method_name, unit_name = definitions[test_id]
        if test_name not in (method_name, unit_name):
            errors.append(
                f"UnitTestResult testName={test_name!r} does not match TestDefinitions "
                f"(method={method_name!r}, unit={unit_name!r}) for testId={test_id!r}."
            )
            continue

        canonical_name = f"{class_name}.{test_name}"
        if canonical_name in observed_canonical:
            errors.append(f"Duplicate canonical test result: {canonical_name}")
            continue
        observed_canonical[canonical_name] = outcome

        if outcome not in KNOWN_OUTCOMES:
            errors.append(
                f"Unknown outcome {outcome!r} for test '{canonical_name}'."
            )
            continue

        if outcome not in NON_EXECUTED_OUTCOMES:
            actual_executed += 1

        if outcome == "Passed":
            actual_passed += 1
        else:
            errors.append(
                f"Test '{canonical_name}' did not pass (outcome={outcome!r})."
            )

    report.total_results = len(unit_results)
    report.passed_results = actual_passed

    if total_counter is not None and len(unit_results) != total_counter:
        errors.append(
            f"Forged or mismatched total count: Counters.total={total_counter}, "
            f"actual UnitTestResult count={len(unit_results)}."
        )
    if passed_counter is not None and actual_passed != passed_counter:
        errors.append(
            f"Forged or mismatched passed count: Counters.passed={passed_counter}, "
            f"actual Passed UnitTestResult count={actual_passed}."
        )
    if executed_counter is not None and actual_executed != executed_counter:
        errors.append(
            f"Forged or mismatched executed count: Counters.executed={executed_counter}, "
            f"actual executed UnitTestResult count={actual_executed}."
        )

    # 4. Verify fixed required M0 tests (exact match, no fuzzy prefixes, no duplicates/ambiguity)
    if not required_tests:
        errors.append("Required test manifest is empty.")
        return report

    seen_required: Set[str] = set()
    matched_required = 0
    for req_name in required_tests:
        if req_name in seen_required:
            errors.append(f"Duplicate entry in required test manifest: {req_name}")
            continue
        seen_required.add(req_name)

        if req_name not in observed_canonical:
            errors.append(f"Missing required M0 test: {req_name}")
            continue

        if observed_canonical[req_name] != "Passed":
            errors.append(
                f"Required M0 test did not pass: {req_name} (outcome={observed_canonical[req_name]!r})"
            )
            continue

        # Ambiguity guard: for non-parameterized required tests, ensure no unexpected
        # parameterized siblings share the exact same base name.
        if "(" not in req_name:
            ambiguous = [
                obs for obs in observed_canonical if obs.startswith(f"{req_name}(")
            ]
            if ambiguous:
                errors.append(
                    f"Ambiguous parameterized results found for non-parameterized required test "
                    f"'{req_name}': {ambiguous}"
                )
                continue

        matched_required += 1

    report.matched_required_count = matched_required
    report.passed = len(errors) == 0
    return report


def main(argv: Sequence[str]) -> int:
    if len(argv) != 2:
        print(
            "Usage: python3 scripts/verify_m0_trx.py <path-to-trx>",
            file=sys.stderr,
        )
        return 2

    trx_path = Path(argv[1])
    report = verify_trx_file(trx_path)
    print(json.dumps(report.to_dict(), ensure_ascii=False, indent=2))
    return 0 if report.passed else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
