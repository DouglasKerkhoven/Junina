#!/usr/bin/env python3
"""Prepare a new, isolated Linux/Docker homologation workspace."""
import argparse
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
from tenant_diagnostic import instrument

HERE = Path(__file__).resolve().parent
WORK = HERE / ".work"
ROOT = HERE.parent

def run(args):
    subprocess.run(args, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)

def stage(repo, destination, kind):
    names = subprocess.check_output(["git", "-C", str(repo), "ls-files", "-z"]).decode().split("\0")
    roots = ("Application/", "Controllers/", "Domain/", "Infra/", "Migrations/", "Security/", "Junina.SecurityAudit/", "Junina.TenantPersistence/") if kind == "api" else ("Components/", "Service/", "Security/", "wwwroot/")
    exact = {"Program.cs", "curitibano.microservico.junina.csproj"} if kind == "api" else {"Program.cs", "curitibano.blazor.junino.csproj"}
    allowed_static = {".css", ".js", ".map", ".png", ".jpg", ".jpeg", ".svg", ".ico", ".woff", ".woff2", ".ttf", ".gif", ".webp"}
    for name in names:
        if not name or not (name in exact or name.startswith(roots)):
            continue
        rel = Path(name)
        if rel.is_absolute() or ".." in rel.parts or any(p in {"bin", "obj"} for p in rel.parts):
            continue
        if rel.suffix.lower() not in {".cs", ".csproj", ".razor", ".cshtml"} | allowed_static:
            continue
        src = repo / rel
        if src.is_symlink() or not src.is_file():
            raise RuntimeError("Unexpected source entry")
        target = destination / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, target)
    if kind == "frontend":
        instrument(destination)
    forbidden = [p for p in destination.rglob("*") if p.is_file() and
                 (".db" in p.name.lower() or p.name.lower().endswith(("-wal", "-shm")))]
    if forbidden:
        raise RuntimeError("Database artifact in build context")
    shutil.copyfile(HERE / ("Dockerfile." + ("api" if kind == "api" else "frontend")), destination / "Dockerfile")
    shutil.copyfile(WORK / "tls/ca.crt", destination / "ca.crt")

def stage_offline():
    destination = WORK / "stage/offline"
    names = subprocess.check_output(["git", "-C", str(ROOT), "ls-files", "-z"]).decode().split("\0")
    for name in names:
        rel = Path(name)
        if not name or not name.startswith(("Junina.OfflineSecurity/", "Junina.OfflineCloud/", "Junina.OfflineEdge/", "Junina.SecurityAudit/")):
            continue
        if rel.is_absolute() or ".." in rel.parts or any(p in {"bin", "obj"} for p in rel.parts):
            continue
        if rel.suffix not in {".cs", ".csproj"}:
            continue
        src = ROOT / rel
        if src.is_symlink() or not src.is_file():
            raise RuntimeError("Unexpected offline source entry")
        target = destination / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, target)
    shutil.copyfile(HERE / "Dockerfile.offline", destination / "Dockerfile")
    shutil.copyfile(WORK / "tls/ca.crt", destination / "ca.crt")

def prepare_offline(env, private):
    offline = WORK / "offline"
    (offline / "control").mkdir(parents=True)
    (offline / "clock").mkdir()
    run(["openssl", "genpkey", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:3072",
         "-out", str(private / "operator.key")])
    os.chmod(private / "operator.key", 0o600)
    run(["openssl", "pkey", "-in", str(private / "operator.key"), "-pubout", "-out", str(private / "operator.pub")])
    import base64
    pem = (private / "operator.pub").read_text().splitlines()
    (offline / "operator.pub").write_text(base64.b64encode(base64.b64decode("".join(pem[1:-1]))).decode())
    (offline / "edge-secret").write_text(env["EDGE_B_SECRET"])
    os.chmod(offline / "edge-secret", 0o444)
    (offline / "clock/offset").write_text("0")
    (offline / "control/state.json").write_text(json.dumps({
        "Version": 1, "AuthorizationVersion": 1, "KeyVersion": 1, "RemovePrevious": False,
        "EdgeActive": True, "OperatorRevoked": False, "RevokedGrants": [], "RevokedKeys": []
    }))
    stage_offline()

def client(client_id, secret=None, probe=False, machine=False):
    attributes = {"access.token.header.type.rfc9068": "true"}
    if not machine:
        attributes["pkce.code.challenge.method"] = "S256"
    result = {
        "clientId": client_id, "protocol": "openid-connect", "enabled": True,
        "publicClient": secret is None, "standardFlowEnabled": not machine,
        "directAccessGrantsEnabled": False, "serviceAccountsEnabled": machine,
        "attributes": attributes, "optionalClientScopes": ["junina-api"],
        "defaultClientScopes": ["profile", "email", "roles"],
    }
    if secret:
        result["secret"] = secret
    if not machine:
        result["redirectUris"] = ["https://localhost:7443/" + ("homolog-callback" if probe else "signin-oidc")]
    if probe:
        attributes["access.token.lifespan"] = "60"
    if client_id == "junina-frontend":
        attributes["access.token.lifespan"] = "90"
    return result

def edge_client(letter, secret):
    result = client("junina-edge-" + letter, secret, machine=True)
    result["optionalClientScopes"] = []
    result["defaultClientScopes"] = ["profile"]
    result["protocolMappers"] = [{
        "name": "edge-audience", "protocol": "openid-connect",
        "protocolMapper": "oidc-audience-mapper",
        "config": {"included.custom.audience": "junina-edge", "access.token.claim": "true",
                   "id.token.claim": "false"}
    }]
    return result

