#!/usr/bin/env python3
"""Real Keycloak, API, SQLite and browser checks for the disposable authorization lab."""
import concurrent.futures
import contextlib
import copy
import json
import os
from pathlib import Path
from playwright.sync_api import expect, sync_playwright
from support import API, FRONT, WORK, Results, HarnessError, http, launch, login, probe_token, wait_ready
from edge_tests import token as device_token

results = Results("granular")
A = "01900000-0000-7000-8000-000000000001"
B = "01900000-0000-7000-8000-000000000002"
def rid(tenant, number):
    return f"01910000-0000-7000-{tenant:04d}-{number:012d}"

@contextlib.contextmanager
def temporary_document(path, change):
    # Only the fixture created for this disposable run may be replaced.
    if path != WORK / "tenant" / "authorization.json" or path.is_symlink():
        raise RuntimeError("Unexpected fixture path")
    original = path.read_bytes()
    data = json.loads(original)
    changed = change(copy.deepcopy(data))
    def write(value):
        temp = path.with_suffix(".granular-next")
        with temp.open("xb") as output:
            output.write(value)
        os.chmod(temp, 0o644)
        os.replace(temp, path)
    write(json.dumps(changed).encode())
    try:
        yield
    finally:
        write(original)

def main():
    wait_ready()
    with sync_playwright() as p:
        browser = launch(p)
        try:
            tokens = {u: probe_token(browser, u)["access_token"] for u in "abcde"}
            edge = device_token("a")
            def call(user, tenant, path, expected=200, method="GET", body=None, extra=None):
                headers = {"Authorization": "Bearer " + (edge if user == "edge" else tokens[user]),
                           "X-Tenant-Id": tenant}
                if extra: headers.update(extra)
                with http() as session:
                    response = session.request(method, API + "/api/lab/authorization" + path,
                        headers=headers, json=body, timeout=25)
                if response.status_code != expected:
                    raise HarnessError(f"status-{response.status_code}-expected-{expected}")
                return response
            def resource(user, tenant, kind, id, status=200):
                return call(user, tenant, f"/resources/{kind}/{id}", status)
            results.case("Tenant administrator reads tenant and companies", lambda: (
                resource("a", A, "Tenant", A), resource("a", A, "Company", rid(1, 10)),
                resource("a", A, "Company", rid(1, 20))))
            results.case("Company scope denies sibling company and product", lambda: (
                resource("c", A, "Company", rid(1, 10)), resource("c", A, "Company", rid(1, 20), 404),
                resource("c", A, "Product", rid(1, 23), 404)))
            results.case("Cross tenant and known foreign identifiers are denied", lambda: (
                call("a", B, "/scopes", 403), resource("a", A, "Product", rid(2, 13), 404)))
            results.case("No membership and device identity are denied", lambda: (
                call("e", A, "/scopes", 403), call("edge", A, "/scopes", 401)))
            def effective_scopes():
                for tenant in (A, B):
                    scopes = call("d", tenant, "/scopes").json()
                    if not any(s["kind"] == "Company" and "product.create" in s["permissions"] for s in scopes):
                        raise HarnessError("missing-company-permission")
            results.case("Effective scopes for both memberships", effective_scopes)
            results.case("Establishment event and inventory ownership", lambda: (
                resource("c", A, "Establishment", rid(1, 11)), resource("c", A, "Event", rid(1, 12)),
                resource("c", A, "Event", rid(1, 22), 404)))
            results.case("Unknown and missing resources", lambda: (
                resource("c", A, "CashRegister", rid(1, 99), 404),
                resource("c", A, "Product", rid(1, 99), 404),
                call("c", A, "/resources/Unknown/bad", 400)))
            results.case("Header and body cannot assign ownership", lambda: (
                call("c", A, "/scopes?tenantId=" + B, 400),
                call("c", A, f"/companies/{rid(1, 10)}/products", 400, "POST",
                    {"sku": "invalid", "tenantId": B})))
            results.case("Authorized synthetic write and denied sibling write", lambda: (
                call("c", A, f"/companies/{rid(1, 10)}/products", 201, "POST", {"sku": "granular-created"}),
                call("c", A, f"/companies/{rid(1, 20)}/products", 404, "POST", {"sku": "granular-denied"})))
            def verify_rows():
                rows = call("a", A, "/products").json()
                assert any(p["sku"] == "granular-created" for p in rows)
                assert not any(p["sku"] == "granular-denied" for p in rows)
            results.case("Denied write left no product", verify_rows)
            def revoke(rows):
                for row in rows:
                    if row["tenantId"] == A:
                        for assignment in row["assignments"]: assignment["revoked"] = True
                return rows
            def revoked():
                with temporary_document(WORK / "tenant/authorization.json", revoke):
                    resource("c", A, "Product", rid(1, 13), 404)
                    call("c", A, f"/companies/{rid(1, 10)}/products", 404, "POST", {"sku": "revoked"})
                resource("c", A, "Product", rid(1, 13))
            results.case("Revocation applies to an existing token", revoked)
            def expire(rows):
                for row in rows:
                    for assignment in row["assignments"]: assignment["expiresAt"] = "2021-01-01T00:00:00Z"
                return rows
            def expired():
                with temporary_document(WORK / "tenant/authorization.json", expire):
                    resource("c", A, "Product", rid(1, 13), 404)
            results.case("Expired assignments are denied", expired)
            def version():
                def change(rows):
                    for row in rows: row["version"]["value"] += 1
                    return rows
                with temporary_document(WORK / "tenant/authorization.json", change):
                    resource("c", A, "Product", rid(1, 13), 404)
            results.case("Authorization version mismatch is denied", version)
            def concurrent_reads():
                def read(i):
                    return resource("c" if i % 2 == 0 else "b", A if i % 2 == 0 else B,
                        "Product", rid(1 if i % 2 == 0 else 2, 13)).status_code
                with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
                    assert list(pool.map(read, range(12))) == [200] * 12
            results.case("Concurrent requests remain isolated", concurrent_reads)
            def ui():
                context = browser.new_context()
                stage = "login"
                try:
                    page = context.new_page()
                    page.goto(FRONT + "/account/login?reauthenticate=true", wait_until="domcontentloaded")
                    login(page, "d")
                    page.wait_for_url(FRONT + "/", timeout=60000)
                    stage = "selector"
                    selector = page.locator("#tenant-choice")
                    selector.wait_for(timeout=45000)
                    stage = "select-first"
                    selector.select_option(A)
                    panel = page.locator('[aria-label="Autorização granular experimental"]')
                    stage = "first-permissions"
                    expect(panel).to_contain_text("product.create", timeout=30000)
                    stage = "select-second"
                    selector.select_option(B)
                    stage = "second-permissions"
                    expect(panel).to_contain_text(rid(2, 10), timeout=30000)
                    stage = "clear-old-permissions"
                    expect(panel).not_to_contain_text(rid(1, 10), timeout=30000)
                except Exception as exc:
                    flags = []
                    if "page" in locals():
                        try:
                            flags.append("interactive-" + str(page.locator('main[data-interactive="true"]').count()))
                            flags.append("selector-" + str(page.locator("#tenant-choice").count()))
                            flags.append("tenant-panel-" + str(page.locator('aside[aria-label="Contexto multiempresa em homologação"]').count()))
                            panel = page.locator('aside[aria-label="Contexto multiempresa em homologação"]')
                            if panel.count():
                                text = panel.inner_text(timeout=2000)
                                for marker, label in (("Tenant ativo:", "active"), ("Selecionar tenant", "choices"),
                                                      ("Contexto indisponível", "unavailable"),
                                                      ("Nenhum vínculo ativo", "empty"), ("Renove sua sessão", "expired")):
                                    if marker in text: flags.append(label)
                        except Exception:
                            flags.append("diagnostic-unavailable")
                    raise HarnessError("browser-stage-" + stage + "-" + type(exc).__name__ +
                                       "-" + "-".join(flags)) from None
                finally:
                    context.close()
            results.case("Browser switches authorized scopes without stale permissions", ui)
        finally:
            browser.close()
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "Granular harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())
