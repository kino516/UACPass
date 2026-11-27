using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace UACPass.UI
{
    /// <summary>控件工厂与轻量自定义控件。</summary>
    public static class Fx
    {
        public const string XmlNs =
            "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

        // ---------- 文本 ----------
        public static TextBlock T(string text, double size, FontWeight weight, Brush fg)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = weight,
                Foreground = fg,
                FontFamily = Theme.FontText,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock T(string text, double size, FontWeight weight, Brush fg, FontFamily family)
        {
            var t = T(text, size, weight, fg);
            t.FontFamily = family;
            return t;
        }

        // ---------- 图标 ----------
        public static Path Glyph(string data, double size, Brush fill)
        {
            var p = new Path
            {
                Data = Geometry.Parse(data),
                Fill = fill,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            return p;
        }

        public static Path Glyph(string data, double w, double h, Brush fill, Pen stroke)
        {
            var p = new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke != null ? stroke.Brush : null,
                StrokeThickness = stroke != null ? stroke.Thickness : 0,
                Fill = fill,
                Stretch = Stretch.Uniform,
                Width = w,
                Height = h,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return p;
        }

        // ---------- 卡片（阴影与内容分离，避免文字被 Effect 糊掉） ----------
        public static Grid Card(UIElement content, double radius, Thickness padding, Brush bg)
        {
            var root = new Grid();
            var back = new Border
            {
                CornerRadius = new CornerRadius(radius),
                Background = bg ?? Theme.Card,
                Effect = Theme.CardShadow()
            };
            var front = new Border
            {
                CornerRadius = new CornerRadius(radius),
                Background = bg ?? Theme.Card,
                BorderBrush = Theme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = padding,
                ClipToBounds = true
            };
            if (content != null) front.Child = content;
            root.Children.Add(back);
            root.Children.Add(front);
            return root;
        }

        // ---------- 按钮 ----------
        private static readonly string ButtonTemplate = @"
<ControlTemplate TargetType='Button' " + XmlNs + @">
  <Border x:Name='bd' CornerRadius='6'
          Background='{TemplateBinding Background}'
          BorderBrush='{TemplateBinding BorderBrush}'
          BorderThickness='{TemplateBinding BorderThickness}'
          SnapsToDevicePixels='True'>
    <ContentPresenter x:Name='cp' HorizontalAlignment='Center' VerticalAlignment='Center'
                      Margin='{TemplateBinding Padding}'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter TargetName='bd' Property='Opacity' Value='0.86'/>
    </Trigger>
    <Trigger Property='IsPressed' Value='True'>
      <Setter TargetName='bd' Property='Opacity' Value='0.72'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter TargetName='bd' Property='Opacity' Value='0.45'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";

        private static ControlTemplate _buttonTemplateCache;

        public static ControlTemplate ButtonTmpl
        {
            get
            {
                if (_buttonTemplateCache == null)
                    _buttonTemplateCache = (ControlTemplate)XamlReader.Parse(ButtonTemplate);
                return _buttonTemplateCache;
            }
        }

        public static Button Primary(string text, double height = 34, double fontSize = 13)
        {
            var b = new Button
            {
                Content = text,
                Height = height,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                FontFamily = Theme.FontText,
                Foreground = Brushes.White,
                Background = Theme.Accent,
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 0, 18, 0),
                Cursor = Cursors.Hand,
                Template = ButtonTmpl,
                Focusable = false
            };
            return b;
        }

        public static Button Outline(string text, double height = 34, double fontSize = 13)
        {
            var b = new Button
            {
                Content = text,
                Height = height,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                FontFamily = Theme.FontText,
                Foreground = Theme.Text,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 0, 0, 0)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 0, 16, 0),
                Cursor = Cursors.Hand,
                Template = ButtonTmpl,
                Focusable = false
            };
            return b;
        }

        public static Button Small(string text, double height = 30, double fontSize = 12.5)
        {
            return Outline(text, height, fontSize);
        }

        // ---------- 窗口按钮 ----------
        public static Border WindowButton(string glyph, bool isClose, MouseButtonEventHandler onClick)
        {
            var bd = new Border
            {
                Width = 46,
                Height = 44,
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var icon = Glyph(glyph, 10, 10, null, null);
            icon.Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44));
            icon.StrokeThickness = 1;
            icon.Fill = null;
            icon.SnapsToDevicePixels = true;
            bd.Child = icon;

            bd.MouseEnter += (s, e) =>
            {
                bd.Background = isClose ? new SolidColorBrush(Theme.CloseHover) : new SolidColorBrush(Color.FromArgb(0x12, 0, 0, 0));
                if (isClose) icon.Stroke = Brushes.White;
            };
            bd.MouseLeave += (s, e) =>
            {
                bd.Background = Brushes.Transparent;
                if (isClose) icon.Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44));
            };
            if (onClick != null) bd.MouseLeftButtonUp += onClick;
            return bd;
        }

        // ---------- Chip ----------
        public static Border Chip(FrameworkElement dot, string bold, string light)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (dot != null)
            {
                dot.Margin = new Thickness(0, 0, 7, 0);
                sp.Children.Add(dot);
            }
            sp.Children.Add(T(bold, 12, FontWeights.SemiBold, Theme.Text));
            if (!string.IsNullOrEmpty(light))
            {
                var t = T(light, 11.5, FontWeights.Normal, Theme.Muted);
                t.Margin = new Thickness(6, 0, 0, 0);
                sp.Children.Add(t);
            }

            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)),
                BorderBrush = Theme.LineBrush,
                BorderThickness = new Thickness(1),
                // 用固定胶囊高度而不是一个大到离谱的半径：WPF 不会自动收敛 CornerRadius，
                // 超过高度一半会画出畸形的椭圆角。
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 0),
                Child = sp
            };
        }

        public static Ellipse Dot(Color color)
        {
            return new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        // ---------- 分割线 ----------
        public static Border HLine(Brush brush)
        {
            return new Border { Height = 1, Background = brush ?? Theme.LineBrush, SnapsToDevicePixels = true };
        }
    }

    /// <summary>Fluent 开关。</summary>
    public class ToggleSwitch : ToggleButton
    {
        private static ControlTemplate _tmpl;

        private static readonly string Tmpl = @"
<ControlTemplate TargetType='ToggleButton' " + Fx.XmlNs + @">
  <Grid Width='40' Height='20' Background='Transparent'>
    <Border x:Name='track' CornerRadius='10' Background='#46000000'/>
    <Ellipse x:Name='knob' Width='12' Height='12' Fill='White'
             HorizontalAlignment='Left' Margin='4,0,0,0'>
      <Ellipse.RenderTransform>
        <TranslateTransform X='0'/>
      </Ellipse.RenderTransform>
    </Ellipse>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='track' Property='Background' Value='#0067C0'/>
      <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
      <Setter TargetName='knob' Property='Margin' Value='0,0,4,0'/>
    </Trigger>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter TargetName='track' Property='Opacity' Value='0.88'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter TargetName='track' Property='Opacity' Value='0.4'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";

        public ToggleSwitch()
        {
            if (_tmpl == null) _tmpl = (ControlTemplate)XamlReader.Parse(Tmpl);
            Template = _tmpl;
            Width = 40;
            Height = 20;
            Focusable = false;
            Cursor = Cursors.Hand;
            IsChecked = false;
        }
    }

    /// <summary>可拖动的行抓手（点阵）。</summary>
    public class GripHandle : FrameworkElement
    {
        public static readonly DependencyProperty DotBrushProperty =
            DependencyProperty.Register("DotBrush", typeof(Brush), typeof(GripHandle),
                new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush DotBrush
        {
            get { return (Brush)GetValue(DotBrushProperty); }
            set { SetValue(DotBrushProperty, value); }
        }

        public GripHandle()
        {
            Width = 10;
            Height = 14;
            Cursor = Cursors.SizeNS;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var brush = DotBrush ?? Brushes.Black;
            double r = 1.4;
            for (int col = 0; col < 2; col++)
            {
                for (int row = 0; row < 3; row++)
                {
                    double x = col * 5 + 2.2;
                    double y = row * 5 + 2.2;
                    dc.DrawEllipse(brush, null, new Point(x, y), r, r);
                }
            }
        }
    }
}
