// Look and feel: colors, control styles (loaded from XAML), icons and small UI building blocks.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCVerdict
{
    static class T
    {
        public static readonly SolidColorBrush Bg = Ui.B("#0B1020");
        public static readonly SolidColorBrush Side = Ui.B("#0E1528");
        public static readonly SolidColorBrush Card = Ui.B("#131B2F");
        public static readonly SolidColorBrush Card2 = Ui.B("#1A2440");
        public static readonly SolidColorBrush Line = Ui.B("#222D48");
        public static readonly SolidColorBrush Text = Ui.B("#E6EAF2");
        public static readonly SolidColorBrush Muted = Ui.B("#8B96AE");
        public static readonly SolidColorBrush Faint = Ui.B("#5D6884");
        public static readonly SolidColorBrush Accent = Ui.B("#7C83FF");
        public static readonly SolidColorBrush Accent2 = Ui.B("#22D3EE");
        public static readonly SolidColorBrush Good = Ui.B("#34D399");
        public static readonly SolidColorBrush Warn = Ui.B("#FBBF24");
        public static readonly SolidColorBrush Bad = Ui.B("#F87171");
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");
    }

    static class Icons
    {
        public const string Home = "M3,11 L12,3.5 L21,11 M5.5,9.5 V20.5 H18.5 V9.5 M10,20.5 V14.5 H14 V20.5";
        public const string Checklist = "M10,6 H20 M10,12 H20 M10,18 H20 M3.5,6 L5,7.5 L7.5,4.5 M3.5,12 L5,13.5 L7.5,10.5 M3.5,18 L5,19.5 L7.5,16.5";
        public const string Report = "M6,2.5 H14 L19,7.5 V21.5 H6 Z M14,2.5 V7.5 H19 M9,12 H16 M9,15.5 H16 M9,19 H13";
        public const string Battery = "M2.5,7.5 H18.5 V16.5 H2.5 Z M18.5,10 H21 V14 H18.5 M5.5,10.5 V13.5 M8.5,10.5 V13.5 M11.5,10.5 V13.5";
        public const string Storage = "M3,5 H21 V19 H3 Z M3,14 H21 M6.5,16.5 H7 M10,16.5 H17.5";
        public const string Memory = "M2,7 H22 V15 H2 Z M5.5,10 V12 M9.5,10 V12 M14.5,10 V12 M18.5,10 V12 M4.5,15 V18 M8,15 V18 M11,15 V18 M13,15 V18 M16,15 V18 M19.5,15 V18";
        public const string Cpu = "M7,7 H17 V17 H7 Z M10,10 H14 V14 H10 Z M9.5,3 V7 M14.5,3 V7 M9.5,17 V21 M14.5,17 V21 M3,9.5 H7 M3,14.5 H7 M17,9.5 H21 M17,14.5 H21";
        public const string Gpu = "M2,6 H19 V16 H2 Z M19,8.5 H22 M19,12.5 H22 M5,16 V19 H12 V16 M7,11 A3,3 0 1 0 13,11 A3,3 0 1 0 7,11 M15.5,9 H16.5 M15.5,13 H16.5";
        public const string Display = "M3,4 H21 V16 H3 Z M8,20 H16 M12,16 V20";
        public const string Keyboard = "M2,6 H22 V18 H2 Z M6,10 H6.01 M10,10 H10.01 M14,10 H14.01 M18,10 H18.01 M7,14 H17";
        public const string Mouse = "M12,3 C8.5,3 6,5.5 6,9 V15 C6,18.5 8.5,21 12,21 C15.5,21 18,18.5 18,15 V9 C18,5.5 15.5,3 12,3 Z M12,6.5 V10";
        public const string Audio = "M4,9 H8 L13,5 V19 L8,15 H4 Z M16.5,9.5 C17.5,10.5 17.5,13.5 16.5,14.5 M19,7 C21.3,9.3 21.3,14.7 19,17";
        public const string Camera = "M3,7.5 H7 L9,5 H15 L17,7.5 H21 V19 H3 Z M8.5,13 A3.5,3.5 0 1 0 15.5,13 A3.5,3.5 0 1 0 8.5,13";
        public const string Wifi = "M2,9 C7.5,4 16.5,4 22,9 M5,12.5 C9,9 15,9 19,12.5 M8.5,16 C10.5,14.3 13.5,14.3 15.5,16 M12,19.5 H12.01";
        public const string Shield = "M12,3 L20,6 V11 C20,16 16.5,19.5 12,21 C7.5,19.5 4,16 4,11 V6 Z M8.5,12 L11,14.5 L15.5,9.5";
        public const string Usb = "M12,3 V16 M9.5,5.5 L12,3 L14.5,5.5 M12,12 L7.5,9.5 V7.5 M12,14 L16.5,11.5 V9.5 M10,18 A2,2 0 1 0 14,18 A2,2 0 1 0 10,18";
        public const string Bolt = "M13,2.5 L5,13.5 H11 L10,21.5 L19,9.5 H13 Z";
        public const string Speed = "M4,17 A8,8 0 1 1 20,17 M12,17 L16,10";
        public const string Thermo = "M10,4 A2,2 0 0 1 14,4 V14 A4,4 0 1 1 10,14 Z M12,9 V16";
        public const string Video = "M3,6 H16 V18 H3 Z M16,10 L21,7 V17 L16,14";
        public const string Pixels = "M4,4 H20 V20 H4 Z M4,9.33 H20 M4,14.66 H20 M9.33,4 V20 M14.66,4 V20";
        public const string Windows = "M3.5,3.5 H11 V11 H3.5 Z M13,3.5 H20.5 V11 H13 Z M3.5,13 H11 V20.5 H3.5 Z M13,13 H20.5 V20.5 H13 Z";
        public const string Lock = "M6,11 H18 V21 H6 Z M8.5,11 V8 A3.5,3.5 0 0 1 15.5,8 V11";
        public const string Mic = "M9,5 A3,3 0 0 1 15,5 V11 A3,3 0 0 1 9,11 Z M5.5,10.5 A6.5,6.5 0 0 0 18.5,10.5 M12,17 V21 M8.5,21 H15.5";
        public const string Clock = "M3,12 A9,9 0 1 0 21,12 A9,9 0 1 0 3,12 M12,7 V12 L15.5,14";
        public const string Plug = "M9,3 V8 M15,3 V8 M6,8 H18 V11 A6,6 0 0 1 6,11 Z M12,17 V21";
        public const string Laptop = "M5,5 H19 V15 H5 Z M2.5,18.5 H21.5";
        public const string Play = "M7,4.5 L19,12 L7,19.5 Z";
        public const string Save = "M5,3.5 H16 L20.5,8 V20.5 H3.5 V3.5 Z M7.5,3.5 V8.5 H15 V3.5 M7,20.5 V14 H17 V20.5";
        public const string Image = "M3,5 H21 V19 H3 Z M3,16 L8.5,10.5 L13,15 L16,12 L21,17 M15,8.5 A1.2,1.2 0 1 0 17.4,8.5 A1.2,1.2 0 1 0 15,8.5";
        public const string Refresh = "M20,11 A8,8 0 1 0 17.7,17.7 M20,4.5 V11 H13.5";
        public const string Warn = "M12,3 L22,20 H2 Z M12,9 V14 M12,17 H12.01";
        public const string Feather = "M20.5,3.5 C13,3.5 6.5,7.5 6.5,15 V17.5 H9 C16.5,17.5 20.5,11 20.5,3.5 Z M3.5,20.5 L15,9 M9.5,14.5 H15.5";
        public const string Flame = "M12,2.5 C13.5,6 18.5,9 18.5,14.5 C18.5,18.4 15.6,21.5 12,21.5 C8.4,21.5 5.5,18.4 5.5,14.5 C5.5,11.5 7,9.5 8.5,8 C8.7,10.2 9.8,11.6 11.2,12.2 C10.6,8.8 11,5.5 12,2.5 Z " +
                                    "M12,21.5 C10.3,21.5 9,20.1 9,18.4 C9,16.4 10.6,15.2 12,13.5 C13.4,15.2 15,16.4 15,18.4 C15,20.1 13.7,21.5 12,21.5 Z";
        public const string Check = "M5,12.5 L10,17 L19,7.5";
    }

    static class Theme
    {
        public static void Load(Application app)
        {
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Xaml));
        }

        const string Xaml = @"<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
  <Style x:Key=""Btn"" TargetType=""Button"">
    <Setter Property=""Foreground"" Value=""#E6EAF2""/>
    <Setter Property=""Background"" Value=""#1C2643""/>
    <Setter Property=""BorderBrush"" Value=""#2B3859""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""15,8""/>
    <Setter Property=""Margin"" Value=""0,0,8,8""/>
    <Setter Property=""FontSize"" Value=""13""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Grid x:Name=""root"">
            <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""9""/>
            <Border x:Name=""hover"" Background=""White"" Opacity=""0"" CornerRadius=""9""/>
            <ContentPresenter Margin=""{TemplateBinding Padding}"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" RecognizesAccessKey=""False""/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""hover"" Property=""Opacity"" Value=""0.07""/></Trigger>
            <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""hover"" Property=""Opacity"" Value=""0.15""/></Trigger>
            <Trigger Property=""IsEnabled"" Value=""False""><Setter TargetName=""root"" Property=""Opacity"" Value=""0.4""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""BtnPrimary"" TargetType=""Button"" BasedOn=""{StaticResource Btn}"">
    <Setter Property=""Background"">
      <Setter.Value>
        <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,1"">
          <GradientStop Color=""#6366F1"" Offset=""0""/>
          <GradientStop Color=""#7C3AED"" Offset=""1""/>
        </LinearGradientBrush>
      </Setter.Value>
    </Setter>
    <Setter Property=""BorderBrush"" Value=""#8B8FFF""/>
    <Setter Property=""Foreground"" Value=""White""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
  </Style>
  <Style x:Key=""BtnGood"" TargetType=""Button"" BasedOn=""{StaticResource Btn}"">
    <Setter Property=""Background"" Value=""#10342C""/>
    <Setter Property=""BorderBrush"" Value=""#1D6A55""/>
    <Setter Property=""Foreground"" Value=""#6EE7B7""/>
  </Style>
  <Style x:Key=""BtnBad"" TargetType=""Button"" BasedOn=""{StaticResource Btn}"">
    <Setter Property=""Background"" Value=""#3A1A23""/>
    <Setter Property=""BorderBrush"" Value=""#7A2E3B""/>
    <Setter Property=""Foreground"" Value=""#FCA5A5""/>
  </Style>
  <Style x:Key=""BtnSmall"" TargetType=""Button"" BasedOn=""{StaticResource Btn}"">
    <Setter Property=""Padding"" Value=""11,5""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""Margin"" Value=""6,2,0,2""/>
  </Style>
  <Style x:Key=""CardBtn"" TargetType=""Button"">
    <Setter Property=""Foreground"" Value=""#E6EAF2""/>
    <Setter Property=""Background"" Value=""#1A2440""/>
    <Setter Property=""BorderBrush"" Value=""#222D48""/>
    <Setter Property=""BorderThickness"" Value=""2""/>
    <Setter Property=""Padding"" Value=""22,20""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Grid>
            <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""14""/>
            <Border x:Name=""hover"" Background=""White"" Opacity=""0"" CornerRadius=""14""/>
            <ContentPresenter Margin=""{TemplateBinding Padding}"" RecognizesAccessKey=""False""/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsKeyboardFocused"" Value=""True""><Setter TargetName=""hover"" Property=""Opacity"" Value=""0.03""/></Trigger>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""hover"" Property=""Opacity"" Value=""0.045""/></Trigger>
            <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""hover"" Property=""Opacity"" Value=""0.09""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""Nav"" TargetType=""RadioButton"">
    <Setter Property=""Foreground"" Value=""#9AA5BD""/>
    <Setter Property=""FontSize"" Value=""13.5""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
    <Setter Property=""HorizontalContentAlignment"" Value=""Stretch""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""RadioButton"">
          <Border x:Name=""b"" Background=""Transparent"" CornerRadius=""9"" Padding=""12,8,12,8"" Margin=""10,1,10,1"">
            <Grid>
              <Border x:Name=""bar"" Width=""3"" HorizontalAlignment=""Left"" Margin=""-12,3,0,3"" CornerRadius=""2"" Background=""#7C83FF"" Visibility=""Collapsed""/>
              <ContentPresenter HorizontalAlignment=""{TemplateBinding HorizontalContentAlignment}"" VerticalAlignment=""Center""/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""b"" Property=""Background"" Value=""#151D34""/>
              <Setter Property=""Foreground"" Value=""#E6EAF2""/>
            </Trigger>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""b"" Property=""Background"" Value=""#1C2646""/>
              <Setter Property=""Foreground"" Value=""#FFFFFF""/>
              <Setter TargetName=""bar"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""Seg"" TargetType=""RadioButton"">
    <Setter Property=""Foreground"" Value=""#B4BED2""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
    <Setter Property=""Margin"" Value=""0,0,6,8""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""RadioButton"">
          <Border x:Name=""b"" Background=""#1A2440"" BorderBrush=""#2B3859"" BorderThickness=""1"" CornerRadius=""8"" Padding=""12,6"">
            <ContentPresenter HorizontalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""b"" Property=""BorderBrush"" Value=""#46557E""/></Trigger>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""b"" Property=""Background"" Value=""#2B2F6B""/>
              <Setter TargetName=""b"" Property=""BorderBrush"" Value=""#7C83FF""/>
              <Setter Property=""Foreground"" Value=""White""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False""><Setter TargetName=""b"" Property=""Opacity"" Value=""0.45""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""ThumbStyle"" TargetType=""Thumb"">
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Thumb"">
          <Border x:Name=""t"" CornerRadius=""4"" Background=""#28345A"" Margin=""2""/>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""t"" Property=""Background"" Value=""#3A4874""/></Trigger>
            <Trigger Property=""IsDragging"" Value=""True""><Setter TargetName=""t"" Property=""Background"" Value=""#4B5A8C""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType=""ScrollBar"">
    <Setter Property=""Width"" Value=""10""/>
    <Setter Property=""MinWidth"" Value=""10""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ScrollBar"">
          <Grid Background=""Transparent"">
            <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
              <Track.Thumb><Thumb Style=""{StaticResource ThumbStyle}""/></Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property=""Orientation"" Value=""Horizontal"">
        <Setter Property=""Width"" Value=""Auto""/>
        <Setter Property=""MinWidth"" Value=""0""/>
        <Setter Property=""Height"" Value=""10""/>
        <Setter Property=""MinHeight"" Value=""10""/>
        <Setter Property=""Template"">
          <Setter.Value>
            <ControlTemplate TargetType=""ScrollBar"">
              <Grid Background=""Transparent"">
                <Track x:Name=""PART_Track"" IsDirectionReversed=""False"">
                  <Track.Thumb><Thumb Style=""{StaticResource ThumbStyle}""/></Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType=""ProgressBar"">
    <Setter Property=""Height"" Value=""8""/>
    <Setter Property=""Background"" Value=""#1A2440""/>
    <Setter Property=""Foreground"">
      <Setter.Value>
        <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,0"">
          <GradientStop Color=""#7C83FF"" Offset=""0""/>
          <GradientStop Color=""#22D3EE"" Offset=""1""/>
        </LinearGradientBrush>
      </Setter.Value>
    </Setter>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ProgressBar"">
          <Grid>
            <Border x:Name=""PART_Track"" CornerRadius=""4"" Background=""{TemplateBinding Background}""/>
            <Border x:Name=""PART_Indicator"" CornerRadius=""4"" Background=""{TemplateBinding Foreground}"" HorizontalAlignment=""Left""/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType=""ToolTip"">
    <Setter Property=""Foreground"" Value=""#E6EAF2""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ToolTip"">
          <Border Background=""#1A2440"" BorderBrush=""#2B3859"" BorderThickness=""1"" CornerRadius=""7"" Padding=""9,6"">
            <ContentPresenter/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType=""TextBox"">
    <Setter Property=""Background"" Value=""#1A2440""/>
    <Setter Property=""Foreground"" Value=""#E6EAF2""/>
    <Setter Property=""BorderBrush"" Value=""#2B3859""/>
    <Setter Property=""CaretBrush"" Value=""#E6EAF2""/>
    <Setter Property=""SelectionBrush"" Value=""#7C83FF""/>
    <Setter Property=""Padding"" Value=""6,4""/>
  </Style>
