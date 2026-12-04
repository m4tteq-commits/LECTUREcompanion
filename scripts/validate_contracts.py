#!/usr/bin/env python3
"""Validate the shared contracts without network access.

Checks:
  1. OpenAPI document is 3.1.x, has info, paths, operations with responses
     and operationIds, and every local $ref resolves.
  2. JSON Schemas are draft 2020-12 and every example validates against its
     schema (minimal validator supporting the keywords used here).

Dependencies: PyYAML only. No network, no Docker.

Usage:
    py scripts/validate_contracts.py
Exit code 0 = all good, 1 = problems found.
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path
from typing import Any

import yaml

REPO_ROOT = Path(__file__).resolve().parent.parent

HTTP_METHODS = {"get", "post", "put", "patch", "delete", "head", "options"}


class ValidationError(Exception):
    pass


def _resolve_pointer(document: Any, pointer: str) -> Any:
    if not pointer.startswith("#/"):
        raise ValidationError(f"only local refs are allowed: {pointer}")
    node = document
    for raw_part in pointer[2:].split("/"):
        part = raw_part.replace("~1", "/").replace("~0", "~")
        if isinstance(node, list):
            node = node[int(part)]
        elif isinstance(node, dict) and part in node:
            node = node[part]
        else:
            raise ValidationError(f"unresolved $ref: {pointer}")
    return node


def validate_openapi(document: dict[str, Any]) -> list[str]:
    errors: list[str] = []

    version = str(document.get("openapi", ""))
    if not version.startswith("3.1."):
        errors.append(f"openapi must be 3.1.x, got {version!r}")

    info = document.get("info") or {}
    for key in ("title", "version"):
        if not info.get(key):
            errors.append(f"info.{key} is required")

    paths = document.get("paths") or {}
    if not paths:
        errors.append("paths must not be empty")

    operation_ids: set[str] = set()

    for path, item in paths.items():
        if not isinstance(item, dict):
            errors.append(f"path {path} must be an object")
            continue
        operations = {k: v for k, v in item.items() if k in HTTP_METHODS}
        if not operations:
            errors.append(f"path {path} has no operation")

        for method, operation in operations.items():
            where = f"{method.upper()} {path}"
            if not isinstance(operation, dict):
                errors.append(f"{where}: operation must be an object")
                continue

            operation_id = operation.get("operationId")
            if not operation_id:
                errors.append(f"{where}: operationId is required")
            elif operation_id in operation_ids:
                errors.append(f"{where}: duplicate operationId {operation_id}")
            else:
                operation_ids.add(operation_id)

            responses = operation.get("responses")
            if not responses:
                errors.append(f"{where}: responses are required")

    # Every local $ref must resolve.
    def walk(node: Any, trail: str) -> None:
        if isinstance(node, dict):
            ref = node.get("$ref")
            if isinstance(ref, str):
                try:
                    _resolve_pointer(document, ref)
                except ValidationError as exc:
                    errors.append(f"{trail}: {exc}")
            for key, value in node.items():
                walk(value, f"{trail}/{key}")
        elif isinstance(node, list):
            for index, value in enumerate(node):
                walk(value, f"{trail}/{index}")

    walk(document, "#")

    return errors


def _type_matches(value: Any, expected: str) -> bool:
    if expected == "object":
        return isinstance(value, dict)
    if expected == "array":
        return isinstance(value, list)
    if expected == "string":
        return isinstance(value, str)
    if expected == "integer":
        return isinstance(value, int) and not isinstance(value, bool)
    if expected == "number":
        return isinstance(value, (int, float)) and not isinstance(value, bool)
    if expected == "boolean":
        return isinstance(value, bool)
    if expected == "null":
        return value is None
    return True


def validate_instance(instance: Any, schema: dict[str, Any], root: dict[str, Any], path: str = "$") -> list[str]:
    errors: list[str] = []

    if "$ref" in schema:
        return validate_instance(instance, _resolve_pointer(root, schema["$ref"]), root, path)

    expected = schema.get("type")
    if expected is not None:
        options = expected if isinstance(expected, list) else [expected]
        if not any(_type_matches(instance, option) for option in options):
            errors.append(f"{path}: expected type {expected}, got {type(instance).__name__}")
            return errors

    if "const" in schema and instance != schema["const"]:
        errors.append(f"{path}: expected const {schema['const']!r}, got {instance!r}")

    if "enum" in schema and instance not in schema["enum"]:
        errors.append(f"{path}: {instance!r} is not in enum {schema['enum']}")

    if isinstance(instance, str):
        pattern = schema.get("pattern")
        if pattern and not re.search(pattern, instance):
            errors.append(f"{path}: {instance!r} does not match {pattern}")
        if "minLength" in schema and len(instance) < schema["minLength"]:
            errors.append(f"{path}: shorter than minLength {schema['minLength']}")
        if "maxLength" in schema and len(instance) > schema["maxLength"]:
            errors.append(f"{path}: longer than maxLength {schema['maxLength']}")

    if isinstance(instance, (int, float)) and not isinstance(instance, bool):
        if "minimum" in schema and instance < schema["minimum"]:
            errors.append(f"{path}: below minimum {schema['minimum']}")
        if "maximum" in schema and instance > schema["maximum"]:
            errors.append(f"{path}: above maximum {schema['maximum']}")

    if isinstance(instance, dict):
        for key in schema.get("required", []):
            if key not in instance:
                errors.append(f"{path}: missing required property {key!r}")

        properties = schema.get("properties", {})
        for key, value in instance.items():
            if key in properties:
                errors.extend(validate_instance(value, properties[key], root, f"{path}.{key}"))
            elif schema.get("additionalProperties") is False:
                errors.append(f"{path}: unexpected property {key!r}")

    if isinstance(instance, list) and "items" in schema:
        for index, value in enumerate(instance):
            errors.extend(validate_instance(value, schema["items"], root, f"{path}[{index}]"))

    return errors


def load_yaml(path: Path) -> Any:
    with path.open("r", encoding="utf-8") as handle:
        return yaml.safe_load(handle)


def load_json(path: Path) -> Any:
    with path.open("r", encoding="utf-8") as handle:
        return json.load(handle)


def validate_all(repo_root: Path = REPO_ROOT) -> list[str]:
    errors: list[str] = []

    openapi_path = repo_root / "shared" / "openapi" / "lecturecompanion.v1.yaml"
    if not openapi_path.is_file():
        errors.append(f"missing {openapi_path}")
    else:
        errors.extend(validate_openapi(load_yaml(openapi_path)))

    schema_dir = repo_root / "shared" / "schemas"
    example_dir = repo_root / "shared" / "examples"

    for schema_path in sorted(schema_dir.glob("*.schema.json")):
        schema = load_json(schema_path)
        if schema.get("$schema") != "https://json-schema.org/draft/2020-12/schema":
            errors.append(f"{schema_path.name}: $schema must be draft 2020-12")

        schema_name = schema_path.name.removesuffix(".schema.json")
        example_path = example_dir / f"{schema_name}.example.json"
        if not example_path.is_file():
            errors.append(f"{schema_path.name}: missing example {example_path.name}")
            continue

        example = load_json(example_path)
        errors.extend(
            f"{schema_path.name} / {example_path.name}: {error}"
            for error in validate_instance(example, schema, schema)
        )

    return errors


def main() -> int:
    errors = validate_all()
    if errors:
        print("Contract validation FAILED:")
        for error in errors:
            print(f"  - {error}")
        return 1

    print("Contract validation OK: OpenAPI 3.1 + JSON Schema 2020-12 examples valid.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
