using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PencereApp
{
    // ================================================================ Windows API
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT srcPos, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        public static string ClassOf(IntPtr h) { StringBuilder sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
    }

    // ================================================================ hava durumu
    public class Weather
    {
        public double Temp = double.NaN, Cloud = 0.2, Rain, Snow, Fog, Wind = 5, Ground;   // Cloud, Rain, Snow, Fog, Ground: 0..1, Wind: km/sa
        public bool Thunder; public string Text = "bilinmiyor"; public double Rise, Set;   // Rise, Set: unix saniyesi

        // WMO hava kodları: https://open-meteo.com/en/docs
        public static Weather From(int code, double cloud, double temp, double wind, double snowDepth)
        {
            Weather w = new Weather(); w.Temp = temp; w.Wind = wind; w.Cloud = cloud;
            switch (code)
            {
                case 0: w.Text = "açık"; break;
                case 1: w.Text = "çoğunlukla açık"; break;
                case 2: w.Text = "parçalı bulutlu"; break;
                case 3: w.Text = "kapalı"; w.Cloud = Math.Max(cloud, 0.9); break;
                case 45: case 48: w.Text = "sisli"; w.Fog = 0.75; break;
                case 51: case 53: case 55: case 56: case 57: w.Text = "çiseliyor"; w.Rain = code == 51 ? 0.2 : 0.35; break;
                case 61: case 80: w.Text = "hafif yağmurlu"; w.Rain = 0.45; break;
                case 63: case 66: case 81: w.Text = "yağmurlu"; w.Rain = 0.7; break;
                case 65: case 67: case 82: w.Text = "kuvvetli yağmurlu"; w.Rain = 1; break;
                case 71: case 77: case 85: w.Text = "hafif karlı"; w.Snow = 0.35; break;
                case 73: w.Text = "karlı"; w.Snow = 0.65; break;
                case 75: case 86: w.Text = "yoğun karlı"; w.Snow = 1; break;
                case 95: case 96: case 99: w.Text = "gök gürültülü"; w.Rain = 0.9; w.Thunder = true; break;
            }
            if (w.Rain > 0 || w.Snow > 0) w.Cloud = Math.Max(w.Cloud, 0.8);
            w.Ground = Math.Max(Math.Min(1, snowDepth / 0.12), w.Snow * 0.7);
            return w;
        }
    }
    public class City { public string Name, Where; public double Lat, Lon; public override string ToString() { return Name + (Where == "" ? "" : "  (" + Where + ")"); } }

    static class Net
    {
        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url); r.Timeout = 15000; r.ReadWriteTimeout = 15000;
            using (WebResponse a = r.GetResponse()) using (StreamReader s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }
        static double D(IDictionary<string, object> d, string k, double def) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def; }
        static string S(IDictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static string N(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        public static List<City> Find(string name) { return ParseCities(Get("https://geocoding-api.open-meteo.com/v1/search?count=8&language=tr&format=json&name=" + Uri.EscapeDataString(name))); }
        public static List<City> ParseCities(string json)
        {
            List<City> list = new List<City>(); object res;
            if (!new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json).TryGetValue("results", out res)) return list;
            foreach (object o in (IEnumerable)res)
            {
                IDictionary<string, object> d = (IDictionary<string, object>)o; City c = new City(); c.Name = S(d, "name");
                string a = S(d, "admin1"), b = S(d, "country"); c.Where = a == "" || a == c.Name ? b : a + ", " + b;
                c.Lat = D(d, "latitude", 0); c.Lon = D(d, "longitude", 0); list.Add(c);
            }
            return list;
        }
        public static Weather Read(double lat, double lon)
        {
            return ParseWeather(Get("https://api.open-meteo.com/v1/forecast?latitude=" + N(lat) + "&longitude=" + N(lon)
                + "&current=temperature_2m,weather_code,cloud_cover,wind_speed_10m,snow_depth&daily=sunrise,sunset&timezone=auto&forecast_days=1&timeformat=unixtime"));
        }
        public static Weather ParseWeather(string json)
        {
            Dictionary<string, object> all = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            IDictionary<string, object> c = (IDictionary<string, object>)all["current"], day = (IDictionary<string, object>)all["daily"];
            Weather w = Weather.From((int)D(c, "weather_code", 0), D(c, "cloud_cover", 0) / 100, D(c, "temperature_2m", double.NaN), D(c, "wind_speed_10m", 0), D(c, "snow_depth", 0));
            foreach (object o in (IEnumerable)day["sunrise"]) { w.Rise = Convert.ToDouble(o, CultureInfo.InvariantCulture); break; }
            foreach (object o in (IEnumerable)day["sunset"]) { w.Set = Convert.ToDouble(o, CultureInfo.InvariantCulture); break; }
            return w;
        }
    }

    // ================================================================ pencerenin kendisi (ekrandan bağımsız)
    class Scene
    {
        public const int W = 76, H = 86, GL = 11, GT = 6, GR = 64, GB = 61;   // cam: GL..GR, GT..GB
        public readonly int[] Buf = new int[W * H];
        public Weather Now = new Weather(), Goal = new Weather();
        public double Unix; public int LocalHour = 12; public bool Loki = true, NoData;
        double time, bolt = -9, nextBolt = 4, heart = -9, awake; int boltX;
        readonly Random rnd; readonly List<double[]> drops = new List<double[]>();   // camdaki damla: x, y, boy, hız

        public Scene(int seed) { rnd = new Random(seed); }
        public void Pet() { heart = time; awake = time + 60; }
        bool Asleep { get { return time > awake && (LocalHour >= 23 || LocalHour < 7) && time - bolt > 20; } }

        // ------------------------------------------------------------ gökyüzü hesabı
        static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
        static double Smooth(double v) { v = Clamp(v); return v * v * (3 - 2 * v); }
        // light: 0 gece, 1 gündüz. dusk: gün doğumu ve batımında 1. pos: güneşin (ya da gece ayın) yolu 0..1
        public static void Sky(double now, double rise, double set, int hour, out double light, out double dusk, out double pos)
        {
            if (set - rise < 600)   // bilgi yoksa ya da kutup gecesiyse saate göre
            {
                light = hour >= 7 && hour < 18 ? 1 : 0; dusk = 0; pos = light > 0 ? (hour - 7) / 11.0 : ((hour + 6) % 24) / 13.0; return;
            }
            // Bilgi eskiyse aynı saatleri bugüne taşı.
            double days = Math.Round((now - (rise + set) / 2) / 86400); rise += days * 86400; set += days * 86400;
            light = Smooth((now - rise) / 4800 + 0.5) * Smooth((set - now) / 4800 + 0.5);
            double a = (now - rise) / 2700, b = (now - set) / 2700; dusk = Math.Max(Math.Exp(-a * a), Math.Exp(-b * b));
            if (now >= rise && now <= set) pos = (now - rise) / (set - rise);
            else { double night = 86400 - (set - rise); pos = now > set ? (now - set) / night : 1 - (rise - now) / night; }
        }
        // 0 yeni ay, 0.5 dolunay
        public static double MoonPhase(double unix) { double p = (unix - 947182440) / 86400 / 29.530589 % 1; return p < 0 ? p + 1 : p; }

        public void Step(double dt)
        {
            time += dt; double k = Math.Min(1, dt / 3);
            Now.Cloud += (Goal.Cloud - Now.Cloud) * k; Now.Rain += (Goal.Rain - Now.Rain) * k; Now.Snow += (Goal.Snow - Now.Snow) * k; Now.Fog += (Goal.Fog - Now.Fog) * k;
            Now.Wind += (Goal.Wind - Now.Wind) * k; Now.Ground += (Goal.Ground - Now.Ground) * k; Now.Temp = Goal.Temp; Now.Rise = Goal.Rise; Now.Set = Goal.Set; Now.Thunder = Goal.Thunder;
            if (Now.Thunder && time > nextBolt) { bolt = time; boltX = rnd.Next(GL + 8, GR - 8); nextBolt = time + 6 + rnd.NextDouble() * 14; }
            if (rnd.NextDouble() < dt * Now.Rain * 5 && drops.Count < 46) drops.Add(new[] { rnd.Next(GL, GR + 1), GT + rnd.NextDouble() * 40, 1 + rnd.NextDouble() * 1.2, 0 });
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                double[] d = drops[i]; d[2] += dt * (Now.Rain > 0.05 ? 0.12 : -0.15);       // büyür, yağmur dinince kurur
                if (d[2] > 2.4 || d[3] > 0) { d[3] = 5 + d[2] * 3; d[1] += d[3] * dt; }
                if (d[1] > GB || d[2] <= 0) drops.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------ çizim araçları
        static double Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535.0; } }
        static int Mix(int a, int b, double f)
        {
            f = Clamp(f); int r = (int)(((a >> 16) & 255) * (1 - f) + ((b >> 16) & 255) * f), g = (int)(((a >> 8) & 255) * (1 - f) + ((b >> 8) & 255) * f), bl = (int)((a & 255) * (1 - f) + (b & 255) * f);
            return r << 16 | g << 8 | bl;
        }
        void Px(int x, int y, int rgb, double a)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || a <= 0) return; a = Math.Min(1, a);
            int i = y * W + x; double ba = ((Buf[i] >> 24) & 255) / 255.0, oa = a + ba * (1 - a);
            Buf[i] = (int)Math.Round(oa * 255) << 24 | Mix(Buf[i] & 0xffffff, rgb, a / oa);
        }
        void Out(int x, int y, int rgb, double a) { if (x >= GL && x <= GR && y >= GT && y <= GB) Px(x, y, rgb, a); }   // yalnız camın ardı
        void Box(int x, int y, int w, int h, int rgb) { for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + w; xx++) Px(xx, yy, rgb, 1); }
        static int Col(char c)
        {
            switch (c)
            {
                case 'g': return 0x8b93a1; case 'd': return 0x737b89; case 'l': return 0xa3abb8; case 'w': return 0xc6ccd6; case 'a': return 0xe8a33c; case 'k': return 0x23262e; case 'n': return 0xd98a94;
                case 'o': return 0xd8774a; case 'O': return 0xa95532; case 's': return 0x6b4a33; case 'G': return 0x3f7f4f; case 'v': return 0x62ad6e; default: return 0xe05a72;
            }
        }
        void Sprite(string[] art, int x, int y, int outline)
        {
            if (outline >= 0)
                for (int j = 0; j < art.Length; j++) for (int i = 0; i < art[j].Length; i++) if (art[j][i] != '.') { Px(x + i - 1, y + j, outline, 1); Px(x + i + 1, y + j, outline, 1); Px(x + i, y + j - 1, outline, 1); }
            for (int j = 0; j < art.Length; j++) for (int i = 0; i < art[j].Length; i++) if (art[j][i] != '.') Px(x + i, y + j, Col(art[j][i]), 1);
        }

        // ------------------------------------------------------------ sahne
        double light, dusk, pos, flash;
        public void Render()
        {
            Array.Clear(Buf, 0, Buf.Length);
            Sky(Unix, Now.Rise, Now.Set, LocalHour, out light, out dusk, out pos);
            double since = time - bolt; flash = since < 0.12 ? 1 : since > 0.2 && since < 0.3 ? 0.7 : since < 0.7 && since > 0.3 ? 0.7 - since : 0;
            DrawSky(); DrawClouds(); DrawTown(); DrawFalling(); DrawGlass(); DrawRoom();
        }
        void DrawSky()
        {
            double c = Now.Cloud, clear = 1 - c * 0.75;
            for (int y = GT; y <= GB; y++)
            {
                double f = (y - GT) / (double)(GB - GT);
                int sky = Mix(Mix(0x0b1230, 0x27355f, f), Mix(0x4a9fe4, 0xc3e6f7, f), light);
                sky = Mix(sky, Mix(0x5d5796, 0xf3a268, f), dusk * 0.85 * clear);
                sky = Mix(sky, Mix(Mix(0x161b29, 0x2c3342, f), Mix(0x8593a1, 0xbcc6cd, f), light), c * c * 0.9);
                sky = Mix(sky, 0xe6ecff, flash * 0.6);
                for (int x = GL; x <= GR; x++) Px(x, y, sky, 1);
            }
            double stars = (1 - light) * (1 - dusk * 0.6) * (1 - c);
            if (stars > 0.05) for (int i = 0; i < 34; i++) Out(GL + (int)(Hash(i, 1) * 54), GT + (int)(Hash(i, 2) * 38), 0xf4f1dc, stars * (0.55 + 0.45 * Math.Sin(time * (0.6 + Hash(i, 3)) + i)));
            int cx = GL + 4 + (int)(pos * 45), cy = 44 - (int)(Math.Sin(Math.PI * pos) * 30); bool day = light > 0.5; double vis = Clamp(1.2 - c * 1.5);
            if (day || Unix > 0) for (int y = -7; y <= 7; y++) for (int x = -7; x <= 7; x++)
                    {
                        double r = Math.Sqrt(x * x + y * y);
                        if (day) { if (r <= 4.3) Out(cx + x, cy + y, Mix(0xffe68a, 0xff9a52, dusk), vis); else if (r <= 7) Out(cx + x, cy + y, 0xffeeb0, vis * 0.25 * (7.5 - r) / 3); }
                        else if (r <= 4.3)
                        {
                            double ph = MoonPhase(Unix), edge = Math.Cos(2 * Math.PI * ph) * Math.Sqrt(Math.Max(0, 18.5 - y * y));
                            bool lit = ph < 0.5 ? x >= edge : x <= -edge;
                            Out(cx + x, cy + y, lit ? (Hash(x + 20, y + 20) > 0.8 ? 0xd3cfb8 : 0xf3efd8) : 0x2b3554, lit ? vis : vis * 0.35);
                        }
                    }
            if (since(0.35)) { int bx = boltX; for (int y = GT; y < 44; y++) { if (Hash(y, boltX) > 0.6) bx += Hash(y, boltX + 1) > 0.5 ? 1 : -1; Out(bx, y, 0xffffff, 0.95); if (y % 9 == 5) Out(bx + 1, y, 0xdfe6ff, 0.8); } }
        }
        bool since(double s) { return time - bolt < s; }
        void DrawClouds()
        {
            int n = (int)Math.Round(Now.Cloud * 9); double dark = Math.Max(Now.Rain, Now.Snow * 0.4);
            int top = Mix(Mix(0x39415a, 0xffffff, light), 0xf6b48c, dusk * 0.6), bottom = Mix(Mix(0x262c40, 0xcdd8e2, light), 0xa06a80, dusk * 0.5);
            top = Mix(top, Mix(0x252a38, 0x8b96a3, light), dark * 0.8); bottom = Mix(bottom, Mix(0x1a1e2a, 0x6a7583, light), dark * 0.8);
            for (int i = 0; i < n; i++)
            {
                double span = GR - GL + 34, x0 = GL - 17 + (Hash(i, 11) * span + time * (0.25 + Now.Wind * 0.03) * (0.6 + Hash(i, 12) * 0.8)) % span; int y0 = GT + 5 + (int)(Hash(i, 13) * 17);
                for (int b = 0; b < 5; b++)
                {
                    int r = b == 2 ? 5 : b == 1 || b == 3 ? 4 : 3, bx = (int)x0 + (b - 2) * 4, by = y0 + (b == 2 ? -1 : 1);
                    for (int y = -r; y <= Math.Min(r, 3); y++) for (int x = -r; x <= r; x++) if (x * x + y * y <= r * r) Out(bx + x, by + y, y > 0 ? bottom : top, 1);
                }
            }
        }
        void DrawTown()
        {
            double dim = 0.25 + 0.75 * light; bool lamps = light < 0.4; int hour = LocalHour;
            // arkadaki sıra, sonra öndeki binalar
            for (int x = GL; x <= GR; x++) { int h = 12 + (int)(Hash((x - GL) / 6, 40) * 9); for (int y = GB - h; y <= GB; y++) Out(x, y, Mix(0x1b2238, Mix(0x93a5b8, 0xd09a88, dusk * 0.5), dim * 0.9), 1); if (Now.Ground > 0.1) Out(x, GB - h, Mix(0x5a6684, 0xf4f8fc, dim), 1); }
            int[] bx = { GL, GL + 13, GL + 24, GL + 41 }, bw = { 13, 11, 17, 14 }, bh = { 21, 14, 25, 17 }, wall = { 0xc98a6b, 0xd8c39a, 0x9fb0a8, 0xc7a0a0 };
            for (int b = 0; b < 4; b++)
            {
                int c = Mix(0x141a2c, wall[b], dim * 0.95), top = GB - bh[b];
                for (int y = top; y <= GB; y++) for (int x = bx[b]; x < bx[b] + bw[b]; x++) Out(x, y, x == bx[b] + bw[b] - 1 ? Mix(c, 0, 0.22) : c, 1);
                for (int x = bx[b] - 1; x <= bx[b] + bw[b]; x++) Out(x, top, Mix(0x10141f, 0x8a5444, dim), 1);
                int ch = bx[b] + 3 + b; for (int y = top - 4; y < top; y++) { Out(ch, y, Mix(0x10141f, 0x7a5a50, dim), 1); Out(ch + 1, y, Mix(0x10141f, 0x6a4a42, dim), 1); }
                if (!double.IsNaN(Now.Temp) && Now.Temp < 12) for (int s = 0; s < 6; s++) { double q = (time * 1.6 + s * 1.5) % 9; Out(ch + (int)(q * q * 0.02 * (2 + Now.Wind * 0.2) + Math.Sin(q + s)), top - 5 - (int)q, Mix(0x5a6278, 0xe8ecef, light), 0.5 * (1 - q / 9)); }
                int g = (int)Math.Round(Now.Ground * 2.4); for (int i = 0; i < g; i++) for (int x = bx[b] - 1; x <= bx[b] + bw[b]; x++) if (i == 0 || Hash(x, b) > 0.3) Out(x, top - i, Mix(0x7c88a8, 0xffffff, dim), 1);
                for (int y = top + 4; y < GB - 2; y += 5) for (int x = bx[b] + 2; x < bx[b] + bw[b] - 2; x += 4)
                    {
                        double p = Hash(x, y); bool on = lamps && p < (hour >= 18 && hour < 23 ? 0.65 : hour == 23 || hour == 6 ? 0.3 : hour < 6 ? 0.08 : 0.5);
                        for (int j = 0; j < 3; j++) for (int i = 0; i < 2; i++) Out(x + i, y + j, on ? (p < 0.1 ? 0xffd9a0 : 0xffc861) : Mix(0x0c1120, 0x5d7488, dim), 1);
                    }
            }
            // sokak lambası
            int lx = GL + 38; int pole = Mix(0x0a0d16, 0x39424c, dim);
            for (int y = GB - 15; y <= GB; y++) Out(lx, y, pole, 1); Out(lx + 1, GB - 16, pole, 1); Out(lx + 2, GB - 16, pole, 1); Out(lx + 3, GB - 16, pole, 1);
            if (lamps)
            {
                Out(lx + 2, GB - 15, 0xfff0b8, 1); Out(lx + 3, GB - 15, 0xfff0b8, 1);
                for (int y = 0; y < 15; y++) for (int x = -y / 2 - 1; x <= y / 2 + 2; x++) Out(lx + 2 + x, GB - 14 + y, 0xffd98a, 0.30 * (1 - y / 20.0));
                for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) if (x * x + y * y <= 17) Out(lx + 3 + x, GB - 15 + y, 0xffe2a0, 0.16);
            }
            else { Out(lx + 2, GB - 15, 0xdfe5e8, 1); Out(lx + 3, GB - 15, 0xdfe5e8, 1); }
            int street = Now.Ground > 0.15 ? Mix(0x6f7b9c, 0xf4f8fc, dim) : Mix(0x10131c, 0x6d737a, dim); for (int x = GL; x <= GR; x++) { Out(x, GB, street, 1); if (Hash(x, 77) < Now.Ground) Out(x, GB - 1, street, 1); }
        }
        void DrawFalling()
        {
            double slant = Math.Min(0.9, Now.Wind / 45); int span = GR - GL + 1, tall = GB - GT + 1;
            int n = (int)(Now.Rain * 70); int rain = Mix(0x8fa4cc, 0xe3f0fa, light);
            for (int i = 0; i < n; i++)
            {
                double y = (Hash(i, 21) * tall + time * (62 + Hash(i, 22) * 30)) % tall, x = Hash(i, 23) * span + y * slant; int len = 2 + (int)(Hash(i, 24) * 3);
                for (int k = 0; k < len; k++) Out(GL + (int)(x - k * slant) % span, GT + (int)y - k, rain, 0.55);
            }
            n = (int)(Now.Snow * 95);
            for (int i = 0; i < n; i++)
            {
                double sp = 5 + Hash(i, 32) * 8, t = Hash(i, 31) * tall + time * sp, y = t % tall, x = Hash(i, 33) * span + Math.Sin(time * 0.9 + i) * 2 + time * Now.Wind * 0.18; int px = GL + (int)(((x % span) + span) % span);
                Out(px, GT + (int)y, Mix(0xb9c4e0, 0xffffff, light), 0.95); if (Hash(i, 34) > 0.8) Out(px + 1, GT + (int)y, Mix(0xb9c4e0, 0xffffff, light), 0.8);
            }
            if (Now.Fog > 0.02) for (int y = GT; y <= GB; y++) for (int x = GL; x <= GR; x++) Px(x, y, Mix(0x3b4358, 0xd3d9dc, light), Now.Fog * (0.72 + 0.28 * (y - GT) / tall + 0.10 * Math.Sin(x * 0.12 + time * 0.25 + y * 0.2)));
        }
        void DrawGlass()
        {
            foreach (double[] d in drops)
            {
                int x = (int)d[0], y = (int)d[1]; Out(x, y, 0xe9f6ff, 0.75); Out(x, y + 1, 0x9cc3dc, 0.7); if (d[2] > 1.8) Out(x + 1, y + 1, 0xc9e4f3, 0.6);
                if (d[3] > 0) for (int k = 1; k < 9; k++) Out(x, y - k, 0xd6ebf7, 0.32 * (1 - k / 9.0));
            }
            double cold = double.IsNaN(Now.Temp) ? 0 : Clamp((1 - Now.Temp) / 9);        // sıfırın altında camın köşeleri buz tutar
            if (cold > 0) for (int y = GT; y <= GB; y++) for (int x = GL; x <= GR; x++)
                    {
                        int ex = Math.Min(x - GL, GR - x), ey = Math.Min(y - GT, GB - y); double v = (3 + cold * 9) - (ex + ey) - Hash(x, y) * 4;
                        if (v > 0) Px(x, y, 0xeaf6ff, Math.Min(0.75, 0.25 + v * 0.08));
                    }
            for (int i = 0; i < 10; i++) { Out(GL + 5 + i / 2, GT + 15 - i, 0xffffff, 0.16); Out(GL + 7 + i / 2, GT + 15 - i, 0xffffff, 0.10); Out(GR - 12 + i / 2, GT + 38 - i, 0xffffff, 0.13); }
        }
        static readonly string[] Sit = {
            "..g.......g..",
            "..gg.....gg..",
            "..ggggggggg..",
            ".ggggggggggg.",
            ".gaagggggaag.",
            ".gakggnggkag.",
            "..gggwwwggg..",
            "...ggggggg...",
            "..gdgggggdg..",
            ".ggdglllgdgg.",
            ".ggdglllgdgg.",
            ".gggdgggdggg.",
            ".ggwwdgdwwgg." };
        static readonly string[] Sleep = {
            ".g..g............",
            ".gggggggggggg....",
            "ggggggggggggggg..",
            "gkkgkkgggggggggg.",
            "gggnggggddgggggg.",
            ".ggggggdggggggddd",
            "..wwwddddddddddd." };
        static readonly string[] Pot = { "..v...v..", ".vGv.vGv.", "..vGvGv..", "v..vGv..v", ".vG.G.Gv.", "...GGG...", ".ooooooo.", "..oosoo..", "..ooooo..", "..OOOOO.." };

        void DrawRoom()
        {
            double lamp = 0.72 + 0.28 * light + flash * 0.1;
            int wood = Mix(0x1d1210, 0xe9dcc6, lamp), shade = Mix(0x1d1210, 0xc3ae92, lamp), dark = Mix(0x1d1210, 0x8d745c, lamp);
            // çerçeve
            for (int y = GT - 3; y <= GB + 2; y++) for (int x = GL - 3; x <= GR + 3; x++)
                {
                    if (x >= GL && x <= GR && y >= GT && y <= GB) continue;
                    bool inner = x == GL - 1 || y == GT - 1 || x == GR + 1; Px(x, y, x == GL - 3 || y == GT - 3 || x == GR + 3 ? dark : inner ? shade : wood, 1);
                }
            for (int y = GT; y <= GB; y++) { Px(37, y, wood, 1); Px(38, y, shade, 1); }
            for (int x = GL; x <= GR; x++) { Px(x, 24, wood, 1); Px(x, 25, shade, 1); }
            // camın dışındaki pervazda biriken kar
            double g = Now.Ground * 5; for (int x = GL; x <= GR; x++) { int h = (int)(g * (0.7 + 0.3 * Math.Sin(x * 0.23)) + Hash(x, 5) * Math.Min(1, g)); for (int i = 0; i < h; i++) Px(x, GB - i, Mix(0x9aa6c6, i == h - 1 ? 0xffffff : 0xe6eef6, 0.35 + 0.65 * light), 1); }
            // perdeler ve kornişi
            for (int y = 3; y <= GB + 1; y++) for (int s = 0; s < 2; s++)
                {
                    double t = (y - 3) / 60.0; int w = 6 + (int)(3.5 * Math.Pow(Math.Abs(t - 0.62) * 1.6, 2) + Math.Sin(time * 0.5 + y * 0.12) * 0.6);
                    for (int i = 0; i < w; i++) { int x = s == 0 ? 6 + i : W - 7 - i; int fold = (i + (int)(t * 2)) % 3; Px(x, y, Mix(0x1d1210, fold == 0 ? 0x9c3f4c : fold == 1 ? 0xb9525e : 0xcb6a74, lamp), 1); if (y >= 40 && y <= 41) Px(x, y, Mix(0x1d1210, 0xe5c27a, lamp), 1); }
                }
            Box(3, 1, W - 6, 2, Mix(0x1d1210, 0x7a5236, lamp)); Box(2, 0, 2, 4, Mix(0x1d1210, 0xe5c27a, lamp)); Box(W - 4, 0, 2, 4, Mix(0x1d1210, 0xe5c27a, lamp));
            // mermer pervaz
            Box(4, GB + 3, W - 8, 1, Mix(0x1d1210, 0xfaf4e8, lamp)); Box(4, GB + 4, W - 8, 2, wood); Box(6, GB + 6, W - 12, 1, dark);
            Sprite(Pot, 52, GB + 3 - Pot.Length, -1);
            if (Loki) DrawLoki();
            DrawPlate(lamp);
        }
        void DrawLoki()
        {
            int x = 17, floor = GB + 3, line = 0x3b414d;
            if (Asleep)
            {
                Sprite(Sleep, x - 2, floor - Sleep.Length, line);
                for (int i = 0; i < 2; i++) { double q = (time * 0.35 + i * 0.5) % 1; int zx = x - 1 - (int)(q * 3), zy = floor - 10 - (int)(q * 9); for (int k = 0; k < 3; k++) { Px(zx + k, zy, 0xffffff, 1 - q); Px(zx + k, zy + 2, 0xffffff, 1 - q); } Px(zx + 1, zy + 1, 0xffffff, 1 - q); }
            }
            else
            {
                bool startled = time - bolt < 0.6; int y = floor - Sit.Length - (startled ? 2 : 0);
                double sw = Math.Sin(time * 1.3) * 2.2;                                        // kuyruk
                for (int i = 0; i < 9; i++) { int tx = x + 12 + (int)Math.Round(i * 0.7), ty = floor - 1 - (int)Math.Round(i > 3 ? (i - 3) * (0.8 + sw * 0.15) : 0); Px(tx, ty, 0x7e8694, 1); Px(tx, ty - 1, i > 6 ? 0x737b89 : 0x8b93a1, 1); Px(tx, ty - 2, line, 0.6); }
                Sprite(Sit, x, y, line);
                bool blink = time % 5.3 < 0.16 || (time - heart < 2.5), look = time % 17 > 11;
                if (blink) for (int i = 0; i < 2; i++) { Px(x + 2 + i, y + 4, 0x8b93a1, 1); Px(x + 9 + i, y + 4, 0x8b93a1, 1); Px(x + 2 + i, y + 5, 0x454b57, 1); Px(x + 9 + i, y + 5, 0x454b57, 1); }
                else if (look) { Px(x + 9, y + 5, 0xe8a33c, 1); Px(x + 10, y + 5, 0x23262e, 1); }  // yana bakar
                if (startled) { Px(x + 2, y + 3, 0xe8a33c, 1); Px(x + 3, y + 3, 0xe8a33c, 1); Px(x + 9, y + 3, 0xe8a33c, 1); Px(x + 10, y + 3, 0xe8a33c, 1); }
            }
            double h = time - heart;
            if (h < 2.5) for (int i = 0; i < 3; i++) { double q = h - i * 0.35; if (q < 0 || q > 1.8) continue; int hx = x + 2 + i * 4 + (int)(Math.Sin(q * 4 + i) * 1.5), hy = floor - 17 - (int)(q * 9); string[] art = { "h.h", "hhh", ".h." }; for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) if (art[j][k] == 'h') Px(hx + k, hy + j, 0xe05a72, 1 - q / 2); }
        }
        void DrawPlate(double lamp)
        {
            string s = NoData || double.IsNaN(Now.Temp) ? "--" : ((int)Math.Round(Now.Temp)).ToString(CultureInfo.InvariantCulture) + "o"; int w = s.Length * 4 + 7, x = W / 2 - w / 2, y = GB + 10;
            for (int i = 0; i < 3; i++) { Px(x + 3, y - i - 1, Mix(0x1d1210, 0x8d745c, lamp), 1); Px(x + w - 4, y - i - 1, Mix(0x1d1210, 0x8d745c, lamp), 1); }
            Box(x, y, w, 11, 0x3a2a2b); Box(x + 1, y + 1, w - 2, 9, Mix(0x1d1210, 0xf6eddc, lamp));
            int cx = x + 4;
            foreach (char c in s)
            {
                if (c == '-') Box(cx, y + 5, 3, 1, 0x3a2a2b);
                else if (c == 'o') { Px(cx, y + 3, 0xa8443a, 1); Px(cx + 1, y + 3, 0xa8443a, 1); Px(cx, y + 4, 0xa8443a, 1); Px(cx + 1, y + 4, 0xa8443a, 1); }
                else { string f = Digit(c - '0'); for (int i = 0; i < 15; i++) if (f[i] == '#') Px(cx + i % 3, y + 3 + i / 3, 0x3a2a2b, 1); }
                cx += 4;
            }
        }
        static string Digit(int d)
        {
            string[] f = { "####.##.##.####", ".#.##..#..#.###", "###..#####..###", "###..####..####", "#.##.####..#..#", "####..###..####", "####..####.####", "###..#..#..#..#", "####.#####.####", "####.####..####" };
            return f[d];
        }

        // ------------------------------------------------------------ görüntüye aktarma
        int[] line;
        public void Blit(Bitmap b, int s)
        {
            int bw = W * s; if (line == null || line.Length != bw) line = new int[bw];
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int c = Buf[y * W + x], a = (c >> 24) & 255, p = a << 24 | ((c >> 16) & 255) * a / 255 << 16 | ((c >> 8) & 255) * a / 255 << 8 | (c & 255) * a / 255;
                    for (int k = 0; k < s; k++) line[x * s + k] = p;
                }
                for (int k = 0; k < s; k++) Marshal.Copy(line, 0, new IntPtr(d.Scan0.ToInt64() + (long)(y * s + k) * d.Stride), bw);
            }
            b.UnlockBits(d);
        }
    }

    // ================================================================ ayarlar
    class State
    {
        public int Scale = 3, X = int.MinValue, Y = int.MinValue; public bool Top = true, Loki = true, Through = false;
        public string City = ""; public double Lat, Lon; readonly string path;
        public State(string dir)
        {
            path = Path.Combine(dir, "ayarlar.txt");
            try
            {
                if (!File.Exists(path)) return;
                foreach (string l in File.ReadAllLines(path))
                {
                    int i = l.IndexOf('='), n; double d; if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1);
                    if (k == "sehir") City = v;
                    else if (k == "enlem" && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Lat = d;
                    else if (k == "boylam" && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Lon = d;
                    else if (int.TryParse(v, out n))
                    {
                        if (k == "boyut") Scale = Math.Max(2, Math.Min(5, n)); else if (k == "x") X = n; else if (k == "y") Y = n;
                        else if (k == "ustte") Top = n == 1; else if (k == "loki") Loki = n == 1; else if (k == "tiklama_gecsin") Through = n == 1;
                    }
                }
            }
            catch (Exception ex) { App.Log("Ayar okunamadı: " + ex.Message); }
        }
        public void Save()
        {
            try
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                File.WriteAllLines(path, new[] { "sehir=" + City, "enlem=" + Lat.ToString("0.00", c), "boylam=" + Lon.ToString("0.00", c), "boyut=" + Scale, "x=" + X, "y=" + Y, "ustte=" + (Top ? 1 : 0), "loki=" + (Loki ? 1 : 0), "tiklama_gecsin=" + (Through ? 1 : 0) });
            }
            catch (Exception ex) { App.Log("Ayar yazılamadı: " + ex.Message); }
        }
    }

    // ================================================================ şehir seçme
    class CityForm : Form
    {
        readonly TextBox box = new TextBox(); readonly Button find = new Button(), ok = new Button(); readonly ListBox list = new ListBox(); readonly Label info = new Label();
        public City Picked;
        public CityForm(string current)
        {
            Text = "Pencere Havası: şehrini seç"; Font = new Font("Segoe UI", 10f); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; TopMost = true;
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(420, 330);
            Label l = new Label(); l.Text = "Hangi şehrin havasını görmek istersin?"; l.SetBounds(16, 14, 388, 24);
            box.SetBounds(16, 42, 290, 28); box.Text = current; find.Text = "Ara"; find.SetBounds(314, 41, 90, 29);
            list.SetBounds(16, 82, 388, 150); info.SetBounds(16, 238, 388, 40); info.ForeColor = SystemColors.GrayText; info.Text = "Hava durumu: Open-Meteo.com. Yalnızca seçtiğin şehrin adı ve konumu gönderilir.";
            ok.Text = "Tamam"; ok.SetBounds(314, 286, 90, 30); ok.Enabled = false;
            Controls.AddRange(new Control[] { l, box, find, list, info, ok }); AcceptButton = find;
            find.Click += delegate { Search(); }; list.SelectedIndexChanged += delegate { ok.Enabled = list.SelectedItem != null; if (ok.Enabled) AcceptButton = ok; };
            box.TextChanged += delegate { AcceptButton = find; };
            list.DoubleClick += delegate { Done(); }; ok.Click += delegate { Done(); };
        }
        void Done() { Picked = list.SelectedItem as City; if (Picked != null) { DialogResult = DialogResult.OK; Close(); } }
        void Search()
        {
            string q = box.Text.Trim(); if (q.Length < 2) return; find.Enabled = false; info.Text = "Aranıyor...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<City> r = null; try { r = Net.Find(q); } catch (Exception ex) { App.Log("Şehir arama: " + ex.Message); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        find.Enabled = true; list.Items.Clear(); ok.Enabled = false;
                        if (r == null) { info.Text = "Bağlanılamadı. İnternetini kontrol edip tekrar dene."; return; }
                        foreach (City c in r) list.Items.Add(c);
                        info.Text = r.Count == 0 ? "Bu adla bir şehir bulamadım." : "Listeden şehrini seçip Tamam'a bas."; if (r.Count > 0) list.SelectedIndex = 0;
                    });
                }
                catch (InvalidOperationException) { }   // pencere bu arada kapanmış
            });
        }
    }

    // ================================================================ pencere
    class SceneForm : Form
    {
        public readonly Scene S = new Scene(Environment.TickCount); readonly State st; Bitmap bmp; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(); readonly Stopwatch sw = Stopwatch.StartNew();
        double last, check; bool hidden, errored, down, moved; Point downAt, formAt;
        public double TestUntil = -1; public int TestHour = -1;
        public SceneForm(State s)
        {
            st = s; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = st.Top; Text = "Pencere Havası"; Cursor = Cursors.Hand; Rebuild();
            timer.Interval = 83; timer.Tick += delegate { Frame(); }; timer.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | (st != null && st.Through ? 0x20 : 0); return cp; } }
        public void ApplyThrough() { int ex = Native.GetWindowLong(Handle, -20); Native.SetWindowLong(Handle, -20, st.Through ? ex | 0x20 : ex & ~0x20); }
        public void Rebuild()
        {
            if (bmp != null) bmp.Dispose(); bmp = new Bitmap(Scene.W * st.Scale, Scene.H * st.Scale, PixelFormat.Format32bppPArgb); Size = bmp.Size; Place();
        }
        public void Place()
        {
            Screen sc = st.X == int.MinValue ? Screen.PrimaryScreen : Screen.FromPoint(new Point(st.X + 40, st.Y + 40)); Rectangle wa = sc.WorkingArea;
            int x = st.X == int.MinValue ? wa.Right - Width - 32 : st.X, y = st.Y == int.MinValue ? wa.Top + 70 : st.Y;
            Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y)));
        }
        bool GameOnTop()
        {
            IntPtr h = Native.GetForegroundWindow(); if (h == IntPtr.Zero || h == Handle) return false; string c = Native.ClassOf(h);
            if (c == "Progman" || c == "WorkerW" || c == "XamlExplorerHostIslandWindow" || c == "MultitaskingViewFrame") return false;
            Native.RECT r; if (!Native.GetWindowRect(h, out r)) return false; Rectangle b = Screen.FromControl(this).Bounds;
            return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
        }
        public void Test(Weather w, int hour) { S.Goal = w; TestHour = hour; TestUntil = sw.Elapsed.TotalSeconds + 60; }
        public void EndTest() { TestUntil = -1; TestHour = -1; }
        void Frame()
        {
            try
            {
                double now = sw.Elapsed.TotalSeconds, dt = Math.Min(0.25, now - last); last = now;
                if (now > check) { check = now + 1; bool g = GameOnTop(); if (g != hidden) { hidden = g; Visible = !g; timer.Interval = g ? 1000 : 83; } }
                if (hidden) return;
                if (now > TestUntil) { TestHour = -1; if (App.Real != null) S.Goal = App.Real; }
                DateTime t = DateTime.Now; S.Unix = App.UnixNow(); S.LocalHour = t.Hour; S.Loki = st.Loki; S.NoData = App.Real == null && TestHour < 0;
                if (TestHour >= 0) { S.LocalHour = TestHour; S.Goal.Rise = S.Unix - (TestHour - 7) * 3600.0; S.Goal.Set = S.Goal.Rise + 11 * 3600; }
                S.Step(dt); S.Render(); S.Blit(bmp, st.Scale); Push();
            }
            catch (Exception ex) { if (!errored) { errored = true; App.Log(ex.ToString()); } }
        }
        void Push()
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb);
                Native.PT pos = new Native.PT(Left, Top), size = new Native.PT(bmp.Width, bmp.Height), src = new Native.PT(0, 0); Native.BLEND b = new Native.BLEND(); b.Alpha = 255; b.Format = 1;
                if (!Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref b, 2) && !errored) { errored = true; App.Log("Pencere çizilemedi: " + Marshal.GetLastWin32Error()); }
            }
            finally { if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); } Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; moved = false; downAt = Cursor.Position; formAt = Location; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!down) return; Point c = Cursor.Position; int dx = c.X - downAt.X, dy = c.Y - downAt.Y; if (!moved && Math.Abs(dx) + Math.Abs(dy) < 6) return;
            moved = true; Location = new Point(formAt.X + dx, formAt.Y + dy);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { App.ShowMenu(); return; }
            if (!down) return; down = false; if (!moved) { if (st.Loki) S.Pet(); return; }
            st.X = Left; st.Y = Top; Place(); st.X = Left; st.Y = Top; st.Save();
        }
    }

    // ================================================================ uygulama
    public static class App
    {
        static State st; static SceneForm form; static NotifyIcon tray; static string log, script; static DateTime readAt = DateTime.MinValue; static volatile bool failed; static int busy, version;
        internal static volatile Weather Real;
        public static void Log(string s) { if (log == null) return; try { File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine); } catch { } }
        internal static double UnixNow() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        public static void Run(string scriptPath)
        {
            script = scriptPath; log = Path.Combine(Path.GetDirectoryName(script), "pencere-hata.log");
            // PENCERE_VERI yalnızca denemeler için: ayarları başka klasörde tutar.
            string dir = Environment.GetEnvironmentVariable("PENCERE_VERI") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PencereMasaustu"); Directory.CreateDirectory(dir);
            EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, "PencereMasaustuKapat");   // yeniden açılırsa eskisi kapanır
            bool mine; Mutex mx = new Mutex(true, "PencereMasaustu", out mine);
            if (!mine) { quit.Set(); try { mine = mx.WaitOne(4000); } catch (AbandonedMutexException) { mine = true; } if (!mine) return; }
            try
            {
                Native.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Log(e.Exception.ToString()); };
                st = new State(dir); form = new SceneForm(st); BuildTray(); form.Show();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { try { form.BeginInvoke((MethodInvoker)delegate { form.Place(); }); } catch { } };
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 500; int n = 0;
                t.Tick += delegate
                {
                    if (quit.WaitOne(0)) { Application.Exit(); return; }
                    if (n == 1 && st.City == "") { n++; PickCity(); return; }
                    if (n++ % 10 == 0) { Refresh(false); string s = Status(); tray.Text = s.Length > 63 ? s.Substring(0, 63) : s; }
                };
                t.Start(); Application.Run();
            }
            catch (Exception ex) { Log(ex.ToString()); }
            finally { if (tray != null) tray.Visible = false; try { mx.ReleaseMutex(); } catch { } GC.KeepAlive(mx); }
        }
        // 20 dakikada bir okur; bağlantı yoksa 2 dakikada bir yeniden dener.
        static void Refresh(bool force)
        {
            if (st.City == "" || (!force && (DateTime.Now - readAt).TotalMinutes < (failed ? 2 : 20)) || Interlocked.Exchange(ref busy, 1) == 1) return;
            readAt = DateTime.Now; double lat = st.Lat, lon = st.Lon; int v = version;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Weather w = Net.Read(lat, lon); if (v == version) Real = w; failed = false; }
                catch (Exception ex) { if (!failed) Log("Hava durumu alınamadı: " + ex.Message); failed = true; }
                finally { if (v != version) readAt = DateTime.MinValue; Interlocked.Exchange(ref busy, 0); }
            });
        }
        static bool picking;
        static void PickCity()
        {
            if (picking) return; picking = true;
            try { using (CityForm f = new CityForm(st.City)) if (f.ShowDialog() == DialogResult.OK) { st.City = f.Picked.Name; st.Lat = f.Picked.Lat; st.Lon = f.Picked.Lon; st.Save(); version++; Real = null; Refresh(true); } }
            finally { picking = false; }
        }
        static string Status()
        {
            Weather w = Real; if (st.City == "") return "Şehir seçilmedi"; if (w == null) return st.City + ": " + (failed ? "bağlantı yok" : "hava durumu alınıyor");
            return st.City + ": " + (int)Math.Round(w.Temp) + " °C, " + w.Text + (failed ? " (eski bilgi)" : "");
        }

        static ToolStripMenuItem Item(string text, Action a) { ToolStripMenuItem i = new ToolStripMenuItem(text); if (a != null) i.Click += delegate { a(); }; return i; }
        static ToolStripMenuItem Toggle(string text, Func<bool> get, Action<bool> set) { ToolStripMenuItem i = null; i = Item(text, delegate { set(!get()); i.Checked = get(); st.Save(); }); i.Checked = get(); return i; }
        public static void ShowMenu() { typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(tray, null); }
        static void BuildTray()
        {
            ContextMenuStrip m = new ContextMenuStrip(); ToolStripMenuItem status = Item("", null), wind = Item("", null); status.Enabled = wind.Enabled = false; m.Items.Add(status); m.Items.Add(wind);
            m.Opening += delegate { status.Text = Status(); Weather w = Real; wind.Visible = w != null; if (w != null) wind.Text = "Rüzgâr " + (int)Math.Round(w.Wind) + " km/sa, bulut %" + (int)Math.Round(w.Cloud * 100); };
            m.Items.Add(new ToolStripSeparator()); m.Items.Add(Item("Şimdi yenile", delegate { Refresh(true); })); m.Items.Add(Item("Şehir seç...", PickCity));
            ToolStripMenuItem test = new ToolStripMenuItem("Başka havayı dene (1 dk)"); string[] names = { "Güneşli", "Gün batımı", "Yağmur", "Fırtına", "Kar", "Sis", "Yıldızlı gece" }; int[] codes = { 1, 2, 63, 95, 75, 45, 0 }, hours = { 12, 18, 14, 20, 16, 9, 21 };
            for (int i = 0; i < names.Length; i++) { int k = i; test.DropDownItems.Add(Item(names[i], delegate { form.Test(Sample(codes[k]), hours[k]); })); }
            test.DropDownItems.Add(new ToolStripSeparator()); test.DropDownItems.Add(Item("Gerçek havaya dön", delegate { form.EndTest(); })); m.Items.Add(test);
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem size = new ToolStripMenuItem("Boyut"); string[] sn = { "Küçük", "Orta", "Büyük" };
            for (int i = 0; i < 3; i++) { int v = i + 2; ToolStripMenuItem it = Item(sn[i], delegate { st.Scale = v; st.Save(); form.Rebuild(); }); it.Tag = v; size.DropDownItems.Add(it); }
            size.DropDownOpening += delegate { foreach (ToolStripMenuItem it in size.DropDownItems) it.Checked = (int)it.Tag == st.Scale; }; m.Items.Add(size);
            m.Items.Add(Toggle("Loki pervazda otursun", delegate { return st.Loki; }, delegate (bool v) { st.Loki = v; }));
            m.Items.Add(Toggle("Her zaman üstte", delegate { return st.Top; }, delegate (bool v) { st.Top = v; form.TopMost = v; }));
            m.Items.Add(Toggle("Tıklamalar içinden geçsin", delegate { return st.Through; }, delegate (bool v) { st.Through = v; form.ApplyThrough(); }));
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "PencereHavasi.lnk");
            m.Items.Add(Toggle("Windows açılınca başlat", delegate { return File.Exists(lnk); }, delegate (bool v) { try { if (v) MakeLink(lnk, script); else File.Delete(lnk); } catch (Exception ex) { Log("Başlangıç: " + ex.Message); } }));
            m.Items.Add(Item("Konumu sıfırla", delegate { st.X = st.Y = int.MinValue; st.Save(); form.Place(); })); m.Items.Add(new ToolStripSeparator()); m.Items.Add(Item("Çıkış", delegate { Application.Exit(); }));
            tray = new NotifyIcon(); tray.Icon = MakeIcon(); tray.Text = "Pencere Havası"; tray.ContextMenuStrip = m; tray.Visible = true; tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) form.S.Pet(); };
        }
        public static void MakeLink(string lnk, string scriptPath)
        {
            object sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); string d = Path.GetDirectoryName(scriptPath);
            object s = sh.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk }); Type t = s.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { Path.Combine(Environment.SystemDirectory, "wscript.exe") });
            t.InvokeMember("Arguments", BindingFlags.SetProperty, null, s, new object[] { "\"" + Path.Combine(d, "Pencere.vbs") + "\"" });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, s, new object[] { d });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }
        static Icon MakeIcon()
        {
            using (Bitmap b = new Bitmap(16, 16))
            {
                for (int y = 1; y < 15; y++) for (int x = 1; x < 15; x++)
                    { bool frame = x < 3 || x > 12 || y < 3 || y > 12 || x == 7 || x == 8 || y == 7; b.SetPixel(x, y, frame ? Color.FromArgb(233, 220, 198) : x > 8 && y < 7 ? Color.FromArgb(255, 214, 110) : Color.FromArgb(90, 168, 228)); }
                IntPtr h = b.GetHicon(); try { return (Icon)Icon.FromHandle(h).Clone(); } finally { Native.DestroyIcon(h); }
            }
        }

        // ------------------------------------------------------------ README görselleri ve denemeler için
        public static Weather Sample(int code) { bool snow = code >= 71 && code <= 77; return Weather.From(code, code == 0 ? 0 : code == 1 ? 0.25 : code == 2 ? 0.45 : 0.8, snow ? -4 : code == 1 ? 24 : 11, code == 95 ? 35 : 9, 0); }
        public static double[] SkyAt(double now, double rise, double set, int hour) { double a, b, c; Scene.Sky(now, rise, set, hour, out a, out b, out c); return new[] { a, b, c }; }
        public static double Moon(double unix) { return Scene.MoonPhase(unix); }
        public static Weather Parse(string json) { return Net.ParseWeather(json); }
        public static List<City> Cities(string json) { return Net.ParseCities(json); }
        public static Bitmap Picture(Weather w, double hour, double seconds, bool pet, int scale)
        {
            Scene s = new Scene(4); s.Goal = w; s.LocalHour = (int)hour; s.Unix = 1797959700; w.Rise = s.Unix - (hour - 7) * 3600; w.Set = w.Rise + 11 * 3600;
            for (double t = 0; t < seconds; t += 0.083) { s.Step(0.083); }
            if (pet) { s.Pet(); for (int i = 0; i < 12; i++) s.Step(0.083); }
            s.Render(); Bitmap b = new Bitmap(Scene.W * scale, Scene.H * scale, PixelFormat.Format32bppPArgb); s.Blit(b, scale); return b;
        }
    }
}
