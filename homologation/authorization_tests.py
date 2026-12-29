#!/usr/bin/env python3
"""Real OIDC users and Junina-owned grants against the disposable API."""
import uuid
import subprocess
from pathlib import Path
from playwright.sync_api import sync_playwright
from support import API, WORK, ISSUER, Results, http, launch, probe_token, token_claims, wait_ready
from oidc_tests import COMPOSE

results = Results("authorization")

def main():
    wait_ready()
    with sync_playwright() as p:
        browser = launch(p)
        tokens = {}
        for user in "abcd":
            token = results.case("OIDC login " + user, lambda user=user: probe_token(browser, user)["access_token"])
            if token:
                tokens[user] = token
        browser.close()

    def request(user, method, path, expected, body=None, key=None):
        if user not in tokens:
            raise RuntimeError("Missing authenticated operator")
        headers = {"Authorization": "Bearer " + tokens[user], "X-Role": "Administrador"}
        if key:
            headers["Idempotency-Key"] = key
        with http() as session:
            response = session.request(method, API + path, headers=headers, json=body, timeout=20)
            if response.status_code != expected:
                raise RuntimeError(f"status-{response.status_code}-expected-{expected}")
            return response

    for user, token in tokens.items():
        claims = token_claims(token)
        expected_subject = f"00000000-0000-4000-8000-{ord(user) - ord('a') + 1:012d}"
        print("identity", user, "issuer-matches", claims.get("iss") == ISSUER,
              "subject-matches", claims.get("sub") == expected_subject)

    def grants():
        expected = {
            "a": {"items.read", "items.create", "items.update", "items.deactivate", "sales.create", "payment-methods.read", "reports.read"},
            "b": {"items.read", "sales.create", "payment-methods.read"},
            "c": {"items.read", "items.create", "items.update", "sales.create", "payment-methods.read", "reports.read"},
            "d": set(),
        }
        for user, permissions in expected.items():
            response = request(user, "GET", "/api/me/permissions?subject=admin", 200)
            actual = set(response.json()["permissions"])
            print("grants", user, "count", len(actual), "match", actual == permissions)
            assert actual == permissions
    results.case("Effective grants are server controlled", grants)

    state = {}
    def create():
        body = {"descricao": "Homolog RBAC " + uuid.uuid4().hex[:10], "valor": 7, "quantidade": 20}
        request("b", "POST", "/api/item", 403, body)
        request("d", "POST", "/api/item", 403, body)
        request("c", "POST", "/api/item", 200, body)
        items = request("a", "GET", "/api/item", 200).json()
        item = next(i for i in items if i["descricao"] == body["descricao"])
        state.update(item=item, body=body)
    results.case("Create and read permissions", create)

    def update():
        item = state["item"]
        body = {**state["body"], "id": item["id"], "valor": 8}
        path = "/api/item/id/" + str(item["id"])
        request("b", "PATCH", path, 403, body)
        request("c", "PATCH", path, 200, body)
        assert request("a", "GET", path, 200).json()["valor"] == 8
    results.case("Update permitted and denied", update)

    def sales():
        item = state["item"]["id"]
        key = str(uuid.uuid4())
        body = {"formaId": 2, "itens": [{"itemId": item, "quantidade": 2}]}
        request("d", "POST", "/api/vendas", 403, body, key)
        request("d", "PATCH", "/api/item/baixa", 403, {"itemId": item, "qtdVendida": 1, "formaId": 2})
        path = "/api/item/id/" + str(item)
        assert request("a", "GET", path, 200).json()["quantidade"] == 20
        first = request("b", "POST", "/api/vendas", 200, body, key).text
        request("c", "POST", "/api/vendas", 409, body, key)
        assert request("b", "POST", "/api/vendas", 200, body, key).text == first
        assert request("a", "GET", path, 200).json()["quantidade"] == 18
        request("b", "PATCH", "/api/item/baixa", 200, {"itemId": item, "qtdVendida": 1, "formaId": 2})
        assert request("a", "GET", path, 200).json()["quantidade"] == 17
    results.case("Sales, legacy route, denial and identity-bound replay", sales)

    def reports():
        request("b", "GET", "/api/vendas", 403)
        request("d", "GET", "/api/vendas", 403)
        request("c", "GET", "/api/vendas", 200)
        request("b", "GET", "/api/vendas/inicio/2020-01-01/fim/2099-12-31", 403)
        request("c", "GET", "/api/vendas/inicio/2020-01-01/fim/2099-12-31", 200)
    results.case("Reports require explicit grant", reports)

    def deactivate():
        path = "/api/item/id/" + str(state["item"]["id"])
        request("c", "DELETE", path, 403)
        request("b", "DELETE", path, 403)
        request("a", "DELETE", path, 200)
        history = request("a", "GET", "/api/vendas", 200).json()
        assert any(s["itemId"] == state["item"]["id"] for s in history)
    results.case("Deactivation preserves history", deactivate)
    def revoked_replay():
        # Recreate only the disposable API with an explicit temporary grant override.
        with sync_playwright() as p:
            browser = launch(p)
            try:
                tokens["a"] = probe_token(browser, "a")["access_token"]
                tokens["b"] = probe_token(browser, "b")["access_token"]
            finally:
                browser.close()
        item = state["item"]["id"]
        body = {"formaId": 2, "itens": [{"itemId": item, "quantidade": 1}]}
        # The previous scenario deactivated this item. Create a separate synthetic item.
        body_item = {"descricao": "Homolog revocation " + uuid.uuid4().hex[:10], "valor": 3, "quantidade": 5}
        request("a", "POST", "/api/item", 200, body_item)
        items = request("a", "GET", "/api/item", 200).json()
        item = next(i["id"] for i in items if i["descricao"] == body_item["descricao"])
        body["itens"][0]["itemId"] = item
        key = str(uuid.uuid4())
        first = request("b", "POST", "/api/vendas", 200, body, key).text
        override = WORK / "revoke-operator.yml"
        override.write_text("services:\n  api:\n    environment:\n      Authorization__HomologationGrants__1__Subject: 00000000-0000-4000-8000-000000000099\n")
        def recreate(extra):
            command = COMPOSE + extra + ["up", "-d", "--no-deps", "--no-build", "--force-recreate", "api"]
            result = subprocess.run(command, capture_output=True, text=True)
            if result.returncode:
                raise RuntimeError("Disposable API recreation failed")
            wait_ready()
        try:
            recreate(["-f", str(override)])
            request("b", "POST", "/api/vendas", 403, body, key)
            assert request("a", "GET", "/api/item/id/" + str(item), 200).json()["quantidade"] == 4
        finally:
            recreate([])
        assert request("b", "POST", "/api/vendas", 200, body, key).text == first
        assert request("a", "GET", "/api/item/id/" + str(item), 200).json()["quantidade"] == 4
    results.case("Revocation denies replay and restored grant preserves original sale", revoked_replay)
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "Authorization harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())
