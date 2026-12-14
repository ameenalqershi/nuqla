import contextlib
import http.server
import subprocess
import sys
import threading
import unittest
from pathlib import Path

from health_gate import check, origin

SCRIPT = Path(__file__).with_name("health_gate.py")

@contextlib.contextmanager
def server(overrides=None):
    responses = {
        "/health/live": (200, "text/plain", b"Healthy"),
        "/health/ready": (200, "text/plain", b"Healthy"),
        "/api/v1/health": (200, "application/json", b'{"status":"ok"}'),
    }
    responses.update(overrides or {})
    paths = []
    class Handler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            paths.append(self.path)
            status, mime, body = responses[self.path]
            self.send_response(status)
            self.send_header("Content-Type", mime)
            if status == 302:
                self.send_header("Location", "/health/live")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        def log_message(self, *args):
            pass
    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler) as listener:
        thread = threading.Thread(target=listener.serve_forever, daemon=True)
        thread.start()
        try:
            yield f"http://127.0.0.1:{listener.server_port}", paths
        finally:
            listener.shutdown()
            thread.join()

class HealthGateTests(unittest.TestCase):
    def invoke(self, url):
        return subprocess.run([sys.executable, str(SCRIPT), url], capture_output=True, text=True, timeout=10)

    def test_success_checks_all_three_real_http_routes(self):
        with server() as (url, paths):
            self.assertEqual(self.invoke(url).returncode, 0)
            self.assertEqual(paths, ["/health/live", "/health/ready", "/api/v1/health"])

    def test_unready_fails_even_when_live(self):
        with server({"/health/ready": (503, "text/plain", b"Unhealthy")}) as (url, paths):
            self.assertNotEqual(self.invoke(url).returncode, 0)
            self.assertEqual(paths, ["/health/live", "/health/ready"])

    def test_redirect_is_not_followed(self):
        with server({"/health/ready": (302, "text/plain", b"")}) as (url, paths):
            self.assertNotEqual(self.invoke(url).returncode, 0)
            self.assertEqual(paths, ["/health/live", "/health/ready"])

    def test_rejects_wrong_or_malformed_contract(self):
        for mime, body in [("application/json", b'{"status":"failed"}'),
                           ("application/json", b'{'),
                           ("text/html", b'{"status":"ok"}'),
                           ("application/json", b'x' * 4097)]:
            with self.subTest(mime=mime, size=len(body)), server({"/api/v1/health": (200, mime, body)}) as (url, _):
                self.assertNotEqual(self.invoke(url).returncode, 0)

    def test_unhealthy_body_on_200_fails(self):
        with server({"/health/ready": (200, "text/plain", b"Degraded")}) as (url, _):
            self.assertNotEqual(self.invoke(url).returncode, 0)

    def test_rejects_unsafe_origin_and_timeout(self):
        for value in ("http://example.com", "https://user:pass@example.com", "https://example.com/path", "https://example.com?secret=x"):
            with self.subTest(value=value), self.assertRaises(ValueError):
                origin(value)
        with self.assertRaises(ValueError):
            check("http://127.0.0.1", float("nan"))

    def test_no_response_body_leak(self):
        with server({"/health/ready": (503, "text/plain", b"private-secret-marker")}) as (url, _):
            result = self.invoke(url)
            self.assertNotEqual(result.returncode, 0)
            self.assertNotIn("private-secret-marker", result.stderr + result.stdout)

if __name__ == "__main__":
    unittest.main()
