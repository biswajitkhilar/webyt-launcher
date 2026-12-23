using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Math;
namespace WebYT;

// Original launcher artwork. Regenerate with --art in the source directory.
static class Artwork
{
    static byte[] Png(BitmapSource image, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var data = new MemoryStream();
        png.Save(data);
        var bytes = data.ToArray();
        File.WriteAllBytes(path, bytes);
        return bytes;
    }
    public static int Generate()
    {
        var mark = new DrawingVisual();
        using (var dc = mark.RenderOpen())
        {
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(116, 255, 224), Color.FromRgb(24, 186, 172), 70), null, new Rect(0, 0, 256, 256), 63, 63);
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(12, 28, 33)), null,
                Geometry.Parse("M25 70 L64 70 95 156 119 88 147 88 167 146 195 70 232 70 182 192 150 192 132 143 113 192 76 192 Z"));
        }
        var bmp = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(mark);
        var data = Png(bmp, "Assets/WebYT.png");
        using (var ico = new BinaryWriter(File.Create("Assets/WebYT.ico")))
        {
            ico.Write((ushort)0); ico.Write((ushort)1); ico.Write((ushort)1); ico.Write(0);
            ico.Write((ushort)1); ico.Write((ushort)32); ico.Write(data.Length); ico.Write(22); ico.Write(data);
        }
        const int w = 2100, h = 570;
        var pixels = new byte[w * h * 4];
        double Bell(double x) => Exp(-x * x);
        double Unit(double x) => Clamp(x, 0, 1);
        double Frac(double x) => x - Floor(x);
        Parallel.For(0, h, j =>
        {
            var random = new Random(j);
            double y = (double)j / h;
            for (int i = 0; i < w; i++)
            {
                double x = (double)i / w;
                double glow = 0.36 * Bell((x - .72) * 5) + .55 * Bell((x - .86) * 8) * Bell((y - .38) * 2.5);
                double r = 19 + glow * 138, g = 23 + glow * 53, b = 31 + glow * 9;
                for (int layer = 0; layer < 3; layer++)
                {
                    double u = x * 3.7, center, width, lum, t;
                    if (layer == 0)
                    {
                        center = .19 + .24 * Sin(3.3 * u + .9); width = .31;
                        lum = .3 + .35 * Bell((x - .82) * 10); t = u * 11;
                    }
                    else if (layer == 1)
                    {
                        center = .57 + .36 * Sin(3.8 * u + 1.9); width = .32 + .09 * Cos(3 * u);
                        lum = .24 + .43 * Bell((x - .65) * 13); t = u * 10;
                    }
                    else
                    {
                        center = .81 + .58 * Cos((u - 1.98) * 3.15);
                        width = .31 + .13 * Sin(3.15 * (u - 1.98)) + .08 * Sin(4 * u);
                        lum = .28 + .9 * Bell((x - .715) * 14) + .62 * Bell((x - .927) * 16);
                        t = u * 10 + 1.28 * Sin((u - 2.45) * 3);
                    }
                    double v = (y - center) / width;
                    double edge = Abs(v);
                    t += v * .67 * Cos((u - 2.3) * 2);
                    double shine = Bell((edge - 1) * 13) * lum;
                    if (edge < 1)
                    {
                        double film = .62 + .26 * Cos(2.8 * v + 2 * u) + .1 * Sin(3 * u);
                        if (edge < .69)
                        {
                            film *= .58 + .42 * Frac(t / 5);
                            if (Frac(t / 5) < .026) film = .1;
                            film += .2 * Bell((v + .58) * 5);
                        }
                        else
                        {
                            film *= 1.14;
                            double hole = Pow(Abs((Frac(t) - .5) * 3.1), 6) + Pow(Abs((edge - .837) * 13.3), 6);
                            if (hole < 1) film = .025;
                        }
                        film *= lum;
                        if (edge > .984 || Abs(edge - .696) < .008) film += .32 * lum;
                        r = 28 + film * 324; g = 12 + film * 131 + film * film * 40; b = 10 + film * 18 + film * film * 37;
                    }
                    r += shine * 87; g += shine * 52; b += shine * 12;
                }
                double k = Unit((x - .25) * 2.55);
                k = k * k * (3 - 2 * k);
                double noise = (random.NextDouble() - .5) * (2 + 11 * k);
                int index = (j * w + i) * 4;
                byte Mix(double a, double c) => (byte)Clamp(a + (Min(c, 255) - a) * k + noise, 0, 255);
                pixels[index] = Mix(34, b); pixels[index + 1] = Mix(27, g); pixels[index + 2] = Mix(24, r); pixels[index + 3] = 255;
            }
        });
        Png(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * w), "Assets/Studio.png");
        return 0;
    }
}
