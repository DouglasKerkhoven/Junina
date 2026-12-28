#!/usr/bin/env python3
"""Print only predefined diagnostic categories from disposable frontend logs."""
import re
import subprocess
from pathlib import Path

env = Path(__file__).resolve().parent / ".work/runtime.env"
if not env.is_file():
    raise SystemExit(0)
p = subprocess.run(["docker", "compose", "--env-file", str(env), "-f",
                    str(Path(__file__).resolve().parent / "compose.yml"),
                    "logs", "--no-color", "frontend"], capture_output=True, text=True)
text = p.stdout + p.stderr
types = sorted(set(re.findall(r"\b(?:[A-Za-z][A-Za-z0-9]*Exception|IDX[0-9]{5})\b", text)))
categories = {
    "certificate": r"certificate|SSL connection|UntrustedRoot",
    "metadata": r"IDX20803|IDX20804|configuration from",
    "backchannel": r"backchannel|PushedAuthorization|pushed authorization",
    "antiforgery": r"antiforgery",
    "token-validation": r"token validation|SecurityToken|IDX102|IDX105|IDX141",
    "correlation": r"correlation|nonce",
    "redirect": r"redirect_uri|redirect URI",
    "service-registration": r"Unable to resolve service|No authentication handler",
}
print("Frontend exception types:", ", ".join(types) or "none")
print("Frontend diagnostic categories:", ", ".join(k for k, v in categories.items() if re.search(v, text, re.I)) or "none")
