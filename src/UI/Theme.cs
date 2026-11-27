using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Markup;

namespace UACPass.UI
{
    /// <summary>Fluent 11 视觉令牌。</summary>
    public static class Theme
    {
        // 基础色
        public static readonly Color BgColor = Color.FromRgb(0xF3, 0xF3, 0xF3);
        public static readonly Color CardColor = Color.FromRgb(0xFF, 0xFF, 0xFF);
        public static readonly Color TextColor = Color.FromRgb(0x1A, 0x1A, 0x1A);
        public static readonly Color SubColor = Color.FromRgb(0x60, 0x60, 0x60);
        public static readonly Color MutedColor = Color.FromRgb(0x8B, 0x8B, 0x8B);
        public static readonly Color FaintColor = Color.FromRgb(0xA8, 0xA8, 0xA8);
        public static readonly Color AccentColor = Color.FromRgb(0x00, 0x67, 0xC0);
        public static readonly Color AccentDeep = Color.FromRgb(0x00, 0x5F, 0xB8);
        public static readonly Color AccentSoft = Color.FromRgb(0xE8, 0xF1, 0xFB);
        public static readonly Color GreenColor = Color.FromRgb(0x0F, 0x9D, 0x58);
        public static readonly Color AmberColor = Color.FromRgb(0xB4, 0x7B, 0x00);
        public static readonly Color RedColor = Color.FromRgb(0xC4, 0x2B, 0x1C);
        public static readonly Color CloseHover = Color.FromRgb(0xC4, 0x2B, 0x1C);

        public static readonly Brush Bg = Freeze(new SolidColorBrush(BgColor));
        public static readonly Brush Card = Freeze(new SolidColorBrush(CardColor));
        public static readonly Brush Text = Freeze(new SolidColorBrush(TextColor));
        public static readonly Brush Sub = Freeze(new SolidColorBrush(SubColor));
        public static readonly Brush Muted = Freeze(new SolidColorBrush(MutedColor));
        public static readonly Brush Faint = Freeze(new SolidColorBrush(FaintColor));
        public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
        public static readonly Brush AccentSoftBrush = Freeze(new SolidColorBrush(AccentSoft));
        public static readonly Brush Green = Freeze(new SolidColorBrush(GreenColor));
        public static readonly Brush Amber = Freeze(new SolidColorBrush(AmberColor));
        public static readonly Brush Red = Freeze(new SolidColorBrush(RedColor));
        public static readonly Brush LineBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x0F, 0, 0, 0)));
        public static readonly Brush LineSoft = Freeze(new SolidColorBrush(Color.FromArgb(0x0A, 0, 0, 0)));
        public static readonly Brush HoverFill = Freeze(new SolidColorBrush(Color.FromArgb(0x0A, 0x00, 0x67, 0xC0)));
        public static readonly Brush PressFill = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0x00, 0x67, 0xC0)));
        public static readonly Brush ToggleOff = Freeze(new SolidColorBrush(Color.FromArgb(0x46, 0x00, 0x00, 0x00)));
        public static readonly Brush WindowChromeFill = Freeze(new SolidColorBrush(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF)));

        // 字体
        public static readonly FontFamily FontText =
            new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        public static readonly FontFamily FontDisplay =
            new FontFamily("Segoe UI Variable Display, Segoe UI Semibold, Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily FontMono =
            new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

        public static Brush Freeze(Brush b)
        {
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public static Brush BrushOf(Color c)
        {
            return Freeze(new SolidColorBrush(c));
        }

        /// <summary>从 #RRGGBB 生成一个柔和的渐变图标底色对。</summary>
        public static LinearGradientBrush Gradient(Color from, Color to, double angle = 150)
        {
            var b = new LinearGradientBrush(from, to, angle);
            b.Freeze();
            return b;
        }

        public static DropShadowEffect CardShadow()
        {
            return new DropShadowEffect
            {
                Color = Color.FromRgb(0, 0, 0),
                BlurRadius = 26,
                ShadowDepth = 5,
                Direction = 270,
                Opacity = 0.10,
                RenderingBias = RenderingBias.Performance
            };
        }

        public static DropShadowEffect AccentShadow()
        {
            return new DropShadowEffect
            {
                Color = AccentColor,
                BlurRadius = 14,
                ShadowDepth = 3,
                Direction = 270,
                Opacity = 0.35,
                RenderingBias = RenderingBias.Performance
            };
        }

        public static CubicEase Ease { get { return new CubicEase { EasingMode = EasingMode.EaseOut }; } }

        private const string ScrollBarXaml = @"
<Style TargetType='{x:Type ScrollBar}' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Setter Property='Width' Value='10'/>
  <Setter Property='MinWidth' Value='10'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='{x:Type ScrollBar}'>
        <Grid Background='Transparent' Margin='2,0,2,0'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='{x:Type RepeatButton}'>
                    <Border Background='Transparent'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='{x:Type RepeatButton}'>
                    <Border Background='Transparent'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='{x:Type Thumb}'>
                    <Border Background='#3A000000' CornerRadius='3' Margin='1,0,1,0'/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

        private static Style _scrollBarStyle;

        public static Style ScrollBarStyle()
        {
            if (_scrollBarStyle == null) _scrollBarStyle = (Style)XamlReader.Parse(ScrollBarXaml);
            return _scrollBarStyle;
        }

    }
}
