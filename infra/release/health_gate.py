"""Fail-closed NUQLA deployment health gate (stdlib only)."""
import argparse
import http.client
import json
import math
import sys
from urllib.parse import urlsplit

MAX_BODY = 4096

def origin(value):
    u = urlsplit(value)
    if (u.scheme not in ("http", "https") or not u.hostname or
        u.username is not None or u.password is not None or
        u.path not in ("", "/") or u.query or u.fragment or
        any(c.isspace() for c in value)):
        raise ValueError("expected an HTTP(S) origin without credentials or path")
    if u.scheme == "http" and u.hostname not in ("127.0.0.1", "::1", "localhost"):
        raise ValueError("non-loopback origins require HTTPS")
    return u

def check(base, timeout=5):
    u = origin(base)
    if not math.isfinite(timeout) or not 0 < timeout <= 60:
        raise ValueError("timeout must be between 0 and 60 seconds")
    cls = http.client.HTTPSConnection if u.scheme == "https" else http.client.HTTPConnection
    for path in ("/health/live", "/health/ready", "/api/v1/health"):
        conn = cls(u.hostname, u.port, timeout=timeout)
        try:
            conn.request("GET", path, headers={"Accept": "*/*", "Cache-Control": "no-cache"})
            with conn.getresponse() as res:
                if res.status != 200:
                    raise RuntimeError(f"{path}: HTTP {res.status}")
                body = res.read(MAX_BODY + 1)
                if len(body) > MAX_BODY:
                    raise RuntimeError(f"{path}: oversized response")
                if path == "/api/v1/health":
                    if res.headers.get_content_type() != "application/json" or json.loads(body) != {"status": "ok"}:
                        raise RuntimeError(f"{path}: unexpected health contract")
                elif body != b"Healthy":
                    raise RuntimeError(f"{path}: unexpected health status")
        finally:
            conn.close()

def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin", help="HTTPS origin (HTTP only for loopback)")
    parser.add_argument("--timeout", type=float, default=5)
    args = parser.parse_args(argv)
    try:
        check(args.origin, args.timeout)
    except (ValueError, OSError, http.client.HTTPException, RuntimeError) as exc:
        # Never print response bodies, origins, or credentials.
        print("NUQLA health gate FAILED (" + type(exc).__name__ + ")", file=sys.stderr)
        return 1
    print("NUQLA health gate PASSED (health only; not product readiness)")
    return 0

if __name__ == "__main__":
    sys.exit(main())
