using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UACPass.Interop;

namespace UACPass.Core
{
    /// <summary>启动结果。</summary>
    public class LaunchResult
    {
        public bool Ok;
        public int Pid;
        public string Error;
        public override string ToString() { return Ok ? ("pid " + Pid) : Error; }
    }

    /// <summary>
    /// 拉起目标进程。
    /// - 管理员模式：调用方已是高完整性进程，CreateProcess 直接继承管理员令牌，子进程不触发 UAC。
    /// - 普通模式：从 explorer.exe 复制一个中等完整性主令牌，CreateProcessAsUser 降权启动，
    ///   同样不触发任何提示（也不需要 UAC）。
    /// </summary>
    public static class Launcher
    {
        public static LaunchResult Start(AppEntry e)
        {
            var r = new LaunchResult();
            if (e == null) { r.Error = "条目为空"; return r; }
            if (string.IsNullOrEmpty(e.Target)) { r.Error = "未设置目标"; return r; }
            if (!File.Exists(e.Target)) { r.Error = "目标不存在：" + e.Target; return r; }

            try
            {
                string target = e.Target;
                string args = e.Arguments ?? "";
                string workDir = string.IsNullOrEmpty(e.WorkDir) ? (Path.GetDirectoryName(target) ?? "") : e.WorkDir;

                string ext = Path.GetExtension(target).ToLowerInvariant();
                if (ext == ".bat" || ext == ".cmd")
                {
                    args = "/c \"" + target + "\" " + args;
                    target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                }
                else if (ext == ".ps1")
                {
                    args = "-NoProfile -ExecutionPolicy Bypass -File \"" + target + "\" " + args;
                    target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                        @"WindowsPowerShell\v1.0\powershell.exe");
                }
                else if (ext == ".msi")
                {
                    args = "/i \"" + target + "\" " + args;
                    target = "msiexec.exe";
                }

                if (e.RunAsAdmin)
                {
                    int pid;
                    string err;
                    if (LaunchWithInheritedToken(target, args, workDir, out pid, out err))
                    {
                        r.Ok = true; r.Pid = pid;
                        Log.Ok("启动 " + e.Name + " (pid " + pid + ") — 管理员上下文，无 UAC");
                        return r;
                    }
                    // 兜底：ShellExecute runas（可能弹一次 UAC）
                    if (ShellExecuteRunas(target, args, workDir))
                    {
                        r.Ok = true; r.Pid = 0;
                        Log.Warn("启动 " + e.Name + " 走了 ShellExecute 兜底通道");
                        return r;
                    }
                    r.Error = err;
                    Log.Error("启动 " + e.Name + " 失败：" + err);
                    return r;
                }
                else
                {
                    int pid;
                    string err;
                    if (LaunchAsMediumIL(target, args, workDir, out pid, out err))
                    {
                        r.Ok = true; r.Pid = pid;
                        Log.Ok("启动 " + e.Name + " (pid " + pid + ") — 普通权限，无 UAC");
                        return r;
                    }
                    // 降权失败则退回继承令牌
                    if (LaunchWithInheritedToken(target, args, workDir, out pid, out err))
                    {
                        r.Ok = true; r.Pid = pid;
                        Log.Warn("降权失败，已改用管理员上下文启动 " + e.Name + "：" + err);
                        return r;
                    }
                    r.Error = err;
                    Log.Error("启动 " + e.Name + " 失败：" + err);
                    return r;
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
                Log.Error("启动异常：" + ex.Message);
                return r;
            }
        }

        // ---------------- 实现 ----------------

        private static bool LaunchWithInheritedToken(string exe, string args, string workDir, out int pid, out string error)
        {
            pid = 0; error = "";
            var si = new Native.STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(Native.STARTUPINFO));
            si.dwFlags = Native.STARTF_USESHOWWINDOW;
            si.wShowWindow = Native.SW_SHOWNORMAL;

            var cmd = new StringBuilder(BuildCommandLine(exe, args), 32768);
            Native.PROCESS_INFORMATION pi;
            bool ok = Native.CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false,
                Native.CREATE_UNICODE_ENVIRONMENT, IntPtr.Zero,
                string.IsNullOrEmpty(workDir) ? null : workDir, ref si, out pi);

            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                error = "CreateProcess 失败（" + err + "）：" + new System.ComponentModel.Win32Exception(err).Message;
                return false;
            }
            pid = pi.dwProcessId;
            SafeClose(pi.hThread);
            SafeClose(pi.hProcess);
            return true;
        }

        private static bool LaunchAsMediumIL(string exe, string args, string workDir, out int pid, out string error)
        {
            pid = 0; error = "";
            int explorerPid = FindExplorerPid();
            if (explorerPid == 0) { error = "找不到当前会话的 explorer.exe"; return false; }

            IntPtr hProc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, explorerPid);
            if (hProc == IntPtr.Zero) { error = "打开 explorer 进程失败"; return false; }

            IntPtr hToken = IntPtr.Zero, hDup = IntPtr.Zero, env = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(hProc, Native.TOKEN_DUPLICATE | Native.TOKEN_QUERY, out hToken))
                {
                    error = "打开 explorer 令牌失败";
                    return false;
                }
                if (!Native.DuplicateTokenEx(hToken, Native.MAXIMUM_ALLOWED, IntPtr.Zero,
                        Native.SecurityImpersonation, Native.TokenPrimary, out hDup))
                {
                    error = "复制令牌失败";
                    return false;
                }

                Native.CreateEnvironmentBlock(out env, hDup, false);

                var si = new Native.STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(Native.STARTUPINFO));
                si.dwFlags = Native.STARTF_USESHOWWINDOW;
                si.wShowWindow = Native.SW_SHOWNORMAL;
                si.lpDesktop = "winsta0\\default";

                var cmd = new StringBuilder(BuildCommandLine(exe, args), 32768);
                Native.PROCESS_INFORMATION pi;
                bool ok = Native.CreateProcessAsUser(hDup, exe, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    Native.CREATE_UNICODE_ENVIRONMENT, env,
                    string.IsNullOrEmpty(workDir) ? null : workDir, ref si, out pi);

                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    error = "CreateProcessAsUser 失败（" + err + "）：" + new System.ComponentModel.Win32Exception(err).Message;
                    return false;
                }
                pid = pi.dwProcessId;
                SafeClose(pi.hThread);
                SafeClose(pi.hProcess);
                return true;
            }
            finally
            {
                if (env != IntPtr.Zero) Native.DestroyEnvironmentBlock(env);
                SafeClose(hDup);
                SafeClose(hToken);
                SafeClose(hProc);
            }
        }

        private static int FindExplorerPid()
        {
            try
            {
                int mySession;
                Native.ProcessIdToSessionId(Process.GetCurrentProcess().Id, out mySession);
                foreach (var p in Process.GetProcessesByName("explorer"))
                {
                    try
                    {
                        int s;
                        if (Native.ProcessIdToSessionId(p.Id, out s) && s == mySession) return p.Id;
                    }
                    catch { }
                }
            }
            catch { }
            return 0;
        }

        private static bool ShellExecuteRunas(string exe, string args, string workDir)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = string.IsNullOrEmpty(workDir) ? null : workDir
                };
                var p = Process.Start(psi);
                return p != null;
            }
            catch { return false; }
        }

        private static string BuildCommandLine(string exe, string args)
        {
            string s = "\"" + exe + "\"";
            if (!string.IsNullOrEmpty(args)) s += " " + args;
            return s;
        }

        private static void SafeClose(IntPtr h)
        {
            if (h != IntPtr.Zero) Native.CloseHandle(h);
        }
    }
}
