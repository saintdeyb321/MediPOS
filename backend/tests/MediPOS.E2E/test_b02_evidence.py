"""Regress the versioned B-02 evidence gate without Docker or secrets."""
import unittest
from xml.etree import ElementTree as ET

from b02_evidence import MODES, PILOT, inspect, required_markers

SHA = "a" * 40
BUILD = "b" * 64
PG = "B02 POSTGRES 180007 ORIGIN https://localhost:38027 ROLE medipos_test_runtime"


def evidence(mode, sha=SHA):
    return [f"B02 SHA {sha} BUILD {BUILD} MODE {mode}", PG] + [
        "B02 " + marker for marker in required_markers(mode)
    ]


def report(lines, result="Pass", assembly_overrides=None, pilot=PILOT):
    root = ET.Element("assemblies")
    attributes = {"total": "1", "passed": "1", "failed": "0", "skipped": "0", "not-run": "0", "errors": "0"}
    attributes.update(assembly_overrides or {})
    assembly = ET.SubElement(root, "assembly", attributes)
    test = ET.SubElement(ET.SubElement(assembly, "collection"), "test", type=pilot[0], method=pilot[1], result=result)
    ET.SubElement(test, "output").text = "\r\n".join(lines)
    return ET.tostring(root, encoding="utf-8")


