#!/usr/bin/env python3
"""Verify real disposable component audit chains. Never print event contents."""
import copy
from datetime import datetime, timezone
import hashlib
import json
from itertools import groupby
import re
import subprocess
import tempfile
from pathlib import Path
import uuid

from playwright.sync_api import sync_playwright
from support import API, ENV, WORK, HarnessError, Results, http, launch, probe_token, wait_ready
from offline_tests import COMPOSE_OFFLINE

results = Results("security-audit")
COMPOSE = COMPOSE_OFFLINE + ["-f", str(WORK.parent / "compose.audit.yml")]
EPOCH = datetime(1970, 1, 1, tzinfo=timezone.utc)

def command(args):
    proc = subprocess.run(args, capture_output=True, text=True)
    if proc.returncode:
        raise HarnessError("docker-command-failed")
    return proc.stdout.strip()

def container(service):
    value = command(COMPOSE + ["ps", "-q", service])
    if not re.fullmatch(r"[a-f0-9]{12,64}", value):
        raise HarnessError("container-id-invalid")
    return value

def millis(value):
    dt = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if dt.utcoffset() is None or dt.utcoffset().total_seconds() != 0 or dt.microsecond % 1000:
        raise HarnessError("timestamp-invalid")
    delta = dt - EPOCH
    return (delta.days * 86400 + delta.seconds) * 1000 + delta.microseconds // 1000

def canonical(e):
    # Ordered fields match integrity version 1 in AuditIntegrity.Canonical.
    fields = {
        "integrityVersion": e["integrityVersion"], "streamId": e["streamId"],
        "sequenceNumber": e["sequenceNumber"], "previousHash": e["previousHash"],
        "eventId": e["eventId"], "schemaVersion": e["schemaVersion"], "eventType": e["eventType"],
        "severity": e["severity"], "outcome": e["outcome"],
        "occurredAtUtc": millis(e["occurredAtUtc"]), "recordedAtUtc": millis(e["recordedAtUtc"]),
        "correlationId": e["correlationId"], "traceId": e["traceId"],
        "sourceComponent": e["sourceComponent"], "actorType": e["actorType"],
        "actorIssuer": e["actorIssuer"], "actorSubject": e["actorSubject"], "edgeId": e["edgeId"],
        "resourceType": e["resourceType"], "resourceId": e["resourceId"], "action": e["action"],
        "reasonCode": e["reasonCode"], "metadata": dict(sorted(e["metadata"].items()))
    }
    return json.dumps(fields, ensure_ascii=True, separators=(",", ":")).encode("utf-8")

def verify(events, checkpoint=None):
    try:
        if not events:
            return False
        stream, previous, ids = events[0]["streamId"], None, set()
        if uuid.UUID(stream).int == 0:
            return False
        for number, event in enumerate(events, 1):
            if (event["streamId"] != stream or event["sequenceNumber"] != number or
                event["previousHash"] != previous or event["integrityVersion"] != 1 or
                event["schemaVersion"] != 1 or event["eventId"] in ids or
                hashlib.sha256(canonical(event)).hexdigest().upper() != event["eventHash"]):
                return False
            ids.add(event["eventId"])
            previous = event["eventHash"]
        return checkpoint is None or checkpoint == (stream, len(events), previous)
    except (KeyError, ValueError, TypeError):
        return False

def commercial():
    # Recreate only this disposable project's API after earlier tests restarted it.
    command(COMPOSE + ["up", "-d", "--no-deps", "--no-build", "--force-recreate", "api"])
    wait_ready()
    with sync_playwright() as p:
        browser = launch(p)
        try:
            human = probe_token(browser, "a")["access_token"]
            denied = probe_token(browser, "d")["access_token"]
        finally:
            browser.close()
    def request(method, path, expected, token=human, body=None, key=None):
        headers = {"Authorization": "Bearer " + token, "X-Actor-Id": "forged",
                   "X-Correlation-Id": "forged"}
        if key:
            headers["Idempotency-Key"] = key
        with http() as client:
            response = client.request(method, API + path, headers=headers, json=body, timeout=25)
            if response.status_code != expected:
                raise HarnessError(f"status-{response.status_code}-expected-{expected}")
            return response
    request("GET", "/api/item", 403, denied)
    request("GET", "/api/item", 401, "invalid-synthetic-token")
    item = request("POST", "/api/item", 200, body={"descricao": "Audit synthetic", "valor": 4, "quantidade": 10}).json()
    path = "/api/item/id/" + str(item["id"])
    request("PATCH", path, 200, body={"id": item["id"], "descricao": "Audit synthetic", "valor": 5, "quantidade": 10})
    body = {"formaId": 2, "itens": [{"itemId": item["id"], "quantidade": 2}]}
    key = str(uuid.uuid4())
    first = request("POST", "/api/vendas", 200, body=body, key=key)
    replay = request("POST", "/api/vendas", 200, body=body, key=key)
    if first.text != replay.text:
        raise HarnessError("replay-mismatch")
    request("POST", "/api/vendas", 409, body={"formaId": 2, "itens": [{"itemId": item["id"], "quantidade": 999}]},
            key=str(uuid.uuid4()))
    request("PATCH", "/api/item/baixa", 200, body={"itemId": item["id"], "qtdVendida": 1, "formaId": 2})
    request("DELETE", path, 200)
    return str(uuid.UUID(first.headers["X-Correlation-Id"]))

