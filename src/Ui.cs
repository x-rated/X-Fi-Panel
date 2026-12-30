// The window: controls drawn to match WinUI 3 (Windows 11), on a Mica backdrop.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// WinUI 3 theme resources. Shapes keep their alpha; text colors are opaque.
class Theme {
    public bool Dark;
    public Color Text, Text2, Card, CardStroke, Control, ControlHover, ControlPressed, Stroke, StrokeBottom,
        Strong, ToggleOff, ToggleOffHover, ToggleOffPressed, SubtleHover, SubtlePressed, Thumb,
        Accent, AccentHover, AccentPressed, OnAccent, Focus, FocusInner;

    static Color C(uint argb) { return Color.FromArgb(unchecked((int)argb)); }

    public static Theme Create(bool dark, Color accent) {
        Theme t = new Theme();
        t.Dark = dark;
        t.Text = C(dark ? 0xFFFFFFFF : 0xFF1B1B1B);
        t.Text2 = C(dark ? 0xFFC8C8C8 : 0xFF5F5F5F);
        t.Card = C(dark ? 0x0DFFFFFFu : 0xB3FFFFFF);
        t.CardStroke = C(dark ? 0x19000000u : 0x0F000000u);
        t.Control = C(dark ? 0x0FFFFFFFu : 0xB3FFFFFF);
        t.ControlHover = C(dark ? 0x15FFFFFFu : 0x80F9F9F9);
        t.ControlPressed = C(dark ? 0x08FFFFFFu : 0x4DF9F9F9u);
        t.Stroke = C(dark ? 0x12FFFFFFu : 0x0F000000u);
        t.StrokeBottom = C(dark ? 0x18FFFFFFu : 0x29000000u);
        t.Strong = C(dark ? 0x8BFFFFFF : 0x72000000u);
        t.ToggleOff = C(dark ? 0x19000000u : 0x06000000u);
        t.ToggleOffHover = C(dark ? 0x0BFFFFFFu : 0x0F000000u);
        t.ToggleOffPressed = C(dark ? 0x12FFFFFFu : 0x18000000u);
        t.SubtleHover = C(dark ? 0x0FFFFFFFu : 0x09000000u);
        t.SubtlePressed = C(dark ? 0x0AFFFFFFu : 0x06000000u);
        t.Thumb = C(dark ? 0xFF454545 : 0xFFFFFFFF);
        t.Accent = accent;
        t.AccentHover = Color.FromArgb(230, accent);
        t.AccentPressed = Color.FromArgb(204, accent);
        t.OnAccent = dark ? Color.Black : Color.White;
        t.Focus = t.Text;
        t.FocusInner = dark ? Color.Black : Color.White;
        return t;
    }
}

struct Label {
    public string Text, Face; public int Size, Weight, Align; public Color Color; public Rectangle Rect;
}

class Panel64 : Form {
    const int W = 480, H = 648, Bar = 48, GroupTop = 88, CardTop = 232, CardH = 68, CardGap = 4;
    const string TextFace = "Segoe UI Variable Text", TitleFace = "Segoe UI Variable Display",
        SmallFace = "Segoe UI Variable Small", IconFace = "Segoe Fluent Icons";

    static readonly string[] ModeIcons = { "\uE8B2", "\uE7FC", "\uE8D6" };
    static readonly string[] Outputs = { "Headphones", "Speakers 2/2.1" };
    static readonly string[] OutputIcons = { "\uE7F6", "\uE7F5" };
    static readonly string[] EffectIcons = { "\uE93E", "\uE706", "\uE9E9", "\uE995", "\uE8BD" };

