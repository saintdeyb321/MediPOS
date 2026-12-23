"""Read one xUnit v3 result and publish only approved B-02 evidence."""
import re
import sys
from pathlib import Path
from xml.etree import ElementTree as ET

MODES = ("legacy", "direct", "pricing", "opening", "access", "pwa")
PILOT = ("MediPOS.E2E.CashPilotTests", "CashPilotsOnRealStack")
MAX_REPORT_BYTES = 16 * 1024 * 1024
EXIT_CODES = ("errors", "failed", "not-run", "skipped")
IDENTITY = re.compile(r"SHA ([a-fA-F0-9]{40}) BUILD ([a-f0-9]{64}) MODE (" + "|".join(MODES) + ")")
DATABASE = re.compile(r"POSTGRES 18[0-9]{4} ORIGIN https://localhost:([0-9]{1,5}) ROLE medipos_test_runtime")
HTTP = r"(?:200|201|204|400|401|403|404|409|429|5XX|OTHER)"
STEP = (
    r"(?:SETUP_(?:INPUT|BUILD|FIXTURE|HOST|SEED|CONTEXTS|P0|READINESS|AUTH(?:_(?:SIGN_IN|CSRF|IDENTITY|ISOLATION))?|REACT|MODE)"
    r"|OPENING_(?:SEED|AUTH|FORM|DECIMAL|SUBMIT|RECOVERY|PERSISTENCE)"
    r"|ACCESS_(?:DESIGNATE|UNVERIFIED|VERIFIED|SCOPE|REACT|PERSISTENCE|SESSION)"
    r"|PWA_(?:PAGE|ACTIVATION|CONTROL|CACHE|EGRESS|FALLBACK|OFFLINE_API|ISOLATION|POS_(?:SEED|SESSION(?:_(?:PAGE|NAVIGATION|ACTIVATION|RELOAD|CONTROL))?|AUTH_(?:ORIGIN|TICKET|EXCHANGE|CSRF|PROFILE|NAVIGATION|ROUTE|LOGIN|PROVIDER|CALLBACK|SESSION)|DRAWER|PREPARE|QUEUE|REPLAY(?:_(?:ARM|RECONNECT|POST|RECEIPT|ACK|SYNC_PAGE|RECONCILE|ACCEPTED|ATTEMPTS|TICKET))?|CONFLICT|REVOCATION|PERSISTENCE|RESTART|ONLINE_ACK))"
    r"|PWA_POS_UPGRADE(?:_(?:RESTART|SESSION|RESYNC|SCHEMA|RESYNC_REQUIRED|CATALOG_READY|CATALOG_VERSION|DEVICE"
    r"|ENVELOPE_V1|RECONCILE_V1|QUEUE_V2|ENVELOPE_V2|ENVELOPE_V1_RETAINED|RECONCILE_V2))?)"
)
FAILURE = r"(?:SQL_(?:23503|23505|23514|42501|40001|40P01|42703|42P01|OTHER)|HTTP_" + HTTP + r"|ASSERT|BROWSER|TIMEOUT|CANCELLED|OTHER)"
MARKERS = (
    IDENTITY,
    DATABASE,
    re.compile(r"DIAG " + STEP + r" (?:START|HTTP " + HTTP + r"|FAIL " + FAILURE + ")"),
    *(re.compile(pattern) for pattern in (
        r"(PRICING|OPENING|ACCESS|PWA|PWA POS) (START|PASS)",
        r"PWA POS (RESTART|UPGRADE|ONLINE_ACK) PASS",
        r"DIRECT (RECEIPT|CHECKOUT) (START|PASS)",
        r"DIRECT CHECKOUT PHASE (DRAWER|CHOICE|NAVIGATION|NAVTOCASH|NAVTOPOS|CARTRETAINED|UNSENTRELOAD|PAYMENT|LOSTACK|RECOVERY|TICKET|PERSISTENCE|DENIAL|VOIDCLOSE|REVERSED) (START|PASS|FAIL)",
        r"P[0-5] START",
        r"P[0-2] PASS",
        r"P3 PASS CASH_HISTORY_AND_RECOVERY",
        r"P4 PASS POS_PAY_TICKET_VOID",
        r"P5 PASS CATALOG_SEARCH_WRITE_IMPORT",
        r"P5 DIAG (SEED|SEARCH|CREATE|EDIT|ASSOCIATION|IMPORT|PERSISTENCE) (START|PASS)",
        r"P5 DIAG SEED FAIL (ACTORS|PRODUCTS|FOREIGN_TENANT|SESSIONS)",
        r"P5 DIAG SEARCH FAIL (DEFAULT_PAGE|INGREDIENT_UI|LITERAL_FILTERS|PERMISSIONS|CLEAR|FOREIGN_DIRECTORY)",
        r"P5 DIAG CREATE FAIL (FORM|POST_LOST_ACK|REENTRY|RECONCILIATION)",
        r"P5 DIAG CREATE FAIL RECONCILIATION_(CONSULT|GET|HTTP|ID_CODE|OBSERVED|INPUT|CHECKBOX|CONFIRM|UNLOCK|STORAGE|COUNTS)",
        r"P5 DIAG CREATE FAIL (PREFLIGHT|REVIEW|CLICK|COUNTS|NO_POST|NO_INTERCEPTION|UPSTREAM_REJECT|RESPONSE_CONTRACT|ACK_ABORT|UI_PENDING|PERSISTENCE|INDETERMINADA)",
        r"P5 CREATE (CLICK DONE|GUARD PENDING|ID (VALID|INVALID)|ABORT (DONE|FAILED)|DISPOSE FAILED|READ FAILED)",
        r"P5 CREATE UPSTREAM (201|400|401|403|409|429|5XX|OTHER)",
        r"P5 CREATE POST (0|1|MANY) INTERCEPT (0|1|MANY)",
        r"P5 CREATE READ (BEFORE|AFTER_RESPONSE|INCONCLUSIVE) PRODUCTS (0|1|MANY) AUDIT (0|1|MANY) OWNER (0|1|MANY) LOTS (0|1|MANY) MOVES (0|1|MANY) MATCH (YES|NO|UNKNOWN)",
        r"P5 DIAG EDIT FAIL (METADATA|STALE_REVISION|PRICES|UNITS|LEGACY_UNITS|STATUS)",
        r"P5 DIAG EDIT FAIL UNITS_(GET|VERSION|PUT|STALE|STALE_CSRF|STALE_REQUEST|CODE|READ_BEFORE|READ_AFTER_PUT|READ_AFTER_STALE|PERSISTED_VERSION|PERSISTED_ROWS|AUDIT|EFFECTS|CONFLICT_STATE)",
        r"P5 UNITS (GET|PUT|STALE|STALE_CSRF) HTTP (200|400|401|403|404|409|429|5XX|OTHER)",
        r"P5 UNITS READ (BEFORE|AFTER_PUT|AFTER_STALE|INCONCLUSIVE) VERSION (SAME|CHANGED) ROWS (0|1|MANY) AUDIT (0|1|MANY) EFFECTS (SAME|CHANGED)",
        r"P5 UNITS STALE_CSRF REUSED",
        r"P5 UNITS READ INCONCLUSIVE FAILED",
        r"P5 DIAG ASSOCIATION FAIL (FORM|POST|READ_ONLY_REFERENCE)",
        r"P5 DIAG IMPORT FAIL (TEMPLATE|WORKBOOK|POST_LOST_ACK|RECEIPT|PAGINATION|PERMISSIONS|COMPLETE)",
        r"P5 DIAG PERSISTENCE FAIL (RLS|LOCAL_AND_LINKED|UNITS|IMPORT_ROWS|AUDIT|NO_STOCK|CLEANUP)",
    )),
)


