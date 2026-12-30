#!/usr/bin/env python3
"""Inventory only the disposable Compose project. Do not export environment or container config."""
import json
import os
from pathlib import Path
import subprocess

work = Path(__file__).resolve().parent / ".work"
env = dict(line.split("=", 1) for line in (work / "runtime.env").read_text().splitlines() if "=" in line)
import re
project = env.get("COMPOSE_PROJECT_NAME", "")
if not re.fullmatch(r"junina-h-[0-9a-f]{16}", project):
    raise SystemExit("Unrecognized disposable project")
base = ["docker", "compose", "--env-file", str(work / "runtime.env"), "-p", project,
        "-f", str(work.parent / "compose.yml"), "-f", str(work / "grants.yml"),
        "-f", str(work.parent / "compose.offline.yml"), "-f", str(work / "offline-grants.yml")]
def output(args):
    return subprocess.check_output(args, text=True).strip()

ids = output(base + ["images", "-q"]).splitlines()
images = []
for image in sorted(set(ids)):
    if not re.fullmatch(r"(?:sha256:)?[0-9a-f]{12,64}", image):
        raise SystemExit("Unexpected image identifier")
    info = json.loads(output(["docker", "image", "inspect", "--format",
                              '{"id":{{json .Id}},"digests":{{json .RepoDigests}}}', image]))
    images.append(info)
if not images:
    raise SystemExit("No disposable images found")
(work / "component-inventory.json").write_text(json.dumps({
    "images": images,
    "python": json.loads(output([os.sys.executable, "-m", "pip", "list", "--format", "json"]))
}, indent=2), encoding="utf-8")
print("Disposable image and Python package inventory generated.")
