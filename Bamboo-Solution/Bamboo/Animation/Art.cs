using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Menggerakkan karakter dari Assets/character. head.png, eyes.png, iris0.png, iris1.png, body.png, arm.png, torso.png dan paw.png
// berasal dari bamboo-wave.png pada kanvas yang sama. torso dan paw dipakai saat duduk tegak. Ekspresi digambar di atas wajah aslinya.
public class B
{
    const float Canvas = 1254;
    static readonly Color ink = Color.FromArgb(42, 27, 30), patch = Color.FromArgb(70, 49, 55), milk = Color.FromArgb(253, 234, 220);
    static readonly Color red = Color.FromArgb(190, 64, 70), tongue = Color.FromArgb(252, 129, 120), tear = Color.FromArgb(125, 205, 245);
    static readonly string[] names = { "body", "arm", "head", "eyes", "iris0", "iris1", "torso", "paw", "sparkles" };
    static Dictionary<string, Bitmap> parts = new Dictionary<string, Bitmap>();
    static Dictionary<string, RectangleF> places = new Dictionary<string, RectangleF>();
    static int cached;
    static Graphics g;

    static float S(double t)
    {
        return (float)Math.Sin(t * Math.PI * 2);
    }
    static float pulse(float t, float center, float width)
    {
        return (float)Math.Exp(-Math.Pow((t - center) / width, 2));
    }

