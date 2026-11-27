using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using UACPass.Core;
using UACPass.Interop;

namespace UACPass.UI
{
    /// <summary>「从运行中的程序添加」：列出当前有窗口的进程，勾选后加入启动列表。</summary>
    public class ProcessChooser : Window
    {
        private class ProcItem
        {
            public string Name;
            public string Path;
            public string Title;
            public ImageSource Icon;
            public bool Checked;
        }

        private readonly List<ProcItem> _items = new List<ProcItem>();
        private readonly List<CheckBox> _boxes = new List<CheckBox>();
        private TextBlock _countText;
        private List<string> _result;

        public static List<string> Show(Window owner)
        {
            var dlg = new ProcessChooser();
            if (owner != null && owner.IsVisible) dlg.Owner = owner;
            dlg.ShowDialog();
            return dlg._result;
        }

        private ProcessChooser()
        {
            Title = "从运行中的程序添加";
            Width = 720;
            Height = 580;
            MinWidth = 560;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Bg;
            FontFamily = Theme.FontText;
            ShowInTaskbar = false;
            UseLayoutRounding = true;

            var root = new Grid { Margin = new Thickness(22, 18, 22, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            // 头部
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var h = Fx.T("当前正在运行的程序", 18, FontWeights.SemiBold, Theme.Text, Theme.FontDisplay);
            h.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(h);
            var sub = Fx.T("只列出有可见窗口的进程，同一路径只出现一次", 11.5, FontWeights.Normal, Theme.Muted);
            sub.Margin = new Thickness(0, 4, 0, 0);
            sub.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(sub);
            head.Children.Add(left);

            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            var allBtn = Fx.Small("全选", 28, 12);
            allBtn.Margin = new Thickness(0, 0, 8, 0);
            allBtn.Click += (s, e) => SetAll(true);
            var noneBtn = Fx.Small("清空", 28, 12);
            noneBtn.Click += (s, e) => SetAll(false);
            tools.Children.Add(allBtn);
            tools.Children.Add(noneBtn);
            Grid.SetColumn(tools, 1);
            head.Children.Add(tools);
            root.Children.Add(head);

            // 列表
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var host = new StackPanel();
            scroll.Content = host;
            try { Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Theme.ScrollBarStyle()); } catch { }
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            Collect(host);

            // 底部
            var foot = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _countText = Fx.T("", 11.5, FontWeights.Normal, Theme.Muted);
            _countText.HorizontalAlignment = HorizontalAlignment.Left;
            foot.Children.Add(_countText);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Fx.Outline("取消", 34, 13);
            cancel.Margin = new Thickness(0, 0, 10, 0);
            cancel.Click += (s, e) => { _result = null; Close(); };
            var ok = Fx.Primary("添加选中项", 34, 13);
            ok.Click += (s, e) => Commit();
            btns.Children.Add(cancel);
            btns.Children.Add(ok);
            Grid.SetColumn(btns, 1);
            foot.Children.Add(btns);
            Grid.SetRow(foot, 2);
            root.Children.Add(foot);

            UpdateCount();
        }

        private void Collect(StackPanel host)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int self = Process.GetCurrentProcess().Id;
            var collected = new List<ProcItem>();

            Process[] procs;
            try { procs = Process.GetProcesses(); }
            catch { procs = new Process[0]; }

            foreach (var p in procs)
            {
                try
                {
                    if (p.Id <= 4 || p.Id == self) continue;
                    if (p.MainWindowHandle == IntPtr.Zero) continue;

                    string path = GetProcessPath(p.Id);
                    if (string.IsNullOrEmpty(path)) continue;
                    if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (path.StartsWith(@"\??\", StringComparison.Ordinal))
                        path = path.Substring(4);
                    if (!seen.Add(path)) continue;

                    string title = "";
                    try { title = p.MainWindowTitle ?? ""; } catch { }

                    collected.Add(new ProcItem
                    {
                        Name = Path.GetFileNameWithoutExtension(path),
                        Path = path,
                        Title = title,
                        Icon = IconCache.Get(path)
                    });
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }

            collected.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            _items.AddRange(collected);

            if (_items.Count == 0)
            {
                var empty = Fx.T("没有找到可添加的进程", 13, FontWeights.Normal, Theme.Faint);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Margin = new Thickness(0, 40, 0, 0);
                host.Children.Add(empty);
                return;
            }

            for (int i = 0; i < _items.Count; i++)
            {
                host.Children.Add(BuildRow(_items[i], i));
            }
        }

        private FrameworkElement BuildRow(ProcItem item, int index)
        {
            var bd = new Border
            {
                Height = 54,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                BorderBrush = Theme.LineSoft,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(12, 0, 14, 0)
            };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new CheckBox
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                IsChecked = item.Checked,
                Focusable = false
            };
            cb.Checked += (s, e) => { item.Checked = true; UpdateCount(); };
            cb.Unchecked += (s, e) => { item.Checked = false; UpdateCount(); };
            _boxes.Add(cb);
            g.Children.Add(cb);

            var ico = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x0A, 0, 0, 0))
            };
            if (item.Icon != null)
                ico.Child = new Image { Source = item.Icon, Stretch = Stretch.Uniform };
            else
                ico.Child = Fx.T(item.Name.Length > 0 ? item.Name.Substring(0, 1).ToUpperInvariant() : "?",
                    12, FontWeights.Bold, Theme.Muted);
            Grid.SetColumn(ico, 1);
            g.Children.Add(ico);

            var meta = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var nm = Fx.T(item.Name, 13, FontWeights.SemiBold, Theme.Text);
            nm.HorizontalAlignment = HorizontalAlignment.Left;
            meta.Children.Add(nm);
            var pt = Fx.T(item.Path, 10.5, FontWeights.Normal, Theme.Muted, Theme.FontMono);
            pt.HorizontalAlignment = HorizontalAlignment.Left;
            pt.Margin = new Thickness(0, 2, 0, 0);
            pt.MaxWidth = 460;
            meta.Children.Add(pt);
            Grid.SetColumn(meta, 2);
            g.Children.Add(meta);

            if (!string.IsNullOrEmpty(item.Title))
            {
                var tt = Fx.T(item.Title, 10.5, FontWeights.Normal, Theme.Faint);
                tt.MaxWidth = 150;
                tt.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(tt, 3);
                g.Children.Add(tt);
            }

            bd.Child = g;
            bd.MouseLeftButtonUp += (s, e) =>
            {
                if (e.OriginalSource is CheckBox) return;
                cb.IsChecked = !(cb.IsChecked == true);
            };
            bd.Cursor = Cursors.Hand;
            return bd;
        }

        private void SetAll(bool value)
        {
            foreach (var b in _boxes) b.IsChecked = value;
            UpdateCount();
        }

        private void UpdateCount()
        {
            int n = 0;
            foreach (var i in _items) if (i.Checked) n++;
            if (_countText != null)
                _countText.Text = string.Format("共 {0} 个程序，已选 {1} 个", _items.Count, n);
        }

        private void Commit()
        {
            var list = new List<string>();
            foreach (var i in _items) if (i.Checked) list.Add(i.Path);
            _result = list;
            Close();
        }

        private static string GetProcessPath(int pid)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (Native.QueryFullProcessImageName(h, 0, sb, ref size)) return sb.ToString();
                return null;
            }
            finally { Native.CloseHandle(h); }
        }
    }
}
