undefined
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
