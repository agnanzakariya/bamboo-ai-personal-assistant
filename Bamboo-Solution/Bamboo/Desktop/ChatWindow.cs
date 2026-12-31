using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

// Warna, huruf dan gaya kontrol bersama. Nilainya diambil dari SVG di folder Assets.
static class Look
{
    public static readonly Brush Green = solid("#086B50"), Mint = solid("#E2F1E8"), Ink = solid("#262627"), Muted = solid("#62626B"), Line = solid("#BBBBC2"), Red = solid("#C2373D"), Glass = solid("#C7FFFFFF");
    public static readonly FontFamily Font = new FontFamily("Segoe UI, Segoe UI Emoji");
    public static readonly ResourceDictionary Styles = (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Rectangle Stroke='#086B50' StrokeThickness='2' RadiusX='14' RadiusY='14' Margin='-1'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Round' TargetType='Button'>
    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderBrush' Value='Transparent'/>
    <Setter Property='BorderThickness' Value='1'/><Setter Property='Foreground' Value='#262627'/>
    <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='20'/>
        <Border x:Name='tint' Background='#262627' Opacity='0' CornerRadius='20'/>
        <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='tint' Property='Opacity' Value='.07'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='tint' Property='Opacity' Value='.15'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ScrollBar'><Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/><Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb MinHeight='28'><Thumb.Template><ControlTemplate TargetType='Thumb'>
        <Border Background='#5062626B' CornerRadius='3'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ContextMenu'><Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='14'/><Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
      <Border Background='#FCFCFF' BorderBrush='#D5D5DE' BorderThickness='1' CornerRadius='14' Padding='6' Margin='4'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border>
    </ControlTemplate></Setter.Value></Setter></Style>
  <Style TargetType='MenuItem'><Setter Property='Foreground' Value='#262627'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
      <Border x:Name='row' Background='Transparent' CornerRadius='9' Padding='12,7,22,7'><ContentPresenter ContentSource='Header'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#E2F1E8'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");

    static Brush solid(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
    // Bentuk dari panel.svg dengan lebar, tinggi dan arah ekor yang dapat berubah.
    public static Geometry Panel(double w, double h)
    {
        return Geometry.Parse(FormattableString.Invariant($"M40 1H{w - 40}Q{w} 1 {w} 41V{h - 80}Q{w} {h - 62} {w + 17} {h - 52}Q{w + 12} {h - 47} {w} {h - 49}V{h - 41}Q{w} {h - 1} {w - 40} {h - 1}H40Q1 {h - 1} 1 {h - 41}V41Q1 1 40 1Z"));
    }
    public static Brush PanelFill
    {
        get
        {
            return new LinearGradientBrush(Colors.White, Color.FromRgb(240, 241, 255), new Point(0, 0), new Point(.85, 1)) { Opacity = .985 };
        }
    }
    public static Button Button(string label, Action click)
    {
        var b = new Button { Style = (Style)Styles["Round"], Content = label, Padding = new Thickness(16, 8, 16, 9), FontSize = 14 };
        b.Click += delegate
        {
            click();
        };
        return b;
    }
    public static Button IconButton(string icon, string label, double size, Action click)
    {
        var b = new Button { Style = (Style)Styles["Round"], Width = 36, Height = 36, Content = Assets.Picture(icon, size), ToolTip = label };
        AutomationProperties.SetName(b, label);
        b.Click += delegate
        {
            click();
        };
        return b;
    }
}

// Balon singkat di atas panda ketika jendela chat tertutup.
sealed class Bubble : Window
{
    readonly TextBlock text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 21, MaxWidth = 270, Foreground = Look.Ink };
    readonly Polygon tip = new Polygon { Points = new PointCollection { new Point(0, 0), new Point(24, 0), new Point(12, 12) }, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -1, 0, 0) };
    internal string message = "";
    internal event Action Clicked;

    public Bubble()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = ShowActivated = Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Look.Font;
        Cursor = Cursors.Hand;
        var body = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 12, 18, 13), Child = text };
        Content = new StackPanel { Margin = new Thickness(18, 14, 18, 4), Children = { body, tip }, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = .2, Direction = 270, Color = Color.FromRgb(36, 54, 87) } };
        MouseLeftButtonUp += delegate
        {
            Hide();
            if (Clicked != null)
                Clicked();
        };
    }
    public void Set(string value)
    {
        message = value;
        text.Inlines.Clear();
        Emoji.Fill(text, value.Length > 240 ? value.Substring(0, 236) + " ..." : value);
        UpdateLayout();
    }
    // Koordinat dalam satuan WPF. center adalah tengah panda, bottom adalah puncak kepalanya.
    public void PointAt(double center, double bottom, Rect area)
    {
        double w = ActualWidth, l = Math.Max(area.Left, Math.Min(area.Right - w, center - w / 2));
        Left = l;
        Top = Math.Max(area.Top, bottom - ActualHeight);
        tip.Margin = new Thickness(Math.Max(20, Math.Min(Math.Max(20, w - 80), center - l - 30)), -1, 0, 0);
    }
}

