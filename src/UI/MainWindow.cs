using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using UACPass.Core;
using UACPass.Interop;

namespace UACPass.UI
{
    public class MainWindow : Window
    {
        public const string DragFormat = "UACPass.EntryId";

        private readonly AppConfig _cfg;
        private readonly string _exePath;

        private StackPanel _listHost;
        private ScrollViewer _listScroll;
        private Grid _cardRoot;
        private StackPanel _chipHost;
        private TextBlock _footHint;
        private Button _segItems;
        private Button _segSettings;
        private Grid _pageHost;
        private Grid _pageItems;
        private FrameworkElement _pageSettings;
        private Border _dropZone;
        private Border _indicator;
        private TextBlock _dropTitle;
        private TextBlock _h1;
        private TextBlock _subTitle;

        private int _registeredCount;

        /// <summary>托盘是否可用；不可用时「关闭最小化到托盘」自动失效，避免窗口叫不回来。</summary>
        public bool TrayAvailable { get; set; }
        private bool _reallyExit;
        private bool _queueRunning;

        public MainWindow(AppConfig cfg)
        {
            _cfg = cfg;

            // 唯一数据源：系统里的 \UACPass\App_* 任务
            try
            {
                var loaded = TaskService.LoadAll();
                loaded.Sort((a, b) => a.Order.CompareTo(b.Order));
                _cfg.Items.Clear();
                _cfg.Items.AddRange(loaded);
            }
            catch (Exception ex) { Log.Warn("读取任务失败：" + ex.Message); }
            _exePath = Assembly.GetExecutingAssembly().Location;


            Title = "UACPass";
            Width = 1000;
            Height = 664;
            MinWidth = 900;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Bg;
            FontFamily = Theme.FontText;
            Foreground = Theme.Text;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            // 不用 WPF 的 OLE 拖放：管理员进程与 explorer 完整性级别不同，OLE 会被 UIPI 拦截。
            // 改走 shell 的 WM_DROPFILES 通道（见 OnSourceInitialized / WndProc）。
            AllowDrop = false;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 44,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });

