#!/usr/bin/env python3
"""Print only predefined diagnostic categories from disposable frontend logs."""
import re
import subprocess
from pathlib import Path

env = Path(__file__).resolve().parent / ".work/runtime.env"
if not env.is_file():
    raise SystemExit(0)
p = subprocess.run(["docker", "compose", "--env-file", str(env), "-f",
                    str(Path(__file__).resolve().parent / "compose.yml"),
                    "logs", "--no-color", "frontend"], capture_output=True, text=True)
text = p.stdout + p.stderr
types = sorted(set(re.findall(r"\b(?:[A-Za-z][A-Za-z0-9]*Exception|IDX[0-9]{5})\b", text)))
categories = {
    "certificate": r"certificate|SSL connection|UntrustedRoot",
    "metadata": r"IDX20803|IDX20804|configuration from",
    "backchannel": r"backchannel|PushedAuthorization|pushed authorization",
    "antiforgery": r"antiforgery",
    "token-validation": r"token validation|SecurityToken|IDX102|IDX105|IDX141",
    "correlation": r"correlation|nonce",
    "redirect": r"redirect_uri|redirect URI",
    "service-registration": r"Unable to resolve service|No authentication handler",
}
print("Frontend exception types:", ", ".join(types) or "none")
print("Frontend diagnostic categories:", ", ".join(k for k, v in categories.items() if re.search(v, text, re.I)) or "none")

kc = subprocess.run(["docker", "compose", "--env-file", str(env), "-f",
                     str(Path(__file__).resolve().parent / "compose.yml"),
                     "logs", "--no-color", "keycloak"], capture_output=True, text=True)
kt = kc.stdout + kc.stderr
print("Keycloak errors:", ", ".join(c for c in codes if c in kt.lower()) or "none")
for phrase in ("Invalid parameter", "Missing parameter", "Invalid redirect uri", "Invalid client credentials",
               "Code challenge", "PKCE", "Invalid scope", "Invalid request", "Client not found",
               "Failed to authenticate client", "Request not allowed", "Invalid parameter value"):
    if phrase.lower() in kt.lower():
        print("Keycloak diagnostic marker:", phrase)
for pattern in [
    r"(?:invalid|missing|unknown|not allowed|not valid|required)[^\n]{0,55}\b(redirect_uri|client_id|client_secret|response_type|code_challenge|code_challenge_method|scope|request_uri|nonce|state|client_assertion)\b",
    r"\b(redirect_uri|client_id|client_secret|response_type|code_challenge|code_challenge_method|scope|request_uri|nonce|state)\b[^\n]{0,40}(?:invalid|missing|not allowed|not valid|required)"
]:
    print("Keycloak parameter diagnostics:", ", ".join(sorted(set(re.findall(pattern, kt, re.I)))) or "none")

for src, label in ((text, "frontend"), (kt, "keycloak")):
    for phrase in ("Invalid parameter", "Missing parameter", "Invalid redirect uri", "Invalid client credentials",
                   "Code challenge", "PKCE", "Pushed authorization request", "Invalid scope", "Invalid request",
                   "Client not found", "Failed to authenticate client", "Request not allowed"):
        if phrase.lower() in src.lower():
            print(label, "marker:", phrase)
    for pattern in [
        r"(?:invalid|missing|unknown|not allowed|not valid|required)[^\n]{0,55}\b(redirect_uri|client_id|client_secret|response_type|code_challenge|code_challenge_method|scope|request_uri|nonce|state|client_assertion)\b",
        r"\b(redirect_uri|client_id|client_secret|response_type|code_challenge|code_challenge_method|scope|request_uri|nonce|state)\b[^\n]{0,40}(?:invalid|missing|not allowed|not valid|required)"
    ]:
        print(label, "parameter diagnostics:", ", ".join(sorted(set(re.findall(pattern, src, re.I)))) or "none")
