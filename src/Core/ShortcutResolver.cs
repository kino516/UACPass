using System;
using System.IO;
using System.Text;
using UACPass.Interop;

namespace UACPass.Core
{
    /// <summary>快捷方式解析：拖进来一个 .lnk，拿到真实目标与参数。</summary>
    public static class ShortcutResolver
    {
        public static bool TryResolve(string path, out string target, out string arguments, out string workDir)
        {
            target = null;
            arguments = "";
            workDir = "";

            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (ext != ".lnk")
            {
                target = path;
                return true;
            }

            try
            {
                var link = Shell.CreateShellLink();
                var pf = (Shell.IPersistFile)link;
                pf.Load(path, 2 /* STGM_READ */);

                var sbPath = new StringBuilder(1024);
                link.GetPath(sbPath, sbPath.Capacity, IntPtr.Zero, 0);

                var sbArgs = new StringBuilder(1024);
                link.GetArguments(sbArgs, sbArgs.Capacity);

                var sbDir = new StringBuilder(1024);
                link.GetWorkingDirectory(sbDir, sbDir.Capacity);

                string resolved = Environment.ExpandEnvironmentVariables(sbPath.ToString());
                if (string.IsNullOrEmpty(resolved)) return false;

                target = resolved;
                arguments = sbArgs.ToString();
                workDir = Environment.ExpandEnvironmentVariables(sbDir.ToString());
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("解析快捷方式失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>根据目标推断一个顺眼的显示名。</summary>
        public static string GuessName(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "新项目";
                string n = Path.GetFileNameWithoutExtension(path);
                if (string.Equals(n, "steam", StringComparison.OrdinalIgnoreCase)) return "Steam";
                if (n.Length <= 3) return n.ToUpperInvariant();
                return n;
            }
            catch { return "新项目"; }
        }
    }
}
