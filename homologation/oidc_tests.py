#!/usr/bin/env python3
import json
import subprocess
import time
from playwright.sync_api import sync_playwright
from support import API, ENV, ISSUER, WORK, HarnessError, Results, http, launch, probe_token, token_claims, token_header, wait_ready

results = Results("oidc")
COMPOSE = ["docker", "compose", "--env-file", str(WORK / "runtime.env"),
           "-p", ENV["COMPOSE_PROJECT_NAME"], "-f", str(WORK.parent / "compose.yml"), "-f", str(WORK / "grants.yml")]

def compose(*args):
    result = subprocess.run(COMPOSE + list(args), capture_output=True, text=True)
    if result.returncode:
        lower = result.stderr.lower()
        reason = ("not-found" if "not found" in lower or "no such" in lower else
                  "permission" if "permission denied" in lower else
                  "unavailable" if "cannot connect" in lower else "compose-error")
        raise HarnessError(f"{args[0]}-{args[1]}-exit-{result.returncode}-{reason}")

def require(value):
    if value is None:
        raise RuntimeError("Prerequisite failed")
    return value

def api(token=None, expected=200):
    with http() as session:
        headers = {"Authorization": "Bearer " + token} if token else {}
        response = session.get(API + "/api/item", headers=headers, timeout=30)
        assert response.status_code == expected
        return response

def machine(scope="junina-api"):
    with http() as session:
        response = session.post(ISSUER + "/protocol/openid-connect/token", data={
            "grant_type": "client_credentials", "client_id": "junina-machine",
            "client_secret": ENV["PROBE_SECRET"], "scope": scope
        }, timeout=20)
        response.raise_for_status()
        return response.json()["access_token"]

def rotate_key():
    with http() as session:
        response = session.post("https://id.junina.test:8443/realms/master/protocol/openid-connect/token",
            data={"grant_type": "client_credentials", "client_id": "temp-admin",
                  "client_secret": ENV["ADMIN_SECRET"]}, timeout=20)
        response.raise_for_status()
        headers = {"Authorization": "Bearer " + response.json()["access_token"]}
        base = "https://id.junina.test:8443/admin/realms/junina-homolog"
        realm = session.get(base, headers=headers, timeout=20)
        realm.raise_for_status()
        response = session.post(base + "/components", headers=headers, json={
            "name": "homolog-rotation", "providerId": "rsa-generated",
            "providerType": "org.keycloak.keys.KeyProvider", "parentId": realm.json()["id"],
            "config": {"priority": ["1000"], "enabled": ["true"], "active": ["true"], "keySize": ["2048"]}
        }, timeout=20)
        assert response.status_code == 201

def main():
    metadata = results.case("OIDC discovery and JWKS", wait_ready)
    def jwks():
        data = require(metadata)
        assert data["issuer"] == ISSUER
        with http() as session:
            response = session.get(data["jwks_uri"], timeout=20)
            response.raise_for_status()
            assert response.json()["keys"]
    results.case("Published signing keys", jwks)
    results.case("No token is rejected", lambda: api(expected=401))
    with sync_playwright() as p:
        browser = launch(p)
        tokens = results.case("Authorization code with PKCE", lambda: probe_token(browser))
        other = results.case("Other issuer issues token", lambda: probe_token(browser, realm="junina-other"))
        no_scope = results.case("Token without API scope", lambda: probe_token(browser, scope=""))
        browser.close()
    access = tokens["access_token"] if tokens else None
    results.case("Valid access token accepted", lambda: api(require(access)))
    def id_token():
        value = require(tokens)["id_token"]
        aud = token_claims(value)["aud"]
        assert "junina-api" in ([aud] if isinstance(aud, str) else aud)
        api(value, 401)
    results.case("ID token with API audience rejected", id_token)
    results.case("Wrong audience rejected", lambda: api(require(no_scope)["access_token"], 401))
    results.case("Other issuer rejected", lambda: api(require(other)["access_token"], 401))
    def tamper():
        parts = require(access).split(".")
        parts[2] = ("A" if parts[2][0] != "A" else "B") + parts[2][1:]
        api(".".join(parts), 401)
    results.case("Tampered signature rejected", tamper)
    results.case("Malformed token rejected", lambda: api("not-a-jwt", 401))
    def user_access():
        with sync_playwright() as p:
            browser = launch(p)
            try:
                return probe_token(browser, "a")["access_token"]
            finally:
                browser.close()
    def rotate():
        before = user_access()
        api(before)
        rotate_key()
        after = user_access()
        assert token_header(before)["kid"] != token_header(after)["kid"]
        deadline = time.monotonic() + 360
        refresh_at = time.monotonic() + 35
        while time.monotonic() < deadline:
            if time.monotonic() >= refresh_at:
                after = user_access()
                refresh_at = time.monotonic() + 35
            try:
                api(after)
                return
            except AssertionError:
                time.sleep(5)
        raise AssertionError("Signing-key refresh did not converge")
    results.case("Signing key rotation and metadata refresh", rotate)
    def unavailable():
        value = user_access()
        api(value)
        compose("stop", "keycloak")
        try:
            api(value)
            compose("restart", "api")
            deadline = time.monotonic() + 60
            with http() as session:
                while time.monotonic() < deadline:
                    try:
                        if session.get(API + "/api/item", timeout=3).status_code == 401:
                            break
                    except Exception:
                        pass
                    time.sleep(2)
            api(value, 401)
        finally:
            compose("start", "keycloak")
            wait_ready()
    results.case("Provider outage with warm and cold metadata cache", unavailable)
    def expired():
        value = require(access)
        expiry = token_claims(value)["exp"]
        time.sleep(max(0, expiry + 35 - time.time()))
        api(value, 401)
    results.case("Expired token rejected", expired)
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "OIDC harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())

def start_existing(service):
    # Compose start may also restart the one-shot seed dependency. Start only this container.
    result = subprocess.run(COMPOSE + ["ps", "--all", "--quiet", service], capture_output=True, text=True, check=True)
    container = result.stdout.strip()
    if not container or any(c not in "0123456789abcdef" for c in container):
        raise HarnessError("container-id-unavailable")
    result = subprocess.run(["docker", "start", container], capture_output=True, text=True)
    if result.returncode:
        raise HarnessError("container-start-failed")
