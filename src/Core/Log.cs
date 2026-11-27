using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UACPass.Core
{
    public enum LogKind { Info, Ok, Warn, Error }

    public class LogEntry
    {
        public DateTime Time { get; set; }
        public LogKind Kind { get; set; }
        public string Text { get; set; }
        public string TimeText { get { return Time.ToString("HH:mm:ss"); } }
    }

    /// <summary>运行日志：内存环形缓冲 + 文件落盘。</summary>
    public static class Log
    {
        private static readonly object Sync = new object();
        private static readonly List<LogEntry> _entries = new List<LogEntry>();
        private const int MaxEntries = 500;

        /// <summary>日志文件名前缀，用来区分 UI / 执行器 / 安装器。</summary>
        public static string Role = "";

        public static event Action<LogEntry> Added;

        public static IList<LogEntry> Entries
        {
            get { lock (Sync) return _entries.ToArray(); }
        }

        public static void Info(string msg) { Append(LogKind.Info, msg); }
        public static void Ok(string msg) { Append(LogKind.Ok, msg); }
        public static void Warn(string msg) { Append(LogKind.Warn, msg); }
        public static void Error(string msg) { Append(LogKind.Error, msg); }

        private static void Append(LogKind kind, string msg)
        {
            var e = new LogEntry { Time = DateTime.Now, Kind = kind, Text = msg };
            lock (Sync)
            {
                _entries.Add(e);
                if (_entries.Count > MaxEntries) _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath) ?? ".", "logs");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir,
                    "uacpass-" + Role + DateTime.Now.ToString("yyyyMMdd") + ".log");
                File.AppendAllText(file, string.Format("[{0}] {1,-5} {2}\r\n",
                    DateTime.Now.ToString("HH:mm:ss.fff"), kind.ToString().ToUpperInvariant(), msg), Encoding.UTF8);
            }
            catch { /* 日志失败不影响主流程 */ }

            var h = Added;
            if (h != null)
            {
                try { h(e); } catch { }
            }
        }
    }
}