</ResourceDictionary>";
    }

    static class Ui
    {
        public static SolidColorBrush B(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Alpha(SolidColorBrush b, byte a)
        {
            var c = b.Color;
            var nb = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            nb.Freeze();
            return nb;
        }

        public static Style Style(string key)
        {
            return (Style)Application.Current.FindResource(key);
        }

        public static Button Btn(string text, string style = "Btn")
        {
            return new Button { Content = text, Style = Style(style) };
        }

        public static Button Primary(string text) { return Btn(text, "BtnPrimary"); }

        public static Border Card(string title, UIElement content, double width = double.NaN, string icon = null, Brush iconBrush = null)
        {
            var sp = new StackPanel();
            if (title != null)
            {
                var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
                if (icon != null)
                {
                    var ic = Icon(icon, iconBrush ?? T.Accent, 18);
                    ic.Margin = new Thickness(0, 0, 10, 0);
                    head.Children.Add(ic);
                }
                head.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(head);
            }
            if (content != null) sp.Children.Add(content);
            return new Border
            {
                Background = T.Card,
                BorderBrush = T.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(20, 16, 20, 18),
                Margin = new Thickness(8),
                Width = width,
                Child = sp
            };
        }

        public static TextBlock Text(string t, double size = 13, Brush color = null, FontWeight? weight = null)
        {
            var tb = new TextBlock { Text = t, FontSize = size, Foreground = color ?? T.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            if (weight.HasValue) tb.FontWeight = weight.Value;
            return tb;
        }

        public static TextBlock Muted(string t, double size = 12.5) { return Text(t, size, T.Muted); }

        public static TextBlock Label(string t)
        {
            return new TextBlock { Text = t.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = T.Faint, Margin = new Thickness(10, 18, 0, 4) };
        }

        public static TextBlock Big(string t, double size = 34, Brush color = null)
        {
            return new TextBlock { Text = t, FontSize = size, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = color ?? T.Text };
        }

        public static FrameworkElement Icon(string data, Brush stroke, double size = 18)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Path IconPath(FrameworkElement icon)
        {
            return (Path)((Canvas)((Viewbox)icon).Child).Children[0];
        }

        // An icon on a softly colored rounded square.
        public static Border IconTile(string data, SolidColorBrush color, double size = 38)
        {
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3),
                Background = Alpha(color, 40),
                Child = Icon(data, color, size * 0.55),
                VerticalAlignment = VerticalAlignment.Top
            };
        }

        public static Grid KV(IEnumerable<KeyValuePair<string, string>> items, double keyWidth = 150)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int r = 0;
            foreach (var kv in items) AddKV(g, r++, kv.Key, kv.Value);
            return g;
        }

        public static void AddKV(Grid g, int row, string key, string value)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = new TextBlock { Text = key, Foreground = T.Muted, FontSize = 12.5, Margin = new Thickness(0, 4, 10, 4), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = key };
            var v = new TextBox
            {
                Text = value, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4), Padding = new Thickness(0), Foreground = T.Text
            };
            Grid.SetRow(k, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1);
            g.Children.Add(k); g.Children.Add(v);
        }

        public static StackPanel Row(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var i in items) sp.Children.Add(i);
            return sp;
        }

        // Circular gauge.
        public static Grid Ring(double fraction, Brush color, double size, string center, string sub, Brush track = null, Brush text = null, Brush subColor = null)
        {
            if (double.IsNaN(fraction)) fraction = 0;
            fraction = Math.Max(0, Math.Min(1, fraction));
            var g = new Grid { Width = size, Height = size };
            double th = Math.Max(6, size * 0.085), r = (size - th) / 2, c = size / 2;
            g.Children.Add(new Ellipse { Stroke = track ?? T.Card2, StrokeThickness = th });
            if (fraction >= 0.999) g.Children.Add(new Ellipse { Stroke = color, StrokeThickness = th });
            else if (fraction > 0.002)
            {
                double a = fraction * 2 * Math.PI;
                var fig = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
                fig.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, fraction > 0.5, SweepDirection.Clockwise, true));
                var geo = new PathGeometry();
                geo.Figures.Add(fig);
                g.Children.Add(new Path { Data = geo, Stroke = color, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = center, FontSize = size * 0.21, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = text ?? T.Text, HorizontalAlignment = HorizontalAlignment.Center });
            if (sub != null) sp.Children.Add(new TextBlock { Text = sub, FontSize = Math.Max(10.5, size * 0.08), Foreground = subColor ?? T.Muted, HorizontalAlignment = HorizontalAlignment.Center });
            g.Children.Add(sp);
            return g;
        }

        public static SolidColorBrush StatusBrush(TestStatus s)
        {
            switch (s)
            {
                case TestStatus.Pass: return T.Good;
                case TestStatus.Warn: return T.Warn;
                case TestStatus.Fail: return T.Bad;
                case TestStatus.Running: return T.Accent2;
                case TestStatus.Skipped: return T.Muted;
                default: return T.Faint;
            }
        }

        public static string StatusText(TestStatus s)
        {
            switch (s)
            {
                case TestStatus.Pass: return "PASS";
                case TestStatus.Warn: return "WARNING";
                case TestStatus.Fail: return "FAIL";
                case TestStatus.Running: return "RUNNING";
                case TestStatus.Skipped: return "N/A";
                default: return "NOT TESTED";
            }
        }

        // ---- dark dialogs

        static Window Dialog(string title, out StackPanel body, out WrapPanel buttons)
        {
            bool owned = App.Main != null && App.Main.IsVisible;
            var w = new Window
            {
                Title = title, Width = 470, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owned ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = T.Card, Foreground = T.Text, FontFamily = T.Font, ShowInTaskbar = !owned
            };
            if (owned) w.Owner = App.Main;
            w.SourceInitialized += (s, e) => Native.DarkTitleBar(w);
            var root = new StackPanel { Margin = new Thickness(24, 20, 24, 14) };
            body = new StackPanel();
            root.Children.Add(body);
            buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            root.Children.Add(buttons);
            w.Content = root;
            return w;
        }

        public static int Ask(string title, string message, params string[] options)
        {
            StackPanel body; WrapPanel btns;
            var w = Dialog(title, out body, out btns);
            body.Children.Add(Text(title, 17, T.Text, FontWeights.SemiBold));
            body.Children.Add(Text(message, 13, T.Muted));
            int result = -1;
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var b = Btn(options[i], i == 0 ? "BtnPrimary" : "Btn");
                b.Click += (s, e) => { result = idx; w.Close(); };
                btns.Children.Add(b);
            }
            ShowModal(w);
            return result;
        }

        // Shows a dialog; while it's open the app behind it is blurred and dimmed, like the pop-ups inside the window.
        static void ShowModal(Window w)
        {
            var main = w.Owner as MainWindow;
            if (main != null) main.Dim(true);
            try { w.ShowDialog(); }
            finally { if (main != null) main.Dim(false); }
        }

        public static void Message(string title, string message) { Ask(title, message, "OK"); }

        public static string Prompt(string title, string message)
        {
            StackPanel body; WrapPanel btns;
            var w = Dialog(title, out body, out btns);
            body.Children.Add(Text(title, 17, T.Text, FontWeights.SemiBold));
            body.Children.Add(Text(message, 13, T.Muted));
            var box = new TextBox { Height = 66, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
            body.Children.Add(box);
            string result = "";
            var ok = Btn("Save", "BtnPrimary");
            ok.Click += (s, e) => { result = box.Text.Trim(); w.Close(); };
            var skip = Btn("Skip");
            skip.Click += (s, e) => w.Close();
            btns.Children.Add(ok);
            btns.Children.Add(skip);
            w.Loaded += (s, e) => box.Focus();
            ShowModal(w);
            return result;
        }
    }

    // Small colored status pill.
    class Badge : Border
    {
        readonly TextBlock tb;

        public Badge(TestStatus s)
        {
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(9, 3, 9, 3);
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Left;
            tb = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold };
            Child = tb;
            Set(s);
        }

        public void Set(TestStatus s)
        {
            var c = Ui.StatusBrush(s);
            tb.Text = Ui.StatusText(s);
            tb.Foreground = c;
            Background = Ui.Alpha(c, 38);
        }

        public void SetText(string text, SolidColorBrush color)
        {
            tb.Text = text;
            tb.Foreground = color;
            Background = Ui.Alpha(color, 38);
        }
    }

    // Row of pill-shaped choices (replaces drop-down lists).
    class Segmented : WrapPanel
    {
        public event Action<int> Changed;
        readonly List<RadioButton> items = new List<RadioButton>();
        static int counter;

        public Segmented(params string[] labels)
        {
            var group = "seg" + (counter++);
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var rb = new RadioButton { Content = labels[i], GroupName = group, Style = Ui.Style("Seg") };
                rb.Checked += (s, e) => { if (Changed != null) Changed(idx); };
                items.Add(rb);
                Children.Add(rb);
            }
        }

        public int Selected
        {
            get
            {
                for (int i = 0; i < items.Count; i++) if (items[i].IsChecked == true) return i;
                return -1;
            }
            set { if (value >= 0 && value < items.Count) items[value].IsChecked = true; }
        }
    }

    // "Works / Problem" buttons shown under each manual test.
    class VerdictBar : Border
    {
        readonly Badge badge;
        static readonly Dictionary<string, Func<string>> details = new Dictionary<string, Func<string>>();
        static readonly Dictionary<string, string> questions = new Dictionary<string, string>();

        public VerdictBar(string id, string question, Func<string> detail)
        {
            if (detail != null) details[id] = detail;
            questions[id] = question;
            Background = T.Card2;
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(14, 10, 14, 2);
            Margin = new Thickness(0, 14, 0, 0);
            var wp = new WrapPanel();
            wp.Children.Add(new TextBlock { Text = question, FontWeight = FontWeights.SemiBold, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 8) });
            var ok = Ui.Btn("✓  Works", "BtnGood");
            ok.Click += (s, e) => Works(id);
            var bad = Ui.Btn("✗  Problem", "BtnBad");
            bad.Click += (s, e) => Problem(id);
            wp.Children.Add(ok);
            wp.Children.Add(bad);
            badge = new Badge(Results.Get(id).Status) { Margin = new Thickness(6, 0, 0, 8) };
            wp.Children.Add(badge);
            Child = wp;
            Results.Changed += t => { if (t.Id == id) badge.Set(t.Status); };
        }

        // Also used by the Full Test guide, so an answer given there carries the same details as the page's own buttons.
        public static void Works(string id)
        {
            Func<string> f;
            var d = details.TryGetValue(id, out f) ? f() : "";
            Results.Set(id, TestStatus.Pass, "Checked: works" + (string.IsNullOrEmpty(d) ? "" : ". " + d));
        }

        public static void Problem(string id)
        {
            var note = Ui.Prompt("What's wrong?", "Describe the problem in a few words. It will appear in the report.");
            Func<string> f;
            var d = details.TryGetValue(id, out f) ? f() : "";
            Results.Set(id, TestStatus.Fail, "Problem: " + (note == "" ? "found during the test" : note) + (string.IsNullOrEmpty(d) ? "" : ". " + d));
        }

        // The page's question for a check ("Did every key work?"), or null.
        public static string Question(string id)
        {
            string q;
            return questions.TryGetValue(id, out q) ? q : null;
        }
    }
}
