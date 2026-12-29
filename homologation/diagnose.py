#!/usr/bin/env python3
"""Report allowlisted diagnostic markers from disposable services only."""
import re
import subprocess
import json
import ssl
import urllib.request
import urllib.error
import socket
from pathlib import Path

home = Path(__file__).resolve().parent
env = home / ".work/runtime.env"
if not env.is_file():
    raise SystemExit(0)
codes = ("invalid_client", "invalid_request", "invalid_scope", "invalid_grant", "unauthorized_client",
         "invalid_redirect_uri", "invalid_request_uri", "server_error", "access_denied")
phrases = ("Invalid parameter", "Missing parameter", "Invalid redirect uri", "Invalid client credentials",
           "Code challenge", "PKCE", "Pushed authorization request", "Invalid scope", "Invalid request",
           "Client not found", "Failed to authenticate client", "Request not allowed")
fields = r"(redirect_uri|client_id|client_secret|response_type|code_challenge_method|code_challenge|scope|request_uri|nonce|state|client_assertion)"
for service in ("api", "frontend", "keycloak"):
    p = subprocess.run(["docker", "compose", "--env-file", str(env), "-f", str(home / "compose.yml"),
                        "logs", "--no-color", service], capture_output=True, text=True)
    data = p.stdout + p.stderr
    print(service, "exception types:", ", ".join(sorted(set(re.findall(r"\b[A-Za-z][A-Za-z0-9]*Exception\b", data)))) or "none")
    print(service, "error codes:", ", ".join(c for c in codes if c in data.lower()) or "none")
    print(service, "markers:", ", ".join(c for c in phrases if c.lower() in data.lower()) or "none")
    patterns = [r"(?:invalid|missing|unknown|required)[^\n]{0,45}?\b" + fields + r"\b",
                r"\b" + fields + r"\b[^\n]{0,30}?(?:invalid|missing|required)"]
    found = sorted(set(x for pattern in patterns for x in re.findall(pattern, data, re.I)))
    print(service, "affected fields:", ", ".join(found) or "none")

# Do not print response bodies, URLs with query parameters, or service logs.
original_getaddrinfo = socket.getaddrinfo
def local_dns(host, *args, **kwargs):
    return original_getaddrinfo("127.0.0.1" if host == "id.junina.test" else host, *args, **kwargs)
socket.getaddrinfo = local_dns
context = ssl.create_default_context(cafile=str(home / ".work/tls/ca.crt"))
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPSHandler(context=context))
for label, url in (("issuer", "https://id.junina.test:8443/realms/junina-homolog/.well-known/openid-configuration"),
                   ("api", "https://localhost:7444/api/item"),
                   ("frontend", "https://localhost:7443/account/signed-out")):
    try:
        with opener.open(url, timeout=5) as response:
            print(label, "probe status:", response.status)
    except urllib.error.HTTPError as exc:
        print(label, "probe status:", exc.code)
    except Exception as exc:
        print(label, "probe exception:", type(exc).__name__)
