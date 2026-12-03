"""Verify the local API surface and documentation links without modifying sources."""
from pathlib import Path
import json
import re

root = Path(__file__).resolve().parents[1]
api = json.loads((root / 'api/chat.openapi.json').read_text(encoding='utf-8-sig'))
operations = [(p, m) for p, methods in api['paths'].items() for m in methods if m in ('get','post','put','delete','patch')]
assert len(operations) == 14, operations
assert sum(p.startswith('/internal/') for p, _ in operations) == 2
assert '/internal/v1/confirmations/validate' not in api['paths']
for file in [root / 'README.md', *root.glob('docs/*.md')]:
    if not file.exists():
        raise AssertionError(f'Document missing: {file}')
    for target in re.findall(r'\[[^\]]*\]\(<?([^\)]+?)>?\)', file.read_text(encoding='utf-8-sig')):
        if '://' in target or target.startswith('#'):
            continue
        path = target.split('#', 1)[0]
        assert (file.parent / path).exists(), f'{file}: broken link {target}'
print('14 API operations, internal boundary and documentation links: PASS')
