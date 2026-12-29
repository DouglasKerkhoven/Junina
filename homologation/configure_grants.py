#!/usr/bin/env python3
"""Provision server-owned grants for disposable Keycloak users only."""
import os
import time
import uuid
import requests
from support import ENV, ISSUER, WORK, http

def main():
    with http() as session:
        for attempt in range(120):
            try:
                response = session.get(ISSUER + "/.well-known/openid-configuration", timeout=3)
                if response.ok:
                    break
            except requests.RequestException:
                pass
            time.sleep(2)
        else:
            raise RuntimeError("Disposable identity provider did not become ready")

        admin = session.post("https://id.junina.test:8443/realms/master/protocol/openid-connect/token",
            data={"grant_type": "client_credentials", "client_id": "temp-admin",
                  "client_secret": ENV["ADMIN_SECRET"]}, timeout=20)
        admin.raise_for_status()
        headers = {"Authorization": "Bearer " + admin.json()["access_token"]}
        grants = ["services:", "  api:", "    environment:"]
        for index, letter in enumerate("abc"):
            response = session.get("https://id.junina.test:8443/admin/realms/junina-homolog/users",
                params={"username": "operador-" + letter, "exact": "true"}, headers=headers, timeout=20)
            response.raise_for_status()
            users = response.json()
            if len(users) != 1 or users[0]["username"] != "operador-" + letter:
                raise RuntimeError("Unexpected disposable user inventory")
            subject = str(uuid.UUID(users[0]["id"]))
            grants.append(f"      Authorization__HomologationGrants__{index}__Subject: {subject}")
    target = WORK / "grants.yml"
    with target.open("x", encoding="utf-8") as output:
        os.chmod(target, 0o600)
        output.write("\n".join(grants) + "\n")
    print("Configured three explicit disposable subject grants.")

if __name__ == "__main__":
    main()
