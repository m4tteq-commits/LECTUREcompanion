import sys
from pathlib import Path

import pytest

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "scripts"))

from validate_contracts import validate_all  # noqa: E402


def test_contracts_are_valid():
    errors = validate_all(REPO_ROOT)
    assert errors == []


def test_negative_example_is_rejected():
    from validate_contracts import validate_instance

    schema = {
        "type": "object",
        "required": ["rev"],
        "additionalProperties": False,
        "properties": {"rev": {"type": "integer", "minimum": 1}},
    }
    errors = validate_instance({"rev": 0, "surprise": True}, schema, schema)
    assert any("minimum" in error for error in errors)
    assert any("unexpected property" in error for error in errors)