    readonly Effect[] fx = {
        new Effect("Surround",     "5b4777a4-8ad4-4d34-893a-df34da0e56ca", "a5a78ea4-c156-4db7-85aa-81cff1c3f192", 0.01f, null, 0),
        new Effect("Crystalizer",  "3cd83c04-868f-4f08-8d75-b4625ffe3b31", "0f03f0bb-72c7-4ec1-8422-7b8d7410694a", 0.01f, null, 0),
        new Effect("Speaker",      "0519a199-4bc2-4379-8ed8-3d4b26bdd5db", "dd527e35-21a5-4ca6-ab90-8ad464fb55e3", 1f, "91f69b76-147a-48e9-9cb2-875b03cbbd76", 0.06f),
        new Effect("Smart Volume", "9ad782d7-f46e-465c-8df5-3cda75424987", "80b0c7bb-0989-434e-af5b-fb9020f471b3", 0.01f, null, 0),
        new Effect("Dialog Plus",  "ea3137f9-be10-4eaa-8fce-a36988bca7dd", "a79717e9-81cf-4272-adc6-d12b69b389a0", 0.01f, null, 0)
    };

    readonly List<string> ids = new List<string>();                       // focus order
    readonly Dictionary<string, Rectangle> hit = new Dictionary<string, Rectangle>();
    readonly Dictionary<string, float> now = new Dictionary<string, float>(), goal = new Dictionary<string, float>();
    readonly Dictionary<string, IntPtr> fonts = new Dictionary<string, IntPtr>();
    readonly Timer timer = new Timer();
    readonly List<Label> labels = new List<Label>();
    Theme theme;
    float s = 1;
    string hover, pressed, focus;
    bool keyboard, active = true;
    int busy = -1;   // mode being switched to

    public Panel64() {
        Text = "X-Fi Panel";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        theme = Theme.Create(Native.SystemDark(), Native.Accent(Native.SystemDark()));
        Layout_();
        timer.Interval = 15;
        timer.Tick += delegate { Step(); };
        Activated += delegate { active = true; if (pressed == null) Reload(); else Invalidate(); };
        Deactivate += delegate { active = false; keyboard = false; pressed = null; Invalidate(); };
    }

    // ---------------------------------------------------------------- layout (in 96 DPI units)
    void Layout_() {
        AddRadios(0, "mode", CtMode.Names);
        AddRadios(1, "out", Outputs);
        for (int i = 0; i < fx.Length; i++) {
            int y = CardTop + i * (CardH + CardGap);
            Add("sw" + i, new Rectangle(408, y + 10, 40, 20));
            Add("sl" + i, new Rectangle(56, y + 38, 392, 24));
        }
        Add("off", new Rectangle(16, CardTop + fx.Length * (CardH + CardGap) + 8, 448, 32));
        hit["min"] = new Rectangle(W - 138, 0, 46, Bar);       // caption buttons: not in the Tab order
        hit["close"] = new Rectangle(W - 46, 0, 46, Bar);
    }

    void Add(string id, Rectangle r) { ids.Add(id); hit[id] = r; }

    static Rectangle Group(int row) { return new Rectangle(16, GroupTop + row * (CardH + CardGap), 448, CardH); }

    // A horizontal row of radio buttons under the group's header; each is as wide as its circle and label.
    void AddRadios(int row, string prefix, string[] items) {
        int x = 60, y = Group(row).Y + 36;
        for (int n = 0; n < items.Length; n++) {
            int width = 28 + TextWidth(items[n]) + 4;
            Add(prefix + n, new Rectangle(x, y, width, 24));
            x += width + 24;
        }
    }

    // ---------------------------------------------------------------- state
    void Safe(Action a) {
        try { a(); }
        catch (Exception ex) { pressed = null; MessageBox.Show(this, ex.Message, "X-Fi Panel"); }
    }

    void Reload() {
        Safe(delegate { Store.ReadSetup(); foreach (Effect e in fx) Store.Read(e); });
        Invalidate();
    }

    bool Enabled_(string id) { return busy < 0 && (id != "off" || Array.Exists(fx, e => e.On)); }

    void Click_(string id) {
        if (!Enabled_(id)) return;
        int n = id[id.Length - 1] - '0';
        if (id == "min") { hover = null; WindowState = FormWindowState.Minimized; }
        else if (id == "close") { Close(); return; }
        else if (id.StartsWith("mode")) SelectMode(n);
        else if (id.StartsWith("out")) Safe(delegate { Store.WriteSpeakers(n == 0); });
        else if (id.StartsWith("sw")) { fx[n].On = !fx[n].On; Safe(delegate { Store.WriteOn(fx[n]); }); }
        else if (id == "off") Safe(delegate { foreach (Effect e in fx) { e.On = false; Store.WriteOn(e); } });
        Invalidate();
    }

