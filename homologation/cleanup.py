#!/usr/bin/env python3
import json
from pathlib import Path
import re
import shutil
import subprocess

here = Path(__file__).resolve().parent
work = here / ".work"
marker = work / ".junina-homolog-marker"
if work.is_symlink() or not marker.is_file() or marker.read_text() != "junina-homolog-v1":
    raise SystemExit("Refusing cleanup of an unrecognized workspace")
envfile = work / "runtime.env"
if not envfile.is_file():
    raise SystemExit("Missing environment file. Inspect the incomplete workspace manually.")
env = dict(line.split("=", 1) for line in envfile.read_text().splitlines() if "=" in line)
project = env.get("COMPOSE_PROJECT_NAME", "")
if not re.fullmatch(r"junina-h-[0-9a-f]{16}", project):
    raise SystemExit("Refusing cleanup of an unrecognized Compose project")
compose = ["docker", "compose", "--env-file", str(envfile), "-p", project, "-f", str(here / "compose.yml")]
if (work / "offline-grants.yml").is_file():
    compose += ["-f", str(work / "grants.yml"), "-f", str(here / "compose.offline.yml"), "-f", str(work / "offline-grants.yml")]
subprocess.run(compose + ["down", "--volumes", "--remove-orphans"], check=True)
shutil.rmtree(work)
print("Disposable Compose project and workspace removed.")
