#!/usr/bin/env python3
"""Runs the .http files against the running API and checks every response status code.

Usage (API already running, database freshly reset):
    python3 scripts/run_http.py                     # requests.http, deliveries.http, locations.http
    python3 scripts/run_http.py locations.http      # only some files (they depend on the earlier ones)
    python3 scripts/run_http.py --dry-run           # only parse, send nothing

The expected status code is read from the request title:
    ### Sam: Failed from InTransit (200)
    ### Second user: get the first company's truck (expect 404)
A title without a code expects any 2xx. Variables set in response handlers
(client.global.set("token", response.body.token)) are kept between requests and between files,
like in Rider. Only status codes are checked, not response bodies.
"""
import json
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

HTTP_DIR = Path(__file__).resolve().parent.parent / "TruckTracker.API"
DEFAULT_FILES = ["requests.http", "deliveries.http", "locations.http"]
METHODS = ("GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS")


def parse(text):
    """Returns (file variables, requests). Each request is a dict."""
    variables, blocks, current = {}, [], None
    for line in text.splitlines():
        title = re.match(r"^###(?!#)\s*(.*)$", line)
        if title:
            current = {"title": title.group(1).strip(), "lines": []}
            blocks.append(current)
        elif current is None:
            var = re.match(r"^@(\w+)\s*=\s*(.*)$", line)
            if var:
                variables[var.group(1)] = var.group(2).strip()
        elif not re.match(r"^#{4,}", line):  # "#####" lines are just separators
            current["lines"].append(line)

    requests = []
    for block in blocks:
        lines = block["lines"]
        i = 0
        while i < len(lines) and (not lines[i].strip() or lines[i].lstrip().startswith(("#", "//"))):
            i += 1
        if i >= len(lines):
            continue
        parts = lines[i].split()
        if parts[0] not in METHODS or len(parts) < 2:
            continue
        method, url = parts[0], parts[1]
        i += 1

        headers = {}
        while i < len(lines) and lines[i].strip():
            name, _, value = lines[i].partition(":")
            headers[name.strip()] = value.strip()
            i += 1

        body_lines, handler_lines = [], []
        in_handler = False
        for line in lines[i:]:
            if in_handler or line.startswith("> {%"):
                in_handler = True
                handler_lines.append(line)
                if "%}" in line:
                    in_handler = False
            else:
                body_lines.append(line)

        expected = re.search(r"\((?:expect\s+)?(\d{3})\b", block["title"])
        requests.append({
            "title": block["title"],
            "method": method,
            "url": url,
            "headers": headers,
            "body": "\n".join(body_lines).strip(),
            "handler": "\n".join(handler_lines),
            "expected": int(expected.group(1)) if expected else None,
        })
    return variables, requests


def substitute(text, variables):
    missing = []

    def replace(match):
        name = match.group(1)
        if name not in variables:
            missing.append(name)
            return match.group(0)
        return str(variables[name])

    return re.sub(r"\{\{(\w+)\}\}", replace, text), missing


def send(method, url, headers, body):
    data = body.encode() if body and method not in ("GET", "HEAD") else None
    request = urllib.request.Request(url, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return response.status, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8", "replace")


def run_handler(handler, status, body, variables):
    """Supports client.global.set("name", response.body.path), the only handler form used here."""
    if not handler or status >= 300:
        return
    try:
        document = json.loads(body)
    except ValueError:
        return
    for name, path in re.findall(
            r'client\.global\.set\(\s*"(\w+)"\s*,\s*response\.body\.([\w.]+)\s*\)', handler):
        value = document
        for key in path.split("."):
            value = value.get(key) if isinstance(value, dict) else None
        if value is not None:
            variables[name] = value
        else:
            print(f"      warning: response has no '{path}' to store as {name}")


def main():
    args = sys.argv[1:]
    dry_run = "--dry-run" in args
    names = [a for a in args if not a.startswith("--")] or DEFAULT_FILES

    variables = {}
    passed = failed = 0
    failures = []

    for name in names:
        path = HTTP_DIR / name
        file_variables, requests = parse(path.read_text(encoding="utf-8-sig"))
        variables.update(file_variables)
        print(f"\n== {name} ({len(requests)} requests)")

        for r in requests:
            label = f"{name}: {r['title']}"
            expected = r["expected"]
            if dry_run:
                print(f"  {r['method']:6} expects {expected or '2xx'}  {r['title']}")
                continue

            url, missing_url = substitute(r["url"], variables)
            body, missing_body = substitute(r["body"], variables)
            headers, missing_headers = {}, []
            for key, value in r["headers"].items():
                headers[key], missing = substitute(value, variables)
                missing_headers += missing
            missing = missing_url + missing_body + missing_headers
            if missing:
                failed += 1
                failures.append(label)
                print(f"  FAIL  not sent, no value for {sorted(set(missing))}  {r['title']}")
                continue

            status, response_body = send(r["method"], url, headers, body)
            ok = status == expected if expected else 200 <= status < 300
            if ok:
                passed += 1
                print(f"  PASS  {status}  {r['title']}")
            else:
                failed += 1
                failures.append(label)
                print(f"  FAIL  got {status}, expected {expected or '2xx'}  {r['title']}")
                print(f"        {response_body[:200]!r}")
            run_handler(r["handler"], status, response_body, variables)

    if dry_run:
        return 0
    print(f"\n{passed} passed, {failed} failed")
    for f in failures:
        print(f"  - {f}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
