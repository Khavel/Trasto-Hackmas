using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Trasto.Pet;

// The pet and backdrop share one drawing buffer. Only visible pet pixels and live links accept clicks.
internal sealed class Overlay : NativeWindow, IDisposable
{
    const int Layered = 0x80000, Transparent = 0x20, NoActivate = 0x08000000,
        Tool = 0x80, Topmost = 8, Popup = unchecked((int)0x80000000);
    nint memoryDc, dib, original;
    Bitmap? surface;
    Graphics? graphics;
    Painter? painter;
    float currentScale;
    bool visible;
    readonly ClickLayer link, pet, balloon;
    bool above = true;
    internal bool Fixed { get; set; }
    internal event Action<Point,bool>? Moved;
    internal event Action? Deactivated;
    (Point Destination, float Scale, int Pose, float X, float Y, Pin Pin, bool PermissionBadge)? painted;
    internal Point Centre { get; private set; }
    internal float Scale => currentScale;
    internal Image? Badge(Pin pin) => painter?.Badge(pin);
    internal event Action? PetRequested;
    internal event Action? OpenRequested;

    internal Overlay()
    {
        CreateHandle(new CreateParams
        {
            Caption = "Trasto", Style = Popup, ExStyle = Layered | Transparent | Tool | NoActivate | Topmost,
            X = 0, Y = 0, Width = 1, Height = 1
        });
        balloon = new ClickLayer(Handle,Ui.Notification,false,null);
        link = new ClickLayer(Handle, Ui.Pick("Open Trasto card","Abrir tarjeta de Trasto"), false, () => OpenRequested?.Invoke());
        pet = new ClickLayer(Handle, Ui.Wake, true, () => PetRequested?.Invoke(),this);
    }

    internal void SetAbove(bool enabled)
    {
        if (above == enabled) return;
        above = enabled;
        // Order the owned layers along with the owner, without activating any of them.
        nint order = enabled ? -1 : 1; // HWND_TOPMOST or HWND_BOTTOM
        foreach (var window in enabled ? new[]{Handle,balloon.Handle,link.Handle,pet.Handle}
                                      : new[]{pet.Handle,link.Handle,balloon.Handle,Handle})
            SetWindowPos(window,order,0,0,0,0,0x213);
    }

    static void Reveal(nint window)
    {
        // SWP_SHOWWINDOW | NOACTIVATE | NOZORDER | NOMOVE | NOSIZE
        SetWindowPos(window,0,0,0,0,0,0x57);
    }

    internal void Hide()
    {
        link.Hide();
        balloon.Hide();
        pet.Hide();
        painted = null;
        if (visible) ShowWindow(Handle, 0);
        visible = false;
    }

    internal void Render(Frame frame, Card card, Pin pin, float scale, Rectangle area, PetPlace place, bool allowOpen)
    {
        if (painter == null || scale != currentScale)
        {
            ReleaseSurface();
            painter = new Painter(scale);
            currentScale = scale;
            var size = painter.Size;
            var header = new Header { Length = 40, Width = size.Width, Height = -size.Height, Planes = 1, Bits = 32 };
            memoryDc = CreateCompatibleDC(0);
            if (memoryDc == 0) throw new Win32Exception();
            dib = CreateDIBSection(memoryDc, ref header, 0, out var bits, 0, 0);
            if (dib == 0) throw new Win32Exception();
            original = SelectObject(memoryDc, dib);
            if (original == 0) throw new Win32Exception();
            surface = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
            graphics = Graphics.FromImage(surface);
        }
        painter.Paint(graphics!, frame, card, pin, backdropOnly: true);
        var dimensions = painter.Size;
        var destination = place.Origin(area,scale);
        Centre = PetPlace.CentreAt(destination,scale);
        var origin = new Point();
        // AC_SRC_OVER, zero flags, full opacity, AC_SRC_ALPHA.
        var blend = new Blend { ConstantAlpha = 255, AlphaFormat = 1 };
        if (!UpdateLayeredWindow(Handle, 0, ref destination, ref dimensions, memoryDc,
            ref origin, 0, ref blend, 2)) throw new Win32Exception();
        if (!visible) Reveal(Handle);
        visible = true;
        if (frame.Alpha > 0)
        {
            var position = PetPlace.Balloon(destination,area,scale);
            bool below = position.Y > Centre.Y;
            painter.PaintBubble(graphics!,card,frame.Alpha,below);
            balloon.Show(position,memoryDc,Point.Empty,new Size(dimensions.Width,(int)Math.Ceiling(121*scale)));
            if (allowOpen && card.Link && frame.Alpha == 1)
                link.Show(position, memoryDc, new Point(PetPlace.Px(20,scale),PetPlace.Px(below?25:13,scale)),
                    new Size((int)(260*scale),(int)(78*scale)));
            else link.Hide();
        }
        else { link.Hide(); balloon.Hide(); }
        var stamp = (destination, scale, frame.Pose, frame.X, frame.Y, pin, frame.PermissionBadge);
        if (painted == stamp) return;
        painter.PaintPet(graphics!, frame, pin);
        pet.Show(destination, memoryDc, Point.Empty, dimensions);
        painted = stamp;
    }

