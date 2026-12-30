#!/usr/bin/env python3
"""Real Docker network isolation checks using disposable identities and credentials."""
import base64
import concurrent.futures
import json
import os
import re
from pathlib import Path
import subprocess
import time

from playwright.sync_api import sync_playwright
from support import API, ENV, WORK, Results, HarnessError, http, launch, probe_token, token_claims, wait_ready
from edge_tests import token as device_token
from oidc_tests import COMPOSE

results = Results("offline")
EDGE = "https://localhost:" + os.environ.get("OFFLINE_EDGE_PORT", "7445")
CLOUD = "https://localhost:" + os.environ.get("OFFLINE_CLOUD_PORT", "7446")
COMPOSE_OFFLINE = COMPOSE + ["-f", str(WORK.parent / "compose.offline.yml"), "-f", str(WORK / "offline-grants.yml")]
NETWORK = ENV["COMPOSE_PROJECT_NAME"] + "_default"

def command(args, data=None):
    proc = subprocess.run(args, input=data, capture_output=True)
    if proc.returncode:
        raise HarnessError("command-failed-" + str(proc.returncode))
    return proc.stdout

def edge_id():
    value = command(COMPOSE_OFFLINE + ["ps", "-q", "offline-edge"]).decode().strip()
    if not re.fullmatch(r"[a-f0-9]{12,64}", value):
        raise HarnessError("edge-container-missing")
    return value

def request(method, url, expected=200, bearer=None, session_id=None, body=None):
    headers = {}
    if bearer is not None:
        headers["Authorization"] = "Bearer " + bearer
    if session_id is not None:
        headers["Authorization"] = "OfflineSession " + session_id
    with http() as client:
        response = client.request(method, url, headers=headers, json=body, timeout=25)
        if response.status_code != expected:
            raise HarnessError(f"status-{response.status_code}-expected-{expected}")
        return response

def ready():
    wait_ready()
    for _ in range(90):
        try:
            with http() as client:
                if all(client.get(url + "/health", timeout=3).ok for url in (EDGE, CLOUD)):
                    return
        except Exception:
            pass
        time.sleep(2)
    raise HarnessError("offline-services-not-ready")

def control(**changes):
    target = WORK / "offline/control/state.json"
    state = json.loads(target.read_text())
    state.update(changes)
    temp = target.with_suffix(".new")
    temp.write_text(json.dumps(state))
    os.replace(temp, target)

def sign(challenge):
    message = challenge["message"]
    raw = base64.urlsafe_b64decode(message + "=" * (-len(message) % 4))
    signature = command(["openssl", "dgst", "-sha256", "-sign", str(WORK / "private/operator.key")], raw)
    return base64.urlsafe_b64encode(signature).rstrip(b"=").decode()

def challenge(grant):
    return request("POST", EDGE + "/lab/challenge", body={"grant": grant}).json()

def complete(ch, proof=None, expected=200):
    return request("POST", EDGE + "/lab/session", expected=expected, body={
        "challengeId": ch["id"], "signature": proof if proof is not None else sign(ch)
    })

def browser_token(letter):
    # The OIDC suite restarts Keycloak immediately before this suite.
    # Retry only the setup login, with a fresh browser, and record each failure.
    for attempt in range(1, 5):
        try:
            with sync_playwright() as playwright:
                browser = launch(playwright)
                try:
                    return probe_token(browser, letter)["access_token"]
                finally:
                    browser.close()
        except Exception as exc:
            match = re.search(r"net::(ERR_[A-Z_]+)", str(exc))
            code = match.group(1) if match else type(exc).__name__
            print(f"operator probe {letter} attempt {attempt}: {code}", flush=True)
            if attempt == 4:
                raise HarnessError("browser-probe-" + code) from None
            time.sleep(5 * attempt)

