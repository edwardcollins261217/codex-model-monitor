// Passive Windows adapter. Per-turn evidence separation and field paths adapted
// from Codex Runtime Watch, MIT, see ../THIRD-PARTY-NOTICES.txt. No probes or network APIs.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace LocalCheck
{
    internal static class J
    {
        internal static JavaScriptSerializer Parser()
        {
            return new JavaScriptSerializer
            {
                MaxJsonLength = 4194304,
                RecursionLimit = 72
            };
        }

        internal static object Get(Json j, string k)
        {
            object o;
            return j != null && j.TryGetValue(k, out o) ? o : null;
        }

        internal static Json Obj(Json j, string k)
        {
            return Get(j, k) as Json;
        }

        internal static string S(Json j, string k)
        {
            return Get(j, k) as string;
        }

        internal static readonly Regex idPattern = new Regex(@"^[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$");
        internal static bool Id(string s)
        {
            return s != null && idPattern.IsMatch(s);
        }

        internal static string Good(string s)
        {
            return s != null && Regex.IsMatch(s, @"^[\w./@:+-]{1,120}$") ? s : null;
        }

        internal static string Link(string s)
        {
            if (s == null || s.Length > 450)
                return null;
            var m = Regex.Match(s.Trim(), @"^(?:codex://threads/|codex://thread/|codex://local/)?([0-9A-Fa-f-]{36})/?(?:[?#][^\s]*)?$", RegexOptions.IgnoreCase);
            return m.Success && Id(m.Groups[1].Value) ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        internal static string Show(string m, string e)
        {
            return (m ?? "未记录") + "    /    " + (e ?? "未记录");
        }
    }

    internal class Decision
    {
        public int Level; // 0 unknown, 1 matches local baseline, 2 review, 3 direct evidence
        public string Title, Note;
        public Decision(int lvl, string t, string note)
        {
            Level = lvl;
            Title = t;
            Note = note;
        }
    }

    // The same warning in a still-running turn must not reappear on each usage update.
    internal class Notices
    {
        readonly Dictionary<string, string> previous = new Dictionary<string, string>();
        public bool Accept(string session, Turn turn, Decision d, DateTime now)
        {
            if (d.Level == 0)
                return false;
            string prior;
            bool seen = previous.TryGetValue(session, out prior);
            string key = d.Level >= 2 ? d.Title + "|" + turn.Model + "|" + turn.Effort + "|" + turn.Route + "|" + turn.Servers : "";
            previous[session] = key;
            return key != "" && prior != key && (seen || turn.At > now.AddMinutes(-2));
        }
    }

    internal class Turn
    {
        public string Id, Model, Effort, Choice, ChoiceEffort, Source, End;
        public DateTime At;
        public Dictionary<string, int> Use = new Dictionary<string, int>();
        public List<string> Server = new List<string>(), Routes = new List<string>();
        public int Gaps, AttributionGaps;
        public bool Started, Context, ContextConflict, CoreLog;
        public int Count
        {
            get
            {
                return Use.Values.Sum();
            }
        }

        public string Counts
        {
            get
            {
                return (Use.Count > 0 ? string.Join("  ·  ", Use.Select(x => x.Key + " × " + x.Value)) : "暂无记录") + (Gaps > 0 ? "    缺型号 " + Gaps + " 条" : "");
            }
        }

        public string Servers
        {
            get
            {
                return Server.Count == 0 ? "未见明确回报" : string.Join(" / ", Server);
            }
        }

        public string Route
        {
            get
            {
                return Routes.Count == 0 ? "未见记录，实时通知通常不写入日志" : string.Join(" · ", Routes);
            }
        }

        public static bool Lower(string from, string to)
        {
            string[] effort =
            {
                "none",
                "minimal",
                "low",
                "medium",
                "high",
                "xhigh"
            };
            int a = Array.IndexOf(effort, from), b = Array.IndexOf(effort, to);
            return a >= 0 && b >= 0 && a > b;
        }

        public Decision Check(string baseModel, string baseEffort)
        {
            if (Routes.Count > 0)
                return new Decision(3, "有换模记录", Route);
            if (Server.Any(m => Model != null && !string.Equals(m, Model, StringComparison.OrdinalIgnoreCase)))
                return new Decision(3, "服务端标识有差异", Servers + "   ·   仅表示记录中的型号不同");
            if (ContextConflict)
                return new Decision(2, "同轮配置有变化", "同一轮出现多条不同的执行配置，需复核");
            if (!Context || Model == null || Effort == null)
                return new Decision(0, "等待完整记录", "这一轮缺少模型或推理档位，暂时无法核对");
            if (Use.Any(x => x.Key != Model))
                return new Decision(2, "计量型号有差异", "本轮有其他型号的计量记录，需排除压缩等辅助调用");
            if (Choice != null && Choice != Model)
                return new Decision(2, "设置与执行型号不同", "设置为 " + Choice + "，本轮记录为 " + Model);
            if (ChoiceEffort != null && ChoiceEffort != Effort)
                return new Decision(Lower(ChoiceEffort, Effort) ? 3 : 2, "设置与执行档位不同", ChoiceEffort + " → " + Effort + "   ·   请核对是否手动调整");
            if (Model != baseModel)
                return new Decision(2, "模型与基准不同", baseModel + " → " + Model + "   ·   可能是主动切换");
            if (Effort != baseEffort)
                return new Decision(Lower(baseEffort, Effort) ? 3 : 2, Lower(baseEffort, Effort) ? "推理档位低于基准" : "推理档位有变化", baseEffort + " → " + Effort + "   ·   请核对是否手动调整");
            if (AttributionGaps > 0 || Gaps > 0)
                return new Decision(0, "记录不完整", "部分事件缺少可核对的型号或轮次");
            if (Count == 0)
                return new Decision(0, "配置相符，等待计量", "尚未看到本轮的模型计量记录");
            return new Decision(1, "本地记录相符", "本轮 " + Count + " 条计量记录与执行型号一致");
        }
    }

    internal class Session
    {
        public string PathName, Id, Title, ModelChoice, EffortChoice;
        public bool Primary, Meta, Pending;
        public int Errors, Orphans;
        public DateTime Stamp;
        public long Pos, LastSize = -1;
        byte[] prefix = new byte[0];
        public readonly List<Turn> Turns = new List<Turn>();
        readonly Dictionary<string, Turn> byId = new Dictionary<string, Turn>();
        readonly JavaScriptSerializer parser = J.Parser();
        static readonly Regex header = new Regex("\"(?:type|method)\"\\s*:\\s*\"([^\"]{1,65})\"", RegexOptions.Compiled);
        static readonly Regex wanted = new Regex(@"^(?:session_meta|turn_context|task_started|task_complete|turn_aborted|thread_settings_applied|thread_configured|thread/configured|token_usage_record|model/rerouted|model_rerouted|model_reroute|server_model|response\.server_model|server_model_reported)$", RegexOptions.Compiled);
        public Session(string file)
        {
            PathName = file;
        }

        public Turn Latest
        {
            get
            {
                return Turns.Count == 0 ? null : Turns[Turns.Count - 1];
            }
        }

        public string Caption
        {
            get
            {
                return (Title ?? "本地对话") + "  ·  " + (Id ?? "").Substring(0, Math.Min(8, (Id ?? "").Length));
            }
        }

        public override string ToString()
        {
            return Caption;
        }

        Turn Record(string id, DateTime at)
        {
            Turn t;
            if (!byId.TryGetValue(id, out t))
            {
                t = new Turn
                {
                    Id = id,
                    At = at
                };
                byId[id] = t;
                Turns.Add(t);
            }

            return t;
        }

        public void Parse(string line)
        {
            try
            {
                Json o = parser.Deserialize<Json>(line);
                string k = J.S(o, "type") ?? J.S(o, "method");
                Json p = J.Obj(o, "payload") ?? J.Obj(o, "params") ?? o;
                if (k == "event_msg")
                    k = J.S(p, "type");
                if (k == null || !wanted.IsMatch(k))
                    return;
                if (k == "session_meta")
                {
                    string uid = J.S(p, "id") ?? J.S(p, "session_id");
                    if (Meta || !J.Id(uid))
                    {
                        Errors++;
                        return;
                    }

                    Meta = true;
                    Id = uid.ToLowerInvariant();
                    var source = J.Get(p, "source");
                    var category = J.Get(p, "thread_source");
                    Primary = category as string == "user" && (source as string == "vscode" || source as string == "cli" || source as string == "exec" || source as string == "appServer") && J.Get(p, "agent_path") == null && J.Get(p, "parent_thread_id") == null;
                    if (PathName != null && !PathName.EndsWith(Id + ".jsonl", StringComparison.OrdinalIgnoreCase))
                        Primary = false;
                    return;
                }

                if (!Primary)
                    return;
                string tid = J.S(p, "thread_id") ?? J.S(p, "threadId") ?? J.S(o, "thread_id");
                if (tid != null && !string.Equals(tid, Id, StringComparison.OrdinalIgnoreCase))
                    return;
                if (k == "thread_settings_applied" || k == "thread_configured" || k == "thread/configured")
                {
                    var s = J.Obj(p, "thread_settings") ?? p;
                    ModelChoice = J.Good(J.S(s, "model"));
                    EffortChoice = J.Good(J.S(s, "reasoning_effort") ?? J.S(s, "effort"));
                    return;
                }

                string id = J.S(p, "turn_id") ?? J.S(p, "turnId") ?? J.S(o, "turn_id");
                if (!J.Id(id))
                {
                    Orphans++;
                    if (Latest != null)
                        Latest.AttributionGaps++;
                    return;
                }

                DateTime at;
                if (!DateTime.TryParse(J.S(o, "timestamp"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out at))
                    at = DateTime.MinValue;
                at = at.ToLocalTime();
                if (k == "task_started")
                {
                    var begin = Record(id, at);
                    begin.Started = true;
                    return;
                }

                if (k == "turn_context")
                {
                    var t = Record(id, at);
                    string m = J.Good(J.S(p, "model")), e = J.Good(J.S(p, "effort") ?? J.S(p, "reasoning_effort"));
                    if (t.Context && (m != t.Model || e != t.Effort))
                        t.ContextConflict = true;
                    t.Model = m;
                    t.Effort = e;
                    t.Context = true;
                    t.At = at;
                    var s = J.Obj(J.Obj(p, "collaboration_mode"), "settings");
                    t.Choice = J.Good(J.S(s, "model")) ?? ModelChoice;
                    t.ChoiceEffort = J.Good(J.S(s, "reasoning_effort")) ?? EffortChoice;
                    t.Source = J.S(s, "model") != null ? "本轮选择" : ModelChoice != null ? "会话设置" : "选择未记录";
                    return;
                }

                Turn turn;
                if (!byId.TryGetValue(id, out turn))
                {
                    if (k == "task_complete" || k == "turn_aborted")
                        return;
                    turn = Record(id, at);
                }

                if (k == "task_complete" || k == "turn_aborted")
                {
                    turn.End = k;
                    return;
                }

                if (k == "token_usage_record")
                {
                    string model = J.Good(J.S(p, "model"));
                    if (model == null)
                    {
                        turn.Gaps++;
                        return;
                    }

                    int n;
                    turn.Use.TryGetValue(model, out n);
                    turn.Use[model] = n + 1;
                    return;
                }

                bool route = (k == "model/rerouted" || k == "model_rerouted" || k == "model_reroute");
                string server = J.Good(J.S(p, "toModel") ?? J.S(p, "to_model") ?? J.S(p, "server_model") ?? J.S(p, "provider_model") ?? J.S(p, "served_model") ?? J.S(p, "model"));
                if (server == null)
                {
                    turn.AttributionGaps++;
                    return;
                }

                if (!turn.Server.Contains(server))
                    turn.Server.Add(server);
                if (route)
                {
                    string from = J.Good(J.S(p, "fromModel") ?? J.S(p, "from_model")) ?? "未知";
                    string why = J.Good(J.S(p, "reason"));
                    string msg = from + " → " + server + (why == null ? "" : "  (" + why + ")");
                    if (!turn.Routes.Contains(msg))
                        turn.Routes.Add(msg);
                }
            }
            catch (Exception)
            {
                Errors++;
            }
        }

        void Line(byte[] b, int start, int n)
        {
            if (n == 0)
                return;
            string first = Encoding.UTF8.GetString(b, start, Math.Min(640, n));
            Match m = header.Match(first);
            if (!m.Success)
            {
                if (!string.IsNullOrWhiteSpace(first))
                    Errors++;
                return;
            }

            string tag = m.Groups[1].Value;
            if (tag == "event_msg")
            {
                m = m.NextMatch();
                if (!m.Success)
                    return;
                tag = m.Groups[1].Value;
            }

            if (!wanted.IsMatch(tag))
                return;
            if (n > 4194304)
            {
                Errors++;
                return;
            }

            Parse(Encoding.UTF8.GetString(b, start, n).TrimStart('\uFEFF'));
        }

        public bool ReadMore()
        {
            var f = new FileInfo(PathName);
            if (!f.Exists)
                throw new FileNotFoundException();
            if (LastSize == f.Length && Stamp == f.LastWriteTimeUtc)
                return true;
            using (var fs = new FileStream(PathName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
            {
                long end = fs.Length;
                if (end < LastSize || (LastSize == end && LastSize > 0 && Stamp != f.LastWriteTimeUtc))
                    return false;
                byte[] head = new byte[(int)Math.Min(1024, end)];
                int h = fs.Read(head, 0, head.Length);
                if (h != head.Length || !head.Take(prefix.Length).SequenceEqual(prefix))
                    return false;
                prefix = head;
                fs.Position = Pos;
                var buf = new byte[65536];
                using (var rest = new MemoryStream())
                {
                    bool huge = false;
                    while (fs.Position < end)
                    {
                        int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, end - fs.Position));
                        if (n == 0)
                            break;
                        int off = 0;
                        while (off < n)
                        {
                            int i = Array.IndexOf(buf, (byte)10, off, n - off);
                            if (i < 0)
                            {
                                if (rest.Length + n - off > 4194304)
                                    huge = true;
                                if (!huge)
                                    rest.Write(buf, off, n - off);
                                break;
                            }

                            if (huge)
                            {
                                var type = header.Match(Encoding.UTF8.GetString(rest.GetBuffer(), 0, (int)Math.Min(640, rest.Length)));
                                if (!type.Success || wanted.IsMatch(type.Groups[1].Value))
                                    Errors++;
                                huge = false;
                            }
                            else if (rest.Length > 0)
                            {
                                rest.Write(buf, off, i - off);
                                Line(rest.GetBuffer(), 0, (int)rest.Length);
                            }
                            else
                                Line(buf, off, i - off);
                            rest.SetLength(0);
                            off = i + 1;
                            Pos = fs.Position - n + off;
                            if (Meta && !Primary)
                            {
                                LastSize = end;
                                Stamp = f.LastWriteTimeUtc;
                                return true;
                            }
                        }
                    }
                }

                Pending = Pos < end;
                LastSize = end;
                Stamp = f.LastWriteTimeUtc;
            }

            return true;
        }
    }

    internal class Library
    {
        public string Root;
        public Library(string root)
        {
            Root = root;
        }

        readonly Dictionary<string, Session> cache = new Dictionary<string, Session>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        DateTime indexTime;
        public int Faults;
        public List<Session> Poll(string pin)
        {
            Faults = 0;
            var root = new DirectoryInfo(Path.Combine(Root, "sessions"));
            if (!root.Exists)
                throw new DirectoryNotFoundException();
            string index = Path.Combine(Root, "session_index.jsonl");
            if (File.Exists(index) && File.GetLastWriteTimeUtc(index) != indexTime)
            {
                try
                {
                    var parser = J.Parser();
                    using (var fs = new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var rd = new StreamReader(fs))
                    {
                        string l;
                        while ((l = rd.ReadLine()) != null)
                        {
                            if (l.Length > 8192)
                                continue;
                            try
                            {
                                var a = parser.Deserialize<Json>(l);
                                var id = J.S(a, "id");
                                var name = J.S(a, "thread_name");
                                if (J.Id(id) && !string.IsNullOrWhiteSpace(name))
                                {
                                    name = Regex.Replace(name, @"\s+", " ");
                                    names[id] = name.Substring(0, Math.Min(42, name.Length));
                                }
                            }
                            catch
                            {
                            }
                        }
                    }

                    indexTime = File.GetLastWriteTimeUtc(index);
                }
                catch (IOException)
                {
                }
            }

            var files = root.EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories).Where(x => x.Extension == ".jsonl" && (x.Attributes & FileAttributes.ReparsePoint) == 0).OrderByDescending(x => x.LastWriteTimeUtc).ToList();
            var found = new List<Session>();
            var keep = new HashSet<string>();
            foreach (var file in files)
            {
                if (found.Count >= 10 && (pin == null || !file.Name.EndsWith(pin + ".jsonl", StringComparison.OrdinalIgnoreCase)))
                    continue;
                string key = file.FullName;
                Session s;
                if (!cache.TryGetValue(key, out s))
                    cache[key] = s = new Session(key);
                keep.Add(key);
                try
                {
                    if (!s.Meta || s.Primary)
                        if (!s.ReadMore())
                        {
                            cache[key] = s = new Session(key);
                            if (!s.ReadMore())
                            {
                                Faults++;
                                continue;
                            }
                        }

                    if (!s.Primary)
                    {
                        if (!s.Meta)
                            Faults++;
                        continue;
                    }

                    string name;
                    if (names.TryGetValue(s.Id, out name))
                        s.Title = name;
                    found.Add(s);
                }
                catch (IOException)
                {
                    Faults++;
                }
                catch (UnauthorizedAccessException)
                {
                    Faults++;
                }
            }

            foreach (var key in cache.Keys.Where(k => !keep.Contains(k)).ToList())
                cache.Remove(key);
            return found.OrderByDescending(x => x.Latest == null ? DateTime.MinValue : x.Latest.At).ToList();
        }
    }
}
