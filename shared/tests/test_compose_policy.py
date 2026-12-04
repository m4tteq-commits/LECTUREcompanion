import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "scripts"))

from validate_compose import validate_caddyfile, validate_compose  # noqa: E402


def test_compose_follows_isolation_policy():
    assert validate_compose(REPO_ROOT / "server" / "docker-compose.yml") == []


def test_caddyfile_keeps_tls_issuance_enabled():
    assert validate_caddyfile(REPO_ROOT / "server" / "Caddyfile") == []