def required_markers(mode):
    if mode == "legacy":
        return (
            [f"P{i} START" for i in range(6)]
            + [f"P{i} PASS" for i in range(3)]
            + ["P3 PASS CASH_HISTORY_AND_RECOVERY", "P4 PASS POS_PAY_TICKET_VOID", "P5 PASS CATALOG_SEARCH_WRITE_IMPORT"]
        )
    if mode == "direct":
        return [f"DIRECT {scenario} {state}" for scenario in ("RECEIPT", "CHECKOUT") for state in ("START", "PASS")]
    if mode == "pwa":
        return ["PWA START", "PWA POS START", "PWA POS PASS", "PWA POS RESTART PASS", "PWA POS UPGRADE PASS", "PWA POS ONLINE_ACK PASS", "PWA PASS"]
    return [f"{mode.upper()} {state}" for state in ("START", "PASS")]


def inspect(report, sha, mode, exit_code):
    if mode not in MODES or not re.fullmatch(r"[a-f0-9]{40}", sha):
        return [], "INVALID_EXPECTED_IDENTITY"
    # The selected runner produces UTF-8 with no DTD. Reject oversized and untrusted XML before parsing.
    try:
        text = report.decode("utf-8-sig")
        if len(report) > MAX_REPORT_BYTES or "\x00" in text or re.search(r"<!\s*(?:DOCTYPE|ENTITY)\b", text, re.I):
            return [], "INVALID_XML"
        root = ET.fromstring(text)
    except (ET.ParseError, UnicodeError):
        return [], "INVALID_XML"

    assemblies = root.findall("assembly")
    if root.tag != "assemblies" or len(assemblies) != 1:
        return [], "INVALID_ASSEMBLY"
    assembly = assemblies[0]
    tests = assembly.findall("./collection/test")
    pilots = [test for test in tests if (test.get("type"), test.get("method")) == PILOT]
    if len(pilots) != 1:
        return [], "MISSING_OR_DUPLICATE_PILOT"
    pilot = pilots[0]
    output = pilot.findall("output")
    if len(output) != 1 or len(output[0]) != 0:
        return [], "MISSING_OR_INVALID_OUTPUT"

    markers = []
    for line in (output[0].text or "").split("\n"):
        line = line.strip(" \t\r")
        if line.startswith("B02 ") and any(pattern.fullmatch(line[4:]) for pattern in MARKERS):
            markers.append(line[4:])

    if exit_code != 0:
        return markers, "EXECUTOR_FAILED"
    if (
        any(assembly.get(counter) != "0" for counter in EXIT_CODES)
        or assembly.get("total") != str(len(tests))
        or assembly.get("passed") != str(len(tests))
        or any(test.get("result") != "Pass" or test.find("failure") is not None for test in tests)
    ):
        return markers, "NON_PASS_TESTS"
    identities = [IDENTITY.fullmatch(marker) for marker in markers if marker.startswith("SHA ")]
    if len(identities) != 1 or identities[0].group(1) != sha or identities[0].group(3) != mode:
        return markers, "CHECKOUT_BUILD_OR_MODE"
    databases = [DATABASE.fullmatch(marker) for marker in markers if marker.startswith("POSTGRES ")]
    if len(databases) != 1:
        return markers, "POSTGRES_RUNTIME"
    port = int(databases[0].group(1))
    if not (1024 <= port <= 65535) or port in (7243, 7343, 7443):
        return markers, "POSTGRES_RUNTIME"
    if any(re.search(r" (?:FAIL|FAILED)(?: |$)", marker) for marker in markers):
        return markers, "SCENARIO_FAILED"
    for expected in required_markers(mode):
        if markers.count(expected) != 1:
            return markers, "EXPECTED_UNIQUE_MARKER B02 " + expected
    return markers, None


def main():
    if len(sys.argv) != 5 or not re.fullmatch(r"[0-9]{1,3}", sys.argv[4]):
        print("B-02 rejected: INVALID_ARGUMENTS")
        return 1
    path, sha, mode, exit_code = sys.argv[1:]
    try:
        with Path(path).open("rb") as report:
            data = report.read(MAX_REPORT_BYTES + 1)
    except OSError:
        data = b""
    markers, failure = inspect(data, sha, mode, int(exit_code))
    for marker in markers:
        print("B02 " + marker)
    if failure:
        print("B-02 rejected: " + failure)
        return int(exit_code) or 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
