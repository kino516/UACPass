using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace UACPass.Core
{
    /// <summary>
    /// 计划任务管理：**每个启动项独立一个任务**。
    ///
    /// 这样 UACPass 本身完全不需要常驻——开机时由 Windows 的任务计划程序
    /// 直接以管理员令牌拉起每个程序，不经过 UAC，也不需要 UACPass 在场。
    /// UACPass 只是一个配置工具，改完点「应用」写一次任务，然后就可以关掉。
    ///
    /// 任务名：\UACPass\App_&lt;条目 id 前 8 位&gt;
    /// </summary>
    public static class TaskService
    {
        public const string FolderName = "UACPass";
        private const string TaskPrefix = "\\UACPass\\App_";

        // ---------- 任务名 ----------

        public static string TaskNameFor(AppEntry e)
        {
            string id = string.IsNullOrEmpty(e.Id) ? Guid.NewGuid().ToString("N") : e.Id;
            return TaskPrefix + id.Substring(0, 8);
        }

        private static string TaskFilePathFor(string taskName)
        {
            string leaf = taskName.Substring(taskName.LastIndexOf('\\') + 1);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "Tasks", FolderName, leaf);
        }

        /// <summary>该条目对应的任务是否已经存在。</summary>
        public static bool IsRegistered(AppEntry e)
        {
            try { return File.Exists(TaskFilePathFor(TaskNameFor(e))); }
            catch { return false; }
        }

        /// <summary>已注册任务里是否指向当前目标（用于判断是否需要重新应用）。</summary>
        public static bool IsUpToDate(AppEntry e)
        {
            try
            {
                string path = TaskFilePathFor(TaskNameFor(e));
                if (!File.Exists(path)) return false;
                string xml = File.ReadAllText(path, Encoding.Unicode);
                if (string.IsNullOrEmpty(xml)) return false;
                string wantCmd, wantArgs;
                BuildAction(e, out wantCmd, out wantArgs);

                string haveCmd = ExtractTag(xml, "Command");
                string haveArgs = ExtractTag(xml, "Arguments");

                if (!string.Equals(wantCmd ?? "", haveCmd ?? "", StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(wantArgs ?? "", haveArgs ?? "", StringComparison.Ordinal)) return false;

                bool wantsTriggerEnabled = e.AutoStart;
                bool triggerEnabled = System.Text.RegularExpressions.Regex.IsMatch(xml,
                    @"<LogonTrigger>\s*<Enabled>\s*true\s*</Enabled>",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (wantsTriggerEnabled != triggerEnabled) return false;

                int wantPriority = e.HighPriority ? 4 : 7;
                string havePriority = ExtractTag(xml, "Priority");
                if (havePriority != wantPriority.ToString()) return false;

                bool wantsHighest = e.RunAsAdmin;
                bool isHighest = xml.IndexOf("<RunLevel>HighestAvailable</RunLevel>",
                    StringComparison.OrdinalIgnoreCase) >= 0;
                if (wantsHighest != isHighest) return false;

                return true;
            }
            catch { return false; }
        }

        // ---------- 应用（需要管理员） ----------

        /// <summary>把配置整体写入任务计划程序：先清掉旧的，再按当前列表重建。</summary>
        public static bool ApplyAll(AppConfig cfg, out string message, out int created)
        {
            message = "";
            created = 0;

            try
            {
                // 1) 清掉 \UACPass\ 下所有本程序创建的任务（含旧版本遗留的）
                var stale = ListOurTasks();
                foreach (var legacy in new[] { "\\UACPass\\Executor", "\\UACPass\\LogonBoot" })
                    if (!stale.Contains(legacy)) stale.Add(legacy);

                foreach (var name in stale)
                {
                    string stdout, stderr;
                    RunSchtasks(string.Format("/Delete /TN \"{0}\" /F", name), out stdout, out stderr);
                }

                // 2) 逐个重建
                string sid = CurrentSid();
                string user = Environment.UserDomainName + "\\" + Environment.UserName;

                int order = 0;
                foreach (var e in cfg.Items)
                {
                    if (string.IsNullOrEmpty(e.Target) || !File.Exists(e.Target)) continue;
                    order++;

                    string xml = BuildXml(e, sid, user, order);
                    string tmp = Path.Combine(Path.GetTempPath(), "uacpass_task_" + Guid.NewGuid().ToString("N") + ".xml");
                    File.WriteAllText(tmp, xml, Encoding.Unicode);

                    string stdout, stderr;
                    int code = RunSchtasks(
                        string.Format("/Create /TN \"{0}\" /XML \"{1}\" /F", TaskNameFor(e), tmp),
                        out stdout, out stderr);
                    try { File.Delete(tmp); } catch { }

                    if (code == 0) created++;
                    else Log.Warn("创建任务失败 " + e.Name + "：" + FirstLine(stderr, stdout));
                }

                message = string.Format("已应用 {0} 个启动项", created);
                Log.Ok(message);
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                Log.Error("应用配置异常：" + ex.Message);
                return false;
            }
        }

        /// <summary>清空所有任务（卸载时用）。</summary>
        public static bool DeleteAll(out string message)
        {
            message = "";
            try
            {
                int n = 0;
                foreach (var name in ListOurTasks())
                {
                    string stdout, stderr;
                    if (RunSchtasks(string.Format("/Delete /TN \"{0}\" /F", name), out stdout, out stderr) == 0) n++;
                }
                message = string.Format("已删除 {0} 个任务", n);
                return true;
            }
            catch (Exception ex) { message = ex.Message; return false; }
        }

        // ---------- 运行（不需要管理员） ----------

        /// <summary>立即触发某个条目的任务（任务已注册时）。</summary>
        public static bool RunTask(AppEntry e, out string message)
        {
            message = "";
            string stdout, stderr;
            int code = RunSchtasks(string.Format("/Run /TN \"{0}\"", TaskNameFor(e)), out stdout, out stderr);
            if (code == 0) { message = "已触发"; return true; }
            message = FirstLine(stderr, stdout);
            return false;
        }

        // ---------- 从任务反推启动项（唯一数据源） ----------

        /// <summary>扫描 \UACPass\App_* 任务，还原成启动项列表。</summary>
        public static List<AppEntry> LoadAll()
        {
            var list = new List<AppEntry>();
            foreach (var taskName in ListOurTasks())
            {
                try
                {
                    string path = TaskFilePathFor(taskName);
                    if (!File.Exists(path)) continue;
                    string xml = File.ReadAllText(path, Encoding.Unicode);
                    var e = ParseTask(taskName, xml);
                    if (e != null) list.Add(e);
                }
                catch (Exception ex)
                {
                    Log.Warn("解析任务失败 " + taskName + "：" + ex.Message);
                }
            }
            return list;
        }

        private static AppEntry ParseTask(string taskName, string xml)
        {
            if (string.IsNullOrEmpty(xml)) return null;

            string desc = ExtractTag(xml, "Description");
            string cmd = ExtractTag(xml, "Command");
            string args = ExtractTag(xml, "Arguments");
            string wd = ExtractTag(xml, "WorkingDirectory");
            string run = ExtractTag(xml, "RunLevel");

            bool triggerOn = System.Text.RegularExpressions.Regex.IsMatch(xml,
                @"<LogonTrigger>\s*<Enabled>\s*true\s*</Enabled>",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            int delaySec = 0;
            var md = System.Text.RegularExpressions.Regex.Match(xml, @"<Delay>PT(\d+)S</Delay>");
            if (md.Success) int.TryParse(md.Groups[1].Value, out delaySec);

            // 序号：UACPass 启动项 [03]：名称 — 目标
            int order = 999;
            var mo = System.Text.RegularExpressions.Regex.Match(desc, @"\[(\d+)\]");
            if (mo.Success) int.TryParse(mo.Groups[1].Value, out order);

            // 名称 / 目标
            string name = "", target = "";
            string body = desc;
            int colon = body.IndexOf('：');
            if (colon >= 0) body = body.Substring(colon + 1);
            else
            {
                int colon2 = body.IndexOf(':');
                if (colon2 >= 0) body = body.Substring(colon2 + 1);
            }
            int dash = body.IndexOf('—');
            if (dash < 0) dash = body.IndexOf(" - ", StringComparison.Ordinal);
            if (dash >= 0)
            {
                name = body.Substring(0, dash).Trim();
                target = body.Substring(dash + 1).Trim();
            }
            else
            {
                name = body.Trim();
            }

            bool minimized = false;
            string appArgs = "";

            if (args != null && args.IndexOf("--spawn", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                minimized = parts.Length > 1 && parts[1] == "7";
                if (parts.Length > 2)
                {
                    try { target = Encoding.UTF8.GetString(Convert.FromBase64String(parts[2])); } catch { }
                }
                if (parts.Length > 3)
                {
                    try { appArgs = Encoding.UTF8.GetString(Convert.FromBase64String(parts[3])); } catch { }
                }
            }
            else
            {
                target = cmd ?? "";
                appArgs = args ?? "";
            }

            if (string.IsNullOrEmpty(target)) return null;

            return new AppEntry
            {
                Id = taskName.Substring(taskName.LastIndexOf('_') + 1),
                Name = string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(target) : name,
                Target = target,
                Arguments = appArgs,
                WorkDir = wd ?? "",
                AutoStart = triggerOn,
                RunAsAdmin = string.Equals(run, "HighestAvailable", StringComparison.OrdinalIgnoreCase),
                DelayMs = delaySec * 1000,
                Minimized = minimized,
                Order = order
            };
        }

        private static string ExtractTag(string xml, string tag)
        {
            var m = System.Text.RegularExpressions.Regex.Match(xml,
                "<" + tag + ">(.*?)</" + tag + ">",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            if (!m.Success) return "";
            return m.Groups[1].Value
                .Replace("&lt;", "<").Replace("&gt;", ">")
                .Replace("&quot;", "\"").Replace("&apos;", "'")
                .Replace("&amp;", "&")
                .Trim();
        }

        // ---------- 查询 ----------

        /// <summary>列出 \UACPass\ 下属于本程序的所有任务名。</summary>
        public static List<string> ListOurTasks()
        {
            var result = new List<string>();
            try
            {
                string stdout, stderr;
                RunSchtasks("/Query /FO CSV /NH", out stdout, out stderr);
                foreach (var raw in (stdout ?? "").Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length < 3 || line[0] != '"') continue;
                    int end = line.IndexOf('"', 1);
                    if (end < 2) continue;
                    string name = line.Substring(1, end - 1);
                    if (name.StartsWith(TaskPrefix, StringComparison.OrdinalIgnoreCase))
                        result.Add(name);
                }
            }
            catch (Exception ex) { Log.Warn("查询任务列表失败：" + ex.Message); }
            return result;
        }

        /// <summary>已注册且属于本程序的任务数量。</summary>
        public static int CountRegistered()
        {
            return ListOurTasks().Count;
        }

        // ---------- 内部 ----------

        /// <summary>决定任务的「程序 + 参数」，BuildXml 和 IsUpToDate 共用同一套逻辑。</summary>
        private static void BuildAction(AppEntry e, out string command, out string arguments)
        {
            bool useSpawn = e.Minimized || e.SkipIfRunning;

            if (useSpawn)
            {
                string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
                int style = e.Minimized ? 7 : 1;
                string b64Target = System.Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Target ?? ""));
                string b64Args = System.Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Arguments ?? ""));
                command = self;
                arguments = string.Format("--spawn {0} {1} {2} {3}", style, b64Target, b64Args,
                    e.SkipIfRunning ? "1" : "0");
            }
            else
            {
                command = e.Target ?? "";
                arguments = e.Arguments ?? "";
            }
        }

        private static string BuildXml(AppEntry e, string sid, string user, int order)
        {
            // 优先启动：延迟归零 + 高优先级
            int delaySeconds = e.HighPriority ? 0 : (e.DelayMs / 1000);
            if (delaySeconds < 0) delaySeconds = 0;
            if (delaySeconds > 600) delaySeconds = 600;

            int priority = e.HighPriority ? 4 : 7;   // 任务计划程序里 0 最高、7 是默认

            string runLevel = e.RunAsAdmin ? "HighestAvailable" : "LeastPrivilege";
            string workDir = string.IsNullOrEmpty(e.WorkDir)
                ? (Path.GetDirectoryName(e.Target) ?? "")
                : e.WorkDir;

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
            sb.Append("<Task version=\"1.4\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n");
            sb.Append("  <RegistrationInfo>\r\n");
            sb.Append("    <Author>").Append(Esc(user)).Append("</Author>\r\n");
            sb.Append("    <Description>UACPass 启动项 [").Append(order.ToString("D2")).Append("]：")
              .Append(Esc(e.Name)).Append(" — ").Append(Esc(e.Target)).Append("</Description>\r\n");
            sb.Append("  </RegistrationInfo>\r\n");
            sb.Append("  <Triggers>\r\n");
            sb.Append("    <LogonTrigger>\r\n");
            sb.Append("      <Enabled>").Append(e.AutoStart ? "true" : "false").Append("</Enabled>\r\n");
            sb.Append("      <UserId>").Append(Esc(sid)).Append("</UserId>\r\n");
            sb.Append("      <Delay>PT").Append(delaySeconds).Append("S</Delay>\r\n");
            sb.Append("    </LogonTrigger>\r\n");
            sb.Append("  </Triggers>\r\n");
            sb.Append("  <Principals>\r\n");
            sb.Append("    <Principal id=\"Author\">\r\n");
            sb.Append("      <UserId>").Append(Esc(sid)).Append("</UserId>\r\n");
            sb.Append("      <LogonType>InteractiveToken</LogonType>\r\n");
            sb.Append("      <RunLevel>").Append(runLevel).Append("</RunLevel>\r\n");
            sb.Append("    </Principal>\r\n");
            sb.Append("  </Principals>\r\n");
            sb.Append("  <Settings>\r\n");
            sb.Append("    <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>\r\n");
            sb.Append("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n");
            sb.Append("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n");
            sb.Append("    <AllowHardTerminate>true</AllowHardTerminate>\r\n");
            sb.Append("    <StartWhenAvailable>false</StartWhenAvailable>\r\n");
            sb.Append("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n");
            sb.Append("    <IdleSettings>\r\n");
            sb.Append("      <StopOnIdleEnd>false</StopOnIdleEnd>\r\n");
            sb.Append("      <RestartOnIdle>false</RestartOnIdle>\r\n");
            sb.Append("    </IdleSettings>\r\n");
            sb.Append("    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n");
            sb.Append("    <Enabled>true</Enabled>\r\n");
            sb.Append("    <Hidden>false</Hidden>\r\n");
            sb.Append("    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n");
            sb.Append("    <WakeToRun>false</WakeToRun>\r\n");
            sb.Append("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n");
            sb.Append("    <Priority>").Append(priority).Append("</Priority>\r\n");
            sb.Append("  </Settings>\r\n");
            string actionCmd, actionArgs;
            BuildAction(e, out actionCmd, out actionArgs);

            sb.Append("  <Actions Context=\"Author\">\r\n");
            sb.Append("    <Exec>\r\n");
            sb.Append("      <Command>").Append(Esc(actionCmd)).Append("</Command>\r\n");
            if (!string.IsNullOrEmpty(actionArgs))
                sb.Append("      <Arguments>").Append(Esc(actionArgs)).Append("</Arguments>\r\n");
            if (!string.IsNullOrEmpty(workDir))
                sb.Append("      <WorkingDirectory>").Append(Esc(workDir)).Append("</WorkingDirectory>\r\n");
            sb.Append("    </Exec>\r\n");
            sb.Append("  </Actions>\r\n");
            sb.Append("</Task>\r\n");
            return sb.ToString();
        }

        private static string CurrentSid()
        {
            try
            {
                var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                if (id.User != null) return id.User.Value;
            }
            catch { }
            return "S-1-5-32-545";
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                    .Replace("\"", "&quot;").Replace("'", "&apos;");
        }

        private static string FirstLine(string a, string b)
        {
            string s = !string.IsNullOrWhiteSpace(a) ? a : b;
            if (string.IsNullOrWhiteSpace(s)) return "未知错误";
            s = s.Trim();
            int nl = s.IndexOfAny(new[] { '\r', '\n' });
            if (nl > 0) s = s.Substring(0, nl);
            return s.Trim();
        }

        private static int RunSchtasks(string args, out string stdout, out string stderr)
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"),
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(psi))
            {
                stdout = p.StandardOutput.ReadToEnd();
                stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(20000);
                return p.HasExited ? p.ExitCode : -1;
            }
        }
    }
}
