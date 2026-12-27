#!/usr/bin/env python3
"""Validate repository JSON Schema documents against Draft 2020-12."""

from __future__ import annotations

import json
import sys
from pathlib import Path

from jsonschema.validators import validator_for

ROOT = Path(__file__).resolve().parents[1]
SCHEMA_DIR = ROOT / "contracts" / "schemas"
DRAFT_2020_12 = "https://json-schema.org/draft/2020-12/schema"


def main() -> int:
    schema_paths = sorted(SCHEMA_DIR.glob("*.schema.json"))
    if not schema_paths:
        print(f"ERROR: no schema files found in {SCHEMA_DIR}", file=sys.stderr)
        return 1

    failed = False
    for path in schema_paths:
        try:
            schema = json.loads(path.read_text(encoding="utf-8"))
            if schema.get("$schema") != DRAFT_2020_12:
                raise ValueError(f"expected $schema to be {DRAFT_2020_12!r}")

            validator = validator_for(schema)
            validator.check_schema(schema)
            print(f"PASS {path.relative_to(ROOT)} (Draft 2020-12)")
        except Exception as exc:  # noqa: BLE001 - report the exact failing schema
            failed = True
            print(f"FAIL {path.relative_to(ROOT)}: {exc}", file=sys.stderr)

    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