    void SelectMode(int mode) {
        if (mode == Store.Mode) return;
        busy = mode;
        Cursor = Cursors.WaitCursor;
        Refresh();                     // switching blocks for a moment, show the choice first
        Safe(delegate { Store.WriteMode(mode); });
        Cursor = Cursors.Default;
        busy = -1;
        Reload();
    }

    void SetLevel(int i, int v) {
        v = Math.Max(0, Math.Min(100, v));
        if (v == fx[i].Level) return;
        fx[i].Level = v;
        Invalidate();
        Safe(delegate { Store.WriteLevel(fx[i]); });
    }

    void SetLevelAt(int i, int x) {
        Rectangle r = hit["sl" + i];
        SetLevel(i, (int)Math.Round((x - r.X - 11) * 100.0 / (r.Width - 22)));
    }

    // ---------------------------------------------------------------- animation
    float Anim(string key, float target) {
        float v;
        if (!now.TryGetValue(key, out v)) now[key] = v = target;
        goal[key] = target;
        if (Math.Abs(v - target) > 0.005f) timer.Start();
        return v;
    }

    void Step() {
        bool moving = false;
        foreach (KeyValuePair<string, float> g in goal) {
            float v = now[g.Key], d = g.Value - v;
            if (d == 0) continue;
            if (Math.Abs(d) <= 0.005f) now[g.Key] = g.Value;
            else { now[g.Key] = v + d * 0.35f; moving = true; }
        }
        if (!moving) timer.Stop();
        Invalidate();
    }

    static Color Mix(Color a, Color b, float t) {
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    // rest, hover or pressed color, swapped at once: a cross-fade flickers on the translucent fills.
    Color State(string id, Color rest, Color over, Color down) {
        if (!Enabled_(id)) return rest;
        if (pressed == id && hover == id) return down;
        return hover == id || pressed == id ? over : rest;
    }

    // ---------------------------------------------------------------- drawing
    static GraphicsPath Round(RectangleF r, float radius) {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Color c, RectangleF r, float radius) {
        using (GraphicsPath p = Round(r, radius))
        using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
    }

    static void Stroke(Graphics g, Color c, RectangleF r, float radius, float width) {
        r.Inflate(-width / 2, -width / 2);
        using (GraphicsPath p = Round(r, radius - width / 2))
        using (Pen pen = new Pen(c, width)) g.DrawPath(pen, p);
    }

    static void Dot(Graphics g, Color c, float cx, float cy, float diameter) {
        using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - diameter / 2, cy - diameter / 2, diameter, diameter);
    }

    // WinUI "elevation" border: a soft outline with a stronger bottom edge.
    void Elevation(Graphics g, RectangleF r, float radius) {
        Stroke(g, theme.Stroke, r, radius, 1);
        using (Pen pen = new Pen(theme.StrokeBottom, 1)) g.DrawLine(pen, r.X + radius, r.Bottom - 0.5f, r.Right - radius, r.Bottom - 0.5f);
    }

    void Write(string text, string face, int size, int weight, Color color, Rectangle r, int align) {
        Label l = new Label();
        l.Text = text; l.Face = face; l.Size = size; l.Weight = weight; l.Color = color; l.Rect = r; l.Align = align;
        labels.Add(l);
    }

    void Icon_(string glyph, int size, Color color, Rectangle r) { Write(glyph, IconFace, size, 400, color, r, 1); }

    void DrawRadios(Graphics g, int row, string header, string icon, string prefix, string[] items, int active) {
        Rectangle card = Group(row);
        Fill(g, theme.Card, card, 6);
        Stroke(g, theme.CardStroke, card, 6, 1);
        Icon_(icon, 18, theme.Text, new Rectangle(28, card.Y + 10, 20, 20));
        Write(header, TextFace, 14, 400, theme.Text, new Rectangle(60, card.Y + 8, 180, 24), 0);
        for (int n = 0; n < items.Length; n++) {
            Rectangle r = hit[prefix + n];
            DrawRadio(g, prefix + n, r, n == active);
            Write(items[n], TextFace, 14, 400, theme.Text, new Rectangle(r.X + 28, r.Y, r.Width - 20, r.Height), 0);
        }
    }

