using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
partial class Bloom
{
    static void UpdateTest()
    {
        var data = File.ReadAllBytes(exe);
        var asset = new Asset { size = data.Length, version = localVersion };
        using (var sha = System.Security.Cryptography.SHA256.Create()) asset.digest =
            "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        var release = new ReleaseInfo { tag_name = "v1.2.0", assets = new[] { asset } };
        asset.name = "PodBloom.exe";
        asset.browser_download_url = "https://github.com/" + repo + "/releases/download/v1.2.0/PodBloom.exe";
        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        var json = serializer.Serialize(release);
        if (ParseRelease(json, new Version(1, 2, 0, 0)) != null || ParseRelease(json, new Version(1, 1, 0, 0)) == null ||
            ParseRelease(json, new Version(1, 10, 0, 0)) != null)
            throw new Exception("version");
        try
        {
            ParseRelease(json.Replace("github.com", "example.org"), new Version(1, 0));
            throw new Exception("host");
        }
        catch (InvalidDataException)
        {
        }
        data[0] ^= 1;
        try
        {
            Verify(data, asset);
            throw new Exception("digest");
        }
        catch (InvalidDataException)
        {
        }
        data[0] ^= 1;
        Install(data, asset);
    }
    public async void WindowTest()
    {
        try
        {
            card.Visibility = Visibility.Hidden;
            device = new Pods { model = 39, id = "", name = "AirPods Pro 3" };
            var b = new byte[27];
            b[0] = 7;
            b[1] = 25;
            b[2] = 1;
            b[3] = 39;
            b[4] = 32;
            b[5] = 0x75;
            b[8] = 0x59;
            Packet(b, -40);
            if (IsVisible)
                throw new Exception("closed startup");
            b[8] = 0x52;
            Packet(b, -40);
            await Task.Delay(650);
            if (!IsVisible)
                throw new Exception("no popup");
            Hover(new Point(34, 20));
            Aim(new Point(278, 14));
            for (int i = 0; i < 60; i++)
                Advance(1.0 / 60);
            if (x < .7 || membrane.Positions[0].Y < 20.3 || halo.Opacity < .5)
                throw new Exception("hover");
            Grab(new Point(80, 20));
            Pull(new Point(380, 120));
            Advance(.4);
            var far = membrane.Positions[0];
            var near = membrane.Positions[columns * 2];
            var mid = membrane.Positions[columns - 1];
            if (far.X < -169 || far.X > -165 || near.X < 176 || near.X > 177.5 || Math.Abs(mid.X + 2) > .2 ||
                mid.Y > 20 || far.Y < 23)
                throw new Exception("limits " + near + " " + far + " " + mid);
            for (int j = 2; j < membrane.Positions.Count; j++)
                if (membrane.Positions[j].X <= membrane.Positions[j - 2].X)
                    throw new Exception("fold");
            Pull(new Point(-220, -80));
            Advance(.5);
            if (membrane.Positions[0].X > -176 || membrane.Positions[columns * 2].X > 169 ||
                membrane.Positions[columns - 1].Y < 24)
                throw new Exception("reverse");
            if (Release(false))
                throw new Exception("drag click");
            double low = 0;
            for (int i = 0; i < 50; i++)
            {
                Advance(.01);
                low = Math.Max(low, offsetX);
            }
            if (low > .12 || Math.Abs(offsetX) > .03)
                throw new Exception("settle " + low);
            Grab(new Point(80, 20));
            Pull(new Point(410, 85));
            Advance(.045);
            Release(true);
            for (int f = 0; f < 40; f++)
            {
                Advance(.016);
                if (membrane.Positions[columns * 2].X > 178.5)
                    throw new Exception("overshoot");
            }
            if (Math.Abs(offsetX) > .02 || Math.Abs(offsetY) > .02)
                throw new Exception("quick release");
            Grab(new Point(80, 20));
            Pull(new Point(82, 21));
            if (!Release(true))
                throw new Exception("tap");
            Grab(new Point(80, 20));
            Pull(new Point(196, 20));
            Pull(new Point(80, 20));
            if (Release(true))
                throw new Exception("returned drag");
            hovering = false;
            for (int i = 0; i < 60 && tracking; i++)
                Advance(1.0 / 60);
            if (tracking || membrane.Positions[0].Y != 20)
                throw new Exception("rest");
            PressGlass(true);
            await Task.Delay(160);
            if (((ScaleTransform)connect.RenderTransform).ScaleY < 1.04)
                throw new Exception("press");
            PressGlass(false);
            await Task.Delay(380);
            if (((ScaleTransform)connect.RenderTransform).ScaleY > 1.001)
                throw new Exception("release");
            b[8] = 0x5A;
            Packet(b, -40);
            await Task.Delay(350);
            if (IsVisible)
                throw new Exception("not dismissed");
            b[8] = 0x53;
            Packet(b, -40);
            await Task.Delay(100);
            b[8] = 0x5B;
            Packet(b, -40);
            await Task.Delay(70);
            b[8] = 0x54;
            Packet(b, -40);
            await Task.Delay(400);
            if (!IsVisible || leaving)
                throw new Exception("fast reopen");
            paired.Add(new Pods { model = 0x14, id = "test", name = "AirPods Pro 2" });
            b[3] = 0x14;
            b[8] = 0x59;
            Packet(b, -40);
            b[8] = 0x52;
            Packet(b, -40);
            if (shownArt != "pro2" || device.model != 20)
                throw new Exception("model switch");
            b[3] = 39;
            b[8] = 0x59;
            Packet(b, -40);
            if (leaving || shownArt != "pro2")
                throw new Exception("unrelated close");
            File.WriteAllText("windowcheck.txt", "PASS");
        }
        catch (Exception e)
        {
            File.WriteAllText("windowcheck.txt", e.ToString());
        }
        Application.Current.Shutdown();
    }
    public void Test()
    {
        var codes = new[] { 2, 15, 19, 25, 27, 54, 14, 20, 36, 10, 31, 45, 39 };
        var keys = "pods12 pods12 pods3 pods4 pods4 pods5 pro1 pro2 pro2 max1 max1 max2 pro".Split(' ');
        for (int k = 0; k < codes.Length; k++)
        {
            SelectPods(new Pods { model = codes[k], id = "", name = "AirPods Pro 3" });
            if (shownArt != keys[k] || Find<Image>("photo").Source == null)
                throw new Exception("image " + codes[k]);
        }
        if (Pods.Art(255, "AirPods 5") != null)
            throw new Exception("unknown PID");
        title.Text = "AirPods Pro 3";
        File.WriteAllText("check.txt", "");
        var l = new Lid();
        var t = DateTime.UtcNow;
        var b = new byte[27];
        b[0] = 7;
        b[1] = 25;
        b[2] = 1;
        b[3] = 39;
        b[4] = 32;
        b[5] = 85;
        b[8] = 81;
        if (l.Accept(b, 39, -49, t) != LidEvent.Open || l.Accept(b, 39, -49, t.AddSeconds(5)) != LidEvent.None)
            throw new Exception("open");
        b[8] = 89;
        if (l.Accept(b, 39, -49, t.AddSeconds(6)) != LidEvent.Close ||
            l.Accept(b, 39, -49, t.AddSeconds(6.1)) != LidEvent.None)
            throw new Exception("close");
        b[8] = 82;
        if (l.Accept(b, 39, -91, t.AddSeconds(6.2)) != LidEvent.None ||
            l.Accept(b, 20, -51, t.AddSeconds(6.2)) != LidEvent.None ||
            l.Accept(b, 39, -53, t.AddSeconds(6.2)) != LidEvent.Open)
            throw new Exception("reopen");
        b[8] = 89;
        if (l.Accept(b, 39, -49, t.AddSeconds(6.3)) != LidEvent.None)
            throw new Exception("late close");

        b[6] = 0x87;
        b[7] = 0x56;
        b[5] = 0x75;
        Battery(b);
        if (Find<TextBlock>("pct0").Text != "70%" || Find<TextBlock>("pct1").Text != "80%")
            throw new Exception("battery");
        b[6] = 136;
        b[7] = 183;
        Battery(b);
        Display(true);
        state.Text = "已连接";
        Find<System.Windows.Shapes.Ellipse>("dot").Fill = new SolidColorBrush(Color.FromRgb(34, 187, 105));
        if (connect.Visibility != Visibility.Collapsed)
            throw new Exception("button");
        theme = 1;
        ApplyTheme();
        RenderPreview("preview.png");
        theme = 2;
        ApplyTheme();
        RenderPreview("dark.png");
        Display(false);
        state.Text = "未连接";
        connect.Content = "连接";
        Find<System.Windows.Shapes.Ellipse>("dot").Fill = Brushes.DarkGray;
        RenderPreview("dark-before.png");
        theme = 1;
        ApplyTheme();
        RenderPreview("before.png");
        File.AppendAllText("check.txt", "PASS");
    }
    void RenderPreview(string path)
    {
        card.Measure(new Size(424, Height));
        card.Arrange(new Rect(0, 0, 424, Height));
        card.UpdateLayout();
        var bmp = new RenderTargetBitmap(848, (int)Height * 2, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(card);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(path)) enc.Save(f);
    }
}
