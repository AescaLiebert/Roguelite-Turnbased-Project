"""Invoke the project's configured local Unity MCP endpoint when desktop tools are unavailable."""
import argparse
import json
import sys
from pathlib import Path
import urllib.request


def decode(raw):
    text = raw.decode('utf-8')
    if text.lstrip().startswith('{'):
        return json.loads(text)
    messages = []
    for line in text.splitlines():
        if line.startswith('data: '):
            messages.append(json.loads(line[6:]))
    for message in reversed(messages):
        if 'id' in message:
            return message
    if messages:
        return messages[-1]
    raise RuntimeError(text[:2000])


def call(method, params, headers, identity=2):
    body = {'jsonrpc': '2.0', 'method': method, 'params': params}
    if identity is not None:
        body['id'] = identity
    request = urllib.request.Request('http://127.0.0.1:8080/mcp', data=json.dumps(body).encode(), headers=headers)
    with urllib.request.urlopen(request, timeout=120) as response:
        raw = response.read()
        return (decode(raw) if raw else None), dict(response.headers)


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    parser = argparse.ArgumentParser()
    parser.add_argument('method')
    parser.add_argument('params', nargs='?', default='{}')
    parser.add_argument('--output')
    parser.add_argument('--summary', action='store_true')
    args = parser.parse_args()
    headers = {'Accept': 'application/json, text/event-stream', 'Content-Type': 'application/json'}
    initialized, response_headers = call('initialize', {'protocolVersion': '2025-03-26', 'capabilities': {},
        'clientInfo': {'name': 'CrystallizeVerification', 'version': '1'}}, headers, 1)
    for key, value in response_headers.items():
        if key.lower() == 'mcp-session-id':
            headers['Mcp-Session-Id'] = value
    call('notifications/initialized', {}, headers, None)
    result, _ = call(args.method, json.loads(args.params), headers)
    if args.output:
        destination = Path(args.output)
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    if args.summary:
        data = result.get('result', {})
        print(json.dumps({key: [{'name': item.get('name'), 'uri': item.get('uri'), 'description': item.get('description', '')[:120]}
            for item in data.get(key, [])] for key in ['tools', 'resources'] if key in data}, ensure_ascii=False))
    else:
        print(json.dumps(result, ensure_ascii=False))