def collect():
    data = {}
    with tempfile.TemporaryDirectory(prefix="audit-evidence-", dir=WORK) as temporary:
        for service in ("api", "offline-cloud", "offline-edge"):
            path = Path(temporary) / (service + ".ndjson")
            command(["docker", "cp", container(service) + ":/tmp/junina-security-audit.ndjson", str(path)])
            rows = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line]
            raw = path.read_text(encoding="utf-8")
            secrets = [v for k, v in ENV.items() if k.endswith(("_SECRET", "_PASSWORD")) and v]
            if any(secret in raw for secret in secrets) or re.search(r"eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+", raw):
                raise HarnessError("credential-in-audit")
            if "BEGIN PRIVATE KEY" in raw or "BEGIN RSA PRIVATE KEY" in raw:
                raise HarnessError("private-key-in-audit")
            data[service] = rows
    return data

def main():
    correlation = results.case("Real commercial actions and idempotent replay", commercial)
    data = results.case("Collect disposable component evidence and scan secrets", collect)
    if correlation is None or data is None:
        return results.finish()
    def chains():
        for rows in data.values():
            seen = set()
            for stream, group in groupby(rows, key=lambda event: event["streamId"]):
                if stream in seen or not verify(list(group)):
                    raise HarnessError("chain-invalid")
                seen.add(stream)
            if not seen:
                raise HarnessError("chain-empty")
        return True
    results.case("Verify all component chains", chains)
    def commercial_events():
        rows = data["api"]
        types = [r["eventType"] for r in rows]
        required = {"commercial.item.created", "commercial.item.updated", "commercial.item.deactivated",
                    "commercial.sale.created", "commercial.sale.rejected", "commercial.sale.idempotent_replay",
                    "commercial.stock.debited", "authorization.denied", "authentication.token.rejected"}
        if not required.issubset(types):
            raise HarnessError("commercial-events-missing")
        matching = [r for r in rows if r["correlationId"] == correlation]
        if not {"authorization.granted", "commercial.sale.created"}.issubset({r["eventType"] for r in matching}):
            raise HarnessError("correlation-missing")
        if sum(r["eventType"] == "commercial.sale.created" for r in rows) != 2:
            raise HarnessError("sale-duplicated")
        for r in rows:
            if r["eventType"] == "authentication.token.rejected" and (r["actorType"] != 4 or r["actorSubject"] is not None):
                raise HarnessError("untrusted-identity")
        return True
    results.case("Commercial events, correlation and untrusted identity", commercial_events)
    def offline_events():
        cloud = {r["eventType"] for r in data["offline-cloud"]}
        edge = {r["eventType"] for r in data["offline-edge"]}
        if not {"offline.grant.issued", "edge.authentication.succeeded"}.issubset(cloud):
            raise HarnessError("cloud-events-missing")
        required = {"offline.trust.updated", "offline.connectivity.lost", "offline.connectivity.restored",
                    "offline.authentication.succeeded", "offline.session.created", "offline.challenge.replay_detected",
                    "offline.permission.denied", "offline.revocation.received", "offline.key.rotated",
                    "offline.session.expired", "offline.grant.rejected"}
        if not required.issubset(edge):
            raise HarnessError("offline-events-missing:" + ",".join(sorted(required - edge)))
        if not any(r["actorType"] == 2 and r["eventType"] == "offline.session.created" for r in data["offline-edge"]):
            raise HarnessError("offline-identity-missing")
        return True
    results.case("Offline audit survives real network isolation and reconnection", offline_events)
    def tamper():
        original = data["api"]
        checkpoint = (original[0]["streamId"], len(original), original[-1]["eventHash"])
        altered = copy.deepcopy(original)
        altered[0]["reasonCode"] = 999
        if (verify(altered, checkpoint) or verify(original[1:], checkpoint) or
            verify([original[1], original[0]] + original[2:], checkpoint) or
            verify([original[0]] + original, checkpoint) or verify(original[:-1], checkpoint)):
            raise HarnessError("tamper-not-detected")
        return True
    results.case("Synthetic copies detect alteration, deletion, reorder, duplication and truncation", tamper)
    summary = {service: len(rows) for service, rows in data.items()}
    (WORK / "security-audit-counts.json").write_text(json.dumps(summary), encoding="utf-8")
    print("security-audit event counts", json.dumps(summary))
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "audit harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())
