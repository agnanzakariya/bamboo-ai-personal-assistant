using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

// Membaca berkas di folder Assets yang ikut tertanam di dalam EXE.
static class Assets
{
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();

    public static Stream Open(string name)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null)
            throw new FileNotFoundException("Aset tidak ditemukan: " + name);
        return stream;
    }
    static double number(XElement e, string name, double fallback = 0)
    {
        var a = e.Attribute(name);
        return a == null ? fallback : Double.Parse(a.Value, CultureInfo.InvariantCulture);
    }
    static Brush brush(string value)
    {
        return value == null || value == "none" ? null : (Brush)new BrushConverter().ConvertFromInvariantString(value);
    }
    // Mendukung bagian SVG yang dipakai aset Bamboo: path dan circle dengan warna polos.
    public static ImageSource Icon(string name)
    {
        ImageSource ready;
        if (icons.TryGetValue(name, out ready))
            return ready;
        XElement root;
        using (var stream = Open("svg." + name + ".svg"))
            root = XElement.Load(stream);
        var group = new DrawingGroup();
        var box = ((string)root.Attribute("viewBox")).Split(' ').Select(v => Double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        // Bidang kosong menjaga jarak tepi ikon sesuai viewBox.
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(box[0], box[1], box[2], box[3]))));
        foreach (var e in root.Elements())
        {
            Geometry shape;
            if (e.Name.LocalName == "circle")
                shape = new EllipseGeometry(new Point(number(e, "cx"), number(e, "cy")), number(e, "r"), number(e, "r"));
            else if (e.Name.LocalName == "path")
                shape = Geometry.Parse((string)e.Attribute("d")).Clone();
            else
                continue;
            var move = Regex.Match((string)e.Attribute("transform") ?? "", @"translate\(([\d.]+) ([\d.]+)\)");
            if (move.Success)
                shape.Transform = new TranslateTransform(Double.Parse(move.Groups[1].Value, CultureInfo.InvariantCulture), Double.Parse(move.Groups[2].Value, CultureInfo.InvariantCulture));
            Pen pen = null;
            if (e.Attribute("stroke") != null)
                pen = new Pen(brush((string)e.Attribute("stroke")), number(e, "stroke-width", 1)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            group.Children.Add(new GeometryDrawing(brush((string)e.Attribute("fill")), pen, shape));
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return icons[name] = image;
    }
    public static Image Picture(string name, double size)
    {
        return new Image { Source = Icon(name), Width = size, Height = size };
    }
}

// WPF hanya menggambar emoji satu warna. Kelas ini membaca lapisan warna (COLR/CPAL) dari Segoe UI Emoji.
static class Emoji
{
    static readonly Regex pattern = new Regex("(?:[\uD83C-\uD83E][\uDC00-\uDFFF]|[\u231A-\u23FF\u2600-\u27BF\u2B50\u2B55])[\uFE0F\u200D]*");
    static readonly Dictionary<int, ImageSource> cache = new Dictionary<int, ImageSource>();
    static GlyphTypeface font;
    static byte[] data;
    static int colr, cpal;
    static bool loaded;

    static int u16(int p)
    {
        return data[p] << 8 | data[p + 1];
    }
    static int u32(int p)
    {
        return u16(p) << 16 | u16(p + 2);
    }
    static void load()
    {
        loaded = true;
        try
        {
            GlyphTypeface face;
            if (!new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out face))
                return;
            using (var stream = face.GetFontStream())
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                data = memory.ToArray();
            }
            for (int i = 0, n = u16(4); i < n; i++)
            {
                int p = 12 + i * 16;
                string tag = System.Text.Encoding.ASCII.GetString(data, p, 4);
                if (tag == "COLR")
                    colr = u32(p + 8);
                if (tag == "CPAL")
                    cpal = u32(p + 8);
            }
            if (colr > 0 && cpal > 0)
                font = face;
        }
        catch (Exception) { font = null; }
    }
    static ImageSource draw(int code)
    {
        ImageSource ready;
        if (cache.TryGetValue(code, out ready))
            return ready;
        if (!loaded)
            load();
        ushort glyph;
        if (font == null || !font.CharacterToGlyphMap.TryGetValue(code, out glyph))
            return cache[code] = null;
        try
        {
            int lo = 0, hi = u16(colr + 2) - 1, bases = colr + u32(colr + 4), layers = colr + u32(colr + 8);
            int colors = cpal + u32(cpal + 8) + u16(cpal + 12) * 4;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2, p = bases + mid * 6, id = u16(p);
                if (id < glyph)
                    lo = mid + 1;
                else if (id > glyph)
                    hi = mid - 1;
                else
                {
                    var group = new DrawingGroup();
                    for (int i = 0, first = u16(p + 2), n = u16(p + 4); i < n; i++)
                    {
                        int layer = layers + (first + i) * 4, index = u16(layer + 2), c = colors + index * 4;
                        var color = index == 0xFFFF ? Colors.Black : Color.FromArgb(data[c + 3], data[c + 2], data[c + 1], data[c]);
                        group.Children.Add(new GeometryDrawing(new SolidColorBrush(color), null, font.GetGlyphOutline((ushort)u16(layer), 100, 100)));
                    }
                    var image = new DrawingImage(group);
                    image.Freeze();
                    return cache[code] = image;
                }
            }
        }
        catch (Exception) { }
        return cache[code] = null;
    }
    public static void Fill(TextBlock block, string text)
    {
        int at = 0;
        foreach (Match m in pattern.Matches(text))
        {
            var image = draw(Char.ConvertToUtf32(text, m.Index));
            if (image == null)
                continue;
            block.Inlines.Add(new Run(text.Substring(at, m.Index - at)));
            var picture = new Image { Source = image, Height = block.FontSize * 1.3, Margin = new Thickness(1, 0, 1, -4) };
            block.Inlines.Add(new InlineUIContainer(picture) { BaselineAlignment = BaselineAlignment.Center });
            at = m.Index + m.Length;
        }
        block.Inlines.Add(new Run(text.Substring(at)));
    }
}
