// X-Fi Panel - 64-bit replacement for the THX TruStudio Pro page of Creative's panel (SB1270).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[StructLayout(LayoutKind.Sequential)]
struct PKey { public Guid fmtid; public uint pid; }

[StructLayout(LayoutKind.Explicit, Size = 24)]
struct PVar {
    [FieldOffset(0)] public ushort vt;
    [FieldOffset(8)] public float f;
    [FieldOffset(8)] public short b;
    [FieldOffset(8)] public uint u;
}

[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig {
    void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
    void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string dev, int fxStore, ref PKey key, out PVar val);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string dev, int fxStore, ref PKey key, ref PVar val);
}

[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
class PolicyConfigClient { }

class Effect {
    public string Name, EnableId, LevelId, ExtraId; // ExtraId: second value written with the level
    public float LevelScale, ExtraScale;
    public bool On; public int Level = 50;
    public Effect(string name, string enable, string level, float scale, string extra, float extraScale) {
        Name = name; EnableId = enable; LevelId = level; LevelScale = scale;
        ExtraId = extra; ExtraScale = extraScale;
    }
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
    void EnumAudioEndpoints();
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
    [PreserveSig] int Activate(ref Guid iid, int context, IntPtr param, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
    void RegisterControlChangeNotify(); void UnregisterControlChangeNotify(); void GetChannelCount();
    void SetMasterVolumeLevel();
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
    void GetMasterVolumeLevel();
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    void SetChannelVolumeLevel(); void SetChannelVolumeLevelScalar(); void GetChannelVolumeLevel(); void GetChannelVolumeLevelScalar();
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

static class Card {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr device, uint code, byte[] input, int inLen, byte[] output, int outLen, out int done, IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    static IntPtr proxy, dsp;     // \\.\CTPROXY (card), \\.\EMUPIA (mixer)
    static long rootRef, cardRef, mode, engine, owner;

    static void Put(byte[] b, int at, int v) { BitConverter.GetBytes(v).CopyTo(b, at); }
    static void Put(byte[] b, int at, long v) { BitConverter.GetBytes(v).CopyTo(b, at); }

    static byte[] Request(int size, int command, int sub, long obj) {
        byte[] b = new byte[size];
        Put(b, 0, command); Put(b, 4, sub);
        if (size >= 16) Put(b, 8, obj);
        return b;
    }

    static byte[] Send(IntPtr device, byte[] input, int outLen, string step) {
        byte[] output = new byte[outLen];
        int done;
        if (!DeviceIoControl(device, 0xF7770000, input, input.Length, output, outLen, out done, IntPtr.Zero))
            throw new Exception(step + ": Windows error " + Marshal.GetLastWin32Error());
        return output;
    }

    // Replies start with an HRESULT.
    static byte[] Call(IntPtr device, byte[] input, int outLen, string step) {
        byte[] r = Send(device, input, outLen, step);
        int hr = BitConverter.ToInt32(r, 0);
        if (hr < 0) throw new Exception(step + ": the driver returned 0x" + hr.ToString("X8"));
        return r;
    }

    // Object handles are passed back to the driver, so anything that does not look like one stops the program.
    static long Handle(byte[] r, int at, string step) {
        long h = BitConverter.ToInt64(r, at);
        if ((ulong)h < 0xFFFF800000000000UL || (h & 7) != 0) throw new Exception(step + ": invalid handle " + h.ToString("X"));
        return h;
    }

    static IntPtr OpenDevice(string name) {
        IntPtr d = CreateFile(@"\\.\" + name, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (d == new IntPtr(-1)) throw new Exception("Cannot open " + name + ": Windows error " + Marshal.GetLastWin32Error());
        return d;
    }

    public static void Open() {
        proxy = OpenDevice(@"CTPROXY\IDriver");   // without \IDriver the driver answers "success" with an empty reply
        dsp = OpenDevice(@"EMUPIA\IDriver");
        long root = Handle(Send(proxy, Request(8, 6, 0, 0), 8, "root"), 0, "root");
        rootRef = root;
        long card = Handle(Call(proxy, Request(32, 2, 1, root), 16, "card"), 8, "card");
        cardRef = card;
        byte[] q = Request(40, 5, 0, card);
        int[] iid = { unchecked((int)0xFB92DC20), 0x11D3B314, unchecked((int)0xA0006EA6), unchecked((int)0x977B8EC9) };
        for (int i = 0; i < 4; i++) Put(q, 16 + i * 4, iid[i]);
        mode = Handle(Call(proxy, q, 16, "mode interface"), 8, "mode interface");
        engine = Handle(Send(dsp, Request(8, 0xC0, 4, 0), 16, "mixer"), 0, "mixer");
        owner = Handle(Call(dsp, Request(2208, 0xD9, 0, engine), 2192, "mixer owner"), 0x888, "mixer owner");
    }

    public static int Mode() {
        IntPtr buffer = Marshal.AllocHGlobal(16);
        try {
            byte[] r = Request(48, 12, 0, mode);
            Put(r, 16, 0x10000004); Put(r, 24, 4); Put(r, 28, buffer.ToInt64());
            return BitConverter.ToInt32(Call(proxy, r, 16, "read mode"), 8);
        } finally { Marshal.FreeHGlobal(buffer); }
    }

    static void SetProperty(int id, int value, string step) {
        byte[] r = Request(48, 12, 0, mode);
        Put(r, 16, id); Put(r, 20, 4); Put(r, 24, value);
        Call(proxy, r, 8, step);
    }

    static void Release(IntPtr device, int command, long obj, int type) {
        byte[] r = Request(24, command, 2, obj);
        Put(r, 16, type);
        Send(device, r, 8, "release");
    }

    public static void Close() {
        if (owner != 0) Release(dsp, 0xC3, owner, 2);
        if (engine != 0) Release(dsp, 0xC3, engine, 16);
        if (mode != 0) Release(proxy, 3, mode, 9);
        if (cardRef != 0) Release(proxy, 3, cardRef, 2);
        if (rootRef != 0) Release(proxy, 3, rootRef, 1);
        owner = engine = mode = cardRef = rootRef = 0;
        if (dsp != IntPtr.Zero) CloseHandle(dsp);
        if (proxy != IntPtr.Zero) CloseHandle(proxy);
        dsp = proxy = IntPtr.Zero;
    }

    static void Load(byte[] state) {
        int tail = (56 + state.Length + 7) & ~7;
        byte[] r = Request(tail + 16, 0xD9, 7, engine);
        Put(r, 40, owner); Put(r, 48, state.Length);
        state.CopyTo(r, 56);
        long loaded = Handle(Call(dsp, r, 16, "load state"), 8, "load state");
        Call(dsp, Request(16, 0xC5, 8, loaded), 8, "start state");
        byte[] d = Request(24, 0xD9, 4, engine);
        Put(d, 16, loaded);
        Call(dsp, d, 8, "connect state");
        Release(dsp, 0xC3, loaded, 3);
    }

    public static void Switch(int target, byte[] state) {
        SetProperty(0x10000001, target, "begin switch");
        try {
            byte[] clear = Request(24, 0xD9, 5, engine);
            Put(clear, 16, owner);
            Call(dsp, clear, 8, "clear mixer");
            SetProperty(0x10000002, target, "prepare mode");
            Load(state);
        } finally { SetProperty(0x10000003, target, "end switch"); }
    }
}

// Mode switching talks to the driver directly (see Card), no Creative software is needed.
static class CtMode {
    // Order of the buttons; Values are the driver's numbers, Files the factory mixer states in the driver package.
    public static readonly string[] Names = { "Entertainment", "Game", "Audio Creation" };
    static readonly int[] Values = { 1, 0, 2 };
    static readonly string[] Files = { "CTXFIEM.RFX", "CTXFIGM.RFX", "CTXFICM.RFX" };
    static readonly string[] Overrides = { "ent.rfx", "game.rfx", "creation.rfx" };

    // A state file placed next to the program wins over the factory one.
    static byte[] State(int index) {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Overrides[index]);
        if (!File.Exists(path)) {
            path = null;
            DateTime newest = DateTime.MinValue;
            string repository = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository");
            foreach (string package in Directory.GetDirectories(repository, "wdma_emu.inf_amd64_*")) {
                string file = Path.Combine(package, @"Win2K_XP\Data\" + Files[index]);
                if (File.Exists(file) && Directory.GetLastWriteTimeUtc(package) > newest) {
                    path = file;
                    newest = Directory.GetLastWriteTimeUtc(package);
                }
            }
            if (path == null) throw new Exception(Files[index] + " was not found in the installed driver package.");
        }
        byte[] state = File.ReadAllBytes(path);
        if (state.Length < 1000 || state[0] != 'L' || state[1] != 'I' || state[2] != 'S' || state[3] != 'T')
            throw new Exception(path + " is not a mixer state file.");
        return state;
    }

    static IAudioEndpointVolume Volume() {
        IMMDevice device;
        object volume;
        Guid iid = typeof(IAudioEndpointVolume).GUID;
        Marshal.ThrowExceptionForHR(((IMMDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out device));
        Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, IntPtr.Zero, out volume));
        return (IAudioEndpointVolume)volume;
    }

    // Returns the button index of the card's current mode, or -1 when it cannot be read.
    public static int Current() {
        try {
            Card.Open();
            return Array.IndexOf(Values, Card.Mode());
        } catch (Exception) { return -1; }
        finally { Card.Close(); }
    }

    public static void Set(int index) {
        try {
            byte[] state = State(index);
            Card.Open();
            if (Card.Mode() == Values[index]) return;
            IAudioEndpointVolume volume = Volume();
            float level; bool muted;
            Marshal.ThrowExceptionForHR(volume.GetMasterVolumeLevelScalar(out level));
            Marshal.ThrowExceptionForHR(volume.GetMute(out muted));
            Marshal.ThrowExceptionForHR(volume.SetMute(true, IntPtr.Zero));
            try { Card.Switch(Values[index], state); }
            finally {
                // The loaded state carries its own volume; moving the slider makes Windows send its value to the card again.
                Thread.Sleep(300);
                volume.SetMasterVolumeLevelScalar(0, IntPtr.Zero);
                volume.SetMasterVolumeLevelScalar(level, IntPtr.Zero);
                volume.SetMute(true, IntPtr.Zero);
                volume.SetMute(muted, IntPtr.Zero);
            }
            if (Card.Mode() != Values[index]) throw new Exception("the card stayed in another mode");
        } catch (Exception e) {
            throw new Exception("Mode switch failed: " + e.Message + "\nIf the sound stops, restart the computer.");
        } finally { Card.Close(); }
    }
}

static class Store {
    public static bool Demo;
    static readonly List<string> Devices = new List<string>();
    const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";

    // Active playback devices that have Creative's audio processing object attached.
    public static void FindDevices() {
        Devices.Clear();
        using (RegistryKey render = Registry.LocalMachine.OpenSubKey(Root)) {
            foreach (string id in render.GetSubKeyNames()) {
                using (RegistryKey dev = render.OpenSubKey(id))
                using (RegistryKey fx = render.OpenSubKey(id + @"\FxProperties")) {
                    if (fx == null || (Convert.ToInt32(dev.GetValue("DeviceState", 0)) & 0xF) != 1) continue;
                    foreach (string n in fx.GetValueNames()) {
                        string s = fx.GetValue(n) as string;
                        if (s != null && s.IndexOf("579065E3-8E95-45a4-975E-05E0B00B2F6E", StringComparison.OrdinalIgnoreCase) >= 0) {
                            Devices.Add("{0.0.0.00000000}." + id);
                            break;
                        }
                    }
                }
            }
        }
        if (Devices.Count == 0) throw new Exception("No active playback device with the Creative audio filter was found.");
    }

    static PKey Key(string id, uint pid = 0) { PKey k = new PKey(); k.fmtid = new Guid(id); k.pid = pid; return k; }

    static PVar Get(string id, int store = 1) {
        IPolicyConfig p = (IPolicyConfig)new PolicyConfigClient();
        PKey k = Key(id); PVar v;
        Marshal.ThrowExceptionForHR(p.GetPropertyValue(Devices[0], store, ref k, out v));
        return v;
    }

    static void Put(string id, PVar v, int store = 1, uint pid = 0) {
        IPolicyConfig p = (IPolicyConfig)new PolicyConfigClient();
        foreach (string d in Devices) {
            PKey k = Key(id, pid);
            Marshal.ThrowExceptionForHR(p.SetPropertyValue(d, store, ref k, ref v));
        }
    }

    // Speakers (effect store) and mode (device property store), values taken from registry snapshots.
    const string HpFlag = "e8d2d16c-a666-44a0-bb77-3051f7384d22", SpkType = "59fbb5c6-4c98-4741-adc0-40abb474a963";
    public static bool Headphones = true;
    public static int Mode = -1;

    public static void ReadSetup() {
        if (Demo) return;
        PVar t = Get(SpkType);
        if (t.vt == 19) Headphones = t.u == 2;
        Mode = CtMode.Current();
    }

    public static void WriteSpeakers(bool headphones) {
        Headphones = headphones;
        if (Demo) return;
        PVar v = new PVar(); v.vt = 11; v.b = (short)(headphones ? 1 : 0);
        Put(HpFlag, v);
        v = new PVar(); v.vt = 19; v.u = headphones ? 2u : 0u;
        Put(SpkType, v);
    }

    public static void WriteMode(int mode) {
        if (Demo) { Mode = mode; return; }
        CtMode.Set(mode);
        Mode = mode;
        // Endpoint property the old panel wrote on every mode change (1 = Entertainment).
        PVar v = new PVar(); v.vt = 19; v.u = mode == 0 ? 1u : 0u;
        Put("3c6db426-ecff-4e5c-b141-1a8dd906c3ec", v, 0);
        WriteSpeakers(Headphones);
    }

    public static void Read(Effect e) {
        if (Demo) return;
        PVar on = Get(e.EnableId), lv = Get(e.LevelId);
        if (on.vt == 11) e.On = on.b != 0;
        if (lv.vt == 4) e.Level = Math.Max(0, Math.Min(100, (int)Math.Round(lv.f / e.LevelScale)));
    }

    public static void WriteOn(Effect e) {
        if (Demo) return;
        PVar v = new PVar(); v.vt = 11; v.b = (short)(e.On ? 1 : 0);
        Put(e.EnableId, v);
    }

    public static void WriteLevel(Effect e) {
        if (Demo) return;
        PVar v = new PVar(); v.vt = 4; v.f = e.Level * e.LevelScale;
        Put(e.LevelId, v);
        if (e.ExtraId != null) { v.f = e.Level * e.ExtraScale; Put(e.ExtraId, v); }
    }
}

class Panel64 : Form {
    static readonly Color Bg = Color.FromArgb(18, 20, 26), Panel_ = Color.FromArgb(28, 31, 40),
        Accent = Color.FromArgb(64, 156, 255), Text1 = Color.FromArgb(238, 240, 245),
        Text2 = Color.FromArgb(140, 146, 160), Track = Color.FromArgb(52, 57, 70);
    const int W = 520, Top0 = 182, RowH = 78;

    readonly Effect[] fx = {
        new Effect("Surround",     "5b4777a4-8ad4-4d34-893a-df34da0e56ca", "a5a78ea4-c156-4db7-85aa-81cff1c3f192", 0.01f, null, 0),
        new Effect("Crystalizer",  "3cd83c04-868f-4f08-8d75-b4625ffe3b31", "0f03f0bb-72c7-4ec1-8422-7b8d7410694a", 0.01f, null, 0),
        new Effect("Speaker",      "0519a199-4bc2-4379-8ed8-3d4b26bdd5db", "dd527e35-21a5-4ca6-ab90-8ad464fb55e3", 1f, "91f69b76-147a-48e9-9cb2-875b03cbbd76", 0.06f),
        new Effect("Smart Volume", "9ad782d7-f46e-465c-8df5-3cda75424987", "80b0c7bb-0989-434e-af5b-fb9020f471b3", 0.01f, null, 0),
        new Effect("Dialog Plus",  "ea3137f9-be10-4eaa-8fce-a36988bca7dd", "a79717e9-81cf-4272-adc6-d12b69b389a0", 0.01f, null, 0)
    };
    readonly float s;
    int drag = -1;
    readonly Rectangle offBtn = new Rectangle(20, Top0 + 5 * RowH + 8, 480, 46);

    public Panel64() {
        using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
        Text = "X-Fi Panel";
        BackColor = Bg;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size((int)(W * s), (int)((Top0 + 5 * RowH + 74) * s));
        Activated += delegate { Reload(); };
    }

    void Safe(Action a) {
        try { a(); }
        catch (Exception ex) { drag = -1; MessageBox.Show(ex.Message, "X-Fi Panel"); }
    }

    void Reload() {
        if (drag >= 0) return;
        Safe(delegate { Store.ReadSetup(); foreach (Effect e in fx) Store.Read(e); });
        Invalidate();
    }

    static Rectangle RowRect(int i) { return new Rectangle(20, Top0 + i * RowH, 480, RowH - 8); }
    static Rectangle SwitchRect(int i) { return new Rectangle(436, Top0 + i * RowH + 12, 48, 24); }
    static Rectangle SliderRect(int i) { return new Rectangle(38, Top0 + i * RowH + 40, 390, 24); }

    // Selector rows: 0 = mode, 1 = output.
    static Rectangle SegRect(int row, int n, int count) {
        int width = 402 / count;
        return new Rectangle(100 + n * width, 76 + row * 48, width - 2, 40);
    }

    void DrawSelector(Graphics g, int row, string label, string[] items, int active) {
        Write(g, label, 14, FontStyle.Regular, Text2, new Rectangle(20, 76 + row * 48, 74, 40), StringAlignment.Near);
        for (int n = 0; n < items.Length; n++) {
            bool on = n == active;
            Rectangle r = SegRect(row, n, items.Length);
            Fill(g, on ? Accent : Panel_, r, 10);
            Write(g, items[n], 13, on ? FontStyle.Bold : FontStyle.Regular, on ? Color.White : Text2, r, StringAlignment.Center);
        }
    }

    static GraphicsPath Round(Rectangle r, int radius) {
        int d = radius * 2;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Color c, Rectangle r, int radius) {
        using (GraphicsPath p = Round(r, radius))
        using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
    }

    static void Write(Graphics g, string text, float px, FontStyle style, Color c, Rectangle r, StringAlignment align) {
        using (Font f = new Font("Segoe UI", px, style, GraphicsUnit.Pixel))
        using (SolidBrush b = new SolidBrush(c))
        using (StringFormat sf = new StringFormat()) {
            sf.Alignment = align; sf.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, r, sf);
        }
    }

    protected override void OnPaint(PaintEventArgs ev) {
        Graphics g = ev.Graphics;
        g.ScaleTransform(s, s);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        Write(g, "Sound Blaster X-Fi", 24, FontStyle.Bold, Text1, new Rectangle(20, 14, 480, 32), StringAlignment.Near);
        Write(g, "Titanium HD  ·  THX TruStudio Pro", 13, FontStyle.Regular, Text2, new Rectangle(20, 46, 480, 20), StringAlignment.Near);
        DrawSelector(g, 0, "Mode", CtMode.Names, Store.Mode);
        DrawSelector(g, 1, "Output", new string[] { "Headphones", "Speakers 2/2.1" }, Store.Headphones ? 0 : 1);
        for (int i = 0; i < fx.Length; i++) {
            Effect e = fx[i];
            Fill(g, Panel_, RowRect(i), 12);
            Write(g, e.Name, 16, FontStyle.Bold, e.On ? Text1 : Text2, new Rectangle(34, Top0 + i * RowH + 10, 250, 28), StringAlignment.Near);
            Write(g, e.Level + " %", 14, FontStyle.Regular, Text2, new Rectangle(330, Top0 + i * RowH + 10, 90, 28), StringAlignment.Far);
            Rectangle sw = SwitchRect(i);
            Fill(g, e.On ? Accent : Track, sw, 12);
            g.FillEllipse(Brushes.White, e.On ? sw.Right - 21 : sw.X + 3, sw.Y + 3, 18, 18);
            Rectangle sl = SliderRect(i);
            int x = sl.X + sl.Width * e.Level / 100;
            Fill(g, Track, new Rectangle(sl.X, sl.Y + 9, sl.Width, 6), 3);
            if (x - sl.X >= 6) Fill(g, e.On ? Accent : Text2, new Rectangle(sl.X, sl.Y + 9, x - sl.X, 6), 3);
            using (SolidBrush knob = new SolidBrush(e.On ? Text1 : Text2)) g.FillEllipse(knob, x - 8, sl.Y + 4, 16, 16);
        }
        Fill(g, Track, offBtn, 12);
        Write(g, "All effects off", 15, FontStyle.Regular, Text1, offBtn, StringAlignment.Center);
    }

    Point Logical(MouseEventArgs e) { return new Point((int)(e.X / s), (int)(e.Y / s)); }

    void SetLevel(int i, int x) {
        Rectangle sl = SliderRect(i);
        int v = Math.Max(0, Math.Min(100, (int)Math.Round((x - sl.X) * 100.0 / sl.Width)));
        if (v == fx[i].Level) return;
        fx[i].Level = v;
        Invalidate();
        Safe(delegate { Store.WriteLevel(fx[i]); });
    }

    void EffectsOff() {
        Safe(delegate {
            foreach (Effect e in fx) { e.On = false; Store.WriteOn(e); }
        });
        Invalidate();
    }

    void SelectMode(int mode) {
        Cursor = Cursors.WaitCursor;
        Safe(delegate { Store.WriteMode(mode); });
        Cursor = Cursors.Default;
        Reload();
    }

    protected override void OnMouseDown(MouseEventArgs m) {
        if (m.Button != MouseButtons.Left) return;
        Point p = Logical(m);
        for (int n = 0; n < CtMode.Names.Length; n++)
            if (SegRect(0, n, CtMode.Names.Length).Contains(p)) { SelectMode(n); return; }
        for (int n = 0; n < 2; n++) {
            bool headphones = n == 0;
            if (SegRect(1, n, 2).Contains(p)) { Safe(delegate { Store.WriteSpeakers(headphones); }); Invalidate(); return; }
        }
        for (int i = 0; i < fx.Length; i++) {
            if (SwitchRect(i).Contains(p)) {
                fx[i].On = !fx[i].On;
                Effect e = fx[i];
                Safe(delegate { Store.WriteOn(e); });
                Invalidate();
                return;
            }
            Rectangle hit = SliderRect(i);
            hit.Inflate(10, 2);
            if (hit.Contains(p)) { drag = i; SetLevel(i, p.X); return; }
        }
        if (offBtn.Contains(p)) EffectsOff();
    }

    protected override void OnMouseMove(MouseEventArgs m) { if (drag >= 0) SetLevel(drag, Logical(m).X); }
    protected override void OnMouseUp(MouseEventArgs m) { drag = -1; }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args) {
        Store.Demo = Array.IndexOf(args, "--demo") >= 0;
        if (!Store.Demo) SetProcessDPIAware();
        Application.EnableVisualStyles();
        try { if (!Store.Demo) Store.FindDevices(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "X-Fi Panel"); return; }
        Application.Run(new Panel64());
    }
}
