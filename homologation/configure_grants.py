#!/usr/bin/env python3
"""Provision server-owned grants for disposable Keycloak users only."""
import os
import json
import time
import uuid
import requests
from support import ENV, ISSUER, WORK, http
from authorization_fixture import create as create_authorization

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
        subjects = {}
        for index, letter in enumerate("abcdefgh"):
            response = session.get("https://id.junina.test:8443/admin/realms/junina-homolog/users",
                params={"username": "operador-" + letter, "exact": "true"}, headers=headers, timeout=20)
            response.raise_for_status()
            users = response.json()
            if len(users) != 1 or users[0]["username"] != "operador-" + letter:
                raise RuntimeError("Unexpected disposable user inventory")
            subject = str(uuid.UUID(users[0]["id"]))
            subjects[letter] = subject
            if letter == "a":
                operator_subject = subject
            if letter in "abc":
                grants.append(f"      Authorization__HomologationGrants__{index}__Subject: {subject}")
        tenants = [
            {"id": "01900000-0000-7000-8000-000000000001", "name": "Tenant A", "status": "Active"},
            {"id": "01900000-0000-7000-8000-000000000002", "name": "Tenant B", "status": "Active"},
            {"id": "01900000-0000-7000-8000-000000000003", "name": "Tenant suspenso", "status": "Suspended"}]
        assignments = [("a", 0, "Active"), ("b", 1, "Active"), ("c", 0, "Active"),
                       ("d", 0, "Active"), ("d", 1, "Active"), ("f", 0, "Suspended"),
                       ("g", 0, "Revoked"), ("h", 2, "Active")]
        memberships = [{"id": f"01900000-0000-7000-9000-{i + 1:012d}", "tenantId": tenants[t]["id"],
                        "issuer": ISSUER, "subject": subjects[u], "status": state, "authorizationVersion": 1}
                       for i, (u, t, state) in enumerate(assignments)]
        fixture = WORK / "tenant" / "memberships.json"
        with fixture.open("x", encoding="utf-8") as output:
            json.dump({"tenants": tenants, "memberships": memberships}, output)
        os.chmod(fixture, 0o644)
        create_authorization(WORK, ISSUER, subjects, memberships, grants)
        grants.append('      Edge__EnableHomologationRegistry: "true"')
        for index, letter in enumerate("abc"):
            client_id = "junina-edge-" + letter
            response = session.get("https://id.junina.test:8443/admin/realms/junina-homolog/clients",
                params={"clientId": client_id}, headers=headers, timeout=20)
            response.raise_for_status()
            clients = [c for c in response.json() if c["clientId"] == client_id]
            if len(clients) != 1:
                raise RuntimeError("Unexpected disposable client inventory")
            service = session.get("https://id.junina.test:8443/admin/realms/junina-homolog/clients/"
                + clients[0]["id"] + "/service-account-user", headers=headers, timeout=20)
            service.raise_for_status()
            subject = str(uuid.UUID(service.json()["id"]))
            if letter == "b":
                edge_subject = subject
            values = {
                "EdgeId": f"10000000-0000-4000-8000-{index + 1:012d}",
                "Issuer": ISSUER, "Subject": subject, "ClientId": client_id,
                "State": "Suspended" if letter == "c" else "Active",
                "RegisteredAt": "2025-01-01T00:00:00Z", "ActivatedAt": "2025-01-02T00:00:00Z",
                "CredentialVersion": "1", "Permissions__0": "edge.identity.read"
            }
            if letter != "b":
                values["Permissions__1"] = "edge.heartbeat.write"
            for key, value in values.items():
                grants.append(f"      Edge__Devices__{index}__{key}: {json.dumps(value)}")
    target = WORK / "grants.yml"
    with target.open("x", encoding="utf-8") as output:
        os.chmod(target, 0o600)
        output.write("\n".join(grants) + "\n")
    offline = WORK / "offline-grants.yml"
    with offline.open("x", encoding="utf-8") as output:
        os.chmod(offline, 0o600)
        output.write("services:\n  offline-cloud:\n    environment:\n")
        for name, value in {"OperatorIssuer": ISSUER, "OperatorSubject": operator_subject,
                            "EdgeSubject": edge_subject}.items():
            output.write(f"      OfflineLab__{name}: {json.dumps(value)}\n")
    print("Configured explicit disposable subject grants.")

if __name__ == "__main__":
    main()
