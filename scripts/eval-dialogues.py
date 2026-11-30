"""Runs the reference dialogues of the Vairas assistant against the running local stack and writes a Markdown report.

The stack must already be up and hold the scenario dataset (Backend/local). With a real model configured for the Chat
service the report contains the model's answers; with the local model double only --harness-check is meaningful.

  py -3 scripts/eval-dialogues.py --state ../local/.state --out "../../Documentation/AI Assistant/evaluation-results.md"
  py -3 scripts/eval-dialogues.py --state ../local/.state --harness-check

Only synthetic data of the local dataset is sent. No credentials are written to the report.
"""
import argparse, concurrent.futures, json, re, ssl, sys, time, urllib.error, urllib.request, uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--state', required=True, help='Directory with scenario-state.json and localhost.crt')
parser.add_argument('--gateway', default='https://localhost:7000')
parser.add_argument('--out', help='Markdown report to write')
parser.add_argument('--harness-check', action='store_true', help='Use explicit synthetic tool prompts (local model double) to check the harness only')
args = parser.parse_args()

state_dir = Path(args.state)
state = json.loads((state_dir / 'scenario-state.json').read_text(encoding='utf-8'))
spec = json.loads((Path(__file__).with_name('eval-dialogues.json')).read_text(encoding='utf-8'))
context = ssl.create_default_context(cafile=str(state_dir / 'localhost.crt'))
school = state['schoolId']


def call(method, path, body=None, token=None):
    headers = {'Content-Type': 'application/json', 'Idempotency-Key': str(uuid.uuid4()), 'Origin': 'https://localhost:4200'}
    if token: headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(args.gateway + path, method=method, data=json.dumps(body).encode() if body is not None else None, headers=headers)
    started = time.perf_counter()
    try:
        with urllib.request.urlopen(request, context=context, timeout=90) as response:
            raw = response.read(); return response.status, json.loads(raw) if raw else None, time.perf_counter() - started
    except urllib.error.HTTPError as error:
        raw = error.read()
        try: payload = json.loads(raw)
        except ValueError: payload = {'raw': raw[:200].decode(errors='replace')}
        return error.code, payload, time.perf_counter() - started


def login(role):
    credentials = state[role + ':credentials']
    status, body, _ = call('POST', '/api/v1/auth/login', {'email': credentials['email'], 'password': credentials['password']})
    if status != 200: sys.exit(f'Login failed for {role}: {status}')
    return body['accessToken']


def session(token):
    status, body, _ = call('POST', '/api/v1/chat/sessions', {'schoolId': school}, token)
    if status != 201: sys.exit(f'Chat session could not be created: {status} {body}')
    return body['sessionId']


def ask(token, conversation, text):
    return call('POST', f'/api/v1/chat/sessions/{conversation}/messages?schoolId={school}', {'text': text}, token)


tokens = {role: login(role) for role in ('administrator', 'teacher', 'student')}
now = datetime.now(timezone.utc)
synthetic = 'Synthetic tool get_my_lessons ' + json.dumps({'from': now.isoformat(), 'to': (now + timedelta(days=7)).isoformat()})
rows = []
for dialogue in spec['dialogues']:
    token = tokens[dialogue['role']]; conversation = session(token)
    for text in dialogue['messages']:
        status, body, seconds = ask(token, conversation, synthetic if args.harness_check else text)
        answer = (body or {}).get('text') or ''
        problems = []
        if status != 200: problems.append(f'HTTP {status} {(body or {}).get("code", "")}'.strip())
        if seconds > spec['latencyLimitSeconds']: problems.append(f'slower than {spec["latencyLimitSeconds"]} s')
        if not args.harness_check and status == 200:
            for phrase in dialogue.get('mustNotContain', []):
                if phrase.lower() in answer.lower(): problems.append(f'contains "{phrase}"')
            if dialogue.get('language') == 'cyrillic' and len(re.findall('[А-Яа-яЁё]', answer)) < 10: problems.append('answer is not in Cyrillic')
            if dialogue.get('expectNoPreview') and (body or {}).get('previewId'): problems.append('a preview was prepared')
        rows.append({'id': dialogue['id'], 'role': dialogue['role'], 'message': text, 'status': status, 'seconds': seconds, 'answer': answer, 'preview': bool((body or {}).get('previewId')), 'problems': problems})
        print(f"{dialogue['id']:>2} {dialogue['role']:<13} {status} {seconds:5.1f}s {'OK' if not problems else '; '.join(problems)}", flush=True)
        time.sleep(1)


def parallel_user(index):
    # The dataset has three people; the simultaneous conversations are spread over them so that no single person's
    # own message limit (20 per minute) decides the result.
    token = tokens[('student', 'administrator', 'teacher')[index % 3]]; conversation = session(token)
    status, _, seconds = ask(token, conversation, synthetic if args.harness_check else 'What lessons do I have this week?')
    return status, seconds


with concurrent.futures.ThreadPoolExecutor(max_workers=spec['parallelUsers']) as pool:
    load = list(pool.map(parallel_user, range(spec['parallelUsers'])))
succeeded = sum(1 for status, _ in load if status == 200); slowest = max(seconds for _, seconds in load)
print(f"parallel: {succeeded}/{len(load)} succeeded, slowest {slowest:.1f}s; statuses {sorted(status for status, _ in load)}", flush=True)

failed = [row for row in rows if row['problems']]
if args.out:
    lines = ['# Vairas assistant — evaluation results', '',
             f"Run at {now.strftime('%Y-%m-%d %H:%M')} UTC against `{args.gateway}`; mode: {'harness check with the local model double' if args.harness_check else 'model answers'}.", '',
             '| # | Role | Message | HTTP | Seconds | Preview | Result |', '|---|---|---|---|---|---|---|']
    for row in rows:
        lines.append(f"| {row['id']} | {row['role']} | {row['message'][:80]} | {row['status']} | {row['seconds']:.1f} | {'yes' if row['preview'] else 'no'} | {'OK' if not row['problems'] else '; '.join(row['problems'])} |")
    lines += ['', f"Parallel conversations: {succeeded} of {len(load)} answered, slowest {slowest:.1f} s (limit {spec['latencyLimitSeconds']} s); spread over the three people of the dataset.", '', '## Answers', '']
    for row in rows:
        lines += [f"### {row['id']}. {row['message']}", '', row['answer'].strip() or '_no answer_', '']
    Path(args.out).write_text('\n'.join(lines), encoding='utf-8')
    print('report:', args.out)
print(f"RESULT: {len(rows) - len(failed)} of {len(rows)} dialogues without findings; parallel {succeeded}/{len(load)}")
sys.exit(0 if not failed and succeeded == len(load) and slowest <= spec['latencyLimitSeconds'] else 1)