def main():
    stage = "services"
    try:
        ready()
        stage = "operator-a"
        human = browser_token("a")
        stage = "operator-b"
        other = browser_token("b")
        stage = "device-token"
        edge_token = device_token("b")
        stage = "edge-container"
        container = edge_id()
    except Exception as exc:
        reason = type(exc).__name__
        if isinstance(exc, HarnessError):
            reason += ":" + str(exc)
        results.rows.append({"scenario": "laboratory prerequisite " + stage,
                             "status": "failed", "errorType": reason})
        return results.finish()

    disconnected = False
    def disconnect():
        nonlocal disconnected
        command(["docker", "network", "disconnect", NETWORK, container])
        disconnected = True
        data = json.loads(command(["docker", "inspect", container]))
        networks = data[0]["NetworkSettings"]["Networks"]
        assert NETWORK not in networks
        assert len(networks) == 1

    def reconnect():
        nonlocal disconnected
        command(["docker", "network", "connect", NETWORK, container])
        disconnected = False

    def sync(expected=200):
        return request("POST", EDGE + "/lab/sync", expected=expected)

    def issue():
        return request("POST", CLOUD + "/lab/issue", bearer=human).json()["grant"]

    def login(grant):
        return complete(challenge(grant)).json()["session"]

    try:
        results.case("Unauthorized operator cannot issue", lambda: request("POST", CLOUD + "/lab/issue", 403, bearer=other))
        results.case("Device cannot issue grants", lambda: request("POST", CLOUD + "/lab/issue", 401, bearer=edge_token))
        results.case("Edge cannot issue grants", lambda: request("POST", EDGE + "/lab/issue", 404))
        results.case("Authenticated trust synchronization", sync)
        grant = results.case("Authorized central issuance", issue)
        if grant is None:
            return results.finish()
        def online():
            assert request("GET", EDGE + "/lab/connectivity").json() == {"cloud": True, "oidc": True}
        results.case("Connectivity before isolation", online)
        if results.case("Disconnect Edge from external Docker network", lambda: (disconnect(), True)[1]) is None:
            return results.finish()
        def offline():
            assert request("GET", EDGE + "/lab/connectivity").json() == {"cloud": False, "oidc": False}
        results.case("Cloud and OIDC unreachable from Edge", offline)
        results.case("Offline synchronization fails without granting new trust", lambda: sync(503))
        ch = results.case("Create local challenge without network", lambda: challenge(grant))
        if ch is None:
            return results.finish()
        proof = sign(ch)
        def concurrent_proof():
            def attempt(_):
                with http() as client:
                    return client.post(EDGE + "/lab/session", json={"challengeId": ch["id"], "signature": proof},
                                       timeout=25)
            with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
                responses = list(pool.map(attempt, range(2)))
            assert sorted(r.status_code for r in responses) == [200, 403]
            return next(r.json()["session"] for r in responses if r.status_code == 200)
        session_id = results.case("One-time proof consumed atomically", concurrent_proof)
        if session_id is None:
            return results.finish()
        results.case("Signed offline grant is rejected by human granular endpoint",
            lambda: request("GET", API + "/api/lab/authorization/scopes", 401, bearer=grant))
        results.case("Local offline session is rejected by human granular endpoint",
            lambda: request("GET", API + "/api/lab/authorization/scopes", 401, session_id=session_id))
        results.case("Local identity and permissions", lambda: (
            request("GET", EDGE + "/lab/identity", session_id=session_id),
            request("GET", EDGE + "/lab/permissions", session_id=session_id)))
        results.case("Permitted technical operation", lambda: request("POST", EDGE + "/lab/operation/lab.operation.read", session_id=session_id))
        results.case("Unpermitted technical operation", lambda: request("POST", EDGE + "/lab/operation/lab.operation.write", 403, session_id=session_id))
        results.case("Replay denied", lambda: complete(ch, proof, 403))
        results.case("Tampered grant denied", lambda: request("POST", EDGE + "/lab/challenge", 403, body={"grant": grant[:-8] + "AAAAAAAA"}))
        results.case("Tenant API rejects offline grant", lambda: request("GET", API + "/api/tenants/me", 401, bearer=grant))
        results.case("Tenant API rejects offline session", lambda: request("GET", API + "/api/tenants/context", 401, session_id=session_id))
        results.case("Commercial API rejects offline grant", lambda: request("GET", API + "/api/item", 401, bearer=grant))
        results.case("Commercial API rejects local session", lambda: request("GET", API + "/api/item", 401, bearer=session_id))
        results.case("Commercial Edge endpoint rejects offline grant", lambda: request("GET", API + "/api/edge/me", 401, bearer=grant))
        results.case("Commercial Edge endpoint rejects local session", lambda: request("GET", API + "/api/edge/me", 401, session_id=session_id))
        results.case("Offline scheme rejects bearer grant", lambda: request("GET", EDGE + "/lab/identity", 401, bearer=grant))
        results.case("Offline scheme rejects bearer session", lambda: request("GET", EDGE + "/lab/identity", 401, bearer=session_id))
        def restart_disconnected():
            command(["docker", "restart", container])
            for _ in range(60):
                try:
                    request("GET", EDGE + "/health")
                    break
                except Exception:
                    time.sleep(2)
            else:
                raise HarnessError("restarted-edge-not-ready")
            data = json.loads(command(["docker", "inspect", container]))
            networks = data[0]["NetworkSettings"]["Networks"]
            if NETWORK in networks or len(networks) != 1:
                raise HarnessError("restart-network-not-isolated")
            offline()
            request("GET", EDGE + "/lab/identity", 401, session_id=session_id)
            request("POST", EDGE + "/lab/challenge", 403, body={"grant": grant})
            sync(503)
            return True
        results.case("Restart while disconnected loses volatile trust and sessions", restart_disconnected)
        reconnect()
        results.case("Connectivity restored", online)
        results.case("Trust reestablished after disconnected restart", sync)
        results.case("Pre-restart session remains invalid after sync",
                     lambda: request("GET", EDGE + "/lab/identity", 401, session_id=session_id))
        control(Version=2, RevokedGrants=[token_claims(grant)["jti"]])
        results.case("Revocation received on reconnect", sync)
        results.case("Revoked session invalidated", lambda: request("GET", EDGE + "/lab/identity", 401, session_id=session_id))
        results.case("Revoked grant rejected", lambda: request("POST", EDGE + "/lab/challenge", 403, body={"grant": grant}))
        control(Version=1, RevokedGrants=[])
        results.case("Cloud rejects state rollback", lambda: sync(503))
        control(Version=3, RevokedGrants=[token_claims(grant)["jti"]])
        results.case("New trusted state accepted", sync)
        old = issue()
        control(Version=4, KeyVersion=2)
        results.case("Signing key rotation synchronized", sync)
        new = issue()
        results.case("Previous key accepted during transition", lambda: challenge(old))
        results.case("New key accepted during transition", lambda: challenge(new))
        control(Version=5, RemovePrevious=True)
        results.case("Compromised key removal synchronized", sync)
        results.case("Removed key rejected", lambda: request("POST", EDGE + "/lab/challenge", 403, body={"grant": old}))
        results.case("Current key remains usable", lambda: challenge(new))
        active = login(new)
        secret_file = WORK / "offline/edge-secret"
        secret = secret_file.read_text()
        try:
            os.chmod(secret_file, 0o600)
            secret_file.write_text("invalid-disposable-credential")
            os.chmod(secret_file, 0o444)
            results.case("Explicit device denial is not treated as disconnection", lambda: sync(403))
            results.case("Device denial invalidates session", lambda: request("GET", EDGE + "/lab/identity", 401, session_id=active))
        finally:
            os.chmod(secret_file, 0o600)
            secret_file.write_text(secret)
            os.chmod(secret_file, 0o444)
        results.case("Device reauthentication restores trust", sync)
        fresh = issue()
        fresh_session = login(fresh)
        disconnect()
        (WORK / "offline/clock/offset").write_text("3601")
        results.case("Grant expiry under simulated time", lambda: request("POST", EDGE + "/lab/challenge", 403, body={"grant": fresh}))
        results.case("Session expiry under simulated time", lambda: request("GET", EDGE + "/lab/identity", 401, session_id=fresh_session))
        results.case("Isolation remains effective during expiry", offline)
    except Exception as exc:
        def fail():
            raise HarnessError("unexpected-" + type(exc).__name__)
        results.case("Laboratory execution", fail)
    finally:
        if disconnected:
            try:
                reconnect()
            except Exception:
                results.case("Restore disposable Docker network", lambda: (_ for _ in ()).throw(HarnessError("network-restore-failed")))
    return results.finish()

if __name__ == "__main__":
    raise SystemExit(main())