struct Chip
{
    public string Icon, Text;
    public Action Click;
    public Chip(string icon, string text, Action click = null)
    {
        Icon = icon;
        Text = text;
        Click = click;
    }
}

sealed class ChatWindow : Window
{
    const double Pad = 28, Tail = 18, Body = 412;
    public readonly TextBox Input = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.Ink, FontSize = 16, MaxLength = 3000, TextWrapping = TextWrapping.Wrap, MaxHeight = 88, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 4, 0, 5) };
    public event Action Send, Mic, Voice, Hidden, Halt;
    public event Action<string> Picked;
    public bool Closable;
    public string LastMessage = "";
    readonly Path panel = new Path { Stroke = Brushes.White, StrokeThickness = 1, Fill = Look.PanelFill };
    readonly StackPanel log = new StackPanel { Margin = new Thickness(0, 6, 8, 4) };
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly WrapPanel chips = new WrapPanel { Margin = new Thickness(2, 4, 0, 2) };
    readonly TextBlock hint = new TextBlock { Text = "Ketik pesan...", FontSize = 16, Foreground = Look.Muted, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 1) };
    readonly DockPanel content = new DockPanel();
    readonly Button mic, send, voice;
    readonly Ellipse online = new Ellipse { Width = 10, Height = 10, Fill = (Brush)new BrushConverter().ConvertFromString("#19972D"), Margin = new Thickness(9, 5, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly Line muted = new Line { X1 = 3, Y1 = 21, X2 = 21, Y2 = 3, Stroke = Look.Ink, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    readonly bool motion = SystemParameters.ClientAreaAnimation;
    Border typing;
    bool working;

    public ChatWindow(IEnumerable<Chip> more)
    {
        Title = "Bamboo";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Width = Body + Tail + 2 * Pad;
        FontFamily = Look.Font;
        Resources = Look.Styles;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        // Bayangan berada pada elemen sendiri supaya tidak dihitung ulang tiap kali teks berubah.
        panel.Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 7, Direction = 270, Opacity = .24, Color = Color.FromRgb(36, 54, 87) };
        panel.CacheMode = new BitmapCache { RenderAtScale = 2 };
        panel.RenderTransformOrigin = new Point(0, 0);

        var header = new DockPanel { LastChildFill = false, Margin = new Thickness(8, 0, 0, 10), Background = Brushes.Transparent };
        header.Children.Add(Assets.Picture("sprout", 28));
        header.Children.Add(new TextBlock { Text = "Bamboo", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = Look.Ink, Margin = new Thickness(10, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(online);
        var close = Look.IconButton("close", "Tutup (Esc)", 20, Close);
        var menu = Look.IconButton("more", "Menu lainnya", 21, delegate { });
        voice = Look.IconButton("volume", "", 23, delegate
        {
            Voice();
        });
        voice.Content = new Grid { Width = 24, Height = 24, Children = { Assets.Picture("volume", 23), muted } };
        foreach (var b in new[] { close, menu, voice })
        {
            DockPanel.SetDock(b, Dock.Right);
            header.Children.Add(b);
        }
        var list = new ContextMenu { PlacementTarget = menu, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, Resources = Look.Styles };
        foreach (var item in more)
        {
            var entry = new MenuItem { Header = item.Text };
            var action = item.Click;
            // Tunggu menu tertutup sebelum membuka dialog.
            entry.Click += delegate
            {
                Dispatcher.BeginInvoke(action);
            };
            list.Items.Add(entry);
        }
        menu.Click += delegate
        {
            list.IsOpen = true;
        };

        mic = Look.IconButton("mic", "Bicara", 23, delegate
        {
            Mic();
        });
        send = Look.IconButton("send-button", "Kirim (Enter)", 36, delegate
        {
            Send();
        });
        var row = new DockPanel();
        DockPanel.SetDock(send, Dock.Right);
        DockPanel.SetDock(mic, Dock.Right);
        send.Margin = new Thickness(6, 0, 0, 0);
        send.BorderThickness = new Thickness(0);
        send.Width = send.Height = 40;
        row.Children.Add(send);
        row.Children.Add(mic);
        row.Children.Add(new Grid { Children = { hint, Input } });
        var composer = new Border { Background = Look.Glass, BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(27), Padding = new Thickness(16, 6, 7, 6), Margin = new Thickness(0, 8, 0, 0), MinHeight = 54, Child = row };
        AutomationProperties.SetName(Input, "Ketik pesan");
        Input.TextChanged += delegate
        {
            hint.Visibility = Input.Text == "" ? Visibility.Visible : Visibility.Hidden;
        };
        Input.GotKeyboardFocus += delegate
        {
            composer.BorderBrush = Look.Green;
        };
        Input.LostKeyboardFocus += delegate
        {
            composer.BorderBrush = Look.Line;
        };
        Input.PreviewKeyDown += delegate (object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                Send();
            else
            {
                Input.SelectedText = "\n";
                Input.CaretIndex = Input.SelectionStart + 1;
            }
        };

        var rule = new Border { Height = 1, Background = Look.Line, Opacity = .7 };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(rule, Dock.Top);
        DockPanel.SetDock(composer, Dock.Bottom);
        DockPanel.SetDock(chips, Dock.Bottom);
        scroll.Content = log;
        foreach (UIElement e in new UIElement[] { header, rule, composer, chips, scroll })
            content.Children.Add(e);
        Content = new Grid { Children = { panel, content } };
        KeyDown += delegate (object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        };
        ElementHost.EnableModelessKeyboardInterop(this);
        SetVoice(false);
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (Closable)
            return;
        e.Cancel = true;
        Hide();
        Hidden();
    }

    // tip adalah tepi panda yang ditunjuk ekor, bottom garis bawah panel. Semua dalam satuan WPF.
    public void Place(double petLeft, double petRight, double bottom, Rect area)
    {
        double h = Math.Min(478, area.Height - 16);
        bool left = petLeft - Body - Tail >= area.Left || petLeft - area.Left > area.Right - petRight;
        Height = h + 2 * Pad;
        panel.Data = Look.Panel(Body, h);
        panel.RenderTransform = left ? (Transform)new TranslateTransform(Pad, Pad) : new TransformGroup { Children = { new ScaleTransform(-1, 1), new TranslateTransform(Pad + Tail + Body, Pad) } };
        content.Margin = new Thickness(Pad + (left ? 0 : Tail) + 17, Pad + 17, Pad + (left ? Tail : 0) + 17, Pad + 18);
        double x = left ? petLeft - Body - Tail : petRight;
        x = Math.Max(area.Left, Math.Min(area.Right - Body - Tail, x));
        Left = x - Pad;
        Top = Math.Max(area.Top + 6, Math.Min(area.Bottom - 8, bottom) - h) - Pad;
    }
    void enter(FrameworkElement e)
    {
        if (!motion)
            return;
        var shift = new TranslateTransform(0, 8);
        e.RenderTransform = shift;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }
    void add(FrameworkElement e)
    {
        if (typing != null)
            log.Children.Insert(log.Children.IndexOf(typing), e);
        else
            log.Children.Add(e);
        // Batasi tampilan agar aplikasi yang menyala berhari-hari tetap ringan.
        if (log.Children.Count > 200)
            log.Children.RemoveAt(0);
        enter(e);
        scroll.UpdateLayout();
        scroll.ScrollToEnd();
    }
    public void Say(string text, bool mine)
    {
        LastMessage = text;
        var block = new TextBlock { FontSize = 16, LineHeight = 23, TextWrapping = TextWrapping.Wrap, Foreground = mine ? Brushes.White : Look.Ink };
        Emoji.Fill(block, text);
        var copy = new MenuItem { Header = "Salin teks" };
        copy.Click += delegate
        {
            try
            {
                Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.COMException) { }
        };
        var bubble = new Border { Child = block, Background = mine ? Look.Green : Look.Mint, CornerRadius = new CornerRadius(21), Padding = new Thickness(18, 9, 18, 11), Margin = new Thickness(0, 6, 0, 6), MaxWidth = 312, HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, ContextMenu = new ContextMenu { Resources = Look.Styles, Items = { copy } } };
        AutomationProperties.SetName(bubble, (mine ? "Kamu: " : "Bamboo: ") + text);
        add(bubble);
    }
    public void Note(string text)
    {
        add(new TextBlock { Text = text, FontSize = 12.5, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(24, 4, 24, 4), HorizontalAlignment = HorizontalAlignment.Center });
    }
    public void Clear()
    {
        log.Children.Clear();
        typing = null;
        LastMessage = "";
    }
    public void Offer(params Chip[] items)
    {
        chips.Children.Clear();
        foreach (var item in items)
        {
            var chip = item;
            var label = new TextBlock { Text = chip.Text, FontSize = 14.5, VerticalAlignment = VerticalAlignment.Center };
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            if (chip.Icon != null)
            {
                var icon = Assets.Picture(chip.Icon, 20);
                icon.Margin = new Thickness(0, 0, 9, 0);
                face.Children.Add(icon);
            }
            face.Children.Add(label);
            var b = Look.Button("", chip.Click ?? delegate
            {
                Picked(chip.Text);
            });
            b.Content = face;
            b.Background = Look.Glass;
            b.BorderBrush = Look.Line;
            b.Height = 38;
            b.Padding = new Thickness(16, 0, 16, 1);
            b.Margin = new Thickness(0, 4, 8, 4);
            b.IsEnabled = !working;
            AutomationProperties.SetName(b, chip.Text);
            chips.Children.Add(b);
            enter(b);
        }
        scroll.UpdateLayout();
        scroll.ScrollToEnd();
    }
    public void SetVoice(bool on)
    {
        muted.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        voice.Opacity = on ? 1 : .6;
        string label = on ? "Jawaban dibacakan. Klik untuk mematikan" : "Bacakan jawaban";
        voice.ToolTip = label;
        AutomationProperties.SetName(voice, label);
    }
    public void SetStatus(string text)
    {
        online.ToolTip = text;
    }
    public void SetBusy(bool busy, bool recording)
    {
        working = busy || recording;
        Input.IsEnabled = send.IsEnabled = chips.IsEnabled = !working;
        mic.IsEnabled = !busy;
        mic.Background = recording ? Look.Red : Brushes.Transparent;
        ((Image)mic.Content).Opacity = recording ? 0 : 1;
        string label = recording ? "Selesai bicara" : "Bicara";
        mic.ToolTip = label;
        AutomationProperties.SetName(mic, label);
        hint.Text = recording ? "Mendengarkan... klik tombol merah" : "Ketik pesan...";
        foreach (UIElement chip in chips.Children)
            chip.IsEnabled = !working;
        if (busy && typing == null)
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 23 };
            for (int i = 0; i < 3; i++)
            {
                var dot = new Ellipse { Width = 8, Height = 8, Fill = Look.Green, Margin = new Thickness(3, 0, 3, 0), Opacity = .45 };
                if (motion)
                    dot.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(420)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 150) });
                dots.Children.Add(dot);
            }
            var halt = Look.Button("Hentikan", delegate
            {
                Halt();
            });
            halt.FontSize = 13;
            halt.Padding = new Thickness(10, 0, 4, 2);
            dots.Children.Add(halt);
            var bubble = new Border { Child = dots, Background = Look.Mint, CornerRadius = new CornerRadius(21), Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(bubble, "Bamboo sedang berpikir");
            add(bubble);
            typing = bubble;
        }
        else if (!busy && typing != null)
        {
            log.Children.Remove(typing);
            typing = null;
        }
    }
}