    // 20 px circle; the dot is 12 px, grows to 14 px on hover and shrinks to 10 px when pressed.
    void DrawRadio(Graphics g, string id, Rectangle r, bool on) {
        float cx = r.X + 10, cy = r.Y + r.Height / 2f;
        bool down = pressed == id && hover == id;
        float t = Anim(id + ".on", on ? 1 : 0);
        float dot = Anim(id + ".dot", down ? 10 : hover == id && on ? 14 : on ? 12 : 0);
        // WinUI swaps the radio's brushes at once on hover and press, without a cross-fade.
        bool over = hover == id;
        Color off = down ? theme.ToggleOffPressed : over ? theme.ToggleOffHover : theme.ToggleOff;
        Color lit = down ? theme.AccentPressed : over ? theme.AccentHover : theme.Accent;
        Dot(g, Mix(off, lit, t), cx, cy, 20);
        if (t < 1) {
            using (Pen pen = new Pen(Color.FromArgb((int)(theme.Strong.A * (1 - t)), theme.Strong), 1))
                g.DrawEllipse(pen, cx - 9.5f, cy - 9.5f, 19, 19);
        }
        if (dot > 0.5f) Dot(g, on ? theme.OnAccent : theme.Text2, cx, cy, dot);
    }

    static int TextWidth(string text) {
        using (Font f = new Font(TextFace, 14, FontStyle.Regular, GraphicsUnit.Pixel))
            return TextRenderer.MeasureText(text, f, Size.Empty, TextFormatFlags.NoPadding).Width;
    }

    void DrawToggle(Graphics g, int i) {
        string id = "sw" + i;
        Rectangle r = hit[id];
        bool on = fx[i].On, down = pressed == id;
        float t = Anim(id + ".on", on ? 1 : 0);
        Color off = State(id, theme.ToggleOff, theme.ToggleOffHover, theme.ToggleOffPressed);
        Color lit = State(id, theme.Accent, theme.AccentHover, theme.AccentPressed);
        Fill(g, Mix(off, lit, t), r, 10);
        if (t < 1) Stroke(g, Color.FromArgb((int)(theme.Strong.A * (1 - t)), theme.Strong), r, 10, 1);
        float h = Anim(id + ".knob", down ? 14 : hover == id ? 14 : 12);
        float w = Anim(id + ".wide", down ? 17 : hover == id ? 14 : 12);
        float left = r.X + 10 - h / 2, right = r.Right - 10 + h / 2 - w;   // a pressed knob stretches towards the middle
        float x = left + (right - left) * t;
        Fill(g, Mix(theme.Text2, theme.OnAccent, t), new RectangleF(x, r.Y + 10 - h / 2, w, h), h / 2);
        Write(on ? "On" : "Off", TextFace, 14, 400, theme.Text, new Rectangle(r.X - 44, r.Y - 2, 32, 24), 2);
    }

    void DrawSlider(Graphics g, int i) {
        string id = "sl" + i;
        Rectangle r = hit[id];
        bool on = fx[i].On;
        float x = r.X + 11 + (r.Width - 22) * fx[i].Level / 100f, mid = r.Y + r.Height / 2f;
        Color value = on ? State(id, theme.Accent, theme.AccentHover, theme.AccentPressed) : theme.Strong;
        Fill(g, theme.Strong, new RectangleF(r.X + 9, mid - 2, r.Width - 18, 4), 2);
        if (on) Fill(g, value, new RectangleF(r.X + 9, mid - 2, x - r.X - 9, 4), 2);   // an effect that is off has a plain rail
        Dot(g, theme.Stroke, x, mid + 0.5f, 22);
        Dot(g, theme.Thumb, x, mid, 20);
        float dot = Anim(id + ".dot", pressed == id ? 10 : hover == id ? 14 : 12);
        Dot(g, value, x, mid, dot);
    }

