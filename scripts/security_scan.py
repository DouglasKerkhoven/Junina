#!/usr/bin/env python3
"""Scan tracked text at HEAD for high-confidence secret formats. Never print values."""
import re
import subprocess
import sys
from pathlib import PurePosixPath

EXTENSIONS = {".cs", ".razor", ".cshtml", ".csproj", ".props", ".targets", ".sln",
              ".json", ".xml", ".config", ".yml", ".yaml", ".py", ".ps1", ".sh",
              ".md", ".txt", ".pem", ".key", ".env", ".toml", ".js", ".ts"}
RULES = {
    "private-key": re.compile(rb"(?m)^-----BEGIN (?:RSA |EC |OPENSSH |ENCRYPTED )?PRIVATE KEY-----\s*$"),
    "github-token": re.compile(rb"\b(?:gh[pousr]_|github_pat_)[A-Za-z0-9_]{30,}"),
    "jwt": re.compile(rb"\beyJ[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}"),
    "configured-secret": re.compile(rb'(?i)"(?:clientsecret|password|apikey)"\s*:\s*"[a-f0-9]{32,}"'),
}

def git(*args):
    return subprocess.check_output(["git", *args])

def main():
    paths = git("ls-files", "-z").decode("utf-8").split("\0")
    checked = 0
    findings = []
    for name in paths:
        if not name:
            continue
        path = PurePosixPath(name)
        if path.suffix.lower() in {".pfx", ".p12"}:
            findings.append((name, "private-certificate-file"))
            continue
        if path.suffix.lower() not in EXTENSIONS and not path.name.startswith(("Dockerfile", ".env")):
            continue
        content = git("show", "HEAD:" + name)
        if b"\0" in content:
            continue
        checked += 1
        for rule, pattern in RULES.items():
            if pattern.search(content):
                findings.append((name, rule))
    print(f"Tracked text files checked: {checked}; findings: {len(findings)}")
    for name, rule in findings:
        print(f"{rule}: {name}")
    return 1 if findings or not checked else 0

if __name__ == "__main__":
    sys.exit(main())
