"""Create synthetic logs for regression tests and the optional UI preview."""
from datetime import datetime, timedelta, timezone
from pathlib import Path
import json
import sqlite3

out = Path(__file__).resolve().parents[1] / "out"
thread = "de000001-1111-4222-8333-000000000001"
a = "12345678-1111-2222-3333-000000000001"
b = "12345678-1111-2222-3333-000000000002"
core = "codex_core::session"
model = "gpt-6.3-astra"


def database(folder, rows):
    folder.mkdir(parents=True, exist_ok=True)
    file = folder / "logs_2.sqlite"
    if file.exists():
        return
    db = sqlite3.connect(file)
    with db:
        db.execute("CREATE TABLE logs (id INTEGER PRIMARY KEY, thread_id TEXT, "
                   "target TEXT, module_path TEXT, level TEXT, feedback_log_body TEXT)")
        for n, (sid, area, reported) in enumerate(rows):
            body = f"turn_id={b} server reported model {reported} while requested model was A"
            db.execute("INSERT INTO logs VALUES(?,?,?,?,?,?)", (n, sid, area, area, "WARN", body))
    db.close()


database(out / "offline-sample", [(a, core, "B"), (b, core, "C"), (a, "codex_core::tools", "D")])
home = out / "demo-home"
database(home, [])
sessions = home / "sessions"
sessions.mkdir(exist_ok=True)
now = datetime.now(timezone.utc).replace(microsecond=0)
index = {"id": thread, "thread_name": "演示对话 · 校对项目文档", "updated_at": now.isoformat()}
(home / "session_index.jsonl").write_text(json.dumps(index) + "\n", encoding="utf-8")
events = []


def event(at, kind, **payload):
    events.append(json.dumps({"timestamp": at.isoformat(), "ordinal": len(events),
                              "type": kind, "payload": payload}))


event(now - timedelta(minutes=55), "session_meta", id=thread, source="vscode", thread_source="user")
for i, (minutes, effort, count) in enumerate([(48, "xhigh", 5), (32, "medium", 2),
                                             (18, "xhigh", 6), (3, "xhigh", 9)]):
    turn = f"de000002-1111-4222-8333-{i:012d}"
    at = now - timedelta(minutes=minutes)
    event(at, "event_msg", type="thread_settings_applied", thread_id=thread,
          thread_settings={"model": model, "reasoning_effort": effort})
    event(at, "turn_context", turn_id=turn, model=model, effort=effort)
    for j in range(count):
        event(at, "token_usage_record", turn_id=turn, thread_id=thread,
              model="demo-model-b" if (i, j) == (2, 3) else model)
    event(at, "event_msg", type="task_complete", turn_id=turn)
(sessions / f"rollout-{thread}.jsonl").write_text("\n".join(events) + "\n", encoding="utf-8")