def realm(name, env):
    return {
        "realm": name, "enabled": True, "sslRequired": "all",
        "registrationAllowed": False, "resetPasswordAllowed": False,
        "accessTokenLifespan": 300, "ssoSessionIdleTimeout": 900, "ssoSessionMaxLifespan": 1800,
        "clients": [
            client("junina-frontend", env["FRONT_CLIENT_SECRET"]),
            client("junina-probe", probe=True),
            client("junina-machine", env["PROBE_SECRET"], machine=True),
            *[edge_client(letter, env["EDGE_" + letter.upper() + "_SECRET"]) for letter in "abcu"],
        ],
        "clientScopes": [{
            "name": "profile", "protocol": "openid-connect",
            "attributes": {"include.in.token.scope": "true"},
            "protocolMappers": [{
                "name": "Subject (sub)", "protocol": "openid-connect",
                "protocolMapper": "oidc-sub-mapper",
                "config": {"access.token.claim": "true", "introspection.token.claim": "true"}
            }, {
                "name": "preferred_username", "protocol": "openid-connect",
                "protocolMapper": "oidc-usermodel-property-mapper",
                "config": {"user.attribute": "username", "claim.name": "preferred_username",
                           "jsonType.label": "String", "id.token.claim": "true",
                           "access.token.claim": "true", "userinfo.token.claim": "true"}
            }]
        }, {
            "name": "junina-api", "protocol": "openid-connect",
            "attributes": {"include.in.token.scope": "true"},
            "protocolMappers": [{
                "name": "junina-api-audience", "protocol": "openid-connect",
                "protocolMapper": "oidc-audience-mapper",
                "config": {"included.custom.audience": "junina-api",
                           "access.token.claim": "true", "id.token.claim": "true"}
            }]
        }],
        "users": [{
            "username": "operador-" + letter, "enabled": True, "emailVerified": True,
            "email": "operador-" + letter + "@example.test", "firstName": "Operador", "lastName": letter.upper(),
            "credentials": [{"type": "password", "value": env["USER_" + letter.upper() + "_PASSWORD"], "temporary": False}]
        } for letter in "abcdefgh"]
    }

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--frontend", required=True, type=Path)
    args = parser.parse_args()
    frontend = args.frontend.resolve()
    if WORK.exists() or WORK.is_symlink():
        raise SystemExit("Workspace already exists. Run cleanup.py first.")
    for port in (7443, 7444, int(os.environ.get("OFFLINE_EDGE_PORT", "7445")),
                 int(os.environ.get("OFFLINE_CLOUD_PORT", "7446")), 8443):
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", port))
    WORK.mkdir(mode=0o700)
    (WORK / ".junina-homolog-marker").write_text("junina-homolog-v1")
    tls, private = WORK / "tls", WORK / "private"
    tls.mkdir()
    private.mkdir(mode=0o700)
    (WORK / "realm").mkdir()
    (WORK / "tenant").mkdir(mode=0o755)
    run(["openssl", "req", "-x509", "-newkey", "rsa:3072", "-nodes", "-days", "7",
         "-subj", "/CN=Junina disposable homolog CA", "-keyout", str(private / "ca.key"),
         "-out", str(tls / "ca.crt"), "-addext", "basicConstraints=critical,CA:TRUE",
         "-addext", "keyUsage=critical,keyCertSign,cRLSign"])
    run(["openssl", "req", "-new", "-newkey", "rsa:2048", "-nodes",
         "-subj", "/CN=localhost", "-keyout", str(tls / "server.key"), "-out", str(private / "server.csr")])
    ext = private / "extensions.cnf"
    ext.write_text("basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=DNS:localhost,DNS:id.junina.test,DNS:api,DNS:frontend,DNS:offline-cloud,DNS:offline-edge,IP:127.0.0.1\n")
    run(["openssl", "x509", "-req", "-in", str(private / "server.csr"),
         "-CA", str(tls / "ca.crt"), "-CAkey", str(private / "ca.key"), "-CAcreateserial",
         "-days", "7", "-extfile", str(ext), "-out", str(tls / "server.crt")])
    # The generated workspace is private. Container users need read access to the mounted leaf key.
    os.chmod(tls / "server.key", 0o644)
    env = {"COMPOSE_PROJECT_NAME": "junina-h-" + secrets.token_hex(8)}
    for key in ("FRONT_CLIENT_SECRET", "PROBE_SECRET", "ADMIN_SECRET", "USER_A_PASSWORD", "USER_B_PASSWORD", "USER_C_PASSWORD", "USER_D_PASSWORD", "USER_E_PASSWORD", "USER_F_PASSWORD", "USER_G_PASSWORD", "USER_H_PASSWORD",
                "EDGE_A_SECRET", "EDGE_B_SECRET", "EDGE_C_SECRET", "EDGE_U_SECRET"):
        env[key] = secrets.token_hex(24)
    envfile = WORK / "runtime.env"
    envfile.write_text("".join(f"{k}={v}\n" for k, v in env.items()))
    os.chmod(envfile, 0o600)
    for name in ("junina-homolog", "junina-other"):
        (WORK / "realm" / (name + "-realm.json")).write_text(json.dumps(realm(name, env)))
    stage(ROOT, WORK / "stage/api", "api")
    stage(frontend, WORK / "stage/frontend", "frontend")
    prepare_offline(env, private)
    print("Disposable workspace prepared. No database files were copied.")

if __name__ == "__main__":
    main()
