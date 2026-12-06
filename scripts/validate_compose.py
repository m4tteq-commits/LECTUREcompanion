#!/usr/bin/env python3
"""Static policy checks for server/docker-compose.yml.

This does not replace `docker compose config` (which needs Docker). It checks
the invariants that must hold even before the file reaches ZimaOS:

  * PostgreSQL has no published port and is not reachable from the LAN;
  * no host networking, no privileged containers, no GPU devices;
  * the only published port belongs to the reverse proxy;
  * every named volume/network is prefixed with `lc_` so nothing collides
    with existing ZimaOS applications;
  * resource limits exist on every service.

Usage: py scripts/validate_compose.py
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

import yaml

REPO_ROOT = Path(__file__).resolve().parent.parent
COMPOSE_PATH = REPO_ROOT / "server" / "docker-compose.yml"
CADDY_PATH = REPO_ROOT / "server" / "Caddyfile"

_IPV4 = re.compile(r"\b(?:\d{1,3}\.){3}\d{1,3}\b")
_LOOPBACK = {"127.0.0.1", "0.0.0.0"}


def _hardcoded_ips(text: str) -> list[str]:
    return [ip for ip in _IPV4.findall(text) if ip not in _LOOPBACK]


def validate_compose(path: Path = COMPOSE_PATH) -> list[str]:
    errors: list[str] = []

    with path.open("r", encoding="utf-8") as handle:
        document = yaml.safe_load(handle)

    if document.get("name") != "lecturecompanion":
        errors.append("top-level project name must be 'lecturecompanion'")

    services = document.get("services") or {}
    for required in ("api", "db", "caddy"):
        if required not in services:
            errors.append(f"missing service {required}")

    for name, service in services.items():
        if service.get("network_mode") == "host":
            errors.append(f"{name}: network_mode: host is forbidden")
        if service.get("privileged"):
            errors.append(f"{name}: privileged is forbidden")
        if service.get("devices"):
            errors.append(f"{name}: device passthrough is forbidden")
        if not service.get("mem_limit"):
            errors.append(f"{name}: mem_limit is required")
        for network in service.get("networks") or []:
            if network != "lc_internal":
                errors.append(f"{name}: unexpected network {network}")

    db = services.get("db", {})
    if "ports" in db:
        errors.append("db: PostgreSQL must not publish ports")
    if db.get("network_mode") == "host":
        errors.append("db: PostgreSQL must not use host networking")
    if db.get("env_file") or "LC_ADMIN_TOKEN" in (db.get("environment") or {}):
        errors.append("db: pass only PostgreSQL variables, not the application environment")
    db_volumes = [str(volume) for volume in db.get("volumes") or []]
    if any(volume.endswith(":/var/lib/postgresql/data") for volume in db_volumes):
        errors.append("db: postgres:18+ requires the mount at /var/lib/postgresql, not .../data")
    if not any(volume.endswith(":/var/lib/postgresql") for volume in db_volumes):
        errors.append("db: expected lc_pgdata mounted at /var/lib/postgresql")

    api = services.get("api", {})
    if "ports" in api:
        errors.append("api: must only be reachable through the reverse proxy (expose, not ports)")

    caddy_ports = services.get("caddy", {}).get("ports") or []
    joined = " ".join(str(port) for port in caddy_ports)
    if "5432" in joined:
        errors.append("caddy: must not expose PostgreSQL")
    if "18443" not in joined and not any("LC_HTTPS_PORT" in str(p) for p in caddy_ports):
        errors.append("caddy: expected the HTTPS port (default 18443)")
    if len(caddy_ports) != 1 or not str(caddy_ports[0]).startswith("${LC_BIND_ADDRESS:-127.0.0.1}:"):
        errors.append("caddy: HTTPS must bind to loopback by default")

    caddy_env = services.get("caddy", {}).get("environment") or {}
    if "LC_TLS_HOST" not in caddy_env:
        errors.append("caddy: LC_TLS_HOST must be passed from .env (no hardcoded host)")

    text = path.read_text(encoding="utf-8")
    if _hardcoded_ips(text):
        errors.append("compose: no hardcoded LAN/public IPv4 address; use .env values")

    for volume in document.get("volumes") or {}:
        if not volume.startswith("lc_"):
            errors.append(f"volume {volume} must be prefixed with lc_")
    for network in document.get("networks") or {}:
        if not network.startswith("lc_"):
            errors.append(f"network {network} must be prefixed with lc_")

    return errors


def validate_caddyfile(path: Path = CADDY_PATH) -> list[str]:
    """Checks the TLS invariants discovered during the ZimaOS deployment.

    `auto_https off` also disables certificate automation, so `tls internal`
    never issues a leaf certificate. Clients that connect to an IP literal do
    not send SNI, so a default certificate must be selectable.
    """

    errors: list[str] = []
    if not path.exists():
        return [f"missing Caddyfile: {path}"]

    text = path.read_text(encoding="utf-8")
    if re.search(r"^\s*auto_https\s+off\s*$", text, re.MULTILINE):
        errors.append("caddy: `auto_https off` disables internal-CA issuance")
    if "auto_https disable_redirects" not in text:
        errors.append("caddy: expected `auto_https disable_redirects` (keeps issuance)")
    if "default_sni" not in text:
        errors.append("caddy: `default_sni` is required for IP-literal clients (no SNI)")
    if "tls internal" not in text:
        errors.append("caddy: expected `tls internal`")
    if "https://{$LC_TLS_HOST" not in text:
        errors.append("caddy: site address must use `https://{$LC_TLS_HOST...}`")
    if _hardcoded_ips(text) or "0.0.0.0" in text:
        errors.append("caddy: only the container-local health probe may use a literal IP")

    return errors


def main() -> int:
    errors = validate_compose() + validate_caddyfile()
    if errors:
        print("Compose policy FAILED:")
        for error in errors:
            print(f"  - {error}")
        return 1
    print("Compose policy OK: isolated project, no public database, resource limits set, TLS issuance enabled.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