class EvidenceTests(unittest.TestCase):
    def test_each_mode_reads_xml_output_without_console_prefix(self):
        for mode in MODES:
            with self.subTest(mode=mode):
                lines = evidence(mode)
                markers, failure = inspect(report(["  " + line + "\t" for line in lines]), SHA, mode, 0)
                self.assertIsNone(failure)
                self.assertEqual([line[4:] for line in lines], markers)

    def test_requires_exactly_one_marker_per_phase_and_identity(self):
        lines = evidence("legacy")
        for offset in range(len(lines)):
            for damaged in (lines[:offset] + lines[offset + 1 :], lines + [lines[offset]]):
                with self.subTest(offset=offset):
                    self.assertIsNotNone(inspect(report(damaged), SHA, "legacy", 0)[1])

    def test_pwa_session_diagnostics_are_static_and_keep_gate_failure(self):
        lines = evidence("pwa")
        safe = ["B02 DIAG PWA_POS_SESSION_NAVIGATION HTTP 200",
                "B02 DIAG PWA_POS_SESSION_CONTROL FAIL ASSERT",
                "B02 DIAG PWA_POS_AUTH_CSRF HTTP 403",
                "B02 DIAG PWA_POS_AUTH_SESSION HTTP 204",
                "B02 DIAG PWA_POS_REPLAY_POST HTTP 429",
                "B02 DIAG PWA_POS_REPLAY_RECONCILE FAIL BROWSER"]
        unsafe = ["B02 DIAG PWA_POS_AUTH_CSRF HTTP 403 https://private.invalid", "B02 DIAG PWA_POS_AUTH_TOKEN START",
                  "B02 DIAG PWA_POS_REPLAY_EVENTID START", "B02 DIAG PWA_POS_REPLAY_POST HTTP 200 payload"]
        markers, failure = inspect(report(lines + safe + unsafe), SHA, "pwa", 1)
        self.assertEqual("EXECUTOR_FAILED", failure)
        self.assertTrue(all(line[4:] in markers for line in safe))
        self.assertTrue(all(line[4:] not in markers for line in unsafe))

    def test_pwa_upgrade_diagnostics_are_precise_and_do_not_expose_identifiers_or_pass_a_red_gate(self):
        lines = evidence("pwa")
        safe = [
            "B02 DIAG PWA_POS_UPGRADE_RESYNC HTTP 200",
            "B02 DIAG PWA_POS_UPGRADE_RESYNC_REQUIRED FAIL ASSERT",
            "B02 DIAG PWA_POS_UPGRADE_CATALOG_VERSION START",
            "B02 DIAG PWA_POS_UPGRADE_DEVICE FAIL ASSERT",
            "B02 DIAG PWA_POS_UPGRADE_ENVELOPE_V1 FAIL ASSERT",
            "B02 DIAG PWA_POS_UPGRADE_RECONCILE_V1 FAIL BROWSER",
            "B02 DIAG PWA_POS_UPGRADE_RECONCILE_V2 FAIL BROWSER",
        ]
        unsafe = [
            "B02 DIAG PWA_POS_UPGRADE_RESYNC HTTP 200 https://private.invalid",
            "B02 DIAG PWA_POS_UPGRADE_ENVELOPE_V1 FAIL ASSERT body",
            "B02 DIAG PWA_POS_UPGRADE_DEVICE_ID START",
            "B02 DIAG PWA_POS_UPGRADE_POS_OTHER START",
        ]
        report_xml = report(lines + safe + unsafe)
        markers, failure = inspect(report_xml, SHA, "pwa", 1)
        self.assertEqual("EXECUTOR_FAILED", failure)
        self.assertEqual([line[4:] for line in lines + safe], markers)
        self.assertEqual("SCENARIO_FAILED", inspect(report_xml, SHA, "pwa", 0)[1])
        missing = [line for line in lines if line != "B02 PWA POS UPGRADE PASS"]
        self.assertEqual("EXPECTED_UNIQUE_MARKER B02 PWA POS UPGRADE PASS",
                         inspect(report(missing + safe[:1]), SHA, "pwa", 0)[1])

    def test_pwa_shell_alone_cannot_certify_the_offline_sale(self):
        lines = [line for line in evidence("pwa") if "PWA POS" not in line]
        self.assertEqual("EXPECTED_UNIQUE_MARKER B02 PWA POS START", inspect(report(lines), SHA, "pwa", 0)[1])

    def test_requires_each_cutover_scenario(self):
        lines = evidence("pwa")
        for variant in ("RESTART", "UPGRADE", "ONLINE_ACK"):
            expected = f"B02 PWA POS {variant} PASS"
            self.assertEqual("EXPECTED_UNIQUE_MARKER " + expected,
                             inspect(report([line for line in lines if line != expected]), SHA, "pwa", 0)[1])

    def test_wrong_checkout_build_mode_and_database_fail(self):
        lines = evidence("pwa")
        changed = [
            evidence("pwa", "f" * 40),
            [lines[0].replace(BUILD, "bad"), *lines[1:]],
            [lines[0].replace("MODE pwa", "MODE access"), *lines[1:]],
            [lines[0], PG.replace("180007", "170007"), *lines[2:]],
            [lines[0], PG.replace("medipos_test_runtime", "postgres"), *lines[2:]],
            [lines[0], PG.replace("38027", "7243"), *lines[2:]],
        ]
        for attempt in changed:
            self.assertIsNotNone(inspect(report(attempt), SHA, "pwa", 0)[1])

    def test_rejects_nonzero_exit_or_nonpass_counts_even_with_every_marker(self):
        lines = evidence("opening")
        self.assertEqual("EXECUTOR_FAILED", inspect(report(lines), SHA, "opening", 1)[1])
        for counter in ("failed", "not-run", "skipped", "errors"):
            self.assertEqual("NON_PASS_TESTS", inspect(report(lines, assembly_overrides={counter: "1"}), SHA, "opening", 0)[1])
        self.assertEqual("NON_PASS_TESTS", inspect(report(lines, result="Fail"), SHA, "opening", 0)[1])
        self.assertEqual("NON_PASS_TESTS", inspect(report(lines, result="Skip"), SHA, "opening", 0)[1])

    def test_nonpilot_output_and_console_prefix_cannot_supply_evidence(self):
        lines = evidence("access")
        self.assertEqual("MISSING_OR_DUPLICATE_PILOT", inspect(report(lines, pilot=("other.type", "method")), SHA, "access", 0)[1])
        prefixed = [f"{PILOT[0]}.{PILOT[1]} [OUTPUT] {line}" for line in lines]
        self.assertEqual("CHECKOUT_BUILD_OR_MODE", inspect(report(prefixed), SHA, "access", 0)[1])

    def test_allowlisted_diagnostics_survive_failure_without_revealing_payloads(self):
        lines = evidence("opening")
        safe = ["B02 DIAG OPENING_SUBMIT HTTP 409", "B02 DIAG OPENING_PERSISTENCE FAIL SQL_23503"]
        hostile = [
            "::error::SECRET", "B02 DIAG OPENING_FORM FAIL arbitrary secret data", "B02 DIAG SECRET START",
            "B02 PWA PASS malicious", "trace=SECRET B02 OPENING PASS",
        ]
        markers, failure = inspect(report(lines + safe + hostile), SHA, "opening", 1)
        self.assertEqual("EXECUTOR_FAILED", failure)
        self.assertEqual([line[4:] for line in lines + safe], markers)
        self.assertEqual("SCENARIO_FAILED", inspect(report(lines + safe), SHA, "opening", 0)[1])

    def test_invalid_xml_and_entities_fail_closed(self):
        for bad in (b"", b"unclosed<", b"\xff", b"<!DOCTYPE fake [<!ENTITY x 'bad'>]><assemblies/>"):
            self.assertEqual(([], "INVALID_XML"), inspect(bad, SHA, "legacy", 0))


if __name__ == "__main__":
    unittest.main()
