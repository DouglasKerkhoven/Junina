#!/usr/bin/env python3
"""Validate the exact allowlist of sanitized homologation artifacts before upload."""
import json
import re
from pathlib import Path

work = Path(__file__).resolve().parent / ".work"
names = ["authorization", "browser", "tenant", "granular", "edge", "oidc", "offline", "security-audit"]
env = dict(line.split("=", 1) for line in (work / "runtime.env").read_text().splitlines() if "=" in line)
secrets = [v for k, v in env.items() if k.endswith(("_SECRET", "_PASSWORD")) and len(v) >= 8]
paths = [work / (name + "-results.json") for name in names]
paths += [work / "security-audit-counts.json", work / "component-inventory.json"]
for path in paths:
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 2_000_000:
        raise SystemExit("Missing or invalid required evidence: " + path.name)
    text = path.read_text(encoding="utf-8-sig")
    if any(secret in text for secret in secrets) or re.search(
        r"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+|-----BEGIN .*PRIVATE KEY-----|[?&]code=", text):
        raise SystemExit("Sensitive content in evidence: " + path.name)
    data = json.loads(text)
    if path.name.endswith("-results.json"):
        if not isinstance(data, list) or not data or any(not isinstance(row, dict) or
            set(row) - {"scenario", "status", "errorType"} or row.get("status") not in ("passed", "failed", "not-run")
            for row in data):
            raise SystemExit("Invalid results: " + path.name)
    elif path.name == "security-audit-counts.json":
        if not isinstance(data, dict) or not data or any(not isinstance(v, int) or v < 0 for v in data.values()):
            raise SystemExit("Invalid audit counts")
    elif not isinstance(data, dict) or set(data) != {"images", "python"} or not data["images"] or not data["python"]:
        raise SystemExit("Invalid inventory")
print("Validated sanitized evidence files:", len(paths))
