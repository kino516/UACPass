using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace UACPass.Core
{
    /// <summary>配置读写：优先 exe 同目录（绿色），目录不可写时回落 %APPDATA%。</summary>
    public static class ConfigStore
    {
        private const string FileName = "UACPass.data.json";

        private static string _resolvedPath;
        private static bool _portable;

        /// <summary>当前使用的配置文件完整路径。</summary>
        public static string ConfigPath
        {
            get
            {
                if (_resolvedPath == null) Resolve();
                return _resolvedPath;
            }
        }

        /// <summary>true = 配置跟随 exe（便携模式）。</summary>
        public static bool IsPortable
        {
            get
            {
                if (_resolvedPath == null) Resolve();
                return _portable;
            }
        }

        /// <summary>配置目录：系统「文档」下的 UACPass 文件夹。</summary>
        public static string DataFolder
        {
            get
            {
                if (_resolvedPath == null) Resolve();
                return Path.GetDirectoryName(_resolvedPath);
            }
        }

        /// <summary>给界面显示用的短名称。</summary>
        public static string LocationLabel
        {
            get
            {
                if (_resolvedPath == null) Resolve();
                return _portable ? "文档\\UACPass" : "AppData\\UACPass";
            }
        }

        private static void Resolve()
        {
            string docs = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UACPass");
            string target = Path.Combine(docs, FileName);
            string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);

            try
            {
                Directory.CreateDirectory(docs);

                // 旧版本把配置放在 exe 同目录，这里做一次性搬家
                if (!File.Exists(target) && File.Exists(legacy))
                {
                    File.Copy(legacy, target, true);
                    try { File.Move(legacy, legacy + ".migrated"); } catch { }
                }
            }
            catch { }

            if (CanWrite(docs))
            {
                _resolvedPath = target;
                _portable = true;
                return;
            }

            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UACPass");
            try { Directory.CreateDirectory(appData); } catch { }
            _resolvedPath = Path.Combine(appData, FileName);
            _portable = false;
        }

        private static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".uacpass_write_probe");
                using (var fs = new FileStream(probe, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                    fs.WriteByte(0);
                }
                return true;
            }
            catch { return false; }
        }

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return CreateDefault();
                string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return CreateDefault();

                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var raw = ser.Deserialize<Dictionary<string, object>>(json);
                var cfg = new AppConfig();

                if (raw != null)
                {
                    cfg.MinimizeToTray = GetBool(raw, "MinimizeToTray", true);
                    cfg.RunQueueOnLogon = GetBool(raw, "RunQueueOnLogon", true);
                    cfg.ShowLogPanel = GetBool(raw, "ShowLogPanel", false);
                    cfg.LogonDelaySeconds = GetInt(raw, "LogonDelaySeconds", 3);
                    cfg.Version = GetInt(raw, "Version", 1);

                    object itemsObj;
                    if (raw.TryGetValue("Items", out itemsObj) && itemsObj != null)
                    {
                        Log.Info("Items 反序列化类型：" + itemsObj.GetType().FullName);
                        var seq = itemsObj as System.Collections.IEnumerable;
                        if (seq != null)
                        foreach (var o in seq)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            var e = new AppEntry
                            {
                                Id = GetStr(d, "Id", Guid.NewGuid().ToString("N")),
                                Name = GetStr(d, "Name", ""),
                                Target = GetStr(d, "Target", ""),
                                Arguments = GetStr(d, "Arguments", ""),
                                WorkDir = GetStr(d, "WorkDir", ""),
                                AutoStart = GetBool(d, "AutoStart", true),
                                RunAsAdmin = GetBool(d, "RunAsAdmin", true),
                                DelayMs = GetInt(d, "DelayMs", 300),
                                Minimized = GetBool(d, "Minimized", true),
                                SkipIfRunning = GetBool(d, "SkipIfRunning", true),
                                HighPriority = GetBool(d, "HighPriority", false)
                            };
                            if (string.IsNullOrEmpty(e.Name) && !string.IsNullOrEmpty(e.Target))
                                e.Name = Path.GetFileNameWithoutExtension(e.Target);
                            cfg.Items.Add(e);
                        }
                    }
                }
                Log.Info("配置载入：" + cfg.Items.Count + " 项，路径=" + ConfigPath);
                return cfg;
            }
            catch (Exception ex)
            {
                Log.Warn("读取配置失败，使用默认配置：" + ex);
                return CreateDefault();
            }
        }

        private static AppConfig CreateDefault()
        {
            var c = new AppConfig();
            return c;
        }

        /// <summary>把待应用的列表写成临时载荷，交给提权进程读取。</summary>
        public static string WritePayload(List<AppEntry> items)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var root = new Dictionary<string, object>
            {
                { "Version", 1 },
                { "Items", BuildItems(items) }
            };
            string path = Path.Combine(Path.GetTempPath(),
                "uacpass-payload-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, ser.Serialize(root), new UTF8Encoding(false));
            return path;
        }

        /// <summary>提权进程读取载荷。</summary>
        public static List<AppEntry> ReadPayload(string path)
        {
            var list = new List<AppEntry>();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return list;
                string json = File.ReadAllText(path, Encoding.UTF8);
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var raw = ser.Deserialize<Dictionary<string, object>>(json);
                if (raw == null) return list;

                object itemsObj;
                if (!raw.TryGetValue("Items", out itemsObj) || itemsObj == null) return list;
                var seq = itemsObj as System.Collections.IEnumerable;
                if (seq == null) return list;

                foreach (var o in seq)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    list.Add(new AppEntry
                    {
                        Id = GetStr(d, "Id", Guid.NewGuid().ToString("N")),
                        Name = GetStr(d, "Name", ""),
                        Target = GetStr(d, "Target", ""),
                        Arguments = GetStr(d, "Arguments", ""),
                        WorkDir = GetStr(d, "WorkDir", ""),
                        AutoStart = GetBool(d, "AutoStart", true),
                        RunAsAdmin = GetBool(d, "RunAsAdmin", true),
                        DelayMs = GetInt(d, "DelayMs", 0),
                        Minimized = GetBool(d, "Minimized", true),
                        SkipIfRunning = GetBool(d, "SkipIfRunning", true),
                        HighPriority = GetBool(d, "HighPriority", false)
                    });
                }
            }
            catch (Exception ex) { Log.Warn("读取载荷失败：" + ex.Message); }
            return list;
        }

        public static bool Save(AppConfig cfg)
        {
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var root = new Dictionary<string, object>
                {
                    { "Version", 1 },
                    { "MinimizeToTray", cfg.MinimizeToTray },
                    { "RunQueueOnLogon", cfg.RunQueueOnLogon },
                    { "ShowLogPanel", cfg.ShowLogPanel },
                    { "LogonDelaySeconds", cfg.LogonDelaySeconds },
                    { "Items", BuildItems(cfg.Items) }
                };
                string json = Pretty(ser.Serialize(root));

                string path = ConfigPath;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("保存配置失败：" + ex.Message);
                return false;
            }
        }

        private static List<object> BuildItems(List<AppEntry> items)
        {
            var list = new List<object>();
            foreach (var e in items)
            {
                list.Add(new Dictionary<string, object>
                {
                    { "Id", e.Id },
                    { "Name", e.Name },
                    { "Target", e.Target },
                    { "Arguments", e.Arguments },
                    { "WorkDir", e.WorkDir },
                    { "AutoStart", e.AutoStart },
                    { "RunAsAdmin", e.RunAsAdmin },
                    { "DelayMs", e.DelayMs },
                    { "Minimized", e.Minimized },
                    { "SkipIfRunning", e.SkipIfRunning },
                    { "HighPriority", e.HighPriority }
                });
            }
            return list;
        }

        private static string GetStr(Dictionary<string, object> d, string key, string def)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return def;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool def)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b;
                if (bool.TryParse(Convert.ToString(v), out b)) return b;
            }
            return def;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int def)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null)
            {
                int i;
                if (int.TryParse(Convert.ToString(v), out i)) return i;
            }
            return def;
        }

        /// <summary>把单行 JSON 压成便于人读的缩进格式。</summary>
        private static string Pretty(string json)
        {
            var sb = new StringBuilder(json.Length * 2);
            int depth = 0;
            bool inStr = false, esc = false;
            foreach (char ch in json)
            {
                if (inStr)
                {
                    sb.Append(ch);
                    if (esc) esc = false;
                    else if (ch == '\\') esc = true;
                    else if (ch == '"') inStr = false;
                    continue;
                }
                switch (ch)
                {
                    case '"':
                        inStr = true; sb.Append(ch); break;
                    case '{':
                    case '[':
                        sb.Append(ch); sb.Append('\n'); depth++;
                        sb.Append(new string(' ', depth * 2)); break;
                    case '}':
                    case ']':
                        sb.Append('\n'); depth--;
                        sb.Append(new string(' ', Math.Max(depth, 0) * 2));
                        sb.Append(ch); break;
                    case ',':
                        sb.Append(ch); sb.Append('\n');
                        sb.Append(new string(' ', depth * 2)); break;
                    case ':':
                        sb.Append(": "); break;
                    default:
                        sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }
    }
}