// Dialog sederhana untuk Atur AI dan Memori.
sealed class Sheet : Window
{
    readonly StackPanel stack = new StackPanel { Margin = new Thickness(24, 18, 24, 22) };
    public Sheet(string title, Window owner)
    {
        Title = title;
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 470;
        Topmost = true;
        ShowInTaskbar = false;
        FontFamily = Look.Font;
        FontSize = 14;
        Foreground = Look.Ink;
        Background = (Brush)new BrushConverter().ConvertFromString("#F7F8FF");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        // Tetap bisa digulir di layar kecil.
        MaxHeight = SystemParameters.WorkArea.Height;
        Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        KeyDown += delegate (object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }
    public void Put(FrameworkElement e, double top)
    {
        put(e, top);
    }
    T put<T>(T e, double top) where T : FrameworkElement
    {
        e.Margin = new Thickness(0, top, 0, 0);
        stack.Children.Add(e);
        return e;
    }
    public TextBlock Text(string text, bool strong = false)
    {
        return put(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, Foreground = strong ? Look.Ink : Look.Muted, FontSize = strong ? 14 : 13 }, strong ? 14 : 8);
    }
    public ComboBox Combo()
    {
        return put(new ComboBox { Padding = new Thickness(9, 7, 9, 7) }, 6);
    }
    public TextBox Box(bool log = false)
    {
        var box = new TextBox { Padding = new Thickness(7, 6, 7, 7), BorderBrush = Look.Line };
        if (log)
        {
            box.IsReadOnly = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.Height = 130;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.FontSize = 13;
        }
        return put(box, 6);
    }
    public PasswordBox Secret()
    {
        return put(new PasswordBox { Padding = new Thickness(7, 6, 7, 7), BorderBrush = Look.Line }, 6);
    }
    public CheckBox Check(string text, bool on)
    {
        return put(new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, VerticalContentAlignment = VerticalAlignment.Center }, 12);
    }
    public Button Action(string text, bool main, Action click)
    {
        var b = put(Look.Button(text, click), main ? 18 : 8);
        b.Background = main ? Look.Green : Look.Glass;
        b.Foreground = main ? Brushes.White : Look.Ink;
        b.BorderBrush = main ? Look.Green : Look.Line;
        b.Height = 40;
        return b;
    }
}
