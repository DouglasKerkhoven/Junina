#!/usr/bin/env python3
import hashlib
from contextlib import contextmanager
import json
import subprocess
import sys
import time
import uuid
from urllib.parse import urlsplit
from playwright.sync_api import expect, sync_playwright
from support import API, ENV, FRONT, WORK, HarnessError, Results, http, launch, login, probe_token, token_claims
from oidc_tests import machine, compose, start_existing, wait_ready

results = Results("browser")

@contextmanager
def stage(name):
    try:
        yield
    except HarnessError:
        raise
    except Exception as exc:
        message = str(exc).lower()
        markers = (("interrupted by another navigation", "interrupted"),
                   ("execution context was destroyed", "context-destroyed"),
                   ("timeout", "timeout"), ("navigation", "navigation"), ("securityerror", "security"),
                   ("strict mode violation", "strict"), ("target closed", "closed"),
                   ("timeout", "timeout"), ("not attached", "detached"))
        reason = next((label for match, label in markers if match in message), type(exc).__name__)
        raise HarnessError(name + "-" + reason) from None

def open_login(page, user):
    with stage("login-navigation"):
        for attempt in range(3):
            try:
                page.goto(FRONT + "/account/login?reauthenticate=true", wait_until="commit", timeout=30000)
                break
            except Exception as exc:
                if attempt == 2 or "interrupted" not in str(exc).lower():
                    raise
                page.wait_for_timeout(500)
    with stage("login-form"):
        login(page, user)
    with stage("login-return-url"):
        page.wait_for_url(FRONT + "/", wait_until="load", timeout=60000)
    with stage("login-return-ready"):
        ready(page)

def reauthenticate_same_user(page, user):
    page.locator("#password").wait_for(state="visible", timeout=30000)
    if page.locator("#username").is_visible():
        page.locator("#username").fill("operador-" + user)
    page.locator("#password").fill(ENV["USER_" + user.upper() + "_PASSWORD"])
    page.locator("#kc-login").click(no_wait_after=True)

def ready(page):
    page.locator('main[data-interactive="true"]').wait_for(state="attached", timeout=45000)

def visible(page, selector):
    page.locator(selector).first.wait_for(state="visible", timeout=30000)

