import base64
import hashlib
import json
from pathlib import Path
import secrets
import re
import socket
import time
from urllib.parse import parse_qs, urlencode, urlsplit
import requests

WORK = Path(__file__).resolve().parent / ".work"
ENV = dict(line.split("=", 1) for line in (WORK / "runtime.env").read_text().splitlines() if "=" in line)
ISSUER = "https://id.junina.test:8443/realms/junina-homolog"
API = "https://localhost:7444"
FRONT = "https://localhost:7443"
CA = str(WORK / "tls/ca.crt")
_original_getaddrinfo = socket.getaddrinfo

def local_dns(host, *args, **kwargs):
    return _original_getaddrinfo("127.0.0.1" if host == "id.junina.test" else host, *args, **kwargs)

socket.getaddrinfo = local_dns

def http():
    session = requests.Session()
    session.trust_env = False
    session.verify = CA
    return session

def wait_ready():
    with http() as session:
        for _ in range(120):
            try:
                response = session.get(ISSUER + "/.well-known/openid-configuration", timeout=3)
                api = session.get(API + "/api/item", timeout=3)
                front = session.get(FRONT + "/account/signed-out", timeout=3)
                if response.ok and api.status_code == 401 and front.ok:
                    return response.json()
            except requests.RequestException:
                pass
            time.sleep(2)
    raise RuntimeError("Homologation services did not become ready")

def launch(playwright):
    return playwright.chromium.launch(args=["--host-resolver-rules=MAP id.junina.test 127.0.0.1,EXCLUDE localhost"])

def login(page, user):
    page.locator("#username").wait_for(state="visible", timeout=30000)
    page.locator("#username").fill("operador-" + user)
    page.locator("#password").fill(ENV["USER_" + user.upper() + "_PASSWORD"])
    page.locator("#kc-login").click(no_wait_after=True)

def probe_token(browser, user="a", realm="junina-homolog", scope="junina-api"):
    issuer = "https://id.junina.test:8443/realms/" + realm
    verifier = secrets.token_urlsafe(48)
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).rstrip(b"=").decode()
    state, nonce = secrets.token_urlsafe(24), secrets.token_urlsafe(24)
    callback = FRONT + "/homolog-callback"
    query = urlencode({"client_id": "junina-probe", "redirect_uri": callback, "response_type": "code",
                       "scope": "openid " + scope, "state": state, "nonce": nonce,
                       "code_challenge": challenge, "code_challenge_method": "S256"})
    context = browser.new_context()
    try:
        context.route(callback + "**", lambda route: route.fulfill(status=200, body="Callback received"))
        page = context.new_page()
        page.goto(issuer + "/protocol/openid-connect/auth?" + query, wait_until="domcontentloaded")
        login(page, user)
        page.wait_for_url(callback + "**", timeout=60000)
        params = parse_qs(urlsplit(page.url).query)
        assert params.get("state") == [state] and "code" in params
        with http() as session:
            response = session.post(issuer + "/protocol/openid-connect/token", data={
                "grant_type": "authorization_code", "client_id": "junina-probe",
                "redirect_uri": callback, "code": params["code"][0], "code_verifier": verifier
            }, timeout=20)
            response.raise_for_status()
            return response.json()
    finally:
        context.close()

def token_claims(token):
    part = token.split(".")[1]
    return json.loads(base64.urlsafe_b64decode(part + "=" * (-len(part) % 4)))

def token_header(token):
    part = token.split(".")[0]
    return json.loads(base64.urlsafe_b64decode(part + "=" * (-len(part) % 4)))

class HarnessError(RuntimeError):
    pass

class Results:
    def __init__(self, name):
        self.name, self.rows = name, []

    def case(self, name, fn):
        try:
            value = fn()
            self.rows.append({"scenario": name, "status": "passed"})
            return value
        except Exception as exc:
            # Exception messages can contain authorization codes or URLs.
            row = {"scenario": name, "status": "failed", "errorType": type(exc).__name__}
            code = re.search(r"net::(ERR_[A-Z_]+)", str(exc))
            if code:
                row["errorType"] += ":" + code.group(1)
            if isinstance(exc, KeyError) and exc.args and exc.args[0] in (
                "access_token", "id_token", "iss", "sub", "id", "descricao", "quantidade"):
                row["errorType"] += ":" + exc.args[0]
            if isinstance(exc, HarnessError):
                row["errorType"] += ":" + str(exc)
            self.rows.append(row)
            return None

    def blocked(self, name):
        self.rows.append({"scenario": name, "status": "not-run"})

    def finish(self):
        path = WORK / (self.name + "-results.json")
        path.write_text(json.dumps(self.rows, indent=2))
        passed = sum(r["status"] == "passed" for r in self.rows)
        failed = sum(r["status"] == "failed" for r in self.rows)
        skipped = len(self.rows) - passed - failed
        print(f"{self.name}: passed={passed} failed={failed} not-run={skipped}")
        for row in self.rows:
            print(row["status"], row["scenario"], row.get("errorType", ""))
        return 1 if failed or skipped else 0
