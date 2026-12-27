using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace LocalCheck
{
    class Tests
    {
        static int n;
        static string a = "12345678-1111-2222-3333-000000000001", b = "12345678-1111-2222-3333-000000000002", c = "12345678-1111-2222-3333-000000000003";
        static void Is(bool ok, string title)
        {
            if (!ok)
                throw new Exception(title);
            Console.WriteLine("PASS " + title);
            n++;
        }

        static string Line(string kind, string data)
        {
            return "{\"timestamp\":\"2026-12-27T07:00:00Z\",\"ordinal\":1,\"type\":\"" + kind + "\",\"payload\":{" + data + "}}\n";
        }

        static string Meta(string aid, string ts)
        {
            return Line("session_meta", "\"id\":\"" + aid + "\",\"source\":\"vscode\",\"thread_source\":\"" + ts + "\"");
        }

        static string Context(string model, string effort)
        {
            return Line("turn_context", "\"turn_id\":\"" + b + "\",\"model\":\"" + model + "\",\"effort\":\"" + effort + "\"");
        }

        static string Usage(string model)
        {
            return Line("token_usage_record", "\"thread_id\":\"" + a + "\",\"turn_id\":\"" + b + "\",\"model\":\"" + model + "\"");
        }

        static Session New(string m, string e)
        {
            var s = new Session(null);
            s.Parse(Meta(a, "user"));
            s.Parse(Context(m, e));
            return s;
        }

        static int Level(Session s)
        {
            return s.Latest.Check("A", "xhigh").Level;
        }

        static void Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            var s = New("A", "xhigh");
            Is(Level(s) == 0, "no usage remains unknown");
            s.Parse(Usage("A"));
            Is(Level(s) == 1 && s.Latest.Servers.Contains("未见"), "local match does not imply remote verification");
            s.Parse(Usage("B"));
            s.Parse(Usage("A"));
            Is(Level(s) == 2 && s.Latest.Count == 3, "A-B-A, middle mismatch retained");
            Is(Level(New("A", "medium")) == 3, "lower effort against baseline");
            Is(Level(New("B", "xhigh")) == 2, "model name change is for review");
            Is(Level(New("A", "future")) == 2, "unknown effort not ranked");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse(Usage("B").Replace(a, c));
            Is(Level(s) == 1, "foreign thread ignored");
            s.Parse(Line("response_item", "\"text\":\"model/rerouted\""));
            Is(Level(s) == 1, "text mentioning reroute ignored");
            string reroute = "{\"method\":\"model/rerouted\",\"params\":{\"threadId\":\"" + a + "\",\"turnId\":\"" + b + "\",\"fromModel\":\"A\",\"toModel\":\"B\",\"reason\":\"other\"}}";
            s.Parse(reroute.Replace(a, c));
            Is(Level(s) == 1, "foreign reroute ignored");
            s.Parse(reroute);
            s.Parse(reroute);
            Is(Level(s) == 3 && s.Latest.Routes.Count == 1, "same-turn reroute deduplicated");
            s.Parse(Line("event_msg", "\"type\":\"server_model\",\"turn_id\":\"" + b + "\",\"model\":\"A\""));
            Is(Level(s) == 3 && s.Latest.Server.Count == 2, "later return does not erase reroute");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse(Line("event_msg", "\"type\":\"server_model\",\"model\":\"B\""));
            Is(Level(s) == 0 && s.Latest.Server.Count == 0, "unbound evidence is not attached");
            s = new Session(null);
            s.Parse(Meta(a, "guardian_review"));
            Is(!s.Primary, "guardian excluded");
            s.Parse(Context("B", "low"));
            Is(s.Turns.Count == 0, "background event isolated");
            s = new Session(null);
            s.Parse(Meta(a, "user").Replace("\"vscode\"", "{\"subagent\":{}}"));
            Is(!s.Primary, "nested subagent excluded");
            s = new Session(null);
            s.Parse(Meta(a, "user"));
            s.Parse(Line("event_msg", "\"type\":\"thread_settings_applied\",\"thread_settings\":{\"model\":\"X\",\"reasoning_effort\":\"xhigh\"}"));
            s.Parse(Context("A", "xhigh"));
            s.Parse(Usage("A"));
            Is(Level(s) == 2, "prior choice vs runtime mismatch");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse(Line("event_msg", "\"type\":\"thread_settings_applied\",\"thread_settings\":{\"model\":\"X\"}"));
            Is(Level(s) == 1 && s.Latest.Choice == null, "later settings not backfilled");
            s.Parse(Line("event_msg", "\"type\":\"task_started\",\"turn_id\":\"" + c + "\""));
            Is(Level(s) == 0 && s.Latest.Id == c, "new turn awaiting context does not reuse last good turn");
            Is(J.Link("codex://threads/" + a) == a && J.Link("https://example.com/" + a) == null && J.Link("..\\secret") == null, "only local chat links/UUIDs accepted");
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"), "sessions");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "rollout-" + a + ".jsonl");
            var enc = new UTF8Encoding(false);
            File.WriteAllText(file, Meta(a, "user") + Line("response_item", "\"text\":\"" + new string ('x', 160000) + "\"") + Context("A", "xhigh") + Usage("A").TrimEnd(), enc);
            s = new Session(file);
            s.ReadMore();
            Is(s.Pending && s.Latest.Count == 0, "ignore incomplete final line / long unrelated line");
            File.AppendAllText(file, "\n", enc);
            s.ReadMore();
            s.ReadMore();
            Is(Level(s) == 1 && s.Latest.Count == 1 && !s.Pending, "incremental read exactly once");
            File.AppendAllText(file, reroute + "\n", enc);
            s.ReadMore();
            Is(Level(s) == 3, "saved JSON-RPC reroute accepted on disk");
            File.WriteAllText(file, Meta(a, "user") + Context("B", "medium"), enc);
            Is(!s.ReadMore(), "file truncation detected");
            File.WriteAllText(Path.Combine(dir, "rollout-" + c + ".jsonl"), Meta(c, "guardian_review") + Context("Z", "low"), enc);
            var lib = new Library(Path.GetDirectoryName(dir));
            var found = lib.Poll(a);
            Is(found.Count == 1 && found[0].Id == a, "two concurrent files, main only");
            File.WriteAllText(Path.Combine(dir, "rollout-" + c + ".jsonl"), Meta(c, "user") + Context("C", "high"), enc);
            lib = new Library(Path.GetDirectoryName(dir));
            found = lib.Poll(a);
            Is(found.Count == 2 && found.Single(x => x.Id == a).Latest.Model == "B" && found.Single(x => x.Id == c).Latest.Model == "C", "same turn ID across main sessions kept separate");
            var alerts = new Notices();
            var now = DateTime.Now;
            s = New("A", "low");
            var lt = s.Latest;
            var d = lt.Check("A", "xhigh");
            lt.At = now.AddMinutes(-20);
            Is(!alerts.Accept(a, lt, d, now), "old mismatch silent on startup");
            lt.At = now;
            Is(alerts.Accept(b, lt, d, now), "new lowered effort alert");
            Is(!alerts.Accept(b, lt, d, now), "no repeated alert on refresh");
            Is(alerts.Accept(c, lt, d, now), "dedup scoped by thread");
            Is(!alerts.Accept(c, lt, new Decision(1, "ok", ""), now) && alerts.Accept(c, lt, d, now), "repeat only after recovery");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse("{bad");
            Is(s.Errors == 1, "malformed input detected");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse(Line("event_msg", "\"type\":\"model_rerouted\",\"turn_id\":\"" + b + "\",\"from_model\":\"A\",\"to_model\":\"B\""));
            Is(Level(s) == 3, "persisted snake-case reroute");
            s = New("A", "xhigh");
            s.Parse(Line("event_msg", "\"type\":\"server_model_reported\",\"turn_id\":\"" + b + "\",\"model\":\"B\""));
            Is(Level(s) == 3, "explicit server model disagreement");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            s.Parse(Context("B", "xhigh"));
            Is(s.Latest.ContextConflict && Level(s) == 2, "same turn runtime conflict");
            s = New("A", "xhigh");
            s.Parse(Usage("A"));
            string prefix = "turn_id=" + b + " ";
            Is(!RuntimeLog.Apply(s, "server reported model B while requested model was A"), "no turn ID rejected");
            Is(!RuntimeLog.Apply(s, prefix + "server reported model C while requested model was Z"), "unrelated requested model rejected");
            Is(!RuntimeLog.Apply(s, prefix + "turn.id=" + a + " server reported model C while requested model was A"), "ambiguous IDs rejected");
            Is(!RuntimeLog.Apply(s, prefix + "server reported model C while requested model was A (quote)"), "unstructured quote rejected");
            Is(RuntimeLog.Apply(s, prefix + "server reported model A (matches requested model)") && Level(s) == 1, "paired core match");
            Is(RuntimeLog.Apply(s, prefix + "server reported model B while requested model was A") && Level(s) == 3 && s.Latest.CoreLog, "paired core mismatch");
            var archive = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "offline-sample");
            if (!File.Exists(Path.Combine(archive, "logs_2.sqlite")))
                throw new Exception("Missing SQLite fixture. Run tests/test.ps1 first.");
            {
                s = New("A", "xhigh");
                s.Parse(Usage("A"));
                string summary = RuntimeLog.Scan(archive, s);
                Is(summary.StartsWith("运行日志已查") && s.Latest.Server.Count == 1 && s.Latest.Server[0] == "B" && Level(s) == 3, "synthetic read-only log query ignores unrelated modules/threads");
            }

            Console.WriteLine("Passed: " + n);
        }
    }
}
