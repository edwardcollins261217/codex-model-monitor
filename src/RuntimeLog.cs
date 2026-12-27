// The read-only connection only returns narrowly filtered core records for one
// selected session. No extensions, no raw log export and no fallback to creation.
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace LocalCheck
{
    internal static class RuntimeLog
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text16(IntPtr statement, int field);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_db_readonly(IntPtr db, byte[] name);
        static readonly Regex pattern = new Regex(@"(?:^|\s)server reported model ([\w./@:+-]{1,120}) (?:\(matches requested model\)|while requested model was ([\w./@:+-]{1,120}))\s*$", RegexOptions.CultureInvariant);
        static readonly Regex turn = new Regex(@"(?:^|[\s{])(?:turn_id|turn\.id)=""?([a-f0-9-]{36})(?=[""\s}:]|$)", RegexOptions.CultureInvariant);
        public static bool Apply(Session s, string body)
        {
            if (body == null || body.Length > 4096 || body.Contains("\n") && body.TrimEnd().Contains("\n"))
                return false;
            var m = pattern.Match(body);
            if (!m.Success)
                return false;
            var ids = turn.Matches(body).Cast<Match>().Select(z => z.Groups[1].Value).Distinct().ToArray();
            if (ids.Length != 1 || !J.Id(ids[0]))
                return false;
            var t = s.Turns.LastOrDefault(x => x.Id == ids[0]);
            if (t == null || t.Model == null)
                return false;
            string server = m.Groups[1].Value, requested = m.Groups[2].Value;
            if (requested != "" && !string.Equals(requested, t.Model, StringComparison.OrdinalIgnoreCase))
                return false;
            if (requested == "" && !string.Equals(server, t.Model, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!t.Server.Contains(server))
                t.Server.Add(server);
            t.CoreLog = true;
            return true;
        }

        public static string Scan(string home, Session session)
        {
            string path = Path.Combine(home, "logs_2.sqlite");
            if (!File.Exists(path) || session == null || !J.Id(session.Id))
                return "运行日志不可用";
            IntPtr db = IntPtr.Zero, st = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out db, 1, IntPtr.Zero) != 0 || sqlite3_db_readonly(db, new byte[] { 109, 97, 105, 110, 0 }) != 1)
                    return "运行日志未能只读打开";
                // session.Id is a validated UUID read from the matching rollout filename.
                string sql = "SELECT feedback_log_body FROM logs WHERE thread_id='" + session.Id + "' AND target='codex_core::session' AND module_path='codex_core::session' AND level IN ('WARN','INFO')" + " AND length(feedback_log_body)<=4096 AND instr(feedback_log_body,'server reported model ')>0 ORDER BY id DESC LIMIT 256";
                if (sqlite3_prepare16_v2(db, sql, -1, out st, IntPtr.Zero) != 0)
                    return "运行日志结构不兼容";
                int rc, total = 0, ok = 0;
                while ((rc = sqlite3_step(st)) == 100)
                {
                    total++;
                    if (Apply(session, Marshal.PtrToStringUni(sqlite3_column_text16(st, 0))))
                        ok++;
                }

                if (rc != 101)
                    return "运行日志繁忙，稍后重试";
                return "运行日志已查，" + ok + " 条可配对" + (total == ok ? "" : "，另有 " + (total - ok) + " 条未归属");
            }
            catch (Exception)
            {
                return "运行日志不可用";
            }
            finally
            {
                if (st != IntPtr.Zero)
                    sqlite3_finalize(st);
                if (db != IntPtr.Zero)
                    sqlite3_close(db);
            }
        }
    }
}