    void FocusRing(Graphics g) {
        if (!keyboard || focus == null) return;
        RectangleF r = hit[focus];
        float radius = focus.StartsWith("sw") ? 13 : 7;
        if (focus.StartsWith("mode") || focus.StartsWith("out")) r.Inflate(2, 0);
        r.Inflate(3, 3);
        Stroke(g, theme.Focus, r, radius, 2);
        r.Inflate(-2, -2);
        Stroke(g, theme.FocusInner, r, radius - 2, 1);
    }

    // 48 px title bar with its own caption buttons; the window cannot be maximized, so that one is disabled.
    void DrawTitleBar(Graphics g) {
        DrawIcon(g);
        Color text = active ? theme.Text : theme.Text2;
        Color off = theme.Dark ? Color.FromArgb(93, 93, 93) : Color.FromArgb(160, 160, 160);
        Write("X-Fi Panel", SmallFace, 12, 400, text, new Rectangle(44, 0, 200, Bar), 0);

        Color clear = Color.FromArgb(0, theme.SubtleHover), red = Color.FromArgb(196, 43, 28);
        Fill(g, State("min", clear, theme.SubtleHover, theme.SubtlePressed), hit["min"], 0.1f);
        Fill(g, State("close", Color.FromArgb(0, red), red, Color.FromArgb(230, red)), hit["close"], 0.1f);
        Icon_("\uE921", 10, text, hit["min"]);
        Icon_("\uE922", 10, off, new Rectangle(W - 92, 0, 46, Bar));
        Icon_("\uE8BB", 10, hover == "close" ? Color.White : text, hit["close"]);
    }

    // Draws all shapes and collects the texts, which are drawn afterwards.
    List<Label> Render(Graphics g) {
        labels.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        DrawTitleBar(g);
        Write("Sound Blaster X-Fi Titanium HD", TitleFace, 20, 600, theme.Text, new Rectangle(20, Bar + 4, 440, 28), 0);

        int shownMode = busy >= 0 ? busy : Store.Mode;
        DrawRadios(g, 0, "Mode", ModeIcons[Math.Max(0, shownMode)], "mode", CtMode.Names, shownMode);
        int output = Store.Headphones ? 0 : 1;
        DrawRadios(g, 1, "Output", OutputIcons[output], "out", Outputs, output);

        for (int i = 0; i < fx.Length; i++) {
            Rectangle card = new Rectangle(16, CardTop + i * (CardH + CardGap), 448, CardH);
            Fill(g, theme.Card, card, 6);
            Stroke(g, theme.CardStroke, card, 6, 1);
            Icon_(EffectIcons[i], 18, fx[i].On ? theme.Text : theme.Text2, new Rectangle(28, card.Y + 10, 20, 20));
            Write(fx[i].Name, TextFace, 14, 400, theme.Text, new Rectangle(60, card.Y + 8, 180, 24), 0);
            Write(fx[i].Level + " %", SmallFace, 12, 400, theme.Text2, new Rectangle(280, card.Y + 8, 72, 24), 2);
            DrawToggle(g, i);
            DrawSlider(g, i);
        }

        Rectangle off = hit["off"];
        Fill(g, State("off", theme.Control, theme.ControlHover, theme.ControlPressed), off, 4);
        Elevation(g, off, 4);
        bool enabled = Enabled_("off");
        Color label = !enabled ? (theme.Dark ? Color.FromArgb(120, 120, 120) : Color.FromArgb(155, 155, 155))
            : pressed == "off" ? theme.Text2 : theme.Text;
        Write("All effects off", TextFace, 14, 400, label, off, 1);
        FocusRing(g);
        return labels;
    }

    IntPtr FontFor(Label l) {
        string key = l.Face + "|" + l.Size + "|" + l.Weight;
        IntPtr f;
        if (!fonts.TryGetValue(key, out f))
            fonts[key] = f = Native.CreateFont(-(int)Math.Round(l.Size * s), 0, 0, 0, l.Weight, 0, 0, 0, 1, 0, 0, 4 /* antialiased */, 0, l.Face);
        return f;
    }