            try { Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Theme.ScrollBarStyle()); }
            catch { }

            // 关键：WPF 的 TextBox 默认 AllowDrop=true，会把 OLE 拖放目标装回去，
            // 于是 explorer 走 OLE 通道、被 UIPI 拦掉。这里统一关掉，确保只走 WM_DROPFILES。
            try
            {
                var noDrop = new Style(typeof(TextBox));
                noDrop.Setters.Add(new Setter(AllowDropProperty, false));
                Resources.Add(typeof(TextBox), noDrop);

                var noDropPwd = new Style(typeof(PasswordBox));
                noDropPwd.Setters.Add(new Setter(AllowDropProperty, false));
                Resources.Add(typeof(PasswordBox), noDropPwd);
            }
            catch { }

            Content = BuildRoot();

            SourceInitialized += OnSourceInitialized;
            StateChanged += OnStateChanged;
            InitApplyWatcher();
            Closing += OnClosing;

            Log.Added += OnLogAdded;
        }

        // ================= 骨架 =================

        private UIElement BuildRoot()
        {
            var root = new Grid();

            // 背景：浅灰 + 极淡的蓝紫光晕，模拟 Mica
            var bgLayer = new Border();
            var brush = new RadialGradientBrush
            {
                Center = new Point(0.78, -0.06),
                GradientOrigin = new Point(0.78, -0.06),
                RadiusX = 0.9,
                RadiusY = 0.7
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0x00, 0x67, 0xC0), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x67, 0xC0), 1));
            bgLayer.Background = brush;
            root.Children.Add(bgLayer);
            root.Background = Theme.Bg;

            var rows = new Grid();
            rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(rows);

            rows.Children.Add(BuildTitleBar());

            var body = new Grid { Margin = new Thickness(28, 4, 28, 16) };
            Grid.SetRow(body, 1);
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // head
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // chips
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // pages
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer
            rows.Children.Add(body);

            body.Children.Add(BuildHead());

            _chipHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid.SetRow(_chipHost, 1);
            body.Children.Add(_chipHost);

            _pageHost = new Grid();
            Grid.SetRow(_pageHost, 2);
            body.Children.Add(_pageHost);

            _pageItems = BuildItemsPage();
            _pageHost.Children.Add(_pageItems);

            body.Children.Add(BuildFooter());

            RebuildChips();
            RebuildRows();
            Dispatcher.BeginInvoke(new Action(RefreshTaskState),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            return root;
        }

        private UIElement BuildTitleBar()
        {
            var bar = new Grid();
            Grid.SetRow(bar, 0);

            var left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            left.Children.Add(BuildLogo());

            var title = Fx.T("UACPass", 12.5, FontWeights.SemiBold, Theme.Text);
            title.Margin = new Thickness(12, 0, 0, 0);
            left.Children.Add(title);

            var sub = Fx.T("— 静默提权启动器", 12.5, FontWeights.Normal, new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A)));
            sub.Margin = new Thickness(6, 0, 0, 0);
            left.Children.Add(sub);

            bar.Children.Add(left);

            var right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Height = 44
            };
            WindowChrome.SetIsHitTestVisibleInChrome(right, true);

            var min = Fx.WindowButton("M0,5 L10,5", false, (s, e) => WindowState = WindowState.Minimized);
            var max = Fx.WindowButton("M0.5,0.5 L9.5,0.5 L9.5,9.5 L0.5,9.5 Z", false, (s, e) =>
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            var close = Fx.WindowButton("M0,0 L10,10 M10,0 L0,10", true, (s, e) => Close());

            right.Children.Add(min);
            right.Children.Add(max);
            right.Children.Add(close);
            bar.Children.Add(right);

            return bar;
        }

        private static FrameworkElement BuildLogo()
        {
            var host = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = Theme.Gradient(Color.FromRgb(0x2B, 0x88, 0xD8), Color.FromRgb(0x00, 0x4E, 0x8C)),
                VerticalAlignment = VerticalAlignment.Center
            };
            host.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Color.FromRgb(0x00, 0x3C, 0x78),
                BlurRadius = 4,
                ShadowDepth = 1,
                Opacity = 0.45,
                Direction = 270
            };

            var canvas = new Canvas { Width = 22, Height = 22 };
            var shield = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M11,2.8 L18,6.2 V10.9 C18,14.9 15.1,17.8 11,19.2 C6.9,17.8 4,14.9 4,10.9 V6.2 Z"),
                Fill = Brushes.White,
                Stretch = Stretch.None,
                Width = 22,
                Height = 22
            };
            canvas.Children.Add(shield);

            var check = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M7.7,10.9 L10.2,13.4 L14.7,8.3"),
                Stroke = Theme.Accent,
                StrokeThickness = 2.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.None,
                Width = 22,
                Height = 22
            };
            canvas.Children.Add(check);

            host.Child = canvas;
            return host;
        }

        private UIElement BuildHead()
        {
            var grid = new Grid { Margin = new Thickness(0, 8, 0, 16) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            _h1 = Fx.T("开机自启", 26, FontWeights.SemiBold, Theme.Text, Theme.FontDisplay);
            _h1.Margin = new Thickness(-1, 0, 0, 0);
            _h1.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(_h1);
            _subTitle = Fx.T("写入任务计划程序后，开机由 Windows 直接拉起，不弹任何确认框", 12.5, FontWeights.Normal, Theme.Sub);
            _subTitle.Margin = new Thickness(0, 5, 0, 0);
            _subTitle.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(_subTitle);
            grid.Children.Add(left);

            // 分段控件
            var seg = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)),
                BorderBrush = Theme.LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            WindowChrome.SetIsHitTestVisibleInChrome(seg, true);

            var segHost = new StackPanel { Orientation = Orientation.Horizontal };
            _segItems = SegButton("启动项", true);
            _segSettings = SegButton("设置", false);
            _segItems.Click += (s, e) => ShowPage(true);
            _segSettings.Click += (s, e) => ShowPage(false);
            segHost.Children.Add(_segItems);
            segHost.Children.Add(_segSettings);
            seg.Child = segHost;

            Grid.SetColumn(seg, 1);
            grid.Children.Add(seg);

            return grid;
        }

        private Button SegButton(string text, bool active)
        {
            var b = new Button
            {
                Content = text,
                FontSize = 12.5,
                FontFamily = Theme.FontText,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = active ? Theme.Text : new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)),
                Background = active ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(14, 5, 14, 5),
                Cursor = Cursors.Hand,
                Focusable = false,
                Template = Fx.ButtonTmpl
            };
            if (active) b.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1, Opacity = 0.14, Direction = 270
            };
            return b;
        }

        public void ShowItemsPage() { ShowPage(true); }

        public void ShowSettingsPage() { ShowPage(false); }

        private void ShowPage(bool items)
        {
            Log.Info("ShowPage items=" + items + " host=" + (_pageHost == null ? "null" : _pageHost.Children.Count.ToString()));
            foreach (var b in new[] { _segItems, _segSettings })
            {
                bool active = (b == _segItems) == items;
                b.Background = active ? Brushes.White : Brushes.Transparent;
                b.Foreground = active ? Theme.Text : new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44));
                b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                b.Effect = active
                    ? new System.Windows.Media.Effects.DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1, Opacity = 0.14, Direction = 270 }
                    : null;
            }
            if (_pageSettings == null && !items)
            {
                _pageSettings = BuildSettingsPage();
                _pageHost.Children.Add(_pageSettings);
                Log.Info("设置页已构建，高度=" + _pageSettings.ActualHeight);
            }
            if (_h1 != null)
            {
                _h1.Text = items ? "开机自启" : "设置";
                _subTitle.Text = items
                    ? "写入任务计划程序后，开机由 Windows 直接拉起，不弹任何确认框"
                    : "提权通道、启动行为、配置文件位置都在这里";
            }
            _pageItems.Visibility = items ? Visibility.Visible : Visibility.Collapsed;
            if (_pageSettings != null)
                _pageSettings.Visibility = items ? Visibility.Collapsed : Visibility.Visible;
        }

        // ================= 启动项页 =================

        private Grid BuildItemsPage()
        {
            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 卡片：阴影层 + 内容层
            _cardRoot = new Grid();

            var shadow = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                Effect = Theme.CardShadow()
            };
            _cardRoot.Children.Add(shadow);

            var front = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                BorderBrush = Theme.LineBrush,
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            var stack = new Grid();
            _listScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 2, 0, 2)
            };
            _listHost = new StackPanel();
            _listScroll.Content = _listHost;
            stack.Children.Add(_listScroll);

            _indicator = new Border
            {
                Height = 2,
                Background = Theme.Accent,
                CornerRadius = new CornerRadius(1),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(14, 0, 14, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            stack.Children.Add(_indicator);
            Panel.SetZIndex(_indicator, 10);

            front.Child = stack;
            _cardRoot.Children.Add(front);

            Grid.SetRow(_cardRoot, 0);
            page.Children.Add(_cardRoot);

            // 拖放区
            _dropZone = BuildDropZone();
            Grid.SetRow(_dropZone, 1);
            page.Children.Add(_dropZone);

            return page;
        }

        private Border BuildDropZone()
        {
            var bd = new Border
            {
                Height = 74,
                Margin = new Thickness(0, 14, 0, 0),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0x6E, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0, 0, 0)),
                BorderThickness = new Thickness(1.5)
            };

            var dash = (RectangleGeometry)null;
            bd.BorderBrush = null;
            bd.BorderThickness = new Thickness(0);

            var visual = new Grid();
            var dashed = new System.Windows.Shapes.Rectangle
            {
                RadiusX = 9,
                RadiusY = 9,
                Stroke = new SolidColorBrush(Color.FromArgb(0x2E, 0, 0, 0)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection(new double[] { 3, 2 }),
                Fill = Brushes.Transparent
            };
            visual.Children.Add(dashed);

            var inner = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var plusDot = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0x1A, 0x00, 0x67, 0xC0))
            };
            var plusPen = new Pen(Theme.Accent, 1.6)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            plusDot.Child = Fx.Glyph("M5,0 L5,10 M0,5 L10,5", 11, 11, null, plusPen);
            inner.Children.Add(plusDot);

            var txt = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var line1 = new TextBlock { FontFamily = Theme.FontText, FontSize = 12.5, Foreground = Theme.Sub };
            line1.Inlines.Add(new System.Windows.Documents.Run("把 "));
            var b1 = new System.Windows.Documents.Run("exe") { FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent };
            line1.Inlines.Add(b1);
            line1.Inlines.Add(new System.Windows.Documents.Run(" 或 "));
            var b2 = new System.Windows.Documents.Run("快捷方式") { FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent };
            line1.Inlines.Add(b2);
            line1.Inlines.Add(new System.Windows.Documents.Run(" 拖到这里添加"));
            txt.Children.Add(line1);

            _dropTitle = new TextBlock
            {
                FontFamily = Theme.FontText,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)),
                Margin = new Thickness(0, 2, 0, 0),
                Text = "按住列表左侧 ⠿ 可拖拽调整启动顺序"
            };
            txt.Children.Add(_dropTitle);
            inner.Children.Add(txt);
            visual.Children.Add(inner);

            var pickBtn = Fx.Small("从运行中的程序添加", 30, 12);
            pickBtn.HorizontalAlignment = HorizontalAlignment.Right;
            pickBtn.VerticalAlignment = VerticalAlignment.Center;
            pickBtn.Margin = new Thickness(0, 0, 16, 0);
            pickBtn.Click += (s2, e2) => { e2.Handled = true; PickRunning(); };
            visual.Children.Add(pickBtn);

            bd.Child = visual;

            bd.MouseEnter += (s, e) =>
            {
                bd.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x00, 0x67, 0xC0));
                dashed.Stroke = Theme.Accent;
            };
            bd.MouseLeave += (s, e) =>
            {
                bd.Background = new SolidColorBrush(Color.FromArgb(0x6E, 0xFF, 0xFF, 0xFF));
                dashed.Stroke = new SolidColorBrush(Color.FromArgb(0x2E, 0, 0, 0));
            };
            bd.MouseLeftButtonUp += (s, e) => BrowseAdd();
            bd.Cursor = Cursors.Hand;

            return bd;
        }

        private UIElement BuildFooter()
        {
            var grid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(grid, 3);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footHint = Fx.T("", 11.5, FontWeights.Normal, new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x8E)));
            _footHint.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(_footHint);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            var openTask = Fx.Outline("任务计划", 34, 13);
            openTask.Margin = new Thickness(0, 0, 10, 0);
            openTask.Click += (s, e) => OpenTaskScheduler();

            var runAll = Fx.Outline("全部启动", 34, 13);
            runAll.Margin = new Thickness(0, 0, 10, 0);
            runAll.Click += (s, e) => RunQueue(false);

            var apply = Fx.Primary("应用配置", 34, 13);
            apply.Click += (s, e) => ApplyConfig();

            right.Children.Add(openTask);
            right.Children.Add(runAll);
            right.Children.Add(apply);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            return grid;
        }

        // ================= 列表 =================

        public void RebuildRows()
        {
            if (_listHost == null) return;
            _listHost.Children.Clear();

            if (_cfg.Items.Count == 0)
            {
                var empty = new StackPanel
                {
                    Margin = new Thickness(0, 54, 0, 54),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var t1 = Fx.T("还没有任何启动项", 14, FontWeights.SemiBold, Theme.Sub);
                t1.HorizontalAlignment = HorizontalAlignment.Center;
                var t2 = Fx.T("把 exe 或快捷方式拖进窗口，或点击下方虚线框选择文件", 12, FontWeights.Normal, Theme.Faint);
                t2.HorizontalAlignment = HorizontalAlignment.Center;
                t2.Margin = new Thickness(0, 6, 0, 0);
                empty.Children.Add(t1);
                empty.Children.Add(t2);
                _listHost.Children.Add(empty);
            }
            else
            {
                for (int i = 0; i < _cfg.Items.Count; i++)
                {
                    if (i > 0)
                    {
                        var line = Fx.HLine(Theme.LineSoft);
                        line.Margin = new Thickness(72, 0, 0, 0);
                        _listHost.Children.Add(line);
                    }
                    var row = new AppRow(_cfg.Items[i], this);
                    _listHost.Children.Add(row);
                }
            }

            UpdateFootHint();
        }

        private void UpdateFootHint()
        {
            if (_footHint == null) return;
            int auto = 0;
            foreach (var e in _cfg.Items) if (e.AutoStart) auto++;
            bool synced = auto == CountInSync();
            _footHint.Text = string.Format("共 {0} 项 · {1} 项开机自启 · {2}",
                _cfg.Items.Count, auto,
                synced ? "任务已同步，可直接关闭" : "有改动未应用");
        }

        private void RebuildChips()
        {
            if (_chipHost == null) return;
            _chipHost.Children.Clear();

            int want = 0, okCount = 0;
            foreach (var it in _cfg.Items)
            {
                if (!it.AutoStart || !it.Exists) continue;
                want++;
                if (TaskService.IsUpToDate(it)) okCount++;
            }

            bool synced = want == okCount;
            var taskChip = Fx.Chip(Fx.Dot(synced ? Theme.GreenColor : Theme.AmberColor),
                synced ? string.Format("{0} 个任务已就绪", want) : string.Format("待应用（已同步 {0} / 需要 {1}）", okCount, want),
                synced ? "开机自动静默启动" : "点此应用");
            taskChip.Cursor = Cursors.Hand;
            taskChip.MouseLeftButtonUp += (s, e) => ApplyConfig();
            _chipHost.Children.Add(taskChip);

            var modeChip = Fx.Chip(Fx.Dot(Theme.AccentColor),
                string.Format("{0} / {1} 项开机启动", want, _cfg.Items.Count), null);
            _chipHost.Children.Add(modeChip);
        }

        // ================= 应用配置 =================

        /// <summary>
        /// 把当前列表写进任务计划程序。这是唯一需要管理员权限的动作：
        /// 之后所有开机启动都由 Windows 自己完成，UACPass 关掉也不影响。
        /// </summary>
        public void ApplyConfig()
        {
            FlushSave();

            if (CountInSync() == CountAutoStart() && CountAutoStart() > 0)
            {
                RefreshTaskState();
                Toast("任务已经是最新，无需重复应用");
                return;
            }

            var r = MessageBox.Show(this,
                "即将把当前列表写入任务计划程序。\n\n" +
                "系统会弹一次 UAC 确认框，点「是」即可。\n" +
                "写完之后 UACPass 就可以关掉——开机时由 Windows 直接启动这些程序，不再需要它。",
                "UACPass · 应用配置",
                MessageBoxButton.OKCancel, MessageBoxImage.Information);

            if (r != MessageBoxResult.OK) return;

            try
            {
                if (File.Exists(Program.ApplyResultFile)) File.Delete(Program.ApplyResultFile);
            }
            catch { }

            string payload;
            try { payload = ConfigStore.WritePayload(_cfg.Items); }
            catch (Exception ex) { Toast("准备数据失败：" + ex.Message, true); return; }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    _exePath, "--apply \"" + payload + "\"")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = Path.GetDirectoryName(_exePath)
                });
            }
            catch (Exception ex)
            {
                Toast("授权被取消：" + ex.Message, true);
                return;
            }

            Toast("正在写入任务…");
            _applyTries = 0;
            _applyTimer.Stop();
            _applyTimer.Start();
        }

        private int _applyTries;
        private DispatcherTimer _applyTimer;

        private void InitApplyWatcher()
        {
            _applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _applyTimer.Tick += (s, e) =>
            {
                _applyTries++;
                bool done = false;
                string result = null;

                try
                {
                    if (File.Exists(Program.ApplyResultFile))
                    {
                        result = File.ReadAllText(Program.ApplyResultFile, Encoding.UTF8).Trim();
                        done = true;
                    }
                }
                catch { }

                if (!done && _applyTries < 20) return;

                _applyTimer.Stop();
                RefreshTaskState();

                if (result != null && result.StartsWith("OK"))
                    Toast("已应用：" + result.Substring(3) + " 个启动项");
                else if (result != null)
                    Toast("应用失败：" + result.Substring(4), true);
                else
                    Toast("没有收到应用结果，请检查是否点了「是」", true);
            };
        }

        private int CountAutoStart()
        {
            int n = 0;
            foreach (var e in _cfg.Items) if (e.AutoStart && e.Exists) n++;
            return n;
        }

        private int CountInSync()
        {
            int n = 0;
            foreach (var e in _cfg.Items)
                if (e.AutoStart && e.Exists && TaskService.IsUpToDate(e)) n++;
            return n;
        }

        public void RefreshTaskState()
        {
            _registeredCount = TaskService.CountRegistered();
            RebuildChips();
            UpdateFootHint();
        }

        // ================= 交互 =================

        public void OnEntryChanged()
        {
            SaveSoon();
            RebuildChips();
            UpdateFootHint();
        }

        private void SaveSoon()
        {
            // 配置不再落盘：数据以系统任务为准，改动只在内存里，点「应用配置」时才写回任务
        }

        public void FlushSave()
        {
        }

        public void LaunchEntry(AppEntry entry, FrameworkElement anchor)
        {
            FlushSave();

            if (!entry.Exists) { Toast("目标不存在：" + entry.Target, true); return; }

            if (!TaskService.IsRegistered(entry))
            {
                Toast("这一项还没写入任务计划程序，先点「应用配置」", true);
                ApplyConfig();
                return;
            }

            string msg;
            if (TaskService.RunTask(entry, out msg)) Toast("已启动 " + entry.Name);
            else Toast("启动失败：" + msg, true);
        }

        private static bool RunOne(AppEntry e)
        {
            string msg;
            bool ok = TaskService.RunTask(e, out msg);
            if (!ok) Log.Warn("启动失败 " + e.Name + "：" + msg);
            return ok;
        }

        public void RunQueue(bool fromLogon)
        {
            if (_queueRunning) { Toast("启动队列正在执行中"); return; }
            var list = new List<AppEntry>();
            foreach (var e in _cfg.Items) if (e.AutoStart) list.Add(e);
            if (list.Count == 0) { Toast("没有勾选开机自启的项目"); return; }

            _queueRunning = true;
            Log.Info("开始执行启动队列，共 " + list.Count + " 项" + (fromLogon ? "（登录触发）" : "（手动）"));
            StepQueue(list, 0);
        }

        private void StepQueue(List<AppEntry> list, int index)
        {
            if (index >= list.Count)
            {
                _queueRunning = false;
                Log.Info("队列执行完毕");
                Toast("队列执行完毕");
                return;
            }

            var entry = list[index];
            if (TaskService.IsRegistered(entry)) RunOne(entry);
            else Log.Warn("队列跳过 " + entry.Name + "：尚未写入任务计划程序");

            int delay = entry.DelayMs;
            if (delay < 150) delay = 150;
            if (delay > 60000) delay = 60000;

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                StepQueue(list, index + 1);
            };
            timer.Start();
        }

        public void RemoveEntry(AppEntry entry)
        {
            _cfg.Items.Remove(entry);
            RebuildRows();
            OnEntryChanged();
            Log.Info("已移除 " + entry.Name);
        }

        public void MoveEntry(AppEntry entry, int delta)
        {
            int i = _cfg.Items.IndexOf(entry);
            int j = i + delta;
            if (i < 0 || j < 0 || j >= _cfg.Items.Count) return;
            _cfg.Items.RemoveAt(i);
            _cfg.Items.Insert(j, entry);
            RebuildRows();
            OnEntryChanged();
        }

        public void RenameEntry(AppEntry entry)
        {
            string v = InputDialog.Show(this, "重命名", "显示名称", entry.Name);
            if (v == null) return;
            entry.Name = v.Trim();
            entry.NotifyAll();
            RebuildRows();
            OnEntryChanged();
        }

        public void EditDelay(AppEntry entry)
        {
            string v = InputDialog.Show(this, "启动延迟",
                "登录后等多少秒再启动（0–600）", (entry.DelayMs / 1000.0).ToString("0.#"));
            if (v == null) return;

            double sec;
            if (!double.TryParse(v.Trim(), out sec)) { Toast("请输入数字", true); return; }
            if (sec < 0) sec = 0;
            if (sec > 600) sec = 600;

            entry.DelayMs = (int)Math.Round(sec * 1000);
            OnEntryChanged();
            RefreshTaskState();
            Toast(string.Format("{0} 的启动延迟已设为 {1:0.#} 秒", entry.Name, sec));
        }

        public void EditArguments(AppEntry entry)
        {
            string v = InputDialog.Show(this, "编辑启动参数", "命令行参数（可留空）", entry.Arguments ?? "");
            if (v == null) return;
            entry.Arguments = v;
            OnEntryChanged();
            Toast("参数已更新");
        }

        // ================= 拖放（文件） =================

        /// <summary>接收来自 shell 的 WM_DROPFILES（管理员进程也能收到）。</summary>
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == (int)Native.WM_DROPFILES)
            {
                try
                {
                    var files = new List<string>();
                    uint count = Native.DragQueryFile(wParam, 0xFFFFFFFF, null, 0);
                    for (uint i = 0; i < count; i++)
                    {
                        uint len = Native.DragQueryFile(wParam, i, null, 0);
                        if (len == 0) continue;
                        var sb = new System.Text.StringBuilder((int)len + 2);
                        if (Native.DragQueryFile(wParam, i, sb, (uint)sb.Capacity) > 0)
                            files.Add(sb.ToString());
                    }
                    Native.DragFinish(wParam);
                    if (files.Count > 0) AddPaths(files);
                }
                catch (Exception ex) { Log.Warn("接收拖放文件失败：" + ex.Message); }
                handled = true;
            }
            return IntPtr.Zero;
        }

        // ================= 拖拽排序（窗口级鼠标追踪，不依赖 OLE） =================

        private AppRow _dragRow;
        private bool _dragArmed;
        private Point _dragOrigin;

        public void BeginRowDrag(AppRow row, Point origin)
        {
            _dragRow = row;
            _dragArmed = true;
            _dragOrigin = origin;
        }

        public void UpdateRowDrag(Point windowPoint)
        {
            if (!_dragArmed || _dragRow == null) return;

            var p = TranslatePoint(windowPoint, _listHost);
            if (Math.Abs(p.Y - _dragOrigin.Y) < 6 && Math.Abs(p.X - _dragOrigin.X) < 6) return;

            _indicatorMarginY = p.Y;
            int idx = (int)Math.Round(p.Y / (AppRow.RowHeight + 1.0));
            if (idx < 0) idx = 0;
            if (idx > _cfg.Items.Count) idx = _cfg.Items.Count;
            _indicator.Margin = new Thickness(14, idx * (AppRow.RowHeight + 1.0) + 2, 14, 0);
            _indicator.Visibility = Visibility.Visible;
            _dragRow.Opacity = 0.55;
        }

        public void EndRowDrag()
        {
            if (!_dragArmed) return;
            _dragArmed = false;
            if (_dragRow != null) _dragRow.Opacity = 1.0;
            _indicator.Visibility = Visibility.Collapsed;

            if (_dragRow != null && _indicatorMarginY >= 0)
            {
                int target = (int)Math.Round(_indicatorMarginY / (AppRow.RowHeight + 1.0));
                MoveById(_dragRow.Entry.Id, target);
            }
            _dragRow = null;
            _indicatorMarginY = -1;
        }

        private double _indicatorMarginY = -1;

        private void MoveById(string id, int targetIndex)
        {
            int from = -1;
            for (int i = 0; i < _cfg.Items.Count; i++)
                if (_cfg.Items[i].Id == id) { from = i; break; }
            if (from < 0) return;

            if (targetIndex > from) targetIndex--;
            if (targetIndex < 0) targetIndex = 0;
            if (targetIndex >= _cfg.Items.Count) targetIndex = _cfg.Items.Count - 1;
            if (targetIndex == from) return;

            var item = _cfg.Items[from];
            _cfg.Items.RemoveAt(from);
            _cfg.Items.Insert(targetIndex, item);
            RebuildRows();
            OnEntryChanged();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragArmed) UpdateRowDrag(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_dragArmed) EndRowDrag();
        }

        public void OpenProcessPicker() { PickRunning(); }

        private void PickRunning()
        {
            try
            {
                var picked = ProcessChooser.Show(this);
                if (picked != null && picked.Count > 0) AddPaths(picked);
            }
            catch (Exception ex) { Log.Error("打开进程选择器失败：" + ex.Message); Toast("打开失败：" + ex.Message, true); }
        }

        private void BrowseAdd()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择要添加的程序",
                Filter = "程序与快捷方式|*.exe;*.lnk;*.bat;*.cmd;*.msi;*.ps1|所有文件|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == true) AddPaths(dlg.FileNames);
        }

        public void AddPaths(IEnumerable<string> paths)
        {
            int added = 0;
            foreach (var p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                string target, args, workDir;
                if (!ShortcutResolver.TryResolve(p, out target, out args, out workDir))
                {
                    target = p; args = ""; workDir = "";
                }
                if (string.IsNullOrEmpty(target)) continue;

                bool dup = false;
                foreach (var e in _cfg.Items)
                    if (string.Equals(e.Target, target, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (dup) continue;

                var name = ShortcutResolver.GuessName(Path.GetExtension(p).ToLowerInvariant() == ".lnk" ? target : p);
                _cfg.Items.Add(AppEntry.Create(target, name, args, workDir));
                added++;
            }

            if (added > 0)
            {
                RebuildRows();
                OnEntryChanged();
                Toast("已添加 " + added + " 项");
                Log.Info("新增 " + added + " 个启动项");
            }
            else
            {
                Toast("没有新增项目（重复或无法解析）", true);
            }
        }

        // ================= 计划任务 =================

        public void RegisterTask()
        {
            ApplyConfig();
        }

        private void OpenTaskScheduler()
        {
            try { System.Diagnostics.Process.Start("taskschd.msc"); }
            catch (Exception ex) { Toast("打开任务计划程序失败：" + ex.Message, true); }
        }

        // ================= 设置页 =================

        private FrameworkElement BuildSettingsPage()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var host = new StackPanel { Margin = new Thickness(0, 4, 10, 6) };

            // 任务计划
            var g1 = SettingsCard("开机启动", "每个程序对应一个计划任务，由 Windows 在登录时直接拉起", host);

            g1.Children.Add(SettingsRow("已注册任务",
                string.Format("当前列表需要 {0} 个，已同步 {1} 个", CountAutoStart(), CountInSync()),
                CountAutoStart() == CountInSync() ? "已同步" : "待应用",
                () => ApplyConfig(), "应用配置"));
            g1.Children.Add(Fx.HLine(Theme.LineSoft));

            g1.Children.Add(SettingsRow("立即启动全部",
                "按当前列表逐个触发任务，不需要 UACPass 常驻",
                null, () => RunQueue(false), "全部启动"));
            g1.Children.Add(Fx.HLine(Theme.LineSoft));

            g1.Children.Add(SettingsRow("打开任务计划程序",
                "\\UACPass\\App_xxxxxxxx（可在这里核对「使用最高权限运行」）",
                null, () => OpenTaskScheduler(), "打开"));
            g1.Children.Add(Fx.HLine(Theme.LineSoft));

            g1.Children.Add(SettingsRow("清除所有任务",
                "把 UACPass 写进系统的启动任务全部删掉，卸载前执行",
                null, () =>
                {
                    var r = MessageBox.Show(this, "确定删除所有由 UACPass 创建的计划任务吗？\n\n删除后开机不会再自动启动这些程序。",
                        "清除任务", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                    if (r != MessageBoxResult.OK) return;

                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_exePath, "--apply-clear")
                        {
                            UseShellExecute = true,
                            Verb = "runas",
                            WorkingDirectory = Path.GetDirectoryName(_exePath)
                        });
                    }
                    catch (Exception ex) { Toast("取消或失败：" + ex.Message, true); return; }

                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                    int n = 0;
                    t.Tick += (s2, e2) =>
                    {
                        if (++n > 6) { t.Stop(); RefreshTaskState(); return; }
                        if (TaskService.CountRegistered() == 0) { t.Stop(); RefreshTaskState(); Toast("任务已清空"); }
                    };
                    t.Start();
                }, "清除"));

            // 数据
            var g3 = SettingsCard("数据与日志", "启动项只存在系统任务里，本程序不另存配置文件", host);
            g3.Children.Add(SettingsRow("运行日志", Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath) ?? "", "logs"), null, () =>
            {
                try
                {
                    string dir = Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath) ?? "", "logs");
                    Directory.CreateDirectory(dir);
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch { }
            }, "打开"));

            var about = new TextBlock
            {
                Text = "UACPass 1.0 · 单文件绿色版 · 不写注册表、不做资源管理器扩展",
                FontFamily = Theme.FontText,
                FontSize = 11,
                Foreground = Theme.Faint,
                Margin = new Thickness(2, 14, 0, 0)
            };
            host.Children.Add(about);

            scroll.Content = host;
            return scroll;
        }

        private string _stringDummy = "";

        /// <summary>返回卡片内容区，标题与卡片本体已加入 host。</summary>
        private StackPanel SettingsCard(string title, string subtitle, Panel host)
        {
            var outer = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            var head = new StackPanel { Margin = new Thickness(2, 0, 0, 8) };
            head.Children.Add(Fx.T(title, 13, FontWeights.SemiBold, Theme.Text));
            if (!string.IsNullOrEmpty(subtitle))
            {
                var s = Fx.T(subtitle, 11.5, FontWeights.Normal, Theme.Muted);
                s.Margin = new Thickness(0, 2, 0, 0);
                head.Children.Add(s);
            }
            outer.Children.Add(head);

            var inner = new StackPanel();
            var card = Fx.Card(inner, 9, new Thickness(0), Brushes.White);
            outer.Children.Add(card);
            host.Children.Add(outer);
            return inner;
        }

        private FrameworkElement SettingsRow(string title, string detail, string status, Action action, string button)
        {
            var grid = new Grid { Height = 62, Margin = new Thickness(16, 0, 14, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var t = Fx.T(title, 13, FontWeights.SemiBold, Theme.Text);
            t.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(t);
            if (!string.IsNullOrEmpty(detail))
            {
                var d = Fx.T(detail, 11, FontWeights.Normal, Theme.Muted, Theme.FontMono);
                d.Margin = new Thickness(0, 3, 0, 0);
                d.MaxWidth = 560;
                d.HorizontalAlignment = HorizontalAlignment.Left;
                left.Children.Add(d);
            }
            grid.Children.Add(left);

            var right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!string.IsNullOrEmpty(status))
            {
                var s = Fx.T(status, 11.5, FontWeights.SemiBold,
                    status.Contains("未") || status.Contains("失败") || status.Contains("离线")
                        ? Theme.Amber : Theme.Green);
                s.Margin = new Thickness(0, 0, 12, 0);
                right.Children.Add(s);
            }
            var b = Fx.Small(button, 28, 12);
            b.Click += (s, e) => action();
            right.Children.Add(b);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            return grid;
        }

        private class SettingsCardHost : StackPanel
        {
        }
        // ================= 窗口事件 =================

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int round = Native.DWMWCP_ROUND;
                Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch { }

            // 关键：本进程以管理员身份（High IL）运行，而资源管理器是 Medium IL。
            // 不显式放行，Windows 的 UIPI 会拦掉拖放，光标变成禁止符。
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_DROPFILES, Native.MSGFLT_ALLOW, IntPtr.Zero);
                Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_COPYDATA, Native.MSGFLT_ALLOW, IntPtr.Zero);
                Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_COPYGLOBALDATA, Native.MSGFLT_ALLOW, IntPtr.Zero);
                Native.DragAcceptFiles(hwnd, true);
                var src = HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(WndProc);
                Log.Info("拖放通道已放行（WM_DROPFILES / WM_COPYDATA / WM_COPYGLOBALDATA）");
            }
            catch (Exception ex)
            {
                Log.Warn("放行拖放通道失败：" + ex.Message);
            }
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                Padding = new Thickness(
                    SystemParameters.WindowResizeBorderThickness.Left,
                    SystemParameters.WindowResizeBorderThickness.Top,
                    SystemParameters.WindowResizeBorderThickness.Right,
                    SystemParameters.WindowResizeBorderThickness.Bottom);
            }
            else Padding = new Thickness(0);
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (CountInSync() != CountAutoStart())
            {
                var r = MessageBox.Show(this,
                    "列表里有改动还没写入任务计划程序。\n\n" +
                    "直接关闭的话，这些改动不会生效。\n\n要现在应用吗？",
                    "UACPass", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

                if (r == MessageBoxResult.Cancel) { e.Cancel = true; return; }
                if (r == MessageBoxResult.Yes) { e.Cancel = true; ApplyConfig(); return; }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            try
            {
                if (Application.Current != null) Application.Current.Shutdown();
            }
            catch { }
        }

        public void AllowRealExit()
        {
            _reallyExit = true;
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
        }

        private void OnLogAdded(LogEntry entry)
        {
            // 预留：日志面板
        }

        // ================= 轻提示 =================

        private Border _toast;
        private DispatcherTimer _toastTimer;

        public void Toast(string text, bool isError = false)
        {
            try
            {
                if (_toast == null)
                {
                    _toast = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(16, 10, 16, 10),
                        Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1F, 0x1F, 0x1F)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 74),
                        IsHitTestVisible = false,
                        Effect = new System.Windows.Media.Effects.DropShadowEffect
                        { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.28, Direction = 270 }
                    };
                    _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
                    _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast.Visibility = Visibility.Collapsed; };
                }

                _toast.Child = new TextBlock
                {
                    Text = text,
                    FontFamily = Theme.FontText,
                    FontSize = 12.5,
                    Foreground = isError ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB4, 0xA9)) : Brushes.White
                };

                if (!((Grid)Content).Children.Contains(_toast)) ((Grid)Content).Children.Add(_toast);
                _toast.Visibility = Visibility.Visible;
                _toastTimer.Stop();
                _toastTimer.Start();
            }
            catch { }
        }
    }
}
