using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UACPass.Core
{
    /// <summary>启动项。</summary>
    public class AppEntry : INotifyPropertyChanged
    {
        private string _name = "";
        private string _target = "";
        private string _arguments = "";
        private string _workDir = "";
        private bool _autoStart = true;
        private bool _runAsAdmin = true;
        private int _delayMs = 300;
        private bool _minimized = true;
        private bool _skipIfRunning = true;
        private bool _highPriority;

        public string Id { get; set; }

        /// <summary>显示与开机启动顺序（从任务描述里的序号还原）。</summary>
        public int Order { get; set; }

        /// <summary>显示名（默认取文件名，可改）。</summary>
        public string Name
        {
            get { return _name; }
            set { if (_name != value) { _name = value; Raise(); } }
        }

        /// <summary>目标 exe 完整路径（.lnk 已解析）。</summary>
        public string Target
        {
            get { return _target; }
            set { if (_target != value) { _target = value; Raise(); Raise("PathText"); } }
        }

        public string Arguments
        {
            get { return _arguments; }
            set { if (_arguments != value) { _arguments = value; Raise(); } }
        }

        public string WorkDir
        {
            get { return _workDir; }
            set { if (_workDir != value) { _workDir = value; Raise(); } }
        }

        /// <summary>登录后自动启动。</summary>
        public bool AutoStart
        {
            get { return _autoStart; }
            set { if (_autoStart != value) { _autoStart = value; Raise(); Raise("BadgeText"); } }
        }

        /// <summary>true=以管理员身份静默启动；false=以当前用户普通权限启动。</summary>
        public bool RunAsAdmin
        {
            get { return _runAsAdmin; }
            set { if (_runAsAdmin != value) { _runAsAdmin = value; Raise(); Raise("BadgeText"); } }
        }

        /// <summary>开机启动时以最小化方式拉起（不弹到前台）。</summary>
        public bool Minimized
        {
            get { return _minimized; }
            set { if (_minimized != value) { _minimized = value; Raise(); Raise("BadgeText"); } }
        }

        /// <summary>启动前如果该程序已经在运行，就跳过（避免开机时开出第二份）。</summary>
        public bool SkipIfRunning
        {
            get { return _skipIfRunning; }
            set { if (_skipIfRunning != value) { _skipIfRunning = value; Raise(); } }
        }

        /// <summary>优先启动：延迟归零 + 提高任务优先级，让它比同批程序更早跑起来。</summary>
        public bool HighPriority
        {
            get { return _highPriority; }
            set { if (_highPriority != value) { _highPriority = value; Raise(); } }
        }

        /// <summary>启动前延迟（毫秒）。</summary>
        public int DelayMs
        {
            get { return _delayMs; }
            set { if (_delayMs != value) { _delayMs = value; Raise(); } }
        }

        // ---- 视图辅助（只读） ----
        public string PathText
        {
            get
            {
                if (string.IsNullOrEmpty(_target)) return "（未设置目标）";
                return _target;
            }
        }

        public string BadgeText { get { return _runAsAdmin ? "管理员" : "普通"; } }

        public bool Exists
        {
            get { return !string.IsNullOrEmpty(_target) && System.IO.File.Exists(_target); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Raise([CallerMemberName] string name = null)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }

        public void NotifyAll()
        {
            Raise("Name"); Raise("Target"); Raise("PathText"); Raise("Arguments");
            Raise("WorkDir"); Raise("AutoStart"); Raise("RunAsAdmin");
            Raise("BadgeText"); Raise("DelayMs"); Raise("Minimized"); Raise("SkipIfRunning"); Raise("HighPriority");
        }

        public AppEntry Clone()
        {
            return new AppEntry
            {
                Id = Id, Name = Name, Target = Target, Arguments = Arguments, WorkDir = WorkDir,
                AutoStart = AutoStart, RunAsAdmin = RunAsAdmin, DelayMs = DelayMs,
                Minimized = Minimized, SkipIfRunning = SkipIfRunning, HighPriority = HighPriority
            };
        }

        public static AppEntry Create(string targetPath, string name, string args, string workDir)
        {
            return new AppEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Target = targetPath,
                Arguments = args ?? "",
                WorkDir = workDir ?? "",
                AutoStart = true,
                RunAsAdmin = true,
                DelayMs = 300,
                Minimized = true,
                SkipIfRunning = true,
                HighPriority = false
            };
        }
    }

    /// <summary>持久化配置。</summary>
    public class AppConfig
    {
        public int Version { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool RunQueueOnLogon { get; set; }
        public bool ShowLogPanel { get; set; }
        public int LogonDelaySeconds { get; set; }
        public List<AppEntry> Items { get; set; }

        public AppConfig()
        {
            Version = 1;
            MinimizeToTray = true;
            RunQueueOnLogon = true;
            ShowLogPanel = false;
            LogonDelaySeconds = 3;
            Items = new List<AppEntry>();
        }
    }
}