    // Lapisan diperkecil sekali per ukuran supaya tiap frame tetap ringan dan tajam.
    static void prepare(int size)
    {
        if (cached == size)
            return;
        foreach (var old in parts.Values)
            old.Dispose();
        parts.Clear();
        foreach (string name in names)
            using (var stream = Assets.Open("character." + name + ".png"))
            using (var source = new Bitmap(stream))
            {
                int w = name == "sparkles" ? Math.Max(1, (int)(size * 180 / Canvas)) : size, h = w * source.Height / source.Width;
                var scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (var canvas = Graphics.FromImage(scaled))
                using (var edge = new ImageAttributes())
                {
                    canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    edge.SetWrapMode(WrapMode.TileFlipXY);
                    canvas.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edge);
                }
                // Buang tepi kosong karena biaya gambar mengikuti luas, bukan isi.
                var box = content(scaled);
                parts[name] = scaled.Clone(box, PixelFormat.Format32bppPArgb);
                scaled.Dispose();
                float unit = Canvas / size;
                places[name] = new RectangleF(box.X * unit, box.Y * unit, box.Width * unit, box.Height * unit);
            }
        cached = size;
    }
    static Rectangle content(Bitmap image)
    {
        int l = image.Width, t = image.Height, r = 0, b = 0;
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image.GetPixel(x, y).A > 0)
                {
                    l = Math.Min(l, x);
                    r = Math.Max(r, x);
                    t = Math.Min(t, y);
                    b = Math.Max(b, y);
                }
        // Sisakan satu piksel agar tepinya tetap halus saat diputar.
        return Rectangle.Intersect(Rectangle.FromLTRB(l - 1, t - 1, r + 2, b + 2), new Rectangle(0, 0, image.Width, image.Height));
    }
    static void layer(string name, float alpha = 1)
    {
        if (alpha <= .01f)
            return;
        if (alpha >= .99f)
        {
            g.DrawImage(parts[name], places[name]);
            return;
        }
        var image = parts[name];
        var p = places[name];
        using (var fade = new ImageAttributes())
        {
            fade.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
            g.DrawImage(image, new[] { p.Location, new PointF(p.Right, p.Top), new PointF(p.Left, p.Bottom) }, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, fade);
        }
    }
    static void turn(float x, float y, float angle)
    {
        g.TranslateTransform(x, y);
        g.RotateTransform(angle);
        g.TranslateTransform(-x, -y);
    }
    static void oval(Color c, float x, float y, float a, float b, float angle = 0)
    {
        var q = g.Save();
        turn(x, y, angle);
        using (var brush = new SolidBrush(c))
            g.FillEllipse(brush, x - a, y - b, 2 * a, 2 * b);
        g.Restore(q);
    }
    static void curve(Color c, float width, params float[] z)
    {
        using (var pen = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawBezier(pen, z[0], z[1], z[2], z[3], z[4], z[5], z[6], z[7]);
    }

    // Tangan depan. Cerminannya menjadi tangan kiri. hold 0 terlipat di perut, 1 menggenggam bambu di dada.
    static void paw(bool left, float hold, float chew, float alpha)
    {
        if (alpha <= .01f)
            return;
        var q = g.Save();
        if (left)
        {
            g.TranslateTransform(1140, 0);
            g.ScaleTransform(-1, 1);
        }
        g.TranslateTransform(0, -hold * ((left ? 52 : -24) + 9 * chew));
        turn(745, 740, hold * (left ? 21 : 9));
        layer("paw", alpha);
        // Garis jari muncul saat menggenggam.
        if (hold > .3f)
        {
            var finger = Color.FromArgb((int)(255 * alpha * (hold - .3f) / .7f), 128, 100, 106);
            curve(finger, 8, 588, 940, 602, 936, 614, 938, 626, 944);
            curve(finger, 8, 592, 972, 606, 967, 618, 968, 630, 973);
        }
        g.Restore(q);
    }
    // Ujung atas bambu tetap di mulut, sedangkan batangnya terdorong naik bersama tangan setiap gigitan.
    static void bamboo(PointF[] stick, float hold, float chew, bool front)
    {
        if (hold <= .02f)
            return;
        var lips = stick[0];
        float gx = 572, gy = 925 - 9 * chew, dx = lips.X - gx, dy = lips.Y - gy;
        float up = (float)Math.Sqrt(dx * dx + dy * dy) * hold, down = 140 * hold;
        var q = g.Save();
        if (front)
            g.SetClip(new RectangleF(0, 0, Canvas, stick[1].Y), CombineMode.Intersect);
        g.TranslateTransform(gx, gy);
        g.RotateTransform((float)(Math.Atan2(dy, dx) * 180 / Math.PI) + 90);
        using (var brush = new SolidBrush(Color.FromArgb(146, 198, 53)))
        using (var leaf = new SolidBrush(Color.FromArgb(174, 220, 58)))
        using (var pen = new Pen(ink, 8) { LineJoin = LineJoin.Round })
        using (var joint = new Pen(Color.FromArgb(84, 134, 32), 7))
        {
            using (var path = new GraphicsPath())
            {
                path.AddBezier(16, down - 34, 40, down - 82, 92, down - 88, 124, down - 74);
                path.AddBezier(124, down - 74, 104, down - 38, 56, down - 18, 16, down - 34);
                g.FillPath(leaf, path);
                g.DrawPath(pen, path);
            }
            g.FillRectangle(brush, -21, -up, 42, up + down);
            for (float y = down - 50; y > 12 - up; y -= 92)
                g.DrawLine(joint, -17, y, 17, y);
            g.DrawRectangle(pen, -21, -up, 42, up + down);
        }
        g.Restore(q);
    }

    // time dalam detik, u kemajuan aksi 0..1, x dan y arah kursor -1..1, side 0 duduk tegak sampai 1 menyamping.
    public static void Paint(Graphics canvas, int size, float time, string act, float u, float x, float y, float joy, float lift, float side, bool talk)
    {
        prepare(size);
        g = canvas;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(size / Canvas, size / Canvas);

        float w = Math.Max(0, Math.Min(1, Math.Min(u * 8, (1 - u) * 8)));
        float yawn = act == "menguap" ? pulse(u, .53f, .21f) : 0;
        float sneeze = act == "bersin" ? pulse(u, .54f, .06f) - .48f * pulse(u, .36f, .13f) + .38f * pulse(u, .69f, .045f) : 0;
        float mad = act == "gemas" ? w : 0, wave = act == "dadah" ? w : 0, eat = act == "makan" ? w : 0;
        float sad = act == "sedih" ? w : 0, think = act == "pikir" ? w : 0;
        float happy = Math.Max(act == "senang" ? w : 0, joy), chew = eat * S(time * 2.8);
        float breath = S(time / 3.4), hop = happy * Math.Abs(S(time * 1.1)) * 46;
        float blink = Math.Min(1, 1.2f * pulse(time / 3.6f % 1, .32f, .024f) + 1.5f * yawn + 2 * Math.Max(0, sneeze));

        // Bayangan mengecil saat Bamboo melompat atau diangkat.
        using (var path = new GraphicsPath())
        {
            float r = 330 - hop * 1.6f - lift * 90;
            path.AddEllipse(575 - r, 1118, 2 * r, 78);
            using (var shadow = new PathGradientBrush(path) { CenterColor = Color.FromArgb((int)(88 - lift * 45), 38, 40, 90), SurroundColors = new[] { Color.Transparent } })
                g.FillPath(shadow, path);
        }

        var root = g.Save();
        g.TranslateTransform(mad * 7 * S(time * 9), -hop - lift * 12);
        turn(575, 1130, lift * 5 * S(time * 1.6));
        float squash = 1 + breath * .007f;
        g.TranslateTransform(0, 1130 * (1 - squash));
        g.ScaleTransform(1, squash);

        // Lengan: 0 terangkat seperti aset, 62 bersandar di samping badan.
        // Saat tegak, tangan kiri terlipat di depan perut dan baru terbuka ketika dipakai.
        float raised = Math.Max(wave, Math.Max(happy, lift));
        var arm = g.Save();
        turn(448, 768, -(62 * (1 - raised) + raised * (38 - 23 * side + 10 * S(time * 1.9)) - think * 40 * side - mad * 25 - 3 * breath));
        // Badan berganti cepat di tengah gerakan supaya tidak terlihat ganda.
        float swap = Math.Max(0, Math.Min(1, (side - .4f) / .2f));
        // Saat makan, kedua tangan depan dipakai memegang bambu, juga ketika menyamping.
        // Kepala menunduk dulu, baru tangan mengambil bambu.
        swap *= 1 - Math.Max(0, Math.Min(1, (eat - .4f) * 5));
        float grab = Math.Max(0, Math.Min(1, (eat - .4f) / .6f)), tilt = side * (1 - .8f * eat);
        grab = grab * grab * (3 - 2 * grab);
        float nodX = x * 5, nodY = 34 * (1 - tilt) + 5 * breath + sad * 12 + Math.Max(0, sneeze) * 26 + chew * 4 + y * 3;
        float angle = -16 * (1 - tilt) + 1.2f * S(time / 5) + x * 3 - think * 4 + wave * 2.5f * S(time * .95) + yawn * -4 + sneeze * 5 + sad * 3 + mad * 1.5f * S(time * 6);
        // Letak mulut dan dagu setelah kepala digerakkan, supaya bambu menyambung dari mulut ke tangan.
        var stick = new[] { new PointF(581, 566), new PointF(560, 752) };
        using (var head = new Matrix())
        {
            head.Translate(nodX, nodY);
            head.RotateAt(angle, new PointF(610, 740));
            head.TransformPoints(stick);
        }
        float free = Math.Max(swap, Math.Min(1, 2 * Math.Max(raised, mad)));
        layer("arm", free);
        g.Restore(arm);
        if (swap < .99f)
        {
            layer("torso");
            bamboo(stick, grab, chew, false);
            paw(false, grab, chew, 1);
            paw(true, grab, chew, 1 - free);
        }
        layer("body", swap);

        var bodyFrame = g.Save();
        g.TranslateTransform(nodX, nodY);
        turn(610, 740, angle);
        // Kepala berlubang di bagian mata, jadi bola mata bergerak di belakangnya dengan tepi tetap halus.
        // Arah pandang diputar balik agar tetap menuju kursor walau kepala miring.
        double r2 = -angle * Math.PI / 180;
        float ex = (float)(x * Math.Cos(r2) - y * Math.Sin(r2)) * 19, ey = (float)(x * Math.Sin(r2) + y * Math.Cos(r2)) * 17;
        layer("eyes");
        var look = g.Save();
        g.TranslateTransform(ex, ey);
        layer("iris0");
        layer("iris1");
        g.Restore(look);
        layer("head");
        face(time, blink, yawn, sneeze, mad, eat, chew, sad, think, happy, wave, talk);
        g.Restore(bodyFrame);
        // Bagian atas bambu melewati depan dagu, bagian bawahnya tetap di balik telapak.
        bamboo(stick, grab, chew, true);
        g.Restore(root);

        if (wave + happy > .02f)
        {
            float k = Math.Min(1, wave + happy) * (.88f + .12f * S(time * 1.3));
            var q = g.Save();
            g.TranslateTransform(150, 185);
            g.ScaleTransform(k, k);
            g.TranslateTransform(-90, -120);
            layer("sparkles");
            g.Restore(q);
        }
        if (think > .05f)
            for (int i = 0; i < 3; i++)
                oval(Color.FromArgb(8, 107, 80), 175 - 52 * i, 330 - 78 * i - 12 * S(time * 1.3 - i * .2), (26 - i * 4) * think, (26 - i * 4) * think);
        if (sneeze > .05f)
            for (int i = -1; i <= 1; i++)
                oval(tear, 470 - 210 * sneeze - i * 48, 690 + i * 44 + 90 * sneeze, 20 * sneeze, 14 * sneeze);
    }

    // Koordinat lokal berpusat di hidung dan miring 16 derajat mengikuti wajah pada aset.
    static void face(float time, float blink, float yawn, float sneeze, float mad, float eat, float chew, float sad, float think, float happy, float wave, bool talk)
    {
        bool arcs = happy > .4f || eat > .45f && chew > 0;
        if (arcs || blink > .12f)
            for (int i = 0; i < 2; i++)
            {
                float ex = i == 0 ? 479 : 743, ey = i == 0 ? 420 : 497, tilt = i == 0 ? 18 : -3;
                if (arcs || blink > .72f)
                {
                    oval(patch, ex, ey, i == 0 ? 77 : 81, i == 0 ? 96 : 104, tilt);
                    var q = g.Save();
                    turn(ex, ey, 16);
                    if (arcs)
                        curve(milk, 15, ex - 50, ey + 20, ex - 32, ey - 42, ex + 32, ey - 42, ex + 50, ey + 20);
                    else
                        curve(milk, 13, ex - 48, ey + 4, ex - 26, ey + 36, ex + 26, ey + 36, ex + 48, ey + 4);
                    g.Restore(q);
                }
                else
                    using (var lid = new GraphicsPath())
                    {
                        // Kelopak turun dari atas dan tetap berada di dalam bentuk mata.
                        lid.AddEllipse(-74, -96, 148, 192);
                        var q = g.Save();
                        g.TranslateTransform(ex, ey);
                        g.RotateTransform(tilt);
                        g.SetClip(new RectangleF(-80, -100, 160, 200 * blink));
                        using (var brush = new SolidBrush(patch))
                            g.FillPath(brush, lid);
                        g.Restore(q);
                    }
            }

        var local = g.Save();
        g.TranslateTransform(591, 484);
        g.RotateTransform(16);

        float open = Math.Max(yawn * 1.25f, Math.Max(happy, wave));
        if (talk)
            open = Math.Max(.25f, .55f + .45f * S(time * 3.7) * S(time * 1.3));
        if (eat > .02f)
            open = .3f + .3f * Math.Max(0, chew);
        if (sneeze > .1f)
            open = Math.Max(open, sneeze);
        if (open < .97f || open > 1.03f)
        {
            oval(milk, 9, 78, 62, 64);
            oval(milk, -44, 34, 14, 13);
            oval(milk, 51, 30, 14, 13);
            mouth(open, sad, mad);
        }

        if (mad > .02f || sad > .02f || think > .02f)
            foreach (int d in new[] { -1, 1 })
            {
                var q = g.Save();
                g.TranslateTransform(12 + d * 128, -158 - (d > 0 ? think * 22 : 0));
                g.RotateTransform(d * (-20 * mad + 20 * sad) - think * 8);
                float s = Math.Min(1, mad + sad + think);
                curve(ink, 17 * s, -46, 6, -20, -9, 20, -9, 46, 6);
                g.Restore(q);
            }
        if (sad > .02f)
        {
            float fall = time * .55f % 1;
            var q = g.Save();
            g.TranslateTransform(-150, 92 + fall * 62);
            using (var drop = new GraphicsPath())
            using (var brush = new SolidBrush(Color.FromArgb((int)(235 * sad * (1 - fall * fall)), tear)))
            {
                drop.AddBezier(0, -36, 6, -18, 21, -4, 21, 12);
                drop.AddBezier(21, 12, 21, 38, -21, 38, -21, 12);
                drop.AddBezier(-21, 12, -21, -4, -6, -18, 0, -36);
                g.FillPath(brush, drop);
            }
            g.Restore(q);
        }
        if (mad > .02f)
        {
            var q = g.Save();
            g.TranslateTransform(228, -222);
            g.ScaleTransform(mad * (1 + .1f * S(time * 3)), mad * (1 + .1f * S(time * 3)));
            for (int i = 0; i < 4; i++)
            {
                g.RotateTransform(90);
                curve(Color.FromArgb(235, 70, 74), 13, 12, 46, 14, 20, 20, 14, 46, 12);
            }
            g.Restore(q);
        }
        g.Restore(local);
    }
    static void mouth(float open, float sad, float mad)
    {
        if (open < .08f)
        {
            if (sad > .3f || mad > .3f)
                curve(ink, 10, -20, 74, -2, 46, 30, 46, 48, 74);
            else
            {
                curve(ink, 9, -36, 40, -30, 66, 4, 66, 9, 40);
                curve(ink, 9, 9, 40, 14, 66, 48, 66, 54, 40);
            }
            return;
        }
        float depth = 34 + 78 * open;
        using (var path = new GraphicsPath())
        {
            path.AddBezier(-34, 40, -20, 54, 4, 52, 9, 36);
            path.AddBezier(9, 36, 14, 52, 38, 54, 52, 40);
            path.AddBezier(52, 40, 52, 40 + depth * 1.2f, -34, 40 + depth * 1.2f, -34, 40);
            path.CloseFigure();
            using (var brush = new SolidBrush(red))
                g.FillPath(brush, path);
            var q = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            oval(tongue, 9, 44 + depth * .85f, 36, depth * .42f);
            g.Restore(q);
            using (var pen = new Pen(ink, 9) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, path);
        }
    }
}
