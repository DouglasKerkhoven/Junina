#!/usr/bin/env python3
"""Disposable client-credentials checks. Never print credentials or tokens."""
import json
import subprocess
from playwright.sync_api import sync_playwright
from support import API, ENV, ISSUER, WORK, HarnessError, Results, http, launch, probe_token, token_claims, wait_ready
from oidc_tests import COMPOSE

results = Results("edge")
TOKEN = ISSUER + "/protocol/openid-connect/token"
ADMIN = "https://id.junina.test:8443/admin/realms/junina-homolog"

def issue(letter, secret=None):
    with http() as session:
        return session.post(TOKEN, data={"grant_type": "client_credentials",
            "client_id": "junina-edge-" + letter,
            "client_secret": secret if secret is not None else ENV["EDGE_" + letter.upper() + "_SECRET"]},
            timeout=20)

def token(letter, secret=None):
    response = issue(letter, secret)
    response.raise_for_status()
    value = response.json()["access_token"]
    claims = token_claims(value)
    assert claims.get("sub") and claims.get("iss") == ISSUER
    assert claims.get("azp", claims.get("client_id")) == "junina-edge-" + letter
    aud = claims.get("aud", [])
    assert "junina-edge" in ([aud] if isinstance(aud, str) else aud)
    assert "junina-api" not in ([aud] if isinstance(aud, str) else aud)
    return value

def request(value, method, path, expected, body=None):
    with http() as session:
        response = session.request(method, API + path, headers={
            "Authorization": "Bearer " + value, "X-Edge-Id": "10000000-0000-4000-8000-000000000001"},
            json=body, timeout=20)
        if response.status_code != expected:
            raise HarnessError(f"status-{response.status_code}-expected-{expected}")
        return response

def main():
    wait_ready()
    values = {}
    for letter in "abcu":
        value = results.case("Client credentials " + letter, lambda letter=letter: token(letter))
        if value:
            values[letter] = value

    def active():
        a = request(values["a"], "GET", "/api/edge/me", 200).json()
        b = request(values["b"], "GET", "/api/edge/me", 200).json()
        assert a["edgeId"] != b["edgeId"]
        request(values["a"], "POST", "/api/edge/heartbeat", 200, {"edgeId": b["edgeId"]})
        request(values["b"], "POST", "/api/edge/heartbeat", 403)
    results.case("Active devices have distinct identities and explicit permissions", active)

    def inactive():
        request(values["c"], "GET", "/api/edge/me", 403)
        request(values["u"], "GET", "/api/edge/me?edgeId=spoof", 403)
        request(values["u"], "POST", "/api/edge/heartbeat", 403, {"clientId": "junina-edge-a"})
    results.case("Suspended and unregistered devices denied", inactive)

    def separation():
        with sync_playwright() as p:
            browser = launch(p)
            try:
                human = probe_token(browser, "a")["access_token"]
            finally:
                browser.close()
        items_before = request(human, "GET", "/api/item", 200).json()
        sales_before = request(human, "GET", "/api/vendas", 200).json()
        request(human, "GET", "/api/edge/me", 401)
        request(values["a"], "GET", "/api/item", 401)
        request(values["a"], "POST", "/api/vendas", 401, {"formaId": 2, "itens": []})
        request(values["b"], "PATCH", "/api/item/baixa", 401, {"itemId": 1, "qtdVendida": 1, "formaId": 2})
        request(values["a"], "GET", "/api/me/permissions", 401)
        assert request(human, "GET", "/api/item", 200).json() == items_before
        assert request(human, "GET", "/api/vendas", 200).json() == sales_before
    results.case("Human and device tokens cannot cross boundaries", separation)

    def rotation():
        with http() as session:
            admin = session.post("https://id.junina.test:8443/realms/master/protocol/openid-connect/token",
                data={"grant_type": "client_credentials", "client_id": "temp-admin",
                      "client_secret": ENV["ADMIN_SECRET"]}, timeout=20)
            admin.raise_for_status()
            headers = {"Authorization": "Bearer " + admin.json()["access_token"]}
            clients = session.get(ADMIN + "/clients", params={"clientId": "junina-edge-a"},
                                  headers=headers, timeout=20)
            clients.raise_for_status()
            matches = [c for c in clients.json() if c["clientId"] == "junina-edge-a"]
            if len(matches) != 1:
                raise HarnessError("rotation-client-inventory")
            rotated = session.post(ADMIN + "/clients/" + matches[0]["id"] + "/client-secret",
                                   headers=headers, timeout=20)
            rotated.raise_for_status()
            secret = rotated.json()["value"]
            # Private disposable file lets the log auditor check the new secret as well.
            target = WORK / "private/rotated-edge-secret"
            with target.open("x") as output:
                __import__("os").chmod(target, 0o600)
                output.write(secret)
        if secret == ENV["EDGE_A_SECRET"]:
            raise HarnessError("rotation-did-not-change-secret")
        old = issue("a")
        if old.status_code == 200:
            # A rotation policy can retain the previous secret until explicitly invalidated.
            with http() as session:
                invalidated = session.delete(ADMIN + "/clients/" + matches[0]["id"] + "/client-secret/rotated",
                                             headers=headers, timeout=20)
                if invalidated.status_code not in (204, 404):
                    raise HarnessError("rotated-secret-invalidation-failed")
            old = issue("a")
        if old.status_code not in (400, 401):
            raise HarnessError(f"old-secret-status-{old.status_code}")
        values["new_a"] = token("a", secret)
        request(values["a"], "GET", "/api/edge/me", 200)
        request(values["new_a"], "GET", "/api/edge/me", 200)
    results.case("Credential rotation rejects old secret and retains existing access token", rotation)

    def revoke():
        override = WORK / "edge-state-override.yml"
        override.write_text('services:\n  api:\n    environment:\n'
            '      Edge__Devices__0__State: Revoked\n'
            '      Edge__Devices__0__RevokedAt: "2026-01-01T00:00:00Z"\n'
            '      Edge__Devices__0__CredentialVersion: "2"\n'
            '      Edge__Devices__1__State: Suspended\n')
        def recreate(extra):
            result = subprocess.run(COMPOSE + extra + ["up", "-d", "--no-deps", "--no-build",
                "--force-recreate", "api"], capture_output=True, text=True)
            if result.returncode:
                raise RuntimeError("Disposable API recreation failed")
            wait_ready()
        try:
            recreate(["-f", str(override)])
            request(values["a"], "GET", "/api/edge/me", 403)
            request(values["new_a"], "POST", "/api/edge/heartbeat", 403)
            request(values["b"], "GET", "/api/edge/me", 403)
        finally:
            recreate([])
    results.case("Revocation and suspension reject unexpired tokens", revoke)
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "Edge harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())
