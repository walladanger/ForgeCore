from __future__ import annotations

import json
import urllib.error
import urllib.request
from typing import Any, Iterator


class HttpError(RuntimeError):
    pass


def _request(url: str, payload: dict[str, Any], headers: dict[str, str]) -> urllib.request.Request:
    body = json.dumps(payload, separators=(",", ":")).encode("utf-8")
    final_headers = {"Content-Type": "application/json", "Accept": "application/json", **headers}
    return urllib.request.Request(url, data=body, headers=final_headers, method="POST")


def post_json(url: str, payload: dict[str, Any], headers: dict[str, str], timeout: float) -> tuple[Any, int]:
    request = _request(url, payload, headers)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            raw = response.read()
            return json.loads(raw.decode("utf-8")), len(raw)
    except urllib.error.HTTPError as exc:
        body = exc.read(4096).decode("utf-8", errors="replace")
        raise HttpError(f"HTTP {exc.code}: {body}") from exc
    except urllib.error.URLError as exc:
        raise HttpError(str(exc.reason)) from exc
    except json.JSONDecodeError as exc:
        raise HttpError(f"Server returned invalid JSON: {exc}") from exc


def iter_sse(url: str, payload: dict[str, Any], headers: dict[str, str], timeout: float) -> Iterator[tuple[Any, int]]:
    request = _request(url, payload, {"Accept": "text/event-stream", **headers})
    try:
        response = urllib.request.urlopen(request, timeout=timeout)
    except urllib.error.HTTPError as exc:
        body = exc.read(4096).decode("utf-8", errors="replace")
        raise HttpError(f"HTTP {exc.code}: {body}") from exc
    except urllib.error.URLError as exc:
        raise HttpError(str(exc.reason)) from exc

    with response:
        for raw_line in response:
            line = raw_line.decode("utf-8", errors="replace").strip()
            if not line or line.startswith(":"):
                continue
            data = line[5:].strip() if line.startswith("data:") else line
            if data == "[DONE]":
                break
            try:
                yield json.loads(data), len(raw_line)
            except json.JSONDecodeError:
                continue

