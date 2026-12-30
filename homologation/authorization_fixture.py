"""Generate server-owned synthetic grants for the disposable Keycloak lab."""
import json
import os
import uuid


def create(work, issuer, subjects, memberships, grants):
    now = "2020-01-01T00:00:00Z"
    end = "2099-01-01T00:00:00Z"
    rows = []
    for member in memberships:
        if member["status"] != "Active":
            continue
        subject = member["subject"]
        user = next(k for k, v in subjects.items() if v == subject)
        tenant = member["tenantId"]
        if user not in "abcd" or tenant.endswith("0003"):
            continue
        number = 1 if tenant.endswith("0001") else 2
        company = f"01910000-0000-7000-{number:04d}-000000000010"
        scope = {"kind": "Tenant", "id": tenant} if user in "ab" else {"kind": "Company", "id": company}
        assignment = {"tenantId": tenant, "membershipId": member["id"],
            "role": "TenantAdministrator" if user in "ab" else "CompanyAdministrator",
            "scope": scope, "notBefore": now, "expiresAt": end, "revoked": False}
        rows.append({"identity": {"issuer": issuer, "subject": subject}, "tenantId": tenant,
            "membershipId": member["id"], "version": {"value": 1}, "assignments": [assignment], "grants": []})
    target = work / "tenant" / "authorization.json"
    with target.open("x", encoding="utf-8") as output:
        json.dump(rows, output)
    os.chmod(target, 0o644)
    grants.extend(['      AuthorizationLab__Enabled: "true"', '      AuthorizationLab__SeedDatabase: "true"',
        '      AuthorizationLab__SourcePath: /tenant-lab/authorization.json',
        f'      AuthorizationLab__DatabasePath: /tmp/junina-auth-lab-{uuid.uuid4().hex}.sqlite'])