def main():
    wait_ready()
    with sync_playwright() as p:
        browser = launch(p)
        a = browser.new_context()
        page = a.new_page()
        state = {}
        def initial():
            with http() as s:
                response = s.get(FRONT + "/itens", allow_redirects=False, timeout=20)
                assert response.status_code in (302, 303) and "/account/login" in response.headers["Location"]
        results.case("Anonymous frontend redirects to login", initial)
        navigation = []
        def record(response):
            if not response.request.is_navigation_request():
                return
            u = urlsplit(response.url)
            host = "frontend" if u.hostname == "localhost" else "identity" if u.hostname == "id.junina.test" else "other"
            path = u.path
            route = (path if path in ("/", "/account/login", "/signin-oidc", "/account/signed-out")
                     else "/authorize" if path.endswith("/protocol/openid-connect/auth")
                     else "/login-actions" if "/login-actions/" in path else "/other")
            location = response.headers.get("location", "")
            dest = urlsplit(location)
            dest_host = ("frontend" if dest.hostname == "localhost" else "identity" if dest.hostname == "id.junina.test"
                         else "relative" if not dest.hostname else "other")
            dest_path = (dest.path if dest.path in ("/", "/account/login", "/signin-oidc") else
                         "/authorize" if dest.path.endswith("/protocol/openid-connect/auth") else "/other")
            marker = " return-url" if "ReturnUrl=" in dest.query or "returnUrl=" in dest.query else ""
            flow = " flow-v2" if response.headers.get("x-junina-login-flow") == "oidc-v2" else ""
            navigation.append(f"{host} {route} {response.status}{flow} -> {dest_host} {dest_path}{marker}")
        page.on("response", record)
        def login_a():
            page.goto(FRONT + "/account/login", wait_until="domcontentloaded")
            assert urlsplit(page.url).hostname == "id.junina.test"
            reauthenticate_same_user(page, "a")
            page.wait_for_url(FRONT + "/", wait_until="load", timeout=60000)
            ready(page)
            cookies = a.cookies()
            auth = [c for c in cookies if c["name"].startswith(".AspNetCore.Cookies")]
            assert auth and auth[0]["secure"] and auth[0]["httpOnly"]
            return True
        logged = results.case("OIDC login, callback and secure cookie", login_a)
        if not logged:
            print("Login navigation:", " | ".join(navigation[-30:]))
        if "--smoke" in sys.argv:
            a.close()
            browser.close()
            return results.finish()
        if not logged:
            for name in ("Items page", "Create item", "Register sale", "Reports", "Token storage",
                         "Session isolation", "Pending recovery", "Session expiration", "Restart", "API outage", "Provider outage"):
                results.blocked(name)
            browser.close()
            return results.finish()

        def items():
            page.goto(FRONT + "/itens", wait_until="domcontentloaded")
            ready(page)
            try:
                visible(page, "text=Homolog Milho")
            except Exception:
                content = page.locator("body").inner_text()
                markers = ("Você não tem permissão para acessar esta página.", "Sua sessão expirou.",
                           "Não foi possível consultar suas permissões.", "Estoque da Festa Junina")
                print("items page markers:", ", ".join(str(i) for i, marker in enumerate(markers) if marker in content) or "none")
                raise
        results.case("Authenticated items page", items)
        description = "Homolog Browser " + uuid.uuid4().hex[:10]
        def create():
            page.get_by_role("button", name="Adicionar Novo Item").click()
            page.get_by_placeholder("Descrição").fill(description)
            page.get_by_placeholder("Quantidade").fill("20")
            page.get_by_placeholder("Valor").fill("7")
            page.get_by_role("button", name="Salvar").click()
            visible(page, "text=" + description)
        results.case("Create synthetic item", create)

        def sale():
            page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
            ready(page)
            row = page.locator("tr").filter(has_text=description)
            row.locator("input[type=number]").fill("2")
            row.locator("input[type=number]").blur()
            page.locator("#formaPagamento").select_option("2")
            page.get_by_role("button", name="Confirmar Venda").click()
            visible(page, "text=A venda foi registrada com sucesso")
        results.case("Transactional sale through frontend", sale)

        def report():
            page.goto(FRONT + "/relatorio-vendas", wait_until="domcontentloaded")
            ready(page)
            visible(page, "text=" + description)
        results.case("Sales report through frontend", report)

        def storage():
            assert page.evaluate("""() => ![...Object.values(localStorage), ...Object.values(sessionStorage)]
                .some(v => typeof v === 'string' && /eyJ[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+\\./.test(v))""")
        results.case("No JWT in browser storage", storage)

        def simultaneous():
            b = browser.new_context()
            try:
                second = b.new_page()
                open_login(second, "b")
                visible(second, "text=Festa Junina")
                ca = [c["value"] for c in a.cookies() if c["name"].startswith(".AspNetCore.Cookies")]
                cb = [c["value"] for c in b.cookies() if c["name"].startswith(".AspNetCore.Cookies")]
                assert ca and cb and ca != cb
            finally:
                b.close()
        results.case("Two simultaneous user sessions", simultaneous)

        def pending_setup():
            with stage("probe"):
                tokens = probe_token(browser)
                token = tokens["access_token"]
                claims = token_claims(tokens["id_token"])
            owner = hashlib.sha256((claims["iss"] + "\0" + claims["sub"]).encode()).hexdigest().upper()
            with stage("api-seed"), http() as s:
                headers = {"Authorization": "Bearer " + token}
                response = s.get(API + "/api/item", headers=headers, timeout=20)
                response.raise_for_status()
                item = next(x for x in response.json() if x["descricao"] == description)
                key = str(uuid.uuid4())
                body = {"formaId": 2, "itens": [{"itemId": item["id"], "quantidade": 1}]}
                response = s.post(API + "/api/vendas", headers={**headers, "Idempotency-Key": key}, json=body, timeout=20)
                assert response.status_code == 200
                state.update(key=key, body=body, owner=owner, item=item["id"])
            attempt = {"idempotencyKey": key, "request": body, "state": 1,
                       "createdAtUtc": "2026-01-01T00:00:00Z", "ownerIdentity": owner}
            payload = json.dumps(["junina.pending-sale.v2." + owner, json.dumps(attempt)])
            script = ("(() => { if (location.origin !== " + json.dumps(FRONT) + ") return; "
                      "if (sessionStorage.getItem('__homolog_seeded')) return; "
                      "const [key,value] = " + payload + "; "
                      "sessionStorage.setItem(key,value); sessionStorage.setItem('__homolog_seeded','1'); })();")
            page.add_init_script(script=script)
            with stage("pending-storage"):
                page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
                ready(page)
                visible(page, "button:has-text('Reenviar tentativa')")
                page.reload(wait_until="domcontentloaded")
                ready(page)
                visible(page, "button:has-text('Reenviar tentativa')")
            return True
        pending = results.case("Prepare uncertain committed sale with original key", pending_setup)

        def install_operator(user):
            # Authenticate with the real provider in a clean context, then install only
            # the local application cookie in the tab whose sessionStorage is under test.
            fresh = browser.new_context()
            try:
                fresh_page = fresh.new_page()
                open_login(fresh_page, user)
                cookies = [c for c in fresh.cookies(FRONT) if c["name"].startswith(".AspNetCore.Cookies")]
                if not cookies:
                    raise HarnessError("local-auth-cookie-missing")
                a.clear_cookies()
                a.add_cookies(cookies)
            finally:
                fresh.close()

        def switch_user():
            assert pending
            other_tab = a.new_page()
            try:
                with stage("duplicate-tab"):
                    saved = page.evaluate("() => Object.entries(sessionStorage)")
                    other_tab.goto(FRONT + "/vendas", wait_until="domcontentloaded")
                    other_tab.evaluate("(entries) => { for (const [key, value] of entries) sessionStorage.setItem(key, value); }", saved)
                    other_tab.reload(wait_until="domcontentloaded")
                    ready(other_tab)
                    visible(other_tab, "button:has-text('Reenviar tentativa')")
                with stage("logout-a"):
                    page.locator("form[action='/account/logout'] button").click()
                    page.wait_for_url(FRONT + "/account/signed-out", timeout=30000)
                with stage("stale-circuit"):
                    other_tab.get_by_role("button", name="Reenviar tentativa").click()
                    visible(other_tab, ".alert-danger")
                other_tab.close()
                with stage("login-b"):
                    install_operator("b")
                    page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
                    ready(page)
                    expect(page.get_by_role("button", name="Confirmar Venda")).to_be_enabled(timeout=30000)
                    if page.get_by_role("button", name="Reenviar tentativa").count() != 0:
                        raise HarnessError("user-b-has-pending-sale")
                with stage("return-a"):
                    page.locator("form[action='/account/logout'] button").click()
                    page.wait_for_url(FRONT + "/account/signed-out", timeout=30000)
                    install_operator("a")
                    page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
                    ready(page)
                    visible(page, "button:has-text('Reenviar tentativa')")
            finally:
                if not other_tab.is_closed():
                    other_tab.close()
        switched = results.case("Logout across tabs and user switch preserve ownership", switch_user)
        if switched is None and results.rows[-1]["status"] == "failed":
            u = urlsplit(page.url)
            host = "frontend" if u.hostname == "localhost" else "identity" if u.hostname == "id.junina.test" else "other"
            path = (u.path if u.path in ("/", "/account/login", "/signin-oidc", "/account/signed-out")
                    else "/login-actions" if "/login-actions/" in u.path else "/other")
            print("Switch location:", host, path)
            print("Switch form state:", "username" if page.locator("#username").count() else "no-username",
                  "error" if page.locator("#input-error, #kc-error-message").count() else "no-error")
            print("Switch navigation:", " | ".join(navigation[-25:]))

        def expire_reauthenticate():
            assert pending
            # The homolog frontend token lasts 90 seconds and the cache expires 30 seconds earlier.
            time.sleep(65)
            with stage("expired-request"):
                page.get_by_role("button", name="Reenviar tentativa").click()
                visible(page, ".alert-danger")
            with stage("renew-login"):
                page.get_by_role("link", name="Renovar sessão").click(no_wait_after=True)
                reauthenticate_same_user(page, "a")
                page.wait_for_url(FRONT + "/", wait_until="load", timeout=60000)
                ready(page)
            with stage("reload-pending"):
                page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
                ready(page)
                visible(page, "button:has-text('Reenviar tentativa')")
            with stage("replay-check"):
                token = probe_token(browser, "a")["access_token"]
                with http() as s:
                    headers = {"Authorization": "Bearer " + token}
                    before = s.get(API + "/api/vendas", headers=headers, timeout=20).json()
                    stock_before = s.get(API + "/api/item/id/" + str(state["item"]), headers=headers, timeout=20).json()
                    page.get_by_role("button", name="Reenviar tentativa").click()
                    visible(page, "text=A venda foi registrada com sucesso")
                    after = s.get(API + "/api/vendas", headers=headers, timeout=20).json()
                    stock_after = s.get(API + "/api/item/id/" + str(state["item"]), headers=headers, timeout=20).json()
                    assert len(before) == len(after) and stock_before["quantidade"] == stock_after["quantidade"]
        results.case("Expiration, reauthentication and idempotent pending replay", expire_reauthenticate)

        def restart():
            compose("restart", "frontend")
            wait_ready()
            seen = []
            page.on("response", lambda response: seen.append(urlsplit(response.url).path))
            page.goto(FRONT + "/itens", wait_until="domcontentloaded", timeout=60000)
            page.wait_for_url(FRONT + "/", wait_until="load", timeout=60000)
            ready(page)
            page.goto(FRONT + "/itens", wait_until="domcontentloaded")
            ready(page)
            visible(page, "text=Homolog Milho")
            assert "/account/login" in seen
        results.case("Frontend restart requires a new local session", restart)

        def permission_navigation():
            for user in ("b", "c", "d"):
                context = browser.new_context()
                try:
                    operator = context.new_page()
                    open_login(operator, user)
                    operator.goto(FRONT + "/itens", wait_until="domcontentloaded")
                    ready(operator)
                    if user == "d":
                        visible(operator, "text=Você não tem permissão para acessar esta página.")
                        assert operator.get_by_role("link", name="Itens", exact=True).count() == 0
                        continue
                    visible(operator, "text=Homolog Milho")
                    if user == "b":
                        assert operator.get_by_role("button", name="Adicionar Novo Item").count() == 0
                        assert operator.get_by_role("button", name="Desativar", exact=True).count() == 0
                        operator.goto(FRONT + "/relatorio-vendas", wait_until="domcontentloaded")
                        visible(operator, "text=Você não tem permissão para acessar esta página.")
                        assert urlsplit(operator.url).hostname == "localhost"
                    else:
                        visible(operator, "button:has-text('Adicionar Novo Item')")
                        assert operator.get_by_role("button", name="Desativar", exact=True).count() == 0
                        operator.goto(FRONT + "/relatorio-vendas", wait_until="domcontentloaded")
                        visible(operator, "text=Relatório de Vendas")
                finally:
                    context.close()
        results.case("Permission menus and direct navigation for operator, supervisor and ungranted user", permission_navigation)

        def api_outage():
            page.goto(FRONT + "/vendas", wait_until="domcontentloaded")
            ready(page)
            row = page.locator("tr").filter(has_text=description)
            row.locator("input[type=number]").fill("1")
            row.locator("input[type=number]").blur()
            page.locator("#formaPagamento").select_option("2")
            compose("stop", "api")
            try:
                with http() as s:
                    try:
                        s.get(API + "/api/item", timeout=3)
                        raise AssertionError("API unexpectedly reachable")
                    except __import__("requests").ConnectionError:
                        pass
                page.get_by_role("button", name="Confirmar Venda").click()
                visible(page, "button:has-text('Reenviar tentativa')")
                assert page.get_by_text("A venda foi registrada com sucesso").count() == 0
            finally:
                start_existing("api")
                wait_ready()
            page.get_by_role("button", name="Reenviar tentativa").click()
            visible(page, "text=A venda foi registrada com sucesso")
        results.case("Temporary API outage and recovery", api_outage)

        def provider_outage():
            compose("stop", "keycloak")
            fresh = browser.new_context()
            try:
                fresh_page = fresh.new_page()
                try:
                    fresh_page.goto(FRONT + "/account/login", wait_until="domcontentloaded", timeout=15000)
                except Exception:
                    pass
                assert not any(c["name"].startswith(".AspNetCore.Cookies") for c in fresh.cookies())
            finally:
                fresh.close()
                start_existing("keycloak")
                wait_ready()
        results.case("Provider outage cannot create an authenticated session", provider_outage)
        a.close()
        browser.close()
    return results.finish()

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        results.rows.append({"scenario": "Browser harness", "status": "failed", "errorType": type(exc).__name__})
        raise SystemExit(results.finish())
