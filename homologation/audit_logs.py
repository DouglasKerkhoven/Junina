#!/usr/bin/env python3
"""Check disposable service logs without printing their contents."""
import re
import subprocess
from pathlib import Path

home = Path(__file__).resolve().parent
envfile = home / ".work/runtime.env"
env = dict(line.split("=", 1) for line in envfile.read_text().splitlines() if "=" in line)
project = env.get("COMPOSE_PROJECT_NAME", "")
if not re.fullmatch(r"junina-h-[0-9a-f]{16}", project):
    raise SystemExit("Unrecognized disposable project")
compose = ["docker", "compose", "--env-file", str(envfile), "-p", project, "-f", str(home / "compose.yml")]
if (home / ".work/offline-grants.yml").is_file():
    compose += ["-f", str(home / ".work/grants.yml"), "-f", str(home / "compose.offline.yml"), "-f", str(home / ".work/offline-grants.yml")]
result = subprocess.run(compose + ["logs", "--no-color"],
                        capture_output=True, text=True)
if result.returncode:
    raise SystemExit("Unable to read disposable service logs")
data = result.stdout + result.stderr
rotated_file = home / ".work/private/rotated-edge-secret"
rotated_secret = rotated_file.read_text() if rotated_file.is_file() else ""
checks = {
    "jwt": bool(re.search(r"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+", data)),
    "authorization-code": bool(re.search(r"[?&]code=[^\s&]+", data, re.I)),
    "private-key": "-----BEGIN PRIVATE KEY-----" in data or "-----BEGIN RSA PRIVATE KEY-----" in data,
    "generated-secret": (any(value and value in data for key, value in env.items()
                            if key.endswith(("_SECRET", "_PASSWORD")))
                         or bool(rotated_secret and rotated_secret in data)),
}
for name, found in checks.items():
    print("log-audit", name, "failed" if found else "passed")
raise SystemExit(1 if any(checks.values()) else 0)
