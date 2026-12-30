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
    p = subprocess.run(["docker", "compose", "--env-file", str(env), "-p", next(line.split("=", 1)[1] for line in env.read_text().splitlines() if line.startswith("COMPOSE_PROJECT_NAME=")), "-f", str(home / "compose.yml"),
                        "logs", "--no-color", service], capture_output=True, text=True)
    data = p.stdout + p.stderr
    if service == "frontend":
        markers = re.findall(r"JUNINA_TENANT_DIAG (?:identity=(?:present|missing|disposed)|"
                             r"identity=unchanged status=(?:Success|Denied|Unavailable|Unauthenticated) choices=[0-9]+|"
                             r"refresh=(?:start|Success|Denied|Unavailable|Unauthenticated|cancelled|skipped)|"
                             r"(?:list|resolve)=(?:start|http-[0-9]{3}|session-expired|transport|json))", data)
        print("frontend tenant diagnostics:", ", ".join(markers[-30:]) or "none")
        granular = re.findall(r"JUNINA_GRANULAR_DIAG scopes=(?:http-[0-9]{3}|count-[0-9]+|json)", data)
        print("frontend granular diagnostics:", ", ".join(granular[-30:]) or "none")
    print(service, "exception types:", ", ".join(sorted(set(re.findall(r"\b[A-Za-z][A-Za-z0-9]*Exception\b", data)))) or "none")
    print(service, "error codes:", ", ".join(c for c in codes if c in data.lower()) or "none")
    print(service, "markers:", ", ".join(c for c in phrases if c.lower() in data.lower()) or "none")
    patterns = [r"(?:invalid|missing|unknown|required)[^\n]{0,45}?\b" + fields + r"\b",
                r"\b" + fields + r"\b[^\n]{0,30}?(?:invalid|missing|required)"]
    found = sorted(set(x for pattern in patterns for x in re.findall(pattern, data, re.I)))
    print(service, "affected fields:", ", ".join(found) or "none")

    print(service, "log command exit:", p.returncode, "bytes:", len(data))
    markers = ("Failed to start", "Failed to import", "Import finished", "Realm import", "already exists",
               "Listening on", "started in", "ERROR", "Permission denied", "address already in use",
               "duplicate key", "invalid UUID", "Connection refused", "Failed to connect")
    print(service, "startup markers:", ", ".join(m for m in markers if m.lower() in data.lower()) or "none")

project = next(line.split("=", 1)[1] for line in env.read_text().splitlines() if line.startswith("COMPOSE_PROJECT_NAME="))
p = subprocess.run(["docker", "compose", "--env-file", str(env), "-p", project, "-f", str(home / "compose.yml"),
                    "ps", "--all", "--format", "json"], capture_output=True, text=True)
for line in p.stdout.splitlines():
    try:
        entry = json.loads(line)
        print("container state:", entry.get("Service"), entry.get("State"), entry.get("ExitCode"))
    except (ValueError, TypeError):
        print("container state: unavailable")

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
    except urllib.error.URLError as exc:
        reason = exc.reason
        print(label, "probe reason:", type(reason).__name__, "errno:", getattr(reason, "errno", None),
              "verify-code:", getattr(reason, "verify_code", None))
    except Exception as exc:
        print(label, "probe exception:", type(exc).__name__)

# Report only recognized technical categories from the Keycloak startup error.
logs = subprocess.run(["docker", "compose", "--env-file", str(env), "-p", project,
                       "-f", str(home / "compose.yml"), "logs", "--no-color", "keycloak"],
                      capture_output=True, text=True).stdout
categories = {
    "realm-import": r"(?i)failed to (?:import|read|load).*realm|error.*import.*realm",
    "json": r"(?i)unrecognized field|cannot deserialize|jsonparseexception|jsonmappingexception",
    "constraint": r"(?i)constraintviolation|duplicate key|unique constraint|duplicate entry",
    "database": r"(?i)database is|jdbc|liquibase|h2database|sqlsyntax|sqlstate",
    "permission": r"(?i)permission denied|accessdenied|read-only file",
    "certificate": r"(?i)certificate|keystore|sslhandshake|private key",
    "configuration": r"(?i)unknown option|invalid option|configuration error|failed to configure",
    "uuid": r"(?i)invalid uuid|illegalargumentexception|invalid.*id",
    "memory": r"(?i)outofmemory|killed|memory limit",
}
for name, pattern in categories.items():
    print("keycloak startup category", name, bool(re.search(pattern, logs)))
types = sorted(set(re.findall(r"\b[A-Za-z][A-Za-z0-9]*(?:Exception|Error)\b", logs)))
print("keycloak technical types:", ", ".join(types) or "none")