    void ReleaseSurface()
    {
        graphics?.Dispose();
        surface?.Dispose();
        painter?.Dispose();
        graphics = null;
        surface = null;
        painter = null;
        if (original != 0) SelectObject(memoryDc, original);
        if (dib != 0) DeleteObject(dib);
        if (memoryDc != 0) DeleteDC(memoryDc);
        original = dib = memoryDc = 0;
    }

    public void Dispose()
    {
        Hide();
        link.DestroyHandle();
        balloon.DestroyHandle();
        pet.DestroyHandle();
        ReleaseSurface();
        DestroyHandle();
    }

    // Per-pixel alpha leaves the empty margins, shadow and decorative effects click-through.
    sealed class ClickLayer : NativeWindow
    {
        readonly Action? clicked;
        readonly Overlay? ownerPet;
        Point start, anchor;
        bool dragging;
        Size threshold;
        readonly bool rightClick;
        bool shown;
        int pressed;
        internal ClickLayer(nint owner, string caption, bool rightClick, Action? clicked, Overlay? ownerPet = null)
        {
            this.clicked = clicked;
            this.ownerPet = ownerPet;
            this.rightClick = rightClick;
            CreateHandle(new CreateParams { Caption = caption, Parent = owner,
                Style = Popup, ExStyle = Layered | Tool | Topmost | (rightClick ? 0 : NoActivate) |
                    (clicked == null ? Transparent : 0), Width = 1, Height = 1 });
        }

        internal void Show(Point destination, nint dc, Point source, Size size)
        {
            destination.Offset(source);
            var blend = new Blend { ConstantAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, 0, ref destination, ref size, dc, ref source, 0, ref blend, 2))
            { Hide(); throw new Win32Exception(); }
            if (!shown) Reveal(Handle);
            shown = true;
        }

        internal void Hide()
        {
            if (shown) ShowWindow(Handle, 0);
            shown = false;
            EndPress();
        }

        static Point Pointer()
        {
            uint packed = GetMessagePos(); // screen coordinates of this message only
            return new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
        }

        void EndPress()
        {
            pressed = 0;
            dragging = false;
            if (GetCapture() == Handle) ReleaseCapture();
        }

        void MoveTo(Point now,bool final)
        {
            if (ownerPet == null || ownerPet.Fixed) return;
            if (!dragging && !PetPlace.PastThreshold(start,now,threshold)) return;
            dragging = true;
            ownerPet.Moved?.Invoke(new(anchor.X+now.X-start.X,anchor.Y+now.Y-start.Y),final);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x1C when m.WParam == 0: // WM_ACTIVATEAPP
                    ownerPet?.Deactivated?.Invoke();
                    break;
                case 0x10 when ownerPet != null: // Alt+F4 must not destroy only the pet layer.
                    ownerPet.Deactivated?.Invoke();
                    return;
                // A user click on the pet activates our thread so the menu loses focus
                // normally on an outside click. Alerts never request activation.
                case 0x21: m.Result = rightClick ? 1 : 3; return;
                case 0x20: Cursor.Current = dragging ? Cursors.SizeAll : Cursors.Hand; m.Result = 1; return;
                case 0x201:
                case 0x204 when rightClick:
                    if (!shown || dragging) return;
                    pressed = m.Msg;
                    if (pressed == 0x201 && ownerPet != null)
                    {
                        start = Pointer();
                        anchor = ownerPet.Centre;
                        threshold = SystemInformation.DragSize;
                        SetCapture(Handle);
                    }
                    return;
                case 0x200 when pressed == 0x201 && ownerPet != null:
                    if ((m.WParam & 1) != 0) MoveTo(Pointer(),false);
                    else EndPress();
                    return;
                case 0x215: // WM_CAPTURECHANGED
                case 0x1f: // WM_CANCELMODE
                    if (dragging) ownerPet?.Moved?.Invoke(ownerPet.Centre,true);
                    EndPress();
                    break;
                case 0x202:
                case 0x205 when rightClick:
                    if (pressed != m.Msg-1) return;
                    if (pressed == 0x201 && ownerPet != null) MoveTo(Pointer(),true);
                    bool fire = shown && !dragging;
                    EndPress();
                    if (fire) clicked?.Invoke();
                    return;
            }
            base.WndProc(ref m);
        }
    }

    [DllImport("user32.dll")] static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetCapture();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern uint GetMessagePos();
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd,nint order,int x,int y,int w,int h,uint flags);

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Length;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize;
        public int Xppm, Yppm;
        public uint Colors, Important;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend { public byte Operation, Flags, ConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(nint hwnd, nint dest, ref Point pos, ref Size size,
        nint source, ref Point offset, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint window, int command);
    [DllImport("gdi32.dll", SetLastError = true)] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern nint CreateDIBSection(nint dc, ref Header header,
        uint usage, out nint bits, nint map, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
