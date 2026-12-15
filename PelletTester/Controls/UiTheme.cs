namespace PelletTester.Controls;

/// <summary>Colours and fonts for the industrial look (spec section 9).</summary>
internal static class UiTheme
{
    public static readonly Color Background = Color.FromArgb(241, 243, 245);
    public static readonly Color Panel = Color.White;
    public static readonly Color HeaderBack = Color.FromArgb(38, 50, 56);
    public static readonly Color HeaderText = Color.White;

    public static readonly Color Green = Color.FromArgb(46, 160, 67);
    public static readonly Color Red = Color.FromArgb(207, 34, 46);
    public static readonly Color Amber = Color.FromArgb(230, 160, 0);
    public static readonly Color Grey = Color.FromArgb(160, 160, 160);
    public static readonly Color LampOff = Color.FromArgb(215, 218, 222);

    public static readonly Color FaultBack = Color.FromArgb(255, 205, 210);
    public static readonly Color WarningBack = Color.FromArgb(255, 236, 179);
    public static readonly Color OutOfRangeBack = Color.FromArgb(255, 243, 205);

    public const int ButtonHeight = 44;

    private static Icon? _appIcon;
    private static bool _appIconLoaded;

    /// <summary>The company logo icon embedded in PelletTester.exe (null if the exe has none).</summary>
    public static Icon? AppIcon
    {
        get
        {
            if (_appIconLoaded) return _appIcon;
            _appIconLoaded = true;
            try
            {
                _appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
            }
            catch (Exception)
            {
                _appIcon = null;
            }
            return _appIcon;
        }
    }

    public static Font UiFont(float size = 10f, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static Font ReportFont() => new("Consolas", 9f);

    /// <summary>Big touch-friendly button (min 40 px tall).</summary>
    public static Button BigButton(string text, Color? back = null, int width = 140)
    {
        var b = new Button
        {
            Text = text,
            Height = ButtonHeight,
            Width = width,
            Font = UiFont(10.5f, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            BackColor = back ?? Color.FromArgb(225, 228, 232),
            ForeColor = back is null ? Color.Black : Color.White,
            Margin = new Padding(4),
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
        return b;
    }

    /// <summary>Invokes on the control's UI thread (async, never blocks the caller).</summary>
    public static void Ui(this Control control, Action action)
    {
        if (control.IsDisposed || !control.IsHandleCreated) return;
        if (control.InvokeRequired)
        {
            try
            {
                control.BeginInvoke(() =>
                {
                    if (!control.IsDisposed) action();
                });
            }
            catch (InvalidOperationException)
            {
                // form is closing
            }
        }
        else
        {
            action();
        }
    }
}

/// <summary>A round status lamp with caption (Ready, Running, Auto, Pump, Alarm).</summary>
internal sealed class StatusLamp : Control
{
    private bool _on;
    private Color _onColor = UiTheme.Green;

    public StatusLamp(string caption, Color onColor)
    {
        Text = caption;
        _onColor = onColor;
        DoubleBuffered = true;
        Size = new Size(110, 34);
        Font = UiTheme.UiFont(10f, FontStyle.Bold);
        Margin = new Padding(4);
    }

    public bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            Invalidate();
        }
    }

    public Color OnColor
    {
        get => _onColor;
        set
        {
            _onColor = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? UiTheme.Panel);
        int d = Height - 10;
        var circle = new Rectangle(4, 5, d, d);
        using (var brush = new SolidBrush(_on ? _onColor : UiTheme.LampOff))
            g.FillEllipse(brush, circle);
        using (var pen = new Pen(Color.FromArgb(120, 120, 120)))
            g.DrawEllipse(pen, circle);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(d + 10, 0, Width - d - 10, Height), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}
