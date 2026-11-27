using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using UACPass.Core;

namespace UACPass
{
    internal static class Program
    {
        private const string MutexName = "UACPass.Ui.Mutex";
        private const string PipeName = "UACPass.Ui.Pipe";

        /// <summary>「应用」子进程把结果写这里，界面轮询读取。</summary>
        public static readonly string ApplyResultFile =
            Path.Combine(Path.GetTempPath(), "UACPass-apply-result.txt");

        [STAThread]
        private static void Main(string[] args)
        {
            try { Run(args); }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "UACPass-crash.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + ex + "\r\n\r\n");
                }
                catch { }
                throw;
            }
        }

        private static void Run(string[] args)
        {
            // 轻量启动器：计划任务通过它按指定窗口状态拉起目标程序，不加载任何界面
            if (args.Length >= 2 && string.Equals(args[0], "--spawn", StringComparison.OrdinalIgnoreCase))
            {
                SpawnTarget(args);
                return;
            }

            string payloadPath = null;
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], "--apply", StringComparison.OrdinalIgnoreCase))
                    payloadPath = args[i + 1];

            if (payloadPath != null)
            {
                RunApply(false, payloadPath);
                return;
            }

            if (HasFlag(args, "--apply-clear"))
            {
                RunApply(true, null);
                return;
            }
            RunUi(args);
        }

        // ================= 轻量启动器 =================

        /// <summary>
        /// 参数：--spawn &lt;windowStyle&gt; &lt;base64(目标)&gt; &lt;base64(参数)&gt;
        /// windowStyle：1=正常，7=最小化且不抢焦点，0=隐藏
        /// </summary>
        private static void SpawnTarget(string[] args)
        {
            try
            {
                int style = 1;
                if (args.Length > 1) int.TryParse(args[1], out style);

                string target = args.Length > 2 ? DecodeB64(args[2]) : "";
                string cmdArgs = args.Length > 3 ? DecodeB64(args[3]) : "";
                bool skipIfRunning = args.Length > 4 && args[4] == "1";
                if (string.IsNullOrEmpty(target) || !File.Exists(target)) return;

                // 已经在跑就不再开第二份（开机自启最容易撞上）
                if (skipIfRunning && IsAlreadyRunning(target))
                {
                    Log.Info("跳过启动（已在运行）：" + Path.GetFileName(target));
                    return;
                }

                string ext = Path.GetExtension(target).ToLowerInvariant();

                // .lnk / .msi / .bat 这类不是 PE 文件，CreateProcess 跑不起来，交给 shell
                if (ext != ".exe" && ext != ".com")
                {
                    var psi = new ProcessStartInfo(target)
                    {
                        UseShellExecute = true,
                        WindowStyle = style == 7 || style == 2
                            ? ProcessWindowStyle.Minimized
                            : (style == 0 ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal),
                        Arguments = cmdArgs ?? "",
                        WorkingDirectory = Path.GetDirectoryName(target)
                    };
                    Process.Start(psi);
                    return;
                }

                var si = new Interop.Native.STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(Interop.Native.STARTUPINFO));
                si.dwFlags = Interop.Native.STARTF_USESHOWWINDOW;
                si.wShowWindow = (short)style;

                string cmd = "\"" + target + "\"" + (string.IsNullOrEmpty(cmdArgs) ? "" : " " + cmdArgs);
                var sb = new StringBuilder(cmd, 32768);

                Interop.Native.PROCESS_INFORMATION pi;
                Interop.Native.CreateProcess(target, sb, IntPtr.Zero, IntPtr.Zero, false,
                    Interop.Native.CREATE_UNICODE_ENVIRONMENT, IntPtr.Zero,
                    Path.GetDirectoryName(target), ref si, out pi);
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "UACPass-crash.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " spawn: " + ex.Message + "\r\n");
                }
                catch { }
            }
        }

        /// <summary>
        /// 已经在运行就返回 true。
        /// 以进程名为主：像 notepad 这类应用在 Win11 上是转发器，
        /// 实际进程的可执行路径会变到 WindowsApps 下面，按路径比对会漏判。
        /// </summary>
        private static bool IsAlreadyRunning(string target)
        {
            try
            {
                string leaf = Path.GetFileNameWithoutExtension(target);
                if (string.IsNullOrEmpty(leaf)) return false;
                return Process.GetProcessesByName(leaf).Length > 0;
            }
            catch { return false; }
        }

        private static string DecodeB64(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }

        // ================= 应用配置（需要一次管理员） =================

        private static void RunApply(bool clearOnly, string payloadPath)
        {
            Log.Role = "apply-";
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;

            try { if (File.Exists(ApplyResultFile)) File.Delete(ApplyResultFile); } catch { }

            if (!ElevationHelper.IsElevated())
            {
                // 被直接双击时自己提权一次
                try
                {
                    Process.Start(new ProcessStartInfo(exe, clearOnly
                        ? "--apply-clear"
                        : "--apply \"" + payloadPath + "\"")
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = Path.GetDirectoryName(exe)
                    });
                }
                catch { }
                return;
            }

            string msg;
            int created = 0;
            bool ok;

            if (clearOnly)
            {
                ok = TaskService.DeleteAll(out msg);
            }
            else
            {
                // 待写列表由界面进程通过临时载荷传进来（不再有配置文件）
                if (!File.Exists(payloadPath))
                {
                    msg = "找不到待写数据，已取消";
                    ok = false;
                }
                else
                {
                    var items = ConfigStore.ReadPayload(payloadPath);
                    var cfg = new AppConfig();
                    cfg.Items.AddRange(items);   // 空列表也是合法输入：等于清空所有任务
                    ok = TaskService.ApplyAll(cfg, out msg, out created);
                }
            }

            try { if (!string.IsNullOrEmpty(payloadPath) && File.Exists(payloadPath)) File.Delete(payloadPath); }
            catch { }

            try
            {
                File.WriteAllText(ApplyResultFile, ok ? ("OK " + created) : ("ERR " + msg), Encoding.UTF8);
            }
            catch { }

            Log.Info("应用完成：" + msg);
        }

        // ================= 界面 =================

        private static void RunUi(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingUi();
                    return;
                }

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    var ex = e.ExceptionObject as Exception;
                    Log.Error("未处理异常：" + (ex != null ? ex.ToString() : "unknown"));
                };

                // 主窗口一关就退出进程。之前用 OnExplicitShutdown，
                // 窗口关掉后消息循环还在跑，进程残留在后台占着单实例锁，
                // 再双击 exe 只会被"已成活实例"挡掉，界面永远出不来。
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };

                // 数据唯一来源是系统任务：这里只给一个空壳，MainWindow 会从 \UACPass\App_* 反推列表
                var cfg = new AppConfig();
                Log.Info("UI 启动，列表来源：任务计划程序 \\UACPass\\");

                var win = new UI.MainWindow(cfg);
                StartUiPipeServer(win);
                win.Show();

                if (HasFlag(args, "--pick"))
                {
                    win.Dispatcher.BeginInvoke(new Action(() => win.OpenProcessPicker()),
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }

                app.Run();
            }
        }

        private static bool HasFlag(string[] args, string flag)
        {
            foreach (var a in args)
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void SignalExistingUi()
        {
            try
            {
                using (var client = new System.IO.Pipes.NamedPipeClientStream(".", PipeName, System.IO.Pipes.PipeDirection.Out))
                {
                    client.Connect(1500);
                    using (var writer = new StreamWriter(client))
                    {
                        writer.Write("show");
                        writer.Flush();
                    }
                }
            }
            catch { }
        }

        private static void StartUiPipeServer(UI.MainWindow win)
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var server = new System.IO.Pipes.NamedPipeServerStream(PipeName,
                                   System.IO.Pipes.PipeDirection.In, 1,
                                   System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.None))
                        {
                            server.WaitForConnection();
                            using (var reader = new StreamReader(server)) reader.ReadToEnd();
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                try { win.ShowFromTray(); } catch { }
                            }));
                        }
                    }
                    catch { Thread.Sleep(400); }
                }
            })
            { IsBackground = true };
            t.Start();
        }
    }
}