    void ClearFonts() {
        foreach (IntPtr f in fonts.Values) Native.DeleteObject(f);
        fonts.Clear();
    }

    Bitmap icon;

    void DrawIcon(Graphics g) {
        if (icon == null)
            using (Icon i = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) icon = i.ToBitmap();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(icon, new Rectangle(16, (Bar - 16) / 2, 16, 16));
    }

    void Paint_() {
        Native.PAINTSTRUCT ps;
        IntPtr target = Native.BeginPaint(Handle, out ps);
        int width = ClientSize.Width, height = ClientSize.Height;
        if (width > 0 && height > 0)
            Native.Present(target, width, height, delegate(IntPtr dc, IntPtr bits) {
                List<Label> texts;
                using (Bitmap bmp = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits))
                using (Graphics g = Graphics.FromImage(bmp)) {
                    g.ScaleTransform(s, s);
                    texts = Render(g);
                }
                IntPtr ux = Native.OpenThemeData(Handle, "Window");
                foreach (Label l in texts) {
                    Rectangle r = new Rectangle((int)Math.Round(l.Rect.X * s), (int)Math.Round(l.Rect.Y * s),
                        (int)Math.Round(l.Rect.Width * s), (int)Math.Round(l.Rect.Height * s));
                    Native.Text(ux, dc, l.Text, FontFor(l), l.Color, r, l.Align);
                }
                Native.CloseThemeData(ux);
            });
        Native.EndPaint(Handle, ref ps);
    }

    // ---------------------------------------------------------------- window messages
    // No system menu, so that Windows does not draw its own small caption buttons over ours.
    protected override CreateParams CreateParams {
        get {
            CreateParams cp = base.CreateParams;
            cp.Style &= ~0x00080000;   // WS_SYSMENU
            cp.Style |= 0x00020000;    // WS_MINIMIZEBOX
            return cp;
        }
    }

    void Fit(uint dpi) {
        s = dpi / 96f;
        ClearFonts();
        // Window size for this monitor's DPI (title bar and borders scale too).
        CreateParams cp = CreateParams;
        Native.RECT r = new Native.RECT();
        r.right = (int)Math.Round(W * s); r.bottom = (int)Math.Round(H * s);
        Native.AdjustWindowRectExForDpi(ref r, cp.Style, false, cp.ExStyle, dpi);
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, r.right - r.left, r.bottom /* no system caption */, 0x36 /* frame changed, no move */);
        Native.SetIcons(Handle, dpi);
        Invalidate();
    }

    void ApplyTheme() {
        bool dark = Native.SystemDark();
        theme = Theme.Create(dark, Native.Accent(dark));
        Native.Mica(Handle, dark);
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        Fit(Native.GetDpiForWindow(Handle));
        ApplyTheme();
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        Fit(Native.GetDpiForWindow(Handle));
        CenterToScreen();
    }

    protected override void WndProc(ref Message m) {
        switch (m.Msg) {
            case Native.WM_NCCALCSIZE: {
                if (m.WParam == IntPtr.Zero) break;
                // Keep the default side and bottom frame, but give the title bar area to the client.
                int top = Marshal.ReadInt32(m.LParam, 4);
                base.WndProc(ref m);
                Marshal.WriteInt32(m.LParam, 4, top);
                return;
            }
            case Native.WM_NCHITTEST: {
                base.WndProc(ref m);
                long l = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(l & 0xFFFF), (short)(l >> 16 & 0xFFFF)));
                if (m.Result == (IntPtr)1 /* HTCLIENT */ && p.Y < Bar * s && HitTest(new Point((int)(p.X / s), (int)(p.Y / s))) == null)
                    m.Result = (IntPtr)2;   // HTCAPTION: drag the window
                return;
            }
            case Native.WM_PAINT: Paint_(); return;
            case Native.WM_ERASEBKGND: m.Result = (IntPtr)1; return;
            case Native.WM_DPICHANGED: {
                uint dpi = (uint)(m.WParam.ToInt64() & 0xFFFF);
                Native.RECT r = (Native.RECT)m.GetLParam(typeof(Native.RECT));
                Native.SetWindowPos(Handle, IntPtr.Zero, r.left, r.top, r.right - r.left, r.bottom - r.top, 0x14 /* no z-order, no activate */);
                Fit(dpi);
                return;
            }
            case Native.WM_SETTINGCHANGE:
            case Native.WM_DWMCOLORIZATIONCOLORCHANGED:
                base.WndProc(ref m);
                ApplyTheme();
                return;
        }
        base.WndProc(ref m);
    }

    // ---------------------------------------------------------------- mouse and keyboard
    Point Logical(MouseEventArgs e) { return new Point((int)(e.X / s), (int)(e.Y / s)); }

    string HitTest(Point p) {
        if (hit["min"].Contains(p)) return "min";
        if (hit["close"].Contains(p)) return "close";
        foreach (string id in ids) {
            Rectangle r = hit[id];
            if (id.StartsWith("sw")) r = Rectangle.FromLTRB(r.X - 44, r.Y - 4, r.Right + 4, r.Bottom + 4);   // the On/Off label toggles too
            if (r.Contains(p)) return id;
        }
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs m) {
        Point p = Logical(m);
        if (pressed != null && pressed.StartsWith("sl")) { SetLevelAt(pressed[2] - '0', p.X); return; }
        string id = HitTest(p);
        if (id != hover) { hover = id; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs m) {
        if (m.Button != MouseButtons.Left) return;
        Point p = Logical(m);
        string id = HitTest(p);
        keyboard = false;
        if (id != null && Enabled_(id)) {
            pressed = hover = focus = id;
            if (id.StartsWith("sl")) SetLevelAt(id[2] - '0', p.X);
        }
        Invalidate();
    }

    // Like a WinUI button: the action runs when the mouse is released over the control it went down on.
    protected override void OnMouseUp(MouseEventArgs m) {
        if (m.Button != MouseButtons.Left || pressed == null) return;
        string id = pressed;
        pressed = null;
        hover = HitTest(Logical(m));
        if (hover == id && !id.StartsWith("sl")) Click_(id);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs m) {
        string id = HitTest(Logical(m));
        if (id != null && id.StartsWith("sl")) SetLevel(id[2] - '0', fx[id[2] - '0'].Level + Math.Sign(m.Delta) * 2);
    }

    void Move_(int step) {
        int i = focus == null ? (step > 0 ? -1 : 0) : ids.IndexOf(focus);
        for (int n = 0; n < ids.Count; n++) {
            i = (i + step + ids.Count) % ids.Count;
            if (Enabled_(ids[i])) break;
        }
        focus = ids[i];
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        bool slider = focus != null && focus.StartsWith("sl");
        int i = slider ? focus[2] - '0' : 0;
        switch (key) {
            case Keys.Alt | Keys.F4: Close(); return true;
            case Keys.Tab: Move_(1); break;
            case Keys.Shift | Keys.Tab: Move_(-1); break;
            case Keys.Left: case Keys.Down:
                if (slider) SetLevel(i, fx[i].Level - 1); else Move_(-1);
                break;
            case Keys.Right: case Keys.Up:
                if (slider) SetLevel(i, fx[i].Level + 1); else Move_(1);
                break;
            case Keys.PageDown: if (slider) SetLevel(i, fx[i].Level - 10); break;
            case Keys.PageUp: if (slider) SetLevel(i, fx[i].Level + 10); break;
            case Keys.Home: if (slider) SetLevel(i, 0); break;
            case Keys.End: if (slider) SetLevel(i, 100); break;
            case Keys.Space: case Keys.Enter:
                if (focus != null && keyboard) Click_(focus);
                break;
            default: return base.ProcessCmdKey(ref msg, key);
        }
        keyboard = true;
        Invalidate();
        return true;
    }

    protected override void Dispose(bool disposing) {
        ClearFonts();
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    [STAThread]
    static void Main(string[] args) {
        Store.Demo = Array.IndexOf(args, "--demo") >= 0;
        Application.EnableVisualStyles();
        try { if (!Store.Demo) Store.FindDevices(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "X-Fi Panel"); return; }
        Application.Run(new Panel64());
    }
}
