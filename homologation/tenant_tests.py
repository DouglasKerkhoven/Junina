#!/usr/bin/env python3
"""Real OIDC checks against server-owned disposable tenant fixtures."""
import concurrent.futures
import json
import os
from playwright.sync_api import expect, sync_playwright
from support import API, FRONT, WORK, HarnessError, Results, http, launch, login, probe_token, wait_ready
from edge_tests import token as edge_token

results = Results("tenant")
A = "01900000-0000-7000-8000-000000000001"
B = "01900000-0000-7000-8000-000000000002"
C = "01900000-0000-7000-8000-000000000003"
UNKNOWN = "01900000-0000-7000-8000-000000000099"

def main():
    wait_ready()
    tokens = {}
    with sync_playwright() as p:
        browser = launch(p)
        try:
            for user in "abcdefgh":
                value = results.case("Real OIDC user " + user,
                    lambda user=user: probe_token(browser, user)["access_token"])
                if value: tokens[user] = value

            def call(user, path, expected, selection=None, token=None, query=""):
                headers = {}
                if token is not None or user is not None:
                    headers["Authorization"] = "Bearer " + (token if token is not None else tokens[user])
                if selection is not None: headers["X-Tenant-Id"] = selection
                with http() as session:
                    response = session.get(API + path + query, headers=headers, timeout=25)
                    if response.status_code != expected:
                        raise HarnessError(f"status-{response.status_code}-expected-{expected}")
                    return response

            def choices():
                for user, expected in {"a": [A], "b": [B], "c": [A], "d": [A, B],
                    "e": [], "f": [], "g": [], "h": []}.items():
                    rows = call(user, "/api/tenants/me", 200).json()
                    assert sorted(x["tenantId"] for x in rows) == sorted(expected)
                    assert all(set(x) == {"tenantId", "name"} for x in rows)
            results.case("Only active own memberships are listed", choices)

            def selections():
                for user, tenant in [("a", A), ("b", B), ("c", A), ("d", A), ("d", B)]:
                    body = call(user, "/api/tenants/context", 200, tenant).json()
                    assert body["tenantId"] == tenant and body["membershipId"] and body["authorizationVersion"] > 0
                for user, tenant in [("a", B), ("b", A), ("c", B), ("e", A), ("f", A), ("g", A),
                                     ("h", C), ("a", UNKNOWN)]:
                    call(user, "/api/tenants/context", 403, tenant)
            results.case("Authorized and denied tenant selections", selections)

            def malformed():
                for value in [None, "", "bad", "00000000-0000-0000-0000-000000000000", A + "," + B]:
                    call("a", "/api/tenants/context", 400, value)
                call("a", "/api/tenants/context", 400, A, query="?tenantId=" + B)
                call(None, "/api/tenants/context", 401, A)
                call(None, "/api/tenants/context", 401, A, token="invalid")
                call(None, "/api/tenants/context", 401, A, token=edge_token("a"))
            results.case("Invalid selection and identity boundaries", malformed)

            def parallel():
                def run(i):
                    user, tenant, other = ("a", A, B) if i % 2 == 0 else ("b", B, A)
                    assert call(user, "/api/tenants/context", 200, tenant).json()["tenantId"] == tenant
                    call(user, "/api/tenants/context", 403, other)
                with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
                    list(pool.map(run, range(12)))
            results.case("Concurrent requests remain isolated", parallel)

            def revoke():
                path = WORK / "tenant" / "memberships.json"
                original = path.read_bytes()
                document = json.loads(original)
                def replace(data):
                    temp = path.with_suffix(".next")
                    with temp.open("xb") as f: f.write(data)
                    os.chmod(temp, 0o644)
                    os.replace(temp, path)
                try:
                    call("a", "/api/tenants/context", 200, A)
                    member = next(m for m in document["memberships"] if m["tenantId"] == A and m["subject"] ==
                                  # The server provisioned this subject from Keycloak; no token is logged.
                                  __import__("support").token_claims(tokens["a"])["sub"])
                    member["authorizationVersion"] += 1
                    replace(json.dumps(document).encode())
                    assert call("a", "/api/tenants/context", 200, A).json()["authorizationVersion"] == member["authorizationVersion"]
                    member["status"] = "Revoked"
                    replace(json.dumps(document).encode())
                    call("a", "/api/tenants/context", 403, A)
                    member["status"] = "Active"
                    next(t for t in document["tenants"] if t["id"] == A)["status"] = "Suspended"
                    replace(json.dumps(document).encode())
                    call("a", "/api/tenants/context", 403, A)
                    replace(b"{invalid")
                    call("a", "/api/tenants/context", 503, A)
                finally:
                    replace(original)
            results.case("Revocation, suspension, version and source failure", revoke)

            def ui():
                context = browser.new_context()
                stage = "login"
                circuit_statuses = []
                page_errors = []
                page = None
                try:
                    page = context.new_page()
                    # Record bounded categories only. URLs and browser messages can contain tokens.
                    from urllib.parse import urlsplit
                    page.on("response", lambda response: circuit_statuses.append(response.status)
                            if urlsplit(response.url).path.startswith("/_blazor") else None)
                    page.on("pageerror", lambda _: page_errors.append(1))
                    page.goto(FRONT + "/account/login?reauthenticate=true", wait_until="domcontentloaded")
                    login(page, "d")
                    page.wait_for_url(FRONT + "/", timeout=60000)
                    stage = "panel"
                    panel = page.locator('aside[aria-label="Contexto multiempresa em homologação"]')
                    panel.wait_for(timeout=45000)
                    stage = "memberships"
                    selector = panel.locator("#tenant-choice")
                    selector.wait_for(timeout=45000)
                    expect(panel).to_contain_text("globais", timeout=30000)
                    stage = "select-a"
                    selector.select_option(A)
                    active = panel.locator("div").filter(has_text="Tenant ativo:")
                    expect(active).to_contain_text("Tenant A", timeout=30000)
                    stage = "select-b"
                    selector.select_option(B)
                    expect(active).to_contain_text("Tenant B", timeout=30000)
                except Exception as exc:
                    status = "unknown"
                    if page is not None:
                        try:
                            panel = page.locator('aside[aria-label="Contexto multiempresa em homologação"]')
                            if panel.count():
                                text = panel.inner_text(timeout=2000)
                                status = next((label for marker, label in [
                                    ("Renove sua sessão", "unauthenticated"),
                                    ("Contexto indisponível", "unavailable"),
                                    ("Nenhum vínculo ativo", "empty"),
                                    ("Seleção não autorizada", "denied"),
                                    ("Selecionar tenant", "selector"),
                                ] if marker in text), "panel")
                        except Exception:
                            pass
                    codes = ",".join(str(x) for x in sorted(set(circuit_statuses))) or "none"
                    raise HarnessError(f"tenant-ui-{stage}-{type(exc).__name__}-panel-{status}"
                                       f"-circuit-{codes}-pageerrors-{len(page_errors)}") from None
                finally:
                    context.close()
            results.case("Browser selects and switches validated tenant with global-data warning", ui)
        finally:
            browser.close()
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "Tenant harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())

