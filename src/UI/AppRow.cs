using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UACPass.Core;

namespace UACPass.UI
{
    /// <summary>列表里的一行程序。</summary>
    public class AppRow : Grid
    {
        public const double RowHeight = 66;

        private readonly AppEntry _entry;
        private readonly MainWindow _owner;
        private readonly Border _surface;
        private readonly Border _badge;
        private readonly TextBlock _badgeText;
        private readonly Button _launchBtn;
        private readonly Border _iconHost;
        private readonly Image _iconImg;
        private readonly TextBlock _fallback;
        private readonly TextBlock _nameText;
        private readonly TextBlock _pathText;

        private Point _dragStart;
        private bool _mayDrag;
        private bool _hover;

        public AppEntry Entry { get { return _entry; } }

        public AppRow(AppEntry entry, MainWindow owner)
        {
            _entry = entry;
            _owner = owner;
            Height = RowHeight;
            Background = Brushes.Transparent;
            AllowDrop = false;

            // 背景层（负责圆角 hover 底色，不透明以免盖住卡片分割线）
            _surface = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(6, 2, 6, 2)
            };
            Children.Add(_surface);

            var grid = new Grid { Margin = new Thickness(8, 0, 14, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });   // grip
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // icon
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // meta
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(226) }); // 两个开关
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // launch
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });  // kebab
            Children.Add(grid);

            // 1. 抓手
            var grip = new GripHandle
            {
                DotBrush = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 0, 0)
            };
            Grid.SetColumn(grip, 0);
            grid.Children.Add(grip);

            // 2. 图标
            _iconHost = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(8, 0, 13, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = Theme.Gradient(Color.FromRgb(0x9A, 0x9A, 0x9A), Color.FromRgb(0x6E, 0x6E, 0x6E))
            };
            var iconOverlay = new Grid();
            _fallback = Fx.T(Initial(entry.Name), 14, FontWeights.Bold, Brushes.White);
            _fallback.HorizontalAlignment = HorizontalAlignment.Center;
            _fallback.VerticalAlignment = VerticalAlignment.Center;
            iconOverlay.Children.Add(_fallback);
            _iconImg = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_iconImg, BitmapScalingMode.HighQuality);
            iconOverlay.Children.Add(_iconImg);
            _iconHost.Child = iconOverlay;
            Grid.SetColumn(_iconHost, 1);
            grid.Children.Add(_iconHost);

            // 3. 名称 / 路径
            var meta = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var nameRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _nameText = Fx.T(entry.Name, 13.5, FontWeights.SemiBold, Theme.Text);
            _nameText.MaxWidth = 320;
            _nameText.HorizontalAlignment = HorizontalAlignment.Left;
            nameRow.Children.Add(_nameText);

            _badge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x1F, 0x0F, 0x9D, 0x58))
            };
            _badgeText = Fx.T("管理员", 10, FontWeights.SemiBold, Theme.Green);
            _badge.Child = _badgeText;
            nameRow.Children.Add(_badge);

            meta.Children.Add(nameRow);

            _pathText = Fx.T(entry.Target, 11.5, FontWeights.Normal, Theme.Muted);
            _pathText.Margin = new Thickness(0, 3, 0, 0);
            _pathText.MaxWidth = 380;
            _pathText.HorizontalAlignment = HorizontalAlignment.Left;
            meta.Children.Add(_pathText);

            Grid.SetColumn(meta, 2);
            grid.Children.Add(meta);

            // 4. 两个开关：开机自启 / 最小化启动
            var toggleWrap = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var autoGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var autoLabel = Fx.T("开机自启", 11.5, FontWeights.Normal, Theme.Sub);
            autoLabel.Margin = new Thickness(0, 0, 9, 0);
            autoGroup.Children.Add(autoLabel);

            var swAuto = new ToggleSwitch { IsChecked = entry.AutoStart };
            swAuto.Checked += (s2, e2) => { entry.AutoStart = true; _owner.OnEntryChanged(); };
            swAuto.Unchecked += (s2, e2) => { entry.AutoStart = false; _owner.OnEntryChanged(); };
            autoGroup.Children.Add(swAuto);
            toggleWrap.Children.Add(autoGroup);

            var miniGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20, 0, 0, 0)
            };
            var miniLabel = Fx.T("最小化", 11.5, FontWeights.Normal, Theme.Sub);
            miniLabel.Margin = new Thickness(0, 0, 9, 0);
            miniLabel.ToolTip = "开机启动时最小化到任务栏，不弹到前台";
            miniGroup.Children.Add(miniLabel);

            var swMini = new ToggleSwitch { IsChecked = entry.Minimized };
            swMini.ToolTip = "开机启动时最小化，不抢焦点";
            swMini.Checked += (s2, e2) =>
            {
                entry.Minimized = true;
                _owner.OnEntryChanged();
                _owner.RefreshTaskState();
            };
            swMini.Unchecked += (s2, e2) =>
            {
                entry.Minimized = false;
                _owner.OnEntryChanged();
                _owner.RefreshTaskState();
            };
            miniGroup.Children.Add(swMini);
            toggleWrap.Children.Add(miniGroup);

            Grid.SetColumn(toggleWrap, 3);
            grid.Children.Add(toggleWrap);

            // 5. 启动按钮
            _launchBtn = Fx.Small("启动", 30, 12.5);
            _launchBtn.Padding = new Thickness(13, 0, 15, 0);
            _launchBtn.Margin = new Thickness(0, 0, 0, 0);
            _launchBtn.VerticalAlignment = VerticalAlignment.Center;
            var btnContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btnContent.Children.Add(Fx.Glyph("M0,0 L8,4.5 L0,9 Z", 9, Theme.Text));
            var bt = Fx.T("启动", 12.5, FontWeights.SemiBold, Theme.Text);
            bt.Margin = new Thickness(6, 0, 0, 0);
            btnContent.Children.Add(bt);
            _launchBtn.Content = btnContent;
            _launchBtn.Click += (s, e) => _owner.LaunchEntry(_entry, this);
            Grid.SetColumn(_launchBtn, 4);
            grid.Children.Add(_launchBtn);

            // 6. 更多
            var kebab = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(5),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Arrow,
                Child = BuildKebabDots(Theme.Muted)
            };
            kebab.MouseEnter += (s, e) => { kebab.Background = new SolidColorBrush(Color.FromArgb(0x10, 0, 0, 0)); kebab.Child = BuildKebabDots(Theme.Text); };
            kebab.MouseLeave += (s, e) => { kebab.Background = Brushes.Transparent; kebab.Child = BuildKebabDots(Theme.Muted); };
            kebab.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowMenu(kebab); };
            Grid.SetColumn(kebab, 5);
            grid.Children.Add(kebab);

            // hover
            MouseEnter += (s, e) => { _hover = true; ApplyHover(); };
            MouseLeave += (s, e) => { _hover = false; ApplyHover(); };
            MouseRightButtonUp += (s, e) => { e.Handled = true; ShowMenu(this); };

            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += (s, e) => { _mayDrag = false; };

            _entry.PropertyChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Refresh));
            Loaded += (s, e) => LoadIcon();
            Refresh();
        }

        private static FrameworkElement BuildKebabDots(Brush brush)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < 3; i++)
            {
                var d = new System.Windows.Shapes.Ellipse
                {
                    Width = 2.8,
                    Height = 2.8,
                    Fill = brush,
                    Margin = new Thickness(0, i == 0 ? 0 : 2.4, 0, 0)
                };
                sp.Children.Add(d);
            }
            return sp;
        }

        private void ApplyHover()
        {
            if (_hover)
            {
                _surface.Background = Theme.HoverFill;
                _launchBtn.Background = Theme.Accent;
                _launchBtn.BorderBrush = Theme.Accent;
                foreach (var c in ((StackPanel)_launchBtn.Content).Children)
                {
                    var p = c as System.Windows.Shapes.Path;
                    if (p != null) p.Fill = Brushes.White;
                    var t = c as TextBlock;
                    if (t != null) t.Foreground = Brushes.White;
                }
            }
            else
            {
                _surface.Background = Brushes.Transparent;
                _launchBtn.Background = Brushes.White;
                _launchBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 0, 0, 0));
                foreach (var c in ((StackPanel)_launchBtn.Content).Children)
                {
                    var p = c as System.Windows.Shapes.Path;
                    if (p != null) p.Fill = Theme.Text;
                    var t = c as TextBlock;
                    if (t != null) t.Foreground = Theme.Text;
                }
            }
        }

        public void Refresh()
        {
            _nameText.Text = string.IsNullOrEmpty(_entry.Name) ? "(未命名)" : _entry.Name;
            _fallback.Text = Initial(_entry.Name);
            _pathText.Inlines.Clear();
            _pathText.Inlines.Add(new System.Windows.Documents.Run(_entry.Target) { Foreground = Theme.Muted });
            if (!_entry.Exists)
            {
                _pathText.Inlines.Add(new System.Windows.Documents.Run("   文件不存在")
                { Foreground = Theme.Red, FontWeight = FontWeights.SemiBold });
            }

            if (_entry.RunAsAdmin)
            {
                _badge.Background = new SolidColorBrush(Color.FromArgb(0x1F, 0x0F, 0x9D, 0x58));
                _badgeText.Text = "管理员";
                _badgeText.Foreground = Theme.Green;
            }
            else
            {
                _badge.Background = new SolidColorBrush(Color.FromArgb(0x12, 0, 0, 0));
                _badgeText.Text = "普通";
                _badgeText.Foreground = Theme.Muted;
            }
        }

        private void LoadIcon()
        {
            try
            {
                var src = IconCache.Get(_entry.Target);
                if (src != null)
                {
                    _iconImg.Source = src;
                    _fallback.Visibility = Visibility.Collapsed;
                    _iconHost.Background = Brushes.Transparent;
                }
                else
                {
                    _iconImg.Source = null;
                    _fallback.Visibility = Visibility.Visible;
                }
            }
            catch { }
        }

        private static string Initial(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            return name.Substring(0, 1).ToUpperInvariant();
        }

        // ---------------- 拖拽排序 ----------------
        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractive(e.OriginalSource as DependencyObject)) { _mayDrag = false; return; }
            _dragStart = e.GetPosition(this);
            _mayDrag = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_mayDrag || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - _dragStart.X) < 6 && Math.Abs(p.Y - _dragStart.Y) < 6) return;

            _mayDrag = false;
            // 不用 OLE 拖放（跨完整性会被 UIPI 拦），交给窗口自己做鼠标追踪排序
            _owner.BeginRowDrag(this, p);
            CaptureMouse();
        }

        private static bool IsInteractive(DependencyObject src)
        {
            while (src != null)
            {
                if (src is ButtonBase || src is System.Windows.Controls.Primitives.ButtonBase) return true;
                if (src is ToggleButton) return true;
                if (src is TextBox) return true;
                src = VisualTreeHelper.GetParent(src);
            }
            return false;
        }

        // ---------------- 右键菜单 ----------------
        private void ShowMenu(UIElement target)
        {
            var menu = new ContextMenu
            {
                PlacementTarget = target,
                Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
                FontFamily = Theme.FontText,
                FontSize = 12.5
            };

            menu.Items.Add(MenuItem(_entry.RunAsAdmin ? "改为「普通权限」启动" : "改为「管理员权限」启动", () =>
            {
                _entry.RunAsAdmin = !_entry.RunAsAdmin;
                Refresh();
                _owner.OnEntryChanged();
            }));
            menu.Items.Add(MenuItem(_entry.Minimized ? "开机启动：改为「正常显示」" : "开机启动：改为「最小化」", () =>
            {
                _entry.Minimized = !_entry.Minimized;
                Refresh();
                _owner.OnEntryChanged();
                _owner.RefreshTaskState();
            }));
            menu.Items.Add(MenuItem((_entry.HighPriority ? "✓ " : "   ") + "优先启动（0 延迟 + 高优先级）", () =>
            {
                _entry.HighPriority = !_entry.HighPriority;
                _owner.OnEntryChanged();
                _owner.RefreshTaskState();
            }));
            menu.Items.Add(MenuItem((_entry.SkipIfRunning ? "✓ " : "   ") + "已在运行则跳过", () =>
            {
                _entry.SkipIfRunning = !_entry.SkipIfRunning;
                _owner.OnEntryChanged();
                _owner.RefreshTaskState();
            }));
            menu.Items.Add(MenuItem(string.Format("启动延迟…（当前 {0:0.#} 秒）", _entry.DelayMs / 1000.0), () =>
            {
                _owner.EditDelay(_entry);
            }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem(_entry.AutoStart ? "取消开机自启" : "设为开机自启", () =>
            {
                _entry.AutoStart = !_entry.AutoStart;
                Refresh();
                _owner.OnEntryChanged();
                _owner.RebuildRows();
            }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem("立即启动", () => _owner.LaunchEntry(_entry, this)));
            menu.Items.Add(MenuItem("打开所在文件夹", () =>
            {
                try
                {
                    if (_entry.Exists)
                        System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + _entry.Target + "\"");
                }
                catch { }
            }));
            menu.Items.Add(MenuItem("编辑参数…", () => _owner.EditArguments(_entry)));
            menu.Items.Add(MenuItem("重命名…", () => _owner.RenameEntry(_entry)));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem("上移", () => _owner.MoveEntry(_entry, -1)));
            menu.Items.Add(MenuItem("下移", () => _owner.MoveEntry(_entry, 1)));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem("从列表移除", () => _owner.RemoveEntry(_entry)));

            menu.IsOpen = true;
        }

        private static MenuItem MenuItem(string text, Action action)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (s, e) => { try { action(); } catch (Exception ex) { Log.Warn(ex.Message); } };
            return mi;
        }
    }
}
