using System;
using System.Windows.Media.Media3D;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;
using Microsoft.Win32;
using F = System.Windows.Forms;
[assembly:System.Reflection.AssemblyTitle("PodBloom")]
[assembly:System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly:System.Reflection.AssemblyProduct("PodBloom")]
enum LidEvent
{
    None,
    Open,
    Close
}
class Lid
{
    DateTime last;
    bool? opened;
    int count;
    public LidEvent Accept(byte[] b, int model, int strength, DateTime now)
    {
        if (strength < -76 || b.Length < 10 || b[0] != 7 || b[1] + 2 > b.Length || b[3] != model || b[4] != 32 ||
            b[2] != 1)
            return LidEvent.None;
        if ((b[5] & 0x54) == 0)
            return LidEvent.None;
        bool open = (b[8] & 8) == 0;
        int c = b[8] & 7;
        var age = (now - last).TotalSeconds;
        // Two buds can report the previous cycle briefly after the case changes state.
        if (age < 3 && (c == ((count + 7) & 7) || (open && opened == false && c == count)))
            return LidEvent.None;
        bool changed = opened != open || (open && (c != count || age > 35));
        last = now;
        count = c;
        opened = open;
        if (!changed)
            return LidEvent.None;
        return open ? LidEvent.Open : LidEvent.Close;
    }
}
partial class Bloom : Window
{
    Grid card;
    TextBlock title, state;
    Button connect;
    F.NotifyIcon tray;
    Pods device;
    BluetoothLEAdvertisementWatcher scan;
    System.Collections.Generic.Dictionary<int, Lid> lids = new System.Collections.Generic.Dictionary<int, Lid>();
    System.Collections.Generic.List<Pods> paired = new System.Collections.Generic.List<Pods>();
    string shownArt;
    void SelectPods(Pods d)
    {
        var key = Pods.Art(d.model, d.name);
        if (key == null)
            return;
        if (device == null || d.id != device.id || d.model != device.model)
            Battery(null);
        device = d;
        title.Text = d.name;
        if (key == shownArt)
            return;
        var photo = Find<Image>("photo");
        var img = new BitmapImage();
        using (var stream = GetType().Assembly.GetManifestResourceStream(key))
        {
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 360;
            img.StreamSource = stream;
            img.EndInit();
            img.Freeze();
        }
        photo.Source = img;
        photo.Height = key == "pro" ? 166 : 106;
        photo.Margin = key == "pro" ? new Thickness(0, -28, 0, -14) : new Thickness(0, -3, 0, 3);
        shownArt = key;
        Find<TextBlock>("label0").Text = d.Max ? "耳机" : "左耳";
        for (int j = 1; j <= 2; j++)
            ((FrameworkElement)Find<TextBlock>("label" + j).Parent).Visibility =
                d.Max ? Visibility.Collapsed : Visibility.Visible;
    }
    DateTime hide, refresh, retry;
    bool online, busy, failed, quit;
    const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
    T Find<T>(string name)
        where T : class
    {
        return card.FindName(name) as T;
    }
    public Bloom()
    {
        Title = "PodBloom";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 424;
        Height = 276;
        using (var stream = GetType().Assembly.GetManifestResourceStream("card")) card =
            (Grid)System.Windows.Markup.XamlReader.Load(stream);
        Content = card;
        title = Find<TextBlock>("title");
        state = Find<TextBlock>("state");
        connect = Find<Button>("connect");
        connect.Click += (s, e) => Link();
        connect.RenderTransform = new ScaleTransform();
        connect.ApplyTemplate();
        lens = (Image)connect.Template.FindName("lens", connect);
        arcs = (Image)connect.Template.FindName("arcs", connect);
        arcs.Source = reflections;
        halo = (Border)connect.Template.FindName("halo", connect);
        ripple = (Border)connect.Template.FindName("ripple", connect);
        halo.Background = spot;
        ripple.Background = wave;
        var surface = (Grid)connect.Template.FindName("fluid", connect);
        SetupMesh(surface);
        sheen = (Border)connect.Template.FindName("sheen", connect);
        edgeLight = (Border)connect.Template.FindName("edgeLight", connect);
        sheen.Background = glow;
        edgeLight.BorderBrush = glint;
        connect.MouseEnter += (s, e) =>
        {
            if (!held && connect.IsEnabled && SystemParameters.ClientAreaAnimation)
                Hover(e.GetPosition(connect));
        };
        connect.MouseMove += (s, e) =>
        {
            if (held)
                Pull(e.GetPosition(connect));
            else if (hovering)
                Aim(e.GetPosition(connect));
        };
        connect.MouseLeave += (s, e) =>
        {
            if (!held)
                hovering = false;
        };
        connect.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (!connect.IsEnabled || leaving)
                return;
            e.Handled = true;
            if (connect.CaptureMouse())
                Grab(e.GetPosition(connect));
        };
        connect.PreviewMouseLeftButtonUp += (s, e) =>
        {
            if (!held)
                return;
            e.Handled = true;
            Point p = e.GetPosition(connect);
            Pull(p);
            bool inside = p.X >= 0 && p.X <= connect.ActualWidth && p.Y >= 0 && p.Y <= connect.ActualHeight;
            bool click = Release(inside);
            connect.ReleaseMouseCapture();
            if (click && !leaving && connect.IsEnabled)
                Link();
        };
        connect.LostMouseCapture += (s, e) =>
        {
            if (held)
                Release(false);
        };
        connect.IsVisibleChanged += (s, e) =>
        {
            if (!connect.IsVisible)
                Rest();
        };
        connect.IsEnabledChanged += (s, e) =>
        {
            if (!connect.IsEnabled)
                hovering = false;
        };
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Button.IsPressedProperty, typeof(Button))
            .AddValueChanged(connect, (s, e) =>
                                      { PressGlass(connect.IsPressed); });
        Find<Button>("close").Click += (s, e) => Dismiss();
        Closing += (s, e) =>
        {
            if (!quit)
            {
                e.Cancel = true;
                Dismiss();
            }
        };
        PreviewKeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
                Dismiss();
        };
        card.MouseLeftButtonDown += (s, e) =>
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        };
        theme = Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\PodBloom", "Theme", 0));
        if (theme < 0 || theme > 2)
            theme = 0;
        ApplyTheme();
        Battery(null);
        UpdateDevice();
    }
    Image arcs;
    readonly WriteableBitmap reflections = new WriteableBitmap(680, 80, 192, 192, PixelFormats.Pbgra32, null);
    readonly byte[] spec = new byte[680 * 80 * 4];
    struct Sample
    {
        public int index;
        public double cos, sin, rim, inner, mask;
    }
    readonly System.Collections.Generic.List<Sample> samples = new System.Collections.Generic.List<Sample>();
    void Reflections(double angle, double strength)
    {
        if (samples.Count == 0)
        {
            for (int row = 0; row < 80; row++)
                for (int col = 0; col < 680; col++)
                {
                    double u = (col + .5) * .5, v = (row + .5) * .5;
                    double dx = u - Math.Max(20, Math.Min(320, u)), dy = v - 20;
                    double r = Math.Sqrt(dx * dx + dy * dy), d = 20 - r;
                    if (d < 0 || d > 6 || Math.Abs(dx) < .01)
                        continue;
                    double ax = dx / r, ay = dy / r;
                    samples.Add(new Sample { index = 4 * (row * 680 + col), cos = ax, sin = ay,
                                             mask = Math.Min(1, 5 * Math.Abs(ax)),
                                             rim = Math.Exp(-Math.Pow((d - .85) / .58, 2)),
                                             inner = Math.Exp(-Math.Pow((d - 2.25 - 1.2 * ax * ax) / .88, 2)) });
                }
        }
        double c = Math.Cos(angle), s = Math.Sin(angle);
        foreach (var sample in samples)
        {
            double q = sample.cos * c + sample.sin * s;
            double p = sample.cos * s - sample.sin * c;
            q *= q;
            q *= q;
            q *= q;
            p *= p;
            p *= p;
            double intensity = strength * sample.mask * (sample.rim * q * q + .56 * sample.inner * p * p);
            int n = sample.index;
            byte a = (byte)Math.Min(255, 234 * intensity);
            spec[n] = a;
            spec[n + 1] = (byte)(a * .98);
            spec[n + 2] = (byte)(a * .84);
            spec[n + 3] = a;
        }
        reflections.WritePixels(new Int32Rect(0, 0, 680, 80), spec, 680 * 4, 0);
    }
    Image lens;
    Border halo, ripple, sheen, edgeLight;
    const int columns = 85;
    MeshGeometry3D membrane = new MeshGeometry3D();
    void SetupMesh(Grid surface)
    {
        var host = (Grid)surface.Parent;
        host.Children.Remove(surface);
        surface.Measure(new Size(340, 40));
        surface.Arrange(new Rect(0, 0, 340, 40));
        var texture = new VisualBrush(surface) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                                                 Viewbox = new Rect(0, 0, 340, 40) };
        for (int i = 0; i <= columns; i++)
        {
            double u = (double)i / columns;
            membrane.TextureCoordinates.Add(new Point(u, 0));
            membrane.TextureCoordinates.Add(new Point(u, 1));
            if (i < columns)
                foreach (int j in new[] { 0, 1, 2, 2, 1, 3 })
                    membrane.TriangleIndices.Add(i * 2 + j);
        }
        membrane.TriangleIndices.Freeze();
        membrane.TextureCoordinates.Freeze();
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Colors.White));
        scene.Children.Add(new GeometryModel3D(membrane, new DiffuseMaterial(texture)));
        var view = new Viewport3D { Width = 368, Height = 68, Margin = new Thickness(-14), IsHitTestVisible = false,
                                    Camera = new OrthographicCamera(new Point3D(0, 0, 50), new Vector3D(0, 0, -1),
                                                                    new Vector3D(0, 1, 0), 368) };
        view.Children.Add(new ModelVisual3D { Content = scene });
        host.Children.Insert(0, view);
        Shape();
    }
    void Shape()
    {
        var pts = new Point3DCollection((columns + 1) * 2);
        // Stretch the entire capsule about its midpoint. The arc and taper span both ends.
        double horizontal = offsetX / 9, vertical = offsetY / 5;
        double reach = (anchor - 170) / 170;
        const double amplitude = .70;
        double strain = horizontal * horizontal / Math.Sqrt(horizontal * horizontal + .005);
        double load = vertical * vertical / Math.Sqrt(vertical * vertical + .005);
        for (int i = 0; i <= columns; i++)
        {
            double u = 340.0 * i / columns, z = (u - 170) / 170;
            double arc = 1 - z * z;
            double shift = z * (3.9 * zoom + 1.1 * strain - 1.6 * load) + 6.4 * horizontal * z * z;
            double bend = vertical * (4.6 * arc - 1.15 + 4.1 * reach * z);
            double taper = 2.25 * horizontal * z;
            double radius = 20 + .42 * amount + 1.65 * zoom + taper - 1.45 * strain * arc + load * (2.15 * arc - .5);
            double shear = .95 * horizontal * (.5 - origin.Y / 40) * arc;
            shift *= amplitude;
            shear *= amplitude;
            bend *= amplitude;
            radius = 20 + .42 * amount + amplitude * (radius - 20 - .42 * amount);
            pts.Add(new Point3D(u - 170 + shift + shear, radius - bend, 0));
            pts.Add(new Point3D(u - 170 + shift - shear, -radius - bend, 0));
        }
        membrane.Positions = pts;
    }
    RadialGradientBrush glow = new RadialGradientBrush(
        Color.FromArgb(80, 89, 214, 255), Color.FromArgb(0, 136, 223, 255)) { RadiusX = .24, RadiusY = .69 };
    RadialGradientBrush glint = new RadialGradientBrush(
        Color.FromArgb(235, 242, 255, 255), Color.FromArgb(0, 193, 251, 255)) { RadiusX = .22, RadiusY = 1.15 };
    bool hovering, tracking, held, dragged;
    Point origin;
    double anchor, targetAnchor, anchorSpeed;
    double goalX, goalY, offsetX, offsetY, speedX, speedY, zoom, zoomSpeed;
    void Grab(Point p)
    {
        anchor = targetAnchor = p.X;
        anchorSpeed = 0;
        origin = p;
        held = true;
        dragged = false;
        Hover(p);
    }
    void Pull(Point p)
    {
        targetAnchor = Math.Max(0, Math.Min(340, p.X));
        Aim(p);
        Vector distance = p - origin;
        if (distance.Length >= 5)
            dragged = true;
        goalX = 9 * Math.Tanh(distance.X / 42);
        goalY = 5 * Math.Tanh(distance.Y / 27);
    }
    bool Release(bool inside)
    {
        bool click = held && !dragged && inside;
        targetAnchor = anchor;
        anchorSpeed = 0;
        held = false;
        hovering = inside;
        goalX = goalY = 0;
        speedX = 34 * Math.Tanh(speedX / 62);
        speedY = 19 * Math.Tanh(speedY / 35);
        zoomSpeed = 3 * Math.Tanh(zoomSpeed / 6);
        return click;
    }
    static void Spring(ref double value, ref double speed, double goal, double h, bool down)
    {
        if (down)
        {
            speed += ((goal - value) * 535 - 42 * speed) * h;
            value += speed * h;
            return;
        }
        // Integrate the damped release from its current position and velocity.
        const double decay = 13.4, w = 8.75;
        double d = value - goal, f = Math.Exp(-decay * h), c = Math.Cos(w * h), s = Math.Sin(w * h) / w;
        value = goal + f * (d * c + (speed + decay * d) * s);
        speed = f * (speed * c - (speed * decay + (decay * decay + w * w) * d) * s);
    }
    double tx, ty, x, y, vx, vy, amount, velocity, phase;
    Stopwatch clock = new Stopwatch();
    void Aim(Point p)
    {
        tx = Math.Min(1, Math.Max(0, p.X / Math.Max(1, connect.ActualWidth)));
        ty = Math.Min(1, Math.Max(0, p.Y / Math.Max(1, connect.ActualHeight)));
    }
    void Hover(Point p)
    {
        Aim(p);
        hovering = true;
        phase = 0;
        if (tracking)
            return;
        tracking = true;
        x = tx;
        y = ty;
        vx = vy = 0;
        clock.Restart();
        CompositionTarget.Rendering += Frame;
    }
    void Rest()
    {
        if (!tracking)
            return;
        held = false;
        if (connect.IsMouseCaptured)
            connect.ReleaseMouseCapture();
        goalX = goalY = offsetX = offsetY = speedX = speedY = zoom = zoomSpeed = 0;
        CompositionTarget.Rendering -= Frame;
        clock.Stop();
        tracking = hovering = false;
        amount = velocity = 0;
        Shape();
        halo.Opacity = sheen.Opacity = edgeLight.Opacity = arcs.Opacity = 0;
    }
    void Frame(object sender, EventArgs args)
    {
        double dt = Math.Min(.05, clock.Elapsed.TotalSeconds);
        clock.Restart();
        Advance(dt);
    }
    void Advance(double dt)
    {
        phase += dt;
        for (double remaining = dt; remaining > 0; remaining -= .006)
        {
            double h = Math.Min(remaining, .006);
            Spring(ref anchor, ref anchorSpeed, targetAnchor, h, true);
            Spring(ref offsetX, ref speedX, goalX, h, held);
            Spring(ref offsetY, ref speedY, goalY, h, held);
            Spring(ref zoom, ref zoomSpeed, held ? 1 : 0, h, held);
            vx += ((tx - x) * 290 - 25 * vx) * h;
            vy += ((ty - y) * 290 - 25 * vy) * h;
            x += vx * h;
            y += vy * h;
            velocity += (((hovering ? 1 : 0) - amount) * 245 - 22 * velocity) * h;
            amount += velocity * h;
        }
        if (!hovering && amount < .003 && Math.Abs(offsetX) + Math.Abs(offsetY) + Math.Abs(zoom) < .025)
        {
            Rest();
            return;
        }
        double a = Math.Min(1, Math.Max(0, amount));
        double breath = Math.Sin(phase * 2.8), swirl = Math.Sin(phase * 1.95);
        Shape();
        double sample = tx * columns;
        int column = Math.Min(columns - 1, (int)sample);
        var aTop = membrane.Positions[2 * column];
        var bTop = membrane.Positions[2 * column + 2];
        var surfaceTop = aTop + (bTop - aTop) * (sample - column);
        var surfaceBottom =
            membrane.Positions[2 * column + 1] +
            (membrane.Positions[2 * column + 3] - membrane.Positions[2 * column + 1]) * (sample - column);
        double cx = Math.Max(.006, Math.Min(.994, tx - (surfaceTop.X - (tx * 340 - 170)) / 340));
        double cy = Math.Max(.04, Math.Min(.96, (surfaceTop.Y - 20 + ty * 40) / (surfaceTop.Y - surfaceBottom.Y)));
        spot.Center = spot.GradientOrigin = new Point(cx, cy);
        spot.RadiusX = .084 + .019 * zoom + .004 * breath;
        spot.RadiusY = spot.RadiusX * 8.5;
        halo.Opacity = a * (.81 + .12 * zoom + .055 * breath);
        glow.Center = glow.GradientOrigin = new Point(x + cx - tx, y + cy - ty);
        glow.RadiusX = .185 + .021 * swirl;
        glow.RadiusY = 1.45;
        glint.Center = glint.GradientOrigin = new Point(cx, cy);
        sheen.Opacity = a * (.56 + .16 * zoom);
        edgeLight.Opacity = a;
        arcs.Opacity = a;
        Reflections(.72 + 1.3 * (x - .5) + .64 * (y - .5) + .1 * swirl + .012 * offsetX, .9);
    }

    RadialGradientBrush spot = new RadialGradientBrush(
        Color.FromArgb(143, 190, 240, 255), Color.FromArgb(0, 122, 209, 255)) { RadiusX = .29, RadiusY = 1.9 };
    RadialGradientBrush wave =
        new RadialGradientBrush(Color.FromArgb(85, 150, 229, 255), Color.FromArgb(0, 120, 211, 255));
    static void Fade(Border element, double to, int ms)
    {
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
    }
    static BitmapSource Glass(bool night)
    {
        const int k = 3, w = 340 * k, h = 40 * k;
        var pixels = new byte[4 * w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double u = (x + .5) / k, v = (y + .5) / k;
                double dx = u - Math.Max(20, Math.Min(320, u)), dy = v - 20;
                double len = Math.Sqrt(dx * dx + dy * dy), edge = 20 - len;
                if (edge < -.17)
                    continue;
                double coverage = Math.Min(1, Math.Max(0, .5 + edge * k));
                double nx = dx / len, ny = dy / len;
                // Refract an oblique soft light field through a rounded glass edge.
                double t = Math.Max(0, 1 - edge / 10.5);
                double slope = t * t * t / Math.Pow(Math.Max(.0001, 1 - t * t * t * t), .75);
                double sin = Math.Min(.999, slope / Math.Sqrt(1 + slope * slope));
                double shift = 23 * Math.Tan(Math.Asin(sin) - Math.Asin(sin / 1.48));
                double X = (u - shift * nx) / 340, Y = (v - shift * ny) / 40;
                double center = Math.Exp(-Math.Pow((X - .50) / .25, 2));
                double left = Math.Exp(-Math.Pow((X + .17 * Y - .19) / .19, 2));
                double right = Math.Exp(-Math.Pow((X + .14 * Y - .98) / .18, 2));
                double field = left * (1 - Y) * .85 + right * Y;
                double facing = -.74 * nx - .673 * ny;
                double cap = Math.Abs(nx);
                double glint = Math.Pow(Math.Abs(facing), 7) * (facing > 0 ? 1 : .92);
                double rim = Math.Exp(-Math.Pow((edge - .66) / .43, 2));
                double bend = Math.Exp(-Math.Max(0, edge) / 3.8);
                double band = Math.Exp(-Math.Pow((edge - 2.05) / 1.3, 2));
                double caustic = band * (.07 + .29 * cap + .24 * field);
                double focus = Math.Exp(-Math.Pow((edge - 1.35 - 2.18 * cap) / .77, 2)) *
                               Math.Pow(Math.Abs(.65 * nx - .76 * ny), 6);
                double light = Math.Min(.99, glint * (1.12 * rim + .24 * bend) + .04 * rim + .28 * caustic +
                                                 .06 * field + .68 * focus);
                double r = night ? 8 : 0, g = (night ? 149 : 116) - center * 18 + field * 23 + caustic * 51, b = 255;
                double depth = 1 - .1 * bend - .13 * band - .14 * cap * band;
                double alpha = coverage * Math.Min(1, (night ? .83 : .84) + .095 * center - .1 * field -
                                                          (night ? .12 : .24) * bend + .42 * rim * glint +
                                                          .14 * caustic + .34 * focus);
                int j = (y * w + x) * 4;
                pixels[j] = (byte)(alpha * (b * depth + (255 - b * depth) * light));
                pixels[j + 1] = (byte)(alpha * (g * depth + (249 - g * depth) * light));
                pixels[j + 2] = (byte)(alpha * (r + (240 - r) * light));
                pixels[j + 3] = (byte)(alpha * 255);
            }
        var result = BitmapSource.Create(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32, null, pixels, w * 4);
        result.Freeze();
        return result;
    }
    void PressGlass(bool down)
    {
        var scale = (ScaleTransform)connect.RenderTransform;
        if (down)
        {
            wave.Center = wave.GradientOrigin = connect.IsMouseOver ? new Point(tx, ty) : new Point(.5, .5);
            wave.BeginAnimation(RadialGradientBrush.RadiusXProperty,
                                new DoubleAnimation(.02, 1.05, TimeSpan.FromMilliseconds(420)) {
                                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                                });
            wave.BeginAnimation(RadialGradientBrush.RadiusYProperty,
                                new DoubleAnimation(.16, 8.9, TimeSpan.FromMilliseconds(420)) {
                                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                                });
        }
        Fade(ripple, down ? 1 : 0, down ? 75 : 320);
        foreach (var dp in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            double to = down ? (dp == ScaleTransform.ScaleXProperty ? 1.018 : 1.075) : 1;
            var move = new DoubleAnimation(to, TimeSpan.FromMilliseconds(down ? 140 : 320));
            move.EasingFunction = new BackEase { Amplitude = down ? .2 : .58, EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(dp, move);
        }
    }
    int theme;
    bool? dark;
    static SolidColorBrush Paint(string hex)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
    void ApplyTheme()
    {
        bool night =
            theme == 2 ||
            (theme == 0 && Convert.ToInt32(Registry.GetValue(
                               @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                               "AppsUseLightTheme", 1)) == 0);
        if (dark == night)
            return;
        dark = night;
        lens.Source = Glass(night);
        var panel = Find<Border>("panel");
        panel.Background = night ? Brushes.Black : Brushes.White;
        panel.BorderBrush = night ? Paint("#303033") : Brushes.White;
        title.Foreground = Paint(night ? "#FBFCFF" : "#151821");
        state.Foreground = Paint(night ? "#B6BFCE" : "#646B79");
        Find<Button>("close").Background = Paint(night ? "#292D34" : "#0D142238");
        Find<System.Windows.Shapes.Path>("cross").Stroke = Paint(night ? "#D0D4DD" : "#737987");
        for (int i = 0; i < 3; i++)
        {
            Find<TextBlock>("pct" + i).Foreground = Paint(night ? "#F6F8FF" : "#181F2E");
            Find<TextBlock>("label" + i).Foreground = Paint(night ? "#C0C8D7" : "#4D5565");
            Find<System.Windows.Shapes.Ellipse>("track" + i).Stroke = Paint(night ? "#343942" : "#DFE5EC");
            if (i > 0)
                Find<Border>("line" + i).Background = Paint(night ? "#20FFFFFF" : "#180F2542");
        }
    }
    void UpdateDevice()
    {
#if TESTS
        paired.Clear();
        paired.Add(new Pods { model = 39, id = "", name = "AirPods Pro 3" });
#else
        paired = Pods.Find().ToList();
#endif
        var current = paired.FirstOrDefault(d => device != null && d.id == device.id) ?? paired.FirstOrDefault();
        if (current != null)
            SelectPods(current);
        else
            device = null;

        refresh = DateTime.UtcNow.AddSeconds(30);
        Status();
    }
    void Status()
    {
        bool audio = device != null && device.Active();
        online = audio || (device != null && device.Linked());
        Display(online);
        if (online)
            failed = false;
        state.Text = online           ? (audio ? "已连接" : "等待音频")
                     : busy           ? "连接中"
                     : failed         ? "连接失败"
                     : device == null ? "未配对"
                     : scan != null && scan.Status != BluetoothLEAdvertisementWatcherStatus.Started ? "蓝牙未开启"
                                                                                                    : "未连接";
        Find<System.Windows.Shapes.Ellipse>("dot").Fill =
            new SolidColorBrush(audio            ? Color.FromRgb(34, 187, 105)
                                : busy || online ? Color.FromRgb(30, 129, 248)
                                                 : Color.FromRgb(160, 168, 181));
        connect.Content = online           ? "完成"
                          : busy           ? "正在连接…"
                          : device == null ? "打开蓝牙设置"
                          : failed         ? "打开蓝牙设置"
                                           : "连接";

        connect.IsEnabled = !busy;
    }
    void Display(bool linked)
    {
        double h = linked ? 228 : 276;
        connect.Visibility = linked ? Visibility.Collapsed : Visibility.Visible;
        if (Height != h)
        {
            if (IsVisible)
                Top += Height - h;
            Height = card.Height = h;
        }
    }
    bool leaving;
    int transition;
    async void Dismiss()
    {
        if (leaving)
            return;
        leaving = true;
        int ticket = ++transition;

        var current = card.RenderTransform as TranslateTransform;
        double startY = current == null ? 0 : current.Y;
        var offset = new TranslateTransform();
        card.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.YProperty,
                              new DoubleAnimation(startY, Height, TimeSpan.FromMilliseconds(230)) {
                                  EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
                              });
        await Task.Delay(240);
        if (ticket != transition)
            return;
        Hide();
        leaving = false;
    }
    static void Settings()
    {
        Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
    }
    async void Link()
    {
        if (busy)
            return;
        Status();
        if (online)
        {
            Dismiss();
            return;
        }
        if (device == null || failed)
        {
            Settings();
            Dismiss();
            return;
        }
        busy = true;
        failed = false;
        Status();
        var d = device;
        var job = Task.Run(() => d.Connect());
        for (int i = 0; i < 30; i++)
        {
            await Task.Delay(500);
            Status();
            if (d.Active())
                break;
            if (i == 13 && !online && job.IsCompleted)
                job = Task.Run(() => d.Connect());
        }
        busy = false;
        failed = !d.Active() && !d.Linked();
        Status();
        hide = DateTime.UtcNow.AddSeconds(failed ? 20 : 12);

        if (job.IsFaulted)
            Debug.WriteLine(job.Exception);
    }
    static void Animate(Animatable o, DependencyProperty property, double from, double to, int ms)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        o.BeginAnimation(property, a);
    }
    void Pop()
    {
        ApplyTheme();
        failed = false;
        Status();
        hide = DateTime.UtcNow.AddSeconds(14);
        if (IsVisible && !leaving)
            return;
        ++transition;
        leaving = false;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width;
        Top = area.Bottom - Height;
        Show();
        var offset = new TranslateTransform();
        card.RenderTransform = offset;
        var spring = new DoubleAnimation(Height, 0, TimeSpan.FromMilliseconds(610)) {
            EasingFunction = new BackEase { Amplitude = .34, EasingMode = EasingMode.EaseOut }
        };
        offset.BeginAnimation(TranslateTransform.YProperty, spring);
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)));
        var rise = new TranslateTransform();
        Find<FrameworkElement>("levels").RenderTransform = rise;
        Animate(rise, TranslateTransform.YProperty, 20, 0, 490);
    }
    DateTime batteryTime;
    void Battery(byte[] b)
    {
        bool flip = b != null && (b[5] & 32) == 0;
        for (int i = 0; i < 3; i++)
        {
            int j = i == 2 ? 2 : flip ? 1 - i : i;
            int value = b == null ? 15 : j == 2 ? b[7] & 15 : (b[6] >> (4 * j)) & 15;
            bool valid = value <= 10;
            var ring = Find<System.Windows.Shapes.Path>("fill" + i);
            var brush = value <= 2 ? Brushes.OrangeRed : Brushes.LimeGreen;
            ring.Stroke = Find<System.Windows.Shapes.Path>("charge" + i).Fill =
                value <= 2 ? brush : new SolidColorBrush(Color.FromRgb(32, 186, 103));
            if (!valid || value == 0)
                ring.Data = null;
            else if (value == 10)
                ring.Data = new EllipseGeometry(new Point(14.5, 14.5), 13, 13);
            else
            {
                double angle = value * Math.PI / 5;
                var arc = new PathFigure { StartPoint = new Point(14.5, 1.5) };
                arc.Segments.Add(new ArcSegment(new Point(14.5 + 13 * Math.Sin(angle), 14.5 - 13 * Math.Cos(angle)),
                                                new Size(13, 13), 0, value > 5, SweepDirection.Clockwise, true));
                ring.Data = new PathGeometry(new[] { arc });
            }
            Find<TextBlock>("pct" + i).Text = (valid ? value * 10 + "%" : "—");
            Find<FrameworkElement>("charge" + i).Visibility =
                valid && (b[7] & (16 << j)) != 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        batteryTime = b == null ? DateTime.MinValue : DateTime.UtcNow;
    }
    void Packet(byte[] bytes, int level)
    {
        if (bytes.Length < 27 || bytes[0] != 7 || bytes[1] != 25 || bytes[2] != 1 || bytes[4] != 32 || level < -76)
            return;
        int code = bytes[3];
        var matched = paired.FirstOrDefault(d => d.model == code);
        if (matched == null)
            return;
        if (matched.Max)
        {
            if (device != null && device.model == code)
            {
                var b = (byte[])bytes.Clone();
                b[5] = 32;
                Battery(b);
            }
            return;
        }
        if (!lids.ContainsKey(code))
            lids[code] = new Lid();
        var change = lids[code].Accept(bytes, code, level, DateTime.UtcNow);
        if (change == LidEvent.Open && !busy && !held)
        {
            SelectPods(matched);
            Pop();
        }
        if (device == null || device.model != code)
            return;
        Battery(bytes);
        if (change == LidEvent.Close && IsVisible)
            Dismiss();
    }
    void Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
    {
        try
        {
            if (e.RawSignalStrengthInDBm < -76)
                return;
            foreach (var m in e.Advertisement.ManufacturerData)
            {
                if (m.CompanyId != 76 || m.Data.Length < 10)
                    continue;
                var bytes = new byte[m.Data.Length];
                using (var r = DataReader.FromBuffer(m.Data))
                {
                    r.ReadBytes(bytes);
                }
                if (bytes[0] != 7)
                    continue;
                int level = e.RawSignalStrengthInDBm;
                Dispatcher.BeginInvoke(new Action(() =>
                                                  { Packet(bytes, level); }));
            }
        }
        catch (Exception)
        {
        }
    }
    void Scan()
    {
        retry = DateTime.UtcNow.AddSeconds(12);
        try
        {
            if (scan == null)
            {
                scan = new BluetoothLEAdvertisementWatcher();
                scan.ScanningMode = BluetoothLEScanningMode.Passive;
                scan.Received += Received;
            }
            if (scan.Status != BluetoothLEAdvertisementWatcherStatus.Started)
                scan.Start();
        }
        catch (Exception)
        {
        }
        tray.Text = "PodBloom · " + (scan != null && scan.Status == BluetoothLEAdvertisementWatcherStatus.Started
                                         ? "正在监听开盖"
                                         : "等待蓝牙");
    }
    public void Start()
    {
        var menu = new F.ContextMenuStrip();
        tray = new F.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(exe), ContextMenuStrip = menu,
                                  Visible = true };
        tray.MouseClick += (s, e) =>
        {
            if (e.Button == F.MouseButtons.Left)
                menu.Show(F.Cursor.Position);
        };
        var maxMenu = new F.ToolStripMenuItem("查看 AirPods Max");
        menu.Items.Add(maxMenu);
        menu.Opening += (s, e) =>
        {
            maxMenu.DropDownItems.Clear();
            foreach (var d in paired.Where(p => p.Max))
            {
                var choice = d;
                maxMenu.DropDownItems.Add(choice.name, null,
                                          (a, b) =>
                                          {
                                              if (!busy)
                                              {
                                                  SelectPods(choice);
                                                  Pop();
                                              }
                                          });
            }
            maxMenu.Visible = maxMenu.DropDownItems.Count > 0;
        };
        menu.Items.Add("蓝牙设置", null, (s, e) => Settings());
        var startup = new F.ToolStripMenuItem("登录时启动");
        startup.Checked = Registry.GetValue(@"HKEY_CURRENT_USER\" + runKey, "PodBloom", null) != null;
        startup.Click += (s, e) =>
        {
            using (var k = Registry.CurrentUser.CreateSubKey(runKey))
            {
                if (startup.Checked)
                    k.DeleteValue("PodBloom", false);
                else
                    k.SetValue("PodBloom", "\"" + exe + "\" /silent");
                startup.Checked = !startup.Checked;
            }
        };
        menu.Items.Add(startup);
        var appearance = new F.ToolStripMenuItem("外观");
        foreach (string label in new[] { "跟随系统", "浅色模式", "深色模式" })
        {
            int index = appearance.DropDownItems.Count;
            var option = new F.ToolStripMenuItem(label) { Checked = theme == index };
            option.Click += (s, e) =>
            {
                theme = index;
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PodBloom")) key.SetValue("Theme", theme);
                foreach (F.ToolStripMenuItem item in appearance.DropDownItems)
                    item.Checked = item == option;
                ApplyTheme();
            };
            appearance.DropDownItems.Add(option);
        }
        menu.Items.Add(appearance);
        SetupUpdates(menu);
        menu.Items.Add("退出", null,
                       (s, e) =>
                       {
                           if (!installing)
                               ExitApp();
                       });
        Scan();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (s, e) =>
        {
            var now = DateTime.UtcNow;

            if (now > retry)
                Scan();
            if (IsVisible && theme == 0)
                ApplyTheme();
            if (batteryTime != DateTime.MinValue && (now - batteryTime).TotalSeconds > 30)
                Battery(null);
            if (!busy && !IsVisible && now > refresh)
                UpdateDevice();
            if (!IsVisible || leaving)
                return;
            if (!busy)
                Status();

            if ((held || IsMouseOver) && hide < now.AddSeconds(4))
                hide = now.AddSeconds(4);
            if (!held && !busy && now > hide)
                Dismiss();
        };
        timer.Start();
    }
    [STAThread]
    static void Main(string[] args)
    {
        try
        {

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Bloom prepared = null;
            if (args.Length == 2 && args[0] == "/updated")
            {
                prepared = new Bloom();
                if (!FinishUpdate(args[1]))
                    return;
                updated = true;
#if TESTS
                File.WriteAllText(exe + ".result", "PASS");
                return;
#endif
            }
#if TESTS
            if (args.Contains("/updatetest"))
            {
                UpdateTest();
                return;
            }
            if (args.Contains("/windowtest"))
            {
                var test = new Bloom();
                app.Startup += (s, e) => test.WindowTest();
                app.Run();
                return;
            }
            if (args.Contains("/test"))
            {
                new Bloom().Test();
                return;
            }
#endif
            if (updated)
            {
                for (int i = 0; i < 100; i++)
                {
                    Thread.Sleep(100);
                    EventWaitHandle probe;
                    if (!EventWaitHandle.TryOpenExisting(@"Local\PodBloom.UI.1", out probe))
                        break;
                    probe.Dispose();
                }
            }
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PodBloom.UI.1", out first))
            {
                if (!first)
                    return;
                var w = prepared ?? new Bloom();
                w.Start();
                app.Run();
                GC.KeepAlive(w);
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "PodBloom-error.txt"), ex.ToString());
        }
    }
}
