using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UACPass.UI
{
    /// <summary>单行输入对话框（重命名 / 编辑参数）。</summary>
    public class InputDialog : Window
    {
        private readonly TextBox _box;
        private string _result;

        private InputDialog(string title, string label, string initial)
        {
            Title = title;
            Width = 420;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Bg;
            FontFamily = Theme.FontText;
            ShowInTaskbar = false;

            var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };

            root.Children.Add(Fx.T(label, 12.5, FontWeights.SemiBold, Theme.Sub));

            _box = new TextBox
            {
                Text = initial ?? "",
                FontSize = 13,
                FontFamily = Theme.FontText,
                Height = 32,
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                BorderBrush = Theme.LineBrush,
                Background = Brushes.White
            };
            _box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { _result = _box.Text; DialogResult = true; }
                else if (e.Key == Key.Escape) { DialogResult = false; }
            };
            root.Children.Add(_box);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            var cancel = Fx.Outline("取消", 32, 12.5);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            cancel.Click += (s, e) => DialogResult = false;
            var ok = Fx.Primary("确定", 32, 12.5);
            ok.Click += (s, e) => { _result = _box.Text; DialogResult = true; };
            btnRow.Children.Add(cancel);
            btnRow.Children.Add(ok);
            root.Children.Add(btnRow);

            Content = root;
            Loaded += (s, e) => { _box.Focus(); _box.SelectAll(); };
        }

        public static string Show(Window owner, string title, string label, string initial)
        {
            var dlg = new InputDialog(title, label, initial);
            if (owner != null && owner.IsVisible) dlg.Owner = owner;
            return dlg.ShowDialog() == true ? dlg._result : null;
        }
    }

}
