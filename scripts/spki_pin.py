#!/usr/bin/env python3
"""Compute the SPKI SHA-256 pin of an X.509 certificate.

Pure standard library: no `cryptography`, no `openssl` binary required.
The pin is the SHA-256 of the DER-encoded SubjectPublicKeyInfo (SPKI), as
used by Android/Windows certificate pinning.

Usage:
    py scripts/spki_pin.py path/to/certificate.crt
    py scripts/spki_pin.py --json path/to/certificate.crt

For the ZimaOS deployment, pin the internal Caddy **CA** (root.crt), not the
short-lived leaf certificate: Caddy issues a new leaf key on every renewal.
"""

from __future__ import annotations

import argparse
import base64
import hashlib
import json
import re
import sys
from pathlib import Path

_PEM = re.compile(
    rb"-----BEGIN CERTIFICATE-----(.+?)-----END CERTIFICATE-----", re.DOTALL
)


def _read_tlv(data: bytes, offset: int) -> tuple[int, int, int]:
    """Return (tag, content_start, element_end) for one DER TLV."""
    if offset + 2 > len(data):
        raise ValueError(f"truncated DER at offset {offset}")
    tag = data[offset]
    first = data[offset + 1]
    cursor = offset + 2
    if first & 0x80:
        count = first & 0x7F
        if count == 0 or cursor + count > len(data):
            raise ValueError("unsupported DER length encoding")
        length = int.from_bytes(data[cursor : cursor + count], "big")
        cursor += count
    else:
        length = first
    end = cursor + length
    if end > len(data):
        raise ValueError(f"DER element overruns buffer at offset {offset}")
    return tag, cursor, end


def extract_spki(der: bytes) -> bytes:
    """Extract the SubjectPublicKeyInfo TLV from a DER certificate."""
    tag, content, _ = _read_tlv(der, 0)
    if tag != 0x30:
        raise ValueError("certificate is not a DER SEQUENCE")

    tag, tbs_start, _ = _read_tlv(der, content)
    if tag != 0x30:
        raise ValueError("tbsCertificate is not a SEQUENCE")

    pos = tbs_start
    tag, _, element_end = _read_tlv(der, pos)
    if tag == 0xA0:  # optional [0] EXPLICIT version
        pos = element_end

    # serialNumber, signature, issuer, validity, subject
    for _ in range(5):
        _, _, pos = _read_tlv(der, pos)

    spki_start = pos
    tag, _, spki_end = _read_tlv(der, spki_start)
    if tag != 0x30:
        raise ValueError("subjectPublicKeyInfo is not a SEQUENCE")
    return der[spki_start:spki_end]


def load_der(path: Path) -> bytes:
    data = path.read_bytes()
    match = _PEM.search(data)
    if match:
        return base64.b64decode(re.sub(rb"\s+", b"", match.group(1)))
    return data


def compute_pin(path: Path) -> dict[str, str]:
    spki = extract_spki(load_der(path))
    digest = hashlib.sha256(spki).digest()
    return {
        "file": str(path),
        "spki_sha256_base64": base64.b64encode(digest).decode("ascii"),
        "spki_sha256_hex": digest.hex(),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("certificate", type=Path)
    parser.add_argument("--json", action="store_true", help="machine-readable output")
    args = parser.parse_args()

    try:
        result = compute_pin(args.certificate)
    except (OSError, ValueError) as exc:
        print(f"spki_pin: {exc}", file=sys.stderr)
        return 1

    if args.json:
        print(json.dumps(result, indent=2))
    else:
        print(f"file:  {result['file']}")
        print(f"SPKI SHA-256 (base64): {result['spki_sha256_base64']}")
        print(f"SPKI SHA-256 (hex):    {result['spki_sha256_hex']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
