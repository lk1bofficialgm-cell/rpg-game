// A software 2D canvas: the stand-in for the browser's <canvas> + CanvasRenderingContext2D.
// Pure C# (nothing from UnityEngine), so the texture painters and the map drawing can be ported line by line and tested
// with plain .NET against Chromium.
//
// How it differs from the browser (the short list; everything else behaves like Chromium):
//  - Pixels are kept as straight (not premultiplied) alpha bytes, rows top to bottom: `canvas.getRGBA()` is the live
//    buffer and getImageData/putImageData round-trip exactly (Chromium loses precision on see-through pixels).
//  - `fillStyle` / `strokeStyle` are a `CanvasStyle`: assign a CSS colour string or a CanvasGradient, as in JS
//    (`g.fillStyle = "#3a2a00"; g.fillStyle = grad;`). An invalid colour string is ignored, like in the browser.
//  - `ImageData.data` is a `byte[]`. JS's Uint8ClampedArray rounds and clamps on every store: where the web code
//    stores a fraction or an out-of-range number (`px[o] = nr`), write `px[o] = ImageData.u8(nr)`.
//  - Text uses a small built-in bold/regular sans font (printable ASCII), not a system font: same placement rules
//    (textAlign, textBaseline, font size, bold, italic) but not the same glyph shapes as the browser.
//  - Not implemented (the game does not use them): clip, shadows, line dashes, patterns, filters, strokeText,
//    isPointInPath, Path2D objects, roundRect, conic gradients.
//
// Drawing is anti-aliased with exact area coverage and true non-zero winding (or even-odd), gradients are
// interpolated in sRGB without premultiplying (as canvas gradients are), drawImage scales with bilinear filtering
// when imageSmoothingEnabled is true and with nearest-neighbour when false.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using SM = System.Math;

namespace Embervale
{
    // =====================================================================================================
    // CSS colours
    // =====================================================================================================
    /// <summary>Reads CSS colour text: #rgb, #rgba, #rrggbb, #rrggbbaa, rgb(), rgba(), hsl(), hsla(), named colours, transparent.</summary>
    public static class CssColor
    {
        struct C4 { public double r, g, b, a; public bool ok; }
        static readonly Dictionary<string, C4> cache = new Dictionary<string, C4>();
        static Dictionary<string, int> named;
        static readonly char[] seps = { ' ', ',', '/', '\t', '\n', '\r' };

        /// <summary>Gives sRGB values 0..1 and alpha 0..1. Returns false (and opaque black) when the text is not a colour.</summary>
        public static bool parse(string css, out double r, out double g, out double b, out double a)
        {
            if (css == null) { r = g = b = 0; a = 1; return false; }
            C4 c;
            if (!cache.TryGetValue(css, out c))
            {
                c.ok = parseCore(css, out c.r, out c.g, out c.b, out c.a);
                if (!c.ok) { c.r = c.g = c.b = 0; c.a = 1; }
                if (cache.Count > 2048) cache.Clear();
                cache[css] = c;
            }
            r = c.r; g = c.g; b = c.b; a = c.a;
            return c.ok;
        }

        static int hx(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        static bool num(string t, out double v, out bool pct)
        {
            pct = false;
            if (t.EndsWith("%")) { pct = true; t = t.Substring(0, t.Length - 1); }
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        static double c01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static double q8(double v01) { return SM.Floor(c01(v01) * 255 + 0.5) / 255; }

        static bool parseCore(string css, out double r, out double g, out double b, out double a)
        {
            r = g = b = 0; a = 1;
            string s = css.Trim();
            int n = s.Length;
            if (n == 0) return false;
            if (s[0] == '#')
            {
                if (n != 4 && n != 5 && n != 7 && n != 9) return false;
                for (int i = 1; i < n; i++) if (hx(s[i]) < 0) return false;
                if (n <= 5)
                {
                    r = hx(s[1]) * 17 / 255.0; g = hx(s[2]) * 17 / 255.0; b = hx(s[3]) * 17 / 255.0;
                    if (n == 5) a = hx(s[4]) * 17 / 255.0;
                }
                else
                {
                    r = (hx(s[1]) * 16 + hx(s[2])) / 255.0; g = (hx(s[3]) * 16 + hx(s[4])) / 255.0; b = (hx(s[5]) * 16 + hx(s[6])) / 255.0;
                    if (n == 9) a = (hx(s[7]) * 16 + hx(s[8])) / 255.0;
                }
                return true;
            }
            string l = s.ToLowerInvariant();
            int p = l.IndexOf('(');
            if (p > 0)
            {
                if (l[n - 1] != ')') return false;
                string fn = l.Substring(0, p).Trim();
                string[] t = l.Substring(p + 1, n - p - 2).Split(seps, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length != 3 && t.Length != 4) return false;
                double v; bool pct;
                if (t.Length == 4)
                {
                    if (!num(t[3], out v, out pct)) return false;
                    a = c01(pct ? v / 100 : v);
                }
                if (fn == "rgb" || fn == "rgba")
                {
                    double[] o = new double[3];
                    for (int i = 0; i < 3; i++)
                    {
                        if (!num(t[i], out v, out pct)) return false;
                        o[i] = q8((pct ? v * 2.55 : v) / 255);
                    }
                    r = o[0]; g = o[1]; b = o[2];
                    return true;
                }
                if (fn == "hsl" || fn == "hsla")
                {
                    string ht = t[0]; double hk = 1;
                    if (ht.EndsWith("deg")) ht = ht.Substring(0, ht.Length - 3);
                    else if (ht.EndsWith("grad")) { ht = ht.Substring(0, ht.Length - 4); hk = 0.9; }
                    else if (ht.EndsWith("rad")) { ht = ht.Substring(0, ht.Length - 3); hk = 180 / SM.PI; }
                    else if (ht.EndsWith("turn")) { ht = ht.Substring(0, ht.Length - 4); hk = 360; }
                    double h, sat, lig;
                    if (!num(ht, out h, out pct) || pct) return false;
                    if (!num(t[1], out sat, out pct)) return false;
                    if (!num(t[2], out lig, out pct)) return false;
                    h = ((h * hk) % 360 + 360) % 360 / 360; sat = c01(sat / 100); lig = c01(lig / 100);
                    if (sat == 0) { r = g = b = q8(lig); return true; }
                    double q = lig < 0.5 ? lig * (1 + sat) : lig + sat - lig * sat, pp = 2 * lig - q;
                    r = q8(hue(pp, q, h + 1.0 / 3)); g = q8(hue(pp, q, h)); b = q8(hue(pp, q, h - 1.0 / 3));
                    return true;
                }
                return false;
            }
            if (l == "transparent") { a = 0; return true; }
            if (named == null)
            {
                named = new Dictionary<string, int>();
                foreach (string kv in NAMES.Split(','))
                {
                    int c = kv.IndexOf(':');
                    named[kv.Substring(0, c)] = int.Parse(kv.Substring(c + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
            }
            int hex;
            if (named.TryGetValue(l, out hex))
            {
                r = ((hex >> 16) & 255) / 255.0; g = ((hex >> 8) & 255) / 255.0; b = (hex & 255) / 255.0;
                return true;
            }
            return false;
        }

        static double hue(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        const string NAMES = "aliceblue:f0f8ff,antiquewhite:faebd7,aqua:00ffff,aquamarine:7fffd4,azure:f0ffff,beige:f5f5dc,bisque:ffe4c4,black:000000,blanchedalmond:ffebcd,blue:0000ff,blueviolet:8a2be2,brown:a52a2a,burlywood:deb887,cadetblue:5f9ea0,chartreuse:7fff00,chocolate:d2691e,coral:ff7f50,cornflowerblue:6495ed,cornsilk:fff8dc,crimson:dc143c,cyan:00ffff,darkblue:00008b,darkcyan:008b8b,darkgoldenrod:b8860b,darkgray:a9a9a9,darkgreen:006400,darkgrey:a9a9a9,darkkhaki:bdb76b,darkmagenta:8b008b,darkolivegreen:556b2f,darkorange:ff8c00,darkorchid:9932cc,darkred:8b0000,darksalmon:e9967a,darkseagreen:8fbc8f,darkslateblue:483d8b,darkslategray:2f4f4f,darkslategrey:2f4f4f,darkturquoise:00ced1,darkviolet:9400d3,deeppink:ff1493,deepskyblue:00bfff,dimgray:696969,dimgrey:696969,dodgerblue:1e90ff,firebrick:b22222,floralwhite:fffaf0,forestgreen:228b22,fuchsia:ff00ff,gainsboro:dcdcdc,ghostwhite:f8f8ff,gold:ffd700,goldenrod:daa520,gray:808080,green:008000,greenyellow:adff2f,grey:808080,honeydew:f0fff0,hotpink:ff69b4,indianred:cd5c5c,indigo:4b0082,ivory:fffff0,khaki:f0e68c,lavender:e6e6fa,lavenderblush:fff0f5,lawngreen:7cfc00,lemonchiffon:fffacd,lightblue:add8e6,lightcoral:f08080,lightcyan:e0ffff,lightgoldenrodyellow:fafad2,lightgray:d3d3d3,lightgreen:90ee90,lightgrey:d3d3d3,lightpink:ffb6c1,lightsalmon:ffa07a,lightseagreen:20b2aa,lightskyblue:87cefa,lightslategray:778899,lightslategrey:778899,lightsteelblue:b0c4de,lightyellow:ffffe0,lime:00ff00,limegreen:32cd32,linen:faf0e6,magenta:ff00ff,maroon:800000,mediumaquamarine:66cdaa,mediumblue:0000cd,mediumorchid:ba55d3,mediumpurple:9370db,mediumseagreen:3cb371,mediumslateblue:7b68ee,mediumspringgreen:00fa9a,mediumturquoise:48d1cc,mediumvioletred:c71585,midnightblue:191970,mintcream:f5fffa,mistyrose:ffe4e1,moccasin:ffe4b5,navajowhite:ffdead,navy:000080,oldlace:fdf5e6,olive:808000,olivedrab:6b8e23,orange:ffa500,orangered:ff4500,orchid:da70d6,palegoldenrod:eee8aa,palegreen:98fb98,paleturquoise:afeeee,palevioletred:db7093,papayawhip:ffefd5,peachpuff:ffdab9,peru:cd853f,pink:ffc0cb,plum:dda0dd,powderblue:b0e0e6,purple:800080,rebeccapurple:663399,red:ff0000,rosybrown:bc8f8f,royalblue:4169e1,saddlebrown:8b4513,salmon:fa8072,sandybrown:f4a460,seagreen:2e8b57,seashell:fff5ee,sienna:a0522d,silver:c0c0c0,skyblue:87ceeb,slateblue:6a5acd,slategray:708090,slategrey:708090,snow:fffafa,springgreen:00ff7f,steelblue:4682b4,tan:d2b48c,teal:008080,thistle:d8bfd8,tomato:ff6347,turquoise:40e0d0,violet:ee82ee,wheat:f5deb3,white:ffffff,whitesmoke:f5f5f5,yellow:ffff00,yellowgreen:9acd32";
    }

    // =====================================================================================================
    // Small DOM types
    // =====================================================================================================
    /// <summary>Raw pixels: 4 bytes per pixel (R, G, B, A, straight alpha), rows top to bottom.</summary>
    public class ImageData
    {
        public int width, height;
        public byte[] data;
        public ImageData() { }
        public ImageData(int width, int height) { this.width = width; this.height = height; data = new byte[SM.Max(0, width) * SM.Max(0, height) * 4]; }
        public ImageData(byte[] data, int width, int height) { this.data = data; this.width = width; this.height = height; }
        /// <summary>What a JS Uint8ClampedArray keeps when a number is stored in it: clamped to 0..255, halves rounded to even, NaN is 0.</summary>
        public static byte u8(double v)
        {
            if (!(v > 0)) return 0;
            if (v >= 255) return 255;
            return (byte)SM.Round(v, MidpointRounding.ToEven);
        }
    }

    public class TextMetrics
    {
        public double width;
        public double actualBoundingBoxLeft, actualBoundingBoxRight, actualBoundingBoxAscent, actualBoundingBoxDescent;
        public double fontBoundingBoxAscent, fontBoundingBoxDescent;
    }

    public class CanvasGradient
    {
        internal bool radial;
        internal double x0, y0, r0, x1, y1, r1;
        internal int n;
        internal double[] off = new double[4], cr = new double[4], cg = new double[4], cb = new double[4], ca = new double[4];

        internal CanvasGradient() { }

        /// <summary>offset is 0..1; color is any CSS colour. Stops with the same offset keep the order they were added in.</summary>
        public void addColorStop(double offset, string color)
        {
            if (!(offset >= 0 && offset <= 1)) throw new ArgumentException("addColorStop: the offset " + offset.ToString(CultureInfo.InvariantCulture) + " is outside 0..1");
            double r, g, b, a;
            if (!CssColor.parse(color, out r, out g, out b, out a)) throw new ArgumentException("addColorStop: '" + color + "' is not a colour");
            if (n == off.Length)
            {
                Array.Resize(ref off, n * 2); Array.Resize(ref cr, n * 2); Array.Resize(ref cg, n * 2); Array.Resize(ref cb, n * 2); Array.Resize(ref ca, n * 2);
            }
            int i = n;
            while (i > 0 && off[i - 1] > offset) { off[i] = off[i - 1]; cr[i] = cr[i - 1]; cg[i] = cg[i - 1]; cb[i] = cb[i - 1]; ca[i] = ca[i - 1]; i--; }
            off[i] = offset; cr[i] = r * 255; cg[i] = g * 255; cb[i] = b * 255; ca[i] = a;
            n++;
        }

        /// <summary>Colour at t: r, g, b in 0..255 and alpha in 0..1, written to o[k..k+3].</summary>
        internal void Eval(double t, double[] o, int k)
        {
            int m = n;
            if (m == 0) { o[k] = o[k + 1] = o[k + 2] = o[k + 3] = 0; return; }
            if (!(t > off[0])) { o[k] = cr[0]; o[k + 1] = cg[0]; o[k + 2] = cb[0]; o[k + 3] = ca[0]; return; }
            if (t >= off[m - 1]) { m--; o[k] = cr[m]; o[k + 1] = cg[m]; o[k + 2] = cb[m]; o[k + 3] = ca[m]; return; }
            int i = 1;
            while (off[i] < t) i++;
            double span = off[i] - off[i - 1], f = span > 0 ? (t - off[i - 1]) / span : 1;
            o[k] = cr[i - 1] + (cr[i] - cr[i - 1]) * f; o[k + 1] = cg[i - 1] + (cg[i] - cg[i - 1]) * f;
            o[k + 2] = cb[i - 1] + (cb[i] - cb[i - 1]) * f; o[k + 3] = ca[i - 1] + (ca[i] - ca[i - 1]) * f;
        }
    }

    /// <summary>
    /// What fillStyle / strokeStyle hold: a CSS colour string or a gradient. Both convert on their own:
    /// `g.fillStyle = "#ffd23f";`  `g.fillStyle = "rgba(0,0,0,0.5)";`  `g.fillStyle = grad;`
    /// </summary>
    public struct CanvasStyle
    {
        public readonly string color;
        public readonly CanvasGradient gradient;
        public CanvasStyle(string color) { this.color = color; gradient = null; }
        public CanvasStyle(CanvasGradient gradient) { color = null; this.gradient = gradient; }
        public static implicit operator CanvasStyle(string color) { return new CanvasStyle(color); }
        public static implicit operator CanvasStyle(CanvasGradient gradient) { return new CanvasStyle(gradient); }
        public override string ToString() { return gradient != null ? "[object CanvasGradient]" : color; }
    }

    // =====================================================================================================
    // The canvas element
    // =====================================================================================================
    /// <summary>
    /// The pixels of a canvas. `new HTMLCanvasElement(64, 64)` stands for
    /// `const c = document.createElement('canvas'); c.width = c.height = 64;`
    /// </summary>
    public partial class HTMLCanvasElement : THREE.IImageSource
    {
        internal int _w, _h, _version;
        internal byte[] _data;
        CanvasRenderingContext2D _ctx;

        public HTMLCanvasElement(int width = 300, int height = 150)
        {
            _w = SM.Max(0, width); _h = SM.Max(0, height);
            _data = new byte[_w * _h * 4];
        }

        /// <summary>Setting the width or the height wipes the canvas and resets the context, like in the browser.</summary>
        public int width { get { return _w; } set { resize(value, _h); } }
        public int height { get { return _h; } set { resize(_w, value); } }
        /// <summary>Goes up on every drawing call, so a texture made from this canvas knows when to upload again.</summary>
        public int version { get { return _version; } }
        /// <summary>The live pixels: R, G, B, A bytes with straight alpha, rows top to bottom.</summary>
        public byte[] getRGBA() { return _data; }

        void resize(int w, int h)
        {
            _w = SM.Max(0, w); _h = SM.Max(0, h);
            _data = new byte[_w * _h * 4];
            _version++;
            if (_ctx != null) _ctx.Reset();
        }

        /// <summary>Only "2d" exists (anything else gives null). The options object of the web code is ignored.</summary>
        public CanvasRenderingContext2D getContext(string contextId = "2d", object options = null)
        {
            if (contextId != "2d") return null;
            if (_ctx == null) _ctx = new CanvasRenderingContext2D(this);
            return _ctx;
        }
    }

    // =====================================================================================================
    // The 2D context
    // =====================================================================================================
    public class CanvasRenderingContext2D
    {
        public readonly HTMLCanvasElement canvas;
        int W, H;
        byte[] D;

        // ---- compositing modes
        const int OP_OVER = 0, OP_DST_OVER = 1, OP_SRC_IN = 2, OP_DST_IN = 3, OP_SRC_OUT = 4, OP_DST_OUT = 5, OP_SRC_ATOP = 6, OP_DST_ATOP = 7,
            OP_XOR = 8, OP_COPY = 9, OP_LIGHTER = 10, OP_MULTIPLY = 11, OP_SCREEN = 12, OP_OVERLAY = 13, OP_DARKEN = 14, OP_LIGHTEN = 15,
            OP_DIFFERENCE = 16, OP_EXCLUSION = 17, OP_HARD_LIGHT = 18;
        static readonly string[] OPS = { "source-over", "destination-over", "source-in", "destination-in", "source-out", "destination-out", "source-atop",
            "destination-atop", "xor", "copy", "lighter", "multiply", "screen", "overlay", "darken", "lighten", "difference", "exclusion", "hard-light" };
        const int CAP_BUTT = 0, CAP_ROUND = 1, CAP_SQUARE = 2, CAP_LONG = 3;
        const int JOIN_MITER = 0, JOIN_ROUND = 1, JOIN_BEVEL = 2;
        /// <summary>How far (in pixels) a flattened curve may stray from the true curve.</summary>
        const double CURVE_TOL = 0.01, ARC_TOL = 0.02;
        /// <summary>A curve gets one very short piece at each end, so that line ends and corners there follow the curve's true direction.</summary>
        const double END_PIECE = 1e-3;

        // ---- drawing state (everything save() keeps)
        CanvasStyle _fillStyle, _strokeStyle;
        double _fR, _fG, _fB, _fA; CanvasGradient _fGrad;
        double _sR, _sG, _sB, _sA; CanvasGradient _sGrad;
        double _ga, _lw, _miter;
        string _cap, _join, _font, _align, _baseline, _opName, _smoothQ;
        double _fontPx; bool _fontBold, _fontItalic, _smooth;
        int _op;
        double _a, _b, _c, _d, _e, _f; // the transform: x' = a x + c y + e, y' = b x + d y + f

        sealed class State
        {
            public CanvasStyle fillStyle, strokeStyle;
            public double fR, fG, fB, fA, sR, sG, sB, sA, ga, lw, miter, fontPx, a, b, c, d, e, f;
            public CanvasGradient fGrad, sGrad;
            public string cap, join, font, align, baseline, opName, smoothQ;
            public bool fontBold, fontItalic, smooth;
            public int op;
        }
        readonly List<State> _stack = new List<State>();
        int _depth;

        // ---- the current path (kept in canvas pixels, as the browser does)
        sealed class PathBuf
        {
            public double[] p = new double[128]; public int np; // points, x then y
            public int[] start = new int[8]; public bool[] closed = new bool[8]; public int ns;
            public bool open, pend; public double pendX, pendY;
            public void Clear() { np = 0; ns = 0; open = false; pend = false; }
            void Pt(double x, double y)
            {
                if (np * 2 + 2 > p.Length) Array.Resize(ref p, p.Length * 2);
                p[np * 2] = x; p[np * 2 + 1] = y; np++;
            }
            public void Move(double x, double y)
            {
                if (ns == start.Length) { Array.Resize(ref start, ns * 2); Array.Resize(ref closed, ns * 2); }
                start[ns] = np; closed[ns] = false; ns++;
                Pt(x, y); open = true; pend = false;
            }
            public void Line(double x, double y)
            {
                if (!open)
                {
                    if (pend) Move(pendX, pendY); else { Move(x, y); return; }
                }
                Pt(x, y);
            }
            public void Close()
            {
                if (!open) return;
                int s = start[ns - 1];
                closed[ns - 1] = true; open = false; pend = true; pendX = p[s * 2]; pendY = p[s * 2 + 1];
            }
            public bool Current(out double x, out double y)
            {
                if (open) { x = p[np * 2 - 2]; y = p[np * 2 - 1]; return true; }
                if (pend) { x = pendX; y = pendY; return true; }
                x = y = 0; return false;
            }
            public int End(int s) { return s + 1 < ns ? start[s + 1] : np; }
        }
        readonly PathBuf _path = new PathBuf(), _tmp = new PathBuf();

        // ---- the paint of the drawing call in progress
        int _pKind; // 0 one colour, 1 linear gradient, 2 radial gradient, 3 picture
        double _pr, _pg, _pb, _pa; // one colour: 0..255 and alpha 0..1 (globalAlpha included)
        double _pAlpha; // globalAlpha for the other kinds
        CanvasGradient _pGrad;
        double _ia, _ib, _ic, _id, _ie, _if; // canvas pixels -> user space
        double _gdx, _gdy, _gInv;
        byte[] _img; int _imgW, _imgH, _cx0, _cx1, _cy0, _cy1; bool _imgSmooth, _imgDirect; int _imgOx, _imgOy;
        double _m0, _m1, _m2, _m3, _m4, _m5; // canvas pixels -> picture pixels

        // ---- scratch (kept between calls so that drawing does not allocate)
        double[] _acc; float[] _cov, _cov2; double[] _sh;
        double[] _ex0 = new double[256], _ey0 = new double[256], _ex1 = new double[256], _ey1 = new double[256], _esl = new double[256], _ekey = new double[256];
        int[] _edir = new int[256], _eord = new int[256];
        int _ne; double _eMinY, _eMaxY;
        int[] _act = new int[64]; int _nAct;
        double[] _bp = new double[130];
        int[] _sIdx = new int[64]; double[] _sXa = new double[64], _sXb = new double[64];
        int _rowMin, _rowMax; bool _evenOdd;
        float[] _mask;
        double[] _q = new double[64], _q2 = new double[64], _q3 = new double[64], _tp = new double[64], _sp = new double[128], _dir = new double[128], _gp = new double[128];
        double _ema, _emb, _emc, _emd, _eme, _emf, _emKy = 1, _emLo, _emHi; bool _emClip;

        internal CanvasRenderingContext2D(HTMLCanvasElement canvas)
        {
            this.canvas = canvas;
            Reset();
        }

        /// <summary>Back to a fresh context (the canvas was resized).</summary>
        internal void Reset()
        {
            W = canvas._w; H = canvas._h; D = canvas._data;
            _acc = new double[W + 3]; _cov = new float[W + 2]; _cov2 = new float[W + 2]; _sh = new double[(W + 1) * 4];
            _fillStyle = "#000000"; _strokeStyle = "#000000";
            _fR = _fG = _fB = 0; _fA = 1; _fGrad = null; _sR = _sG = _sB = 0; _sA = 1; _sGrad = null;
            _ga = 1; _lw = 1; _miter = 10; _cap = "butt"; _join = "miter";
            _font = "10px sans-serif"; _fontPx = 10; _fontBold = false; _fontItalic = false;
            _align = "start"; _baseline = "alphabetic"; _smooth = true; _smoothQ = "low";
            _opName = "source-over"; _op = OP_OVER;
            _a = 1; _b = 0; _c = 0; _d = 1; _e = 0; _f = 0;
            _depth = 0;
            _path.Clear();
        }

        void Touch() { canvas._version++; }

        static bool fin(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        static bool fin(double a, double b) { return fin(a) && fin(b); }
        static bool fin(double a, double b, double c, double d) { return fin(a) && fin(b) && fin(c) && fin(d); }

        // -------------------------------------------------------------------------------------------------
        // state
        // -------------------------------------------------------------------------------------------------
        /// <summary>A CSS colour string or a CanvasGradient. An invalid colour is ignored (the old value stays).</summary>
        public CanvasStyle fillStyle
        {
            get { return _fillStyle; }
            set
            {
                if (value.gradient != null) { _fGrad = value.gradient; _fillStyle = value; return; }
                double r, g, b, a;
                if (value.color == null || !CssColor.parse(value.color, out r, out g, out b, out a)) return;
                _fGrad = null; _fR = r * 255; _fG = g * 255; _fB = b * 255; _fA = a; _fillStyle = value;
            }
        }
        /// <summary>A CSS colour string or a CanvasGradient. An invalid colour is ignored (the old value stays).</summary>
        public CanvasStyle strokeStyle
        {
            get { return _strokeStyle; }
            set
            {
                if (value.gradient != null) { _sGrad = value.gradient; _strokeStyle = value; return; }
                double r, g, b, a;
                if (value.color == null || !CssColor.parse(value.color, out r, out g, out b, out a)) return;
                _sGrad = null; _sR = r * 255; _sG = g * 255; _sB = b * 255; _sA = a; _strokeStyle = value;
            }
        }
        public double globalAlpha { get { return _ga; } set { if (value >= 0 && value <= 1) _ga = value; } }
        /// <summary>source-over, destination-over, source-in, destination-in, source-out, destination-out, source-atop,
        /// destination-atop, xor, copy, lighter, multiply, screen, overlay, darken, lighten, difference, exclusion, hard-light.</summary>
        public string globalCompositeOperation
        {
            get { return _opName; }
            set { int i = Array.IndexOf(OPS, value); if (i >= 0) { _op = i; _opName = value; } }
        }
        public double lineWidth { get { return _lw; } set { if (value > 0 && fin(value)) _lw = value; } }
        /// <summary>"butt" (default), "round" or "square".</summary>
        public string lineCap { get { return _cap; } set { if (value == "butt" || value == "round" || value == "square") _cap = value; } }
        /// <summary>"miter" (default), "round" or "bevel".</summary>
        public string lineJoin { get { return _join; } set { if (value == "miter" || value == "round" || value == "bevel") _join = value; } }
        public double miterLimit { get { return _miter; } set { if (value > 0 && fin(value)) _miter = value; } }
        /// <summary>CSS font text such as "bold 40px sans-serif". Size, bold and italic are used; the family is not (there is one built-in font).</summary>
        public string font
        {
            get { return _font; }
            set { double px; bool bold, italic; if (ParseFont(value, out px, out bold, out italic)) { _font = value; _fontPx = px; _fontBold = bold; _fontItalic = italic; } }
        }
        /// <summary>"start" (default), "end", "left", "right" or "center".</summary>
        public string textAlign { get { return _align; } set { if (value == "start" || value == "end" || value == "left" || value == "right" || value == "center") _align = value; } }
        /// <summary>"alphabetic" (default), "top", "hanging", "middle", "ideographic" or "bottom".</summary>
        public string textBaseline
        {
            get { return _baseline; }
            set { if (value == "alphabetic" || value == "top" || value == "hanging" || value == "middle" || value == "ideographic" || value == "bottom") _baseline = value; }
        }
        /// <summary>true (default): drawImage scales with bilinear filtering. false: nearest pixel.</summary>
        public bool imageSmoothingEnabled { get { return _smooth; } set { _smooth = value; } }
        /// <summary>Kept for the web code; scaling is always bilinear ("low", the browser's default).</summary>
        public string imageSmoothingQuality { get { return _smoothQ; } set { if (value == "low" || value == "medium" || value == "high") _smoothQ = value; } }

        public void save()
        {
            if (_depth == _stack.Count) _stack.Add(new State());
            State s = _stack[_depth++];
            s.fillStyle = _fillStyle; s.strokeStyle = _strokeStyle; s.fR = _fR; s.fG = _fG; s.fB = _fB; s.fA = _fA; s.fGrad = _fGrad;
            s.sR = _sR; s.sG = _sG; s.sB = _sB; s.sA = _sA; s.sGrad = _sGrad; s.ga = _ga; s.lw = _lw; s.miter = _miter; s.cap = _cap; s.join = _join;
            s.font = _font; s.fontPx = _fontPx; s.fontBold = _fontBold; s.fontItalic = _fontItalic; s.align = _align; s.baseline = _baseline;
            s.smooth = _smooth; s.smoothQ = _smoothQ; s.opName = _opName; s.op = _op;
            s.a = _a; s.b = _b; s.c = _c; s.d = _d; s.e = _e; s.f = _f;
        }

        public void restore()
        {
            if (_depth == 0) return;
            State s = _stack[--_depth];
            _fillStyle = s.fillStyle; _strokeStyle = s.strokeStyle; _fR = s.fR; _fG = s.fG; _fB = s.fB; _fA = s.fA; _fGrad = s.fGrad;
            _sR = s.sR; _sG = s.sG; _sB = s.sB; _sA = s.sA; _sGrad = s.sGrad; _ga = s.ga; _lw = s.lw; _miter = s.miter; _cap = s.cap; _join = s.join;
            _font = s.font; _fontPx = s.fontPx; _fontBold = s.fontBold; _fontItalic = s.fontItalic; _align = s.align; _baseline = s.baseline;
            _smooth = s.smooth; _smoothQ = s.smoothQ; _opName = s.opName; _op = s.op;
            _a = s.a; _b = s.b; _c = s.c; _d = s.d; _e = s.e; _f = s.f;
        }

        // -------------------------------------------------------------------------------------------------
        // transform
        // -------------------------------------------------------------------------------------------------
        public void translate(double x, double y)
        {
            if (!fin(x, y)) return;
            _e += _a * x + _c * y; _f += _b * x + _d * y;
        }
        public void scale(double x, double y)
        {
            if (!fin(x, y)) return;
            _a *= x; _b *= x; _c *= y; _d *= y;
        }
        public void rotate(double angle)
        {
            if (!fin(angle)) return;
            double cs = SM.Cos(angle), sn = SM.Sin(angle);
            double na = _a * cs + _c * sn, nb = _b * cs + _d * sn, nc = -_a * sn + _c * cs, nd = -_b * sn + _d * cs;
            _a = na; _b = nb; _c = nc; _d = nd;
        }
        public void transform(double a, double b, double c, double d, double e, double f)
        {
            if (!fin(a, b, c, d) || !fin(e, f)) return;
            double na = _a * a + _c * b, nb = _b * a + _d * b, nc = _a * c + _c * d, nd = _b * c + _d * d, ne = _a * e + _c * f + _e, nf = _b * e + _d * f + _f;
            _a = na; _b = nb; _c = nc; _d = nd; _e = ne; _f = nf;
        }
        public void setTransform(double a, double b, double c, double d, double e, double f)
        {
            if (!fin(a, b, c, d) || !fin(e, f)) return;
            _a = a; _b = b; _c = c; _d = d; _e = e; _f = f;
        }
        public void setTransform() { resetTransform(); }
        public void resetTransform() { _a = 1; _b = 0; _c = 0; _d = 1; _e = 0; _f = 0; }

        bool Invert()
        {
            double det = _a * _d - _b * _c;
            if (!fin(det) || SM.Abs(det) < 1e-300) return false;
            _ia = _d / det; _ib = -_b / det; _ic = -_c / det; _id = _a / det;
            _ie = (_c * _f - _d * _e) / det; _if = (_b * _e - _a * _f) / det;
            return true;
        }
        /// <summary>How many canvas pixels one user unit is, at most.</summary>
        double CtmScale() { return SM.Max(SM.Sqrt(_a * _a + _b * _b), SM.Sqrt(_c * _c + _d * _d)); }

        // -------------------------------------------------------------------------------------------------
        // building a path
        // -------------------------------------------------------------------------------------------------
        public void beginPath() { _path.Clear(); }
        public void closePath() { _path.Close(); }
        public void moveTo(double x, double y)
        {
            if (!fin(x, y)) return;
            _path.Move(_a * x + _c * y + _e, _b * x + _d * y + _f);
        }
        public void lineTo(double x, double y)
        {
            if (!fin(x, y)) return;
            _path.Line(_a * x + _c * y + _e, _b * x + _d * y + _f);
        }
        public void rect(double x, double y, double w, double h)
        {
            if (!fin(x, y, w, h)) return;
            moveTo(x, y); lineTo(x + w, y); lineTo(x + w, y + h); lineTo(x, y + h); closePath();
        }
        public void quadraticCurveTo(double cpx, double cpy, double x, double y)
        {
            if (!fin(cpx, cpy, x, y)) return;
            double cx = _a * cpx + _c * cpy + _e, cy = _b * cpx + _d * cpy + _f, ex = _a * x + _c * y + _e, ey = _b * x + _d * y + _f;
            double x0, y0;
            if (!_path.Current(out x0, out y0)) { _path.Move(cx, cy); x0 = cx; y0 = cy; }
            double ddx = x0 - 2 * cx + ex, ddy = y0 - 2 * cy + ey;
            int n = (int)SM.Ceiling(SM.Sqrt(SM.Sqrt(ddx * ddx + ddy * ddy) / (4 * CURVE_TOL)));
            if (n < 1) n = 1; if (n > 2000) n = 2000;
            for (int i = 0; i <= n + 1; i++)
            {
                double t = i == 0 ? END_PIECE / n : i == n ? 1 - END_PIECE / n : i == n + 1 ? 1 : (double)i / n, mt = 1 - t;
                _path.Line(mt * mt * x0 + 2 * mt * t * cx + t * t * ex, mt * mt * y0 + 2 * mt * t * cy + t * t * ey);
            }
        }
        public void bezierCurveTo(double cp1x, double cp1y, double cp2x, double cp2y, double x, double y)
        {
            if (!fin(cp1x, cp1y, cp2x, cp2y) || !fin(x, y)) return;
            double ax = _a * cp1x + _c * cp1y + _e, ay = _b * cp1x + _d * cp1y + _f, bx = _a * cp2x + _c * cp2y + _e, by = _b * cp2x + _d * cp2y + _f;
            double ex = _a * x + _c * y + _e, ey = _b * x + _d * y + _f;
            double x0, y0;
            if (!_path.Current(out x0, out y0)) { _path.Move(ax, ay); x0 = ax; y0 = ay; }
            double d1x = x0 - 2 * ax + bx, d1y = y0 - 2 * ay + by, d2x = ax - 2 * bx + ex, d2y = ay - 2 * by + ey;
            double dd = SM.Sqrt(SM.Max(d1x * d1x + d1y * d1y, d2x * d2x + d2y * d2y));
            int n = (int)SM.Ceiling(SM.Sqrt(0.75 * dd / CURVE_TOL));
            if (n < 1) n = 1; if (n > 2000) n = 2000;
            for (int i = 0; i <= n + 1; i++)
            {
                double t = i == 0 ? END_PIECE / n : i == n ? 1 - END_PIECE / n : i == n + 1 ? 1 : (double)i / n;
                double mt = 1 - t, w0 = mt * mt * mt, w1 = 3 * mt * mt * t, w2 = 3 * mt * t * t, w3 = t * t * t;
                _path.Line(w0 * x0 + w1 * ax + w2 * bx + w3 * ex, w0 * y0 + w1 * ay + w2 * by + w3 * ey);
            }
        }
        public void arc(double x, double y, double radius, double startAngle, double endAngle, bool counterclockwise = false)
        {
            ellipse(x, y, radius, radius, 0, startAngle, endAngle, counterclockwise);
        }
        public void ellipse(double x, double y, double radiusX, double radiusY, double rotation, double startAngle, double endAngle, bool counterclockwise = false)
        {
            if (!fin(x, y, radiusX, radiusY) || !fin(rotation, startAngle) || !fin(endAngle)) return;
            if (radiusX < 0 || radiusY < 0) throw new ArgumentException("arc: the radius is negative");
            const double TAU = 2 * SM.PI;
            // the same rule as Chromium: a full turn or more is the whole circle, and so is arc(x, y, r, 0, 2 * Math.PI, true)
            double sweep = endAngle - startAngle;
            if (!counterclockwise) { if (sweep >= TAU) sweep = TAU; else if (sweep < 0) sweep = TAU - (-sweep % TAU); }
            else { if (sweep <= -TAU) sweep = -TAU; else if (sweep > 0) sweep = -(TAU - sweep % TAU); }
            double cr = SM.Cos(rotation), sr = SM.Sin(rotation);
            double R = SM.Max(radiusX, radiusY) * CtmScale();
            int n = 1;
            if (sweep != 0 && R > 0)
            {
                double step = R > ARC_TOL * 2 ? 2 * SM.Acos(1 - ARC_TOL / R) : SM.PI / 4;
                if (step > SM.PI / 4) step = SM.PI / 4;
                n = (int)SM.Ceiling(SM.Abs(sweep) / step);
                if (n < 1) n = 1; if (n > 4000) n = 4000;
            }
            // points between the ends sit a hair outside the true curve, so that the polygon has the area of the round shape
            bool full = SM.Abs(sweep) >= TAU - 1e-12;
            double dth = sweep / n, ad = SM.Abs(dth), k = ad > 1e-9 ? SM.Sqrt(ad / SM.Sin(ad)) : 1;
            for (int i = -1; i <= n + 1; i++)
            {
                // i = -1 is the start, i = n + 1 the end; 0 and n are the two very short end pieces
                double th = i < 0 ? startAngle : i > n ? startAngle + sweep : i == 0 ? startAngle + dth * END_PIECE : i == n ? startAngle + sweep - dth * END_PIECE : startAngle + dth * i;
                double kk = (full || (i > 0 && i < n)) ? k : 1;
                double px = radiusX * kk * SM.Cos(th), py = radiusY * kk * SM.Sin(th);
                double ux = x + px * cr - py * sr, uy = y + px * sr + py * cr;
                _path.Line(_a * ux + _c * uy + _e, _b * ux + _d * uy + _f);
                if (sweep == 0) break;
            }
        }
        public void arcTo(double x1, double y1, double x2, double y2, double radius)
        {
            if (!fin(x1, y1, x2, y2) || !fin(radius)) return;
            if (radius < 0) throw new ArgumentException("arcTo: the radius is negative");
            double dx0, dy0;
            if (!_path.Current(out dx0, out dy0)) { moveTo(x1, y1); return; }
            if (!Invert()) { lineTo(x1, y1); return; }
            double x0 = _ia * dx0 + _ic * dy0 + _ie, y0 = _ib * dx0 + _id * dy0 + _if;
            double ax = x0 - x1, ay = y0 - y1, bx = x2 - x1, by = y2 - y1;
            double la = SM.Sqrt(ax * ax + ay * ay), lb = SM.Sqrt(bx * bx + by * by);
            double cross = ax * by - ay * bx;
            if (la < 1e-12 || lb < 1e-12 || radius == 0 || SM.Abs(cross) < 1e-12 * la * lb) { lineTo(x1, y1); return; }
            ax /= la; ay /= la; bx /= lb; by /= lb;
            double cosT = ax * bx + ay * by, half = SM.Acos(SM.Max(-1, SM.Min(1, cosT))) / 2;
            double dist = radius / SM.Tan(half);
            double t1x = x1 + ax * dist, t1y = y1 + ay * dist, t2x = x1 + bx * dist, t2y = y1 + by * dist;
            double mx = ax + bx, my = ay + by, ml = SM.Sqrt(mx * mx + my * my), cd = radius / SM.Sin(half);
            double cx = x1 + mx / ml * cd, cy = y1 + my / ml * cd;
            double a0 = SM.Atan2(t1y - cy, t1x - cx), a1 = SM.Atan2(t2y - cy, t2x - cx);
            lineTo(t1x, t1y);
            arc(cx, cy, radius, a0, a1, (ax * by - ay * bx) > 0);
        }

        // -------------------------------------------------------------------------------------------------
        // drawing calls
        // -------------------------------------------------------------------------------------------------
        /// <summary>fillRule: "nonzero" (default) or "evenodd".</summary>
        public void fill(string fillRule = "nonzero")
        {
            if (!SetPaint(false)) return;
            BeginEdges(); PathEdges(_path); RasterFill(fillRule == "evenodd");
            Touch();
        }
        public void stroke()
        {
            if (!SetPaint(true)) return;
            BeginEdges(); StrokeEdges(_path); RasterFill(false);
            Touch();
        }
        public void fillRect(double x, double y, double w, double h)
        {
            if (!fin(x, y, w, h) || !SetPaint(false)) return;
            FillUserRect(x, y, w, h);
            Touch();
        }
        public void strokeRect(double x, double y, double w, double h)
        {
            if (!fin(x, y, w, h) || (w == 0 && h == 0) || !SetPaint(true)) return;
            _tmp.Clear();
            _tmp.Move(_a * x + _c * y + _e, _b * x + _d * y + _f);
            if (w == 0 || h == 0) _tmp.Line(_a * (x + w) + _c * (y + h) + _e, _b * (x + w) + _d * (y + h) + _f);
            else
            {
                _tmp.Line(_a * (x + w) + _c * y + _e, _b * (x + w) + _d * y + _f);
                _tmp.Line(_a * (x + w) + _c * (y + h) + _e, _b * (x + w) + _d * (y + h) + _f);
                _tmp.Line(_a * x + _c * (y + h) + _e, _b * x + _d * (y + h) + _f);
                _tmp.Close();
            }
            BeginEdges(); StrokeEdges(_tmp); RasterFill(false);
            Touch();
        }
        public void clearRect(double x, double y, double w, double h)
        {
            if (!fin(x, y, w, h)) return;
            // like Chromium, without soft edges: the pixels whose middle lies inside are wiped
            int op = _op;
            _op = OP_DST_OUT; _pKind = 0; _pr = _pg = _pb = 0; _pa = 1;
            FillUserRect(x, y, w, h, true);
            _op = op;
            Touch();
        }

        // ---- gradients
        public CanvasGradient createLinearGradient(double x0, double y0, double x1, double y1)
        {
            return new CanvasGradient { radial = false, x0 = x0, y0 = y0, x1 = x1, y1 = y1 };
        }
        public CanvasGradient createRadialGradient(double x0, double y0, double r0, double x1, double y1, double r1)
        {
            if (r0 < 0 || r1 < 0) throw new ArgumentException("createRadialGradient: a radius is negative");
            return new CanvasGradient { radial = true, x0 = x0, y0 = y0, r0 = r0, x1 = x1, y1 = y1, r1 = r1 };
        }

        // ---- pictures
        /// <summary>Draws the whole picture with its top left corner at (dx, dy).</summary>
        public void drawImage(THREE.IImageSource image, double dx, double dy)
        {
            if (image == null) return;
            drawImage(image, 0, 0, image.width, image.height, dx, dy, image.width, image.height);
        }
        /// <summary>Draws the whole picture scaled into the rectangle (dx, dy, dw, dh).</summary>
        public void drawImage(THREE.IImageSource image, double dx, double dy, double dw, double dh)
        {
            if (image == null) return;
            drawImage(image, 0, 0, image.width, image.height, dx, dy, dw, dh);
        }
        /// <summary>Draws the part (sx, sy, sw, sh) of the picture scaled into the rectangle (dx, dy, dw, dh).</summary>
        public void drawImage(THREE.IImageSource image, double sx, double sy, double sw, double sh, double dx, double dy, double dw, double dh)
        {
            if (image == null || !fin(sx, sy, sw, sh) || !fin(dx, dy, dw, dh)) return;
            int iw = image.width, ih = image.height;
            if (iw <= 0 || ih <= 0) return;
            if (sw < 0) { sx += sw; sw = -sw; }
            if (sh < 0) { sy += sh; sh = -sh; }
            if (dw < 0) { dx += dw; dw = -dw; }
            if (dh < 0) { dy += dh; dh = -dh; }
            if (sw == 0 || sh == 0 || dw == 0 || dh == 0) return;
            // only the part of the source rectangle that lies on the picture is drawn
            double kx = dw / sw, ky = dh / sh;
            if (sx < 0) { dx -= sx * kx; dw += sx * kx; sw += sx; sx = 0; }
            if (sy < 0) { dy -= sy * ky; dh += sy * ky; sh += sy; sy = 0; }
            if (sx + sw > iw) { dw -= (sx + sw - iw) * kx; sw = iw - sx; }
            if (sy + sh > ih) { dh -= (sy + sh - ih) * ky; sh = ih - sy; }
            if (!(sw > 0) || !(sh > 0) || !(dw > 0) || !(dh > 0)) return;
            byte[] src = image.getRGBA();
            if (src == null || src.Length < iw * ih * 4) return;
            if (ReferenceEquals(src, D)) src = (byte[])src.Clone();
            if (!Invert()) return;
            double ux = sw / dw, uy = sh / dh;
            _m0 = _ia * ux; _m2 = _ic * ux; _m4 = (_ie - dx) * ux + sx;
            _m1 = _ib * uy; _m3 = _id * uy; _m5 = (_if - dy) * uy + sy;
            _img = src; _imgW = iw; _imgH = ih;
            // as in Chromium, smoothing at the rim of a part of a picture mixes in the pixels just outside that part
            _cx0 = 0; _cy0 = 0; _cx1 = iw - 1; _cy1 = ih - 1;
            _pKind = 3; _pAlpha = _ga; _pGrad = null; _imgSmooth = _smooth;
            // same size and on whole pixels: a plain copy
            double rx = SM.Round(_m4), ry = SM.Round(_m5);
            _imgDirect = SM.Abs(_m0 - 1) < 1e-12 && SM.Abs(_m3 - 1) < 1e-12 && _m1 == 0 && _m2 == 0 && SM.Abs(_m4 - rx) < 1e-9 && SM.Abs(_m5 - ry) < 1e-9;
            _imgOx = (int)rx; _imgOy = (int)ry;
            if (_op == OP_OVER && !(_ga > 0)) { _img = null; return; }
            // as in Chromium: a picture that stays upright gets hard edges (unless it is under a pixel in size), a turned one soft edges
            bool hard = _b == 0 && _c == 0 && SM.Abs(dw * _a) >= 1 && SM.Abs(dh * _d) >= 1;
            FillUserRect(dx, dy, dw, dh, hard);
            _img = null;
            Touch();
        }

        // ---- raw pixels
        public ImageData createImageData(double sw, double sh)
        {
            int w = (int)SM.Abs(sw), h = (int)SM.Abs(sh);
            if (w == 0 || h == 0) throw new ArgumentException("createImageData: the size is zero");
            return new ImageData(w, h);
        }
        public ImageData createImageData(ImageData imagedata) { return new ImageData(imagedata.width, imagedata.height); }

        /// <summary>A copy of the pixels of a rectangle (straight alpha). Parts outside the canvas are see-through black.</summary>
        public ImageData getImageData(double sx, double sy, double sw, double sh)
        {
            int x = (int)sx, y = (int)sy, w = (int)sw, h = (int)sh;
            if (w == 0 || h == 0) throw new ArgumentException("getImageData: the size is zero");
            if (w < 0) { x += w; w = -w; }
            if (h < 0) { y += h; h = -h; }
            ImageData img = new ImageData(w, h);
            int x0 = SM.Max(0, x), x1 = SM.Min(W, x + w), y0 = SM.Max(0, y), y1 = SM.Min(H, y + h);
            if (x1 > x0)
                for (int j = y0; j < y1; j++) Buffer.BlockCopy(D, (j * W + x0) * 4, img.data, ((j - y) * w + (x0 - x)) * 4, (x1 - x0) * 4);
            return img;
        }

        /// <summary>Writes pixels as they are: no blending, no transform, no globalAlpha.</summary>
        public void putImageData(ImageData imagedata, double dx, double dy)
        {
            if (imagedata == null) return;
            putImageData(imagedata, dx, dy, 0, 0, imagedata.width, imagedata.height);
        }
        public void putImageData(ImageData imagedata, double dx, double dy, double dirtyX, double dirtyY, double dirtyWidth, double dirtyHeight)
        {
            if (imagedata == null || imagedata.data == null || !fin(dx, dy) || !fin(dirtyX, dirtyY, dirtyWidth, dirtyHeight)) return;
            int ox = (int)dx, oy = (int)dy, qx = (int)dirtyX, qy = (int)dirtyY, qw = (int)dirtyWidth, qh = (int)dirtyHeight;
            int w = imagedata.width, h = imagedata.height;
            if (qw < 0) { qx += qw; qw = -qw; }
            if (qh < 0) { qy += qh; qh = -qh; }
            if (qx < 0) { qw += qx; qx = 0; }
            if (qy < 0) { qh += qy; qy = 0; }
            if (qx + qw > w) qw = w - qx;
            if (qy + qh > h) qh = h - qy;
            int x0 = SM.Max(0, ox + qx), x1 = SM.Min(W, ox + qx + qw), y0 = SM.Max(0, oy + qy), y1 = SM.Min(H, oy + qy + qh);
            if (x1 <= x0 || y1 <= y0 || imagedata.data.Length < w * h * 4) return;
            byte[] s = imagedata.data;
            for (int j = y0; j < y1; j++) Buffer.BlockCopy(s, ((j - oy) * w + (x0 - ox)) * 4, D, (j * W + x0) * 4, (x1 - x0) * 4);
            Touch();
        }

        // -------------------------------------------------------------------------------------------------
        // paint
        // -------------------------------------------------------------------------------------------------
        /// <summary>Gets the fill or stroke style ready. False when the call would draw nothing.</summary>
        bool SetPaint(bool stroke)
        {
            CanvasGradient g = stroke ? _sGrad : _fGrad;
            _pAlpha = _ga; _pGrad = g;
            if (g == null)
            {
                _pKind = 0;
                if (stroke) { _pr = _sR; _pg = _sG; _pb = _sB; _pa = _sA * _ga; } else { _pr = _fR; _pg = _fG; _pb = _fB; _pa = _fA * _ga; }
                return _op != OP_OVER || _pa > 0;
            }
            if (_op == OP_OVER && !(_ga > 0)) return false;
            if (!Invert()) return false;
            if (!g.radial)
            {
                _pKind = 1;
                _gdx = g.x1 - g.x0; _gdy = g.y1 - g.y0;
                double len2 = _gdx * _gdx + _gdy * _gdy;
                if (!(len2 > 0)) return false; // both points the same: paints nothing
                _gInv = 1 / len2;
            }
            else
            {
                _pKind = 2;
                if (g.x0 == g.x1 && g.y0 == g.y1 && g.r0 == g.r1) return false;
            }
            return true;
        }

        /// <summary>Fills _sh with the paint's colour for the pixels x0..x1-1 of row y: r, g, b in 0..255, alpha 0..1.</summary>
        void Shade(int y, int x0, int x1)
        {
            double[] sh = _sh; int k = 0;
            double px = x0 + 0.5, py = y + 0.5;
            if (_pKind == 1)
            {
                CanvasGradient g = _pGrad;
                double ux = _ia * px + _ic * py + _ie, uy = _ib * px + _id * py + _if;
                double t = ((ux - g.x0) * _gdx + (uy - g.y0) * _gdy) * _gInv, dt = (_ia * _gdx + _ib * _gdy) * _gInv;
                for (int x = x0; x < x1; x++, k += 4, t += dt) g.Eval(t, sh, k);
            }
            else if (_pKind == 2)
            {
                CanvasGradient g = _pGrad;
                double ux = _ia * px + _ic * py + _ie, uy = _ib * px + _id * py + _if;
                double cdx = g.x1 - g.x0, cdy = g.y1 - g.y0, dr = g.r1 - g.r0, r0 = g.r0;
                if (cdx == 0 && cdy == 0)
                {
                    for (int x = x0; x < x1; x++, k += 4, ux += _ia, uy += _ib)
                    {
                        double ex = ux - g.x0, ey = uy - g.y0;
                        g.Eval((SM.Sqrt(ex * ex + ey * ey) - r0) / dr, sh, k);
                    }
                }
                else
                {
                    double A = cdx * cdx + cdy * cdy - dr * dr;
                    for (int x = x0; x < x1; x++, k += 4, ux += _ia, uy += _ib)
                    {
                        double ex = ux - g.x0, ey = uy - g.y0;
                        double B = ex * cdx + ey * cdy + r0 * dr, C = ex * ex + ey * ey - r0 * r0, t = 0;
                        bool ok = true;
                        if (SM.Abs(A) < 1e-12)
                        {
                            if (SM.Abs(B) < 1e-12) ok = false; else { t = C / (2 * B); if (r0 + t * dr < 0) ok = false; }
                        }
                        else
                        {
                            double disc = B * B - A * C;
                            if (disc < 0) ok = false;
                            else
                            {
                                double sq = SM.Sqrt(disc), ta = (B + sq) / A, tb = (B - sq) / A;
                                t = SM.Max(ta, tb);
                                if (r0 + t * dr < 0) { t = SM.Min(ta, tb); if (r0 + t * dr < 0) ok = false; }
                            }
                        }
                        if (ok) g.Eval(t, sh, k); else { sh[k] = sh[k + 1] = sh[k + 2] = sh[k + 3] = 0; }
                    }
                }
            }
            else
            {
                byte[] s = _img; int iw = _imgW;
                double u = _m0 * px + _m2 * py + _m4, v = _m1 * px + _m3 * py + _m5;
                const double I255 = 1.0 / 255;
                if (!_imgSmooth)
                {
                    for (int x = x0; x < x1; x++, k += 4, u += _m0, v += _m1)
                    {
                        int iu = (int)SM.Floor(u), iv = (int)SM.Floor(v);
                        if (iu < _cx0) iu = _cx0; else if (iu > _cx1) iu = _cx1;
                        if (iv < _cy0) iv = _cy0; else if (iv > _cy1) iv = _cy1;
                        int so = (iv * iw + iu) * 4;
                        sh[k] = s[so]; sh[k + 1] = s[so + 1]; sh[k + 2] = s[so + 2]; sh[k + 3] = s[so + 3] * I255;
                    }
                }
                else
                {
                    for (int x = x0; x < x1; x++, k += 4, u += _m0, v += _m1)
                    {
                        double fu = u - 0.5, fv = v - 0.5;
                        double flu = SM.Floor(fu), flv = SM.Floor(fv);
                        double tx = fu - flu, ty = fv - flv;
                        int iu0 = (int)flu, iv0 = (int)flv, iu1 = iu0 + 1, iv1 = iv0 + 1;
                        if (iu0 < _cx0) iu0 = _cx0; else if (iu0 > _cx1) iu0 = _cx1;
                        if (iu1 < _cx0) iu1 = _cx0; else if (iu1 > _cx1) iu1 = _cx1;
                        if (iv0 < _cy0) iv0 = _cy0; else if (iv0 > _cy1) iv0 = _cy1;
                        if (iv1 < _cy0) iv1 = _cy0; else if (iv1 > _cy1) iv1 = _cy1;
                        int o00 = (iv0 * iw + iu0) * 4, o10 = (iv0 * iw + iu1) * 4, o01 = (iv1 * iw + iu0) * 4, o11 = (iv1 * iw + iu1) * 4;
                        double w00 = (1 - tx) * (1 - ty), w10 = tx * (1 - ty), w01 = (1 - tx) * ty, w11 = tx * ty;
                        int a00 = s[o00 + 3], a10 = s[o10 + 3], a01 = s[o01 + 3], a11 = s[o11 + 3];
                        if ((a00 & a10 & a01 & a11) == 255)
                        {
                            sh[k] = s[o00] * w00 + s[o10] * w10 + s[o01] * w01 + s[o11] * w11;
                            sh[k + 1] = s[o00 + 1] * w00 + s[o10 + 1] * w10 + s[o01 + 1] * w01 + s[o11 + 1] * w11;
                            sh[k + 2] = s[o00 + 2] * w00 + s[o10 + 2] * w10 + s[o01 + 2] * w01 + s[o11 + 2] * w11;
                            sh[k + 3] = 1;
                        }
                        else
                        {
                            // see-through pixels are mixed by how much of them there is (premultiplied), like the browser
                            w00 *= a00; w10 *= a10; w01 *= a01; w11 *= a11;
                            double wa = w00 + w10 + w01 + w11;
                            if (wa <= 0) { sh[k] = sh[k + 1] = sh[k + 2] = sh[k + 3] = 0; }
                            else
                            {
                                double inv = 1 / wa;
                                sh[k] = (s[o00] * w00 + s[o10] * w10 + s[o01] * w01 + s[o11] * w11) * inv;
                                sh[k + 1] = (s[o00 + 1] * w00 + s[o10 + 1] * w10 + s[o01 + 1] * w01 + s[o11 + 1] * w11) * inv;
                                sh[k + 2] = (s[o00 + 2] * w00 + s[o10 + 2] * w10 + s[o01 + 2] * w01 + s[o11 + 2] * w11) * inv;
                                sh[k + 3] = wa * I255;
                            }
                        }
                    }
                }
            }
        }

        // -------------------------------------------------------------------------------------------------
        // putting colour on pixels
        // -------------------------------------------------------------------------------------------------
        /// <summary>Normal blending of one straight-alpha colour (0..255, alpha 0..1) over a pixel.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Over(byte[] d, int o, double sr, double sg, double sb, double a)
        {
            if (a >= 0.998) { d[o] = (byte)(sr + 0.5); d[o + 1] = (byte)(sg + 0.5); d[o + 2] = (byte)(sb + 0.5); d[o + 3] = 255; return; }
            int da = d[o + 3];
            if (da == 255)
            {
                double dr = d[o], dg = d[o + 1], db = d[o + 2];
                d[o] = (byte)(dr + (sr - dr) * a + 0.5); d[o + 1] = (byte)(dg + (sg - dg) * a + 0.5); d[o + 2] = (byte)(db + (sb - db) * a + 0.5);
                return;
            }
            double k = da * (1.0 / 255) * (1 - a), oa = a + k;
            int ob = (int)(oa * 255 + 0.5);
            if (ob <= 0) { d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0; return; }
            double inv = 1 / oa;
            d[o] = (byte)((sr * a + d[o] * k) * inv + 0.5); d[o + 1] = (byte)((sg * a + d[o + 1] * k) * inv + 0.5); d[o + 2] = (byte)((sb * a + d[o + 2] * k) * inv + 0.5);
            d[o + 3] = (byte)ob;
        }

        static double Mix(int op, double s, double d)
        {
            switch (op)
            {
                case OP_MULTIPLY: return s * d * (1.0 / 255);
                case OP_SCREEN: return s + d - s * d * (1.0 / 255);
                case OP_OVERLAY: return d <= 127.5 ? 2 * s * d * (1.0 / 255) : 255 - 2 * (255 - s) * (255 - d) * (1.0 / 255);
                case OP_HARD_LIGHT: return s <= 127.5 ? 2 * s * d * (1.0 / 255) : 255 - 2 * (255 - s) * (255 - d) * (1.0 / 255);
                case OP_DARKEN: return s < d ? s : d;
                case OP_LIGHTEN: return s > d ? s : d;
                case OP_DIFFERENCE: return s > d ? s - d : d - s;
                default: return s + d - 2 * s * d * (1.0 / 255); // exclusion
            }
        }

        /// <summary>Any compositing mode: one straight-alpha colour (0..255, alpha 0..1) onto a pixel.</summary>
        void Comp(byte[] d, int o, double sr, double sg, double sb, double sa)
        {
            double da = d[o + 3] * (1.0 / 255), dr = d[o], dg = d[o + 1], db = d[o + 2];
            double R, G, B, oa;
            if (_op >= OP_MULTIPLY)
            {
                double both = sa * da, so = sa * (1 - da), dn = da * (1 - sa);
                oa = both + so + dn;
                R = so * sr + dn * dr + both * Mix(_op, sr, dr); G = so * sg + dn * dg + both * Mix(_op, sg, dg); B = so * sb + dn * db + both * Mix(_op, sb, db);
            }
            else
            {
                double fa, fb;
                switch (_op)
                {
                    case OP_DST_OVER: fa = 1 - da; fb = 1; break;
                    case OP_SRC_IN: fa = da; fb = 0; break;
                    case OP_DST_IN: fa = 0; fb = sa; break;
                    case OP_SRC_OUT: fa = 1 - da; fb = 0; break;
                    case OP_DST_OUT: fa = 0; fb = 1 - sa; break;
                    case OP_SRC_ATOP: fa = da; fb = 1 - sa; break;
                    case OP_DST_ATOP: fa = 1 - da; fb = sa; break;
                    case OP_XOR: fa = 1 - da; fb = 1 - sa; break;
                    case OP_COPY: fa = 1; fb = 0; break;
                    case OP_LIGHTER: fa = 1; fb = 1; break;
                    default: fa = 1; fb = 1 - sa; break;
                }
                double ka = sa * fa, kb = da * fb;
                oa = ka + kb;
                R = sr * ka + dr * kb; G = sg * ka + dg * kb; B = sb * ka + db * kb;
                if (oa > 1) oa = 1;
            }
            int ob = (int)(oa * 255 + 0.5);
            if (ob <= 0) { d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0; return; }
            double inv = 1 / oa;
            R = R * inv + 0.5; G = G * inv + 0.5; B = B * inv + 0.5;
            d[o] = R >= 255 ? (byte)255 : (byte)R; d[o + 1] = G >= 255 ? (byte)255 : (byte)G; d[o + 2] = B >= 255 ? (byte)255 : (byte)B;
            d[o + 3] = (byte)ob;
        }

        /// <summary>Paints the pixels x0..x1-1 of row y. cov[x] says how much of pixel x is covered (null: all of it).</summary>
        void BlendRow(int y, int x0, int x1, float[] cov)
        {
            if (x1 <= x0) return;
            byte[] d = D; int o = (y * W + x0) * 4;
            if (_pKind == 0)
            {
                double sr = _pr, sg = _pg, sb = _pb, sa = _pa;
                if (_op == OP_OVER)
                {
                    if (cov == null && sa >= 0.998)
                    {
                        byte br = (byte)(sr + 0.5), bg = (byte)(sg + 0.5), bb = (byte)(sb + 0.5);
                        for (int x = x0; x < x1; x++, o += 4) { d[o] = br; d[o + 1] = bg; d[o + 2] = bb; d[o + 3] = 255; }
                        return;
                    }
                    for (int x = x0; x < x1; x++, o += 4)
                    {
                        double a = cov == null ? sa : sa * cov[x];
                        if (a < 0.001) continue;
                        Over(d, o, sr, sg, sb, a);
                    }
                    return;
                }
                if (_op == OP_DST_OUT && cov == null && sa >= 1) { Array.Clear(d, o, (x1 - x0) * 4); return; }
                for (int x = x0; x < x1; x++, o += 4) Comp(d, o, sr, sg, sb, cov == null ? sa : sa * cov[x]);
                return;
            }
            double ga = _pAlpha;
            if (_pKind == 3 && _imgDirect && _op == OP_OVER)
            {
                int sy = y + _imgOy, sx0 = x0 + _imgOx;
                if (sy >= 0 && sy < _imgH && sx0 >= 0 && x1 + _imgOx <= _imgW)
                {
                    byte[] s = _img; int so = (sy * _imgW + sx0) * 4;
                    if (cov == null && ga >= 1)
                    {
                        for (int x = x0; x < x1; x++, o += 4, so += 4)
                        {
                            int a8 = s[so + 3];
                            if (a8 == 255) { d[o] = s[so]; d[o + 1] = s[so + 1]; d[o + 2] = s[so + 2]; d[o + 3] = 255; }
                            else if (a8 != 0) Over(d, o, s[so], s[so + 1], s[so + 2], a8 * (1.0 / 255));
                        }
                    }
                    else
                    {
                        for (int x = x0; x < x1; x++, o += 4, so += 4)
                        {
                            double a = s[so + 3] * (1.0 / 255) * ga;
                            if (cov != null) a *= cov[x];
                            if (a < 0.001) continue;
                            Over(d, o, s[so], s[so + 1], s[so + 2], a);
                        }
                    }
                    return;
                }
            }
            Shade(y, x0, x1);
            double[] sh = _sh; int k = 0;
            if (_op == OP_OVER)
            {
                for (int x = x0; x < x1; x++, o += 4, k += 4)
                {
                    double a = sh[k + 3] * ga;
                    if (cov != null) a *= cov[x];
                    if (a < 0.001) continue;
                    Over(d, o, sh[k], sh[k + 1], sh[k + 2], a);
                }
            }
            else
            {
                for (int x = x0; x < x1; x++, o += 4, k += 4)
                {
                    double a = sh[k + 3] * ga;
                    if (cov != null) a *= cov[x];
                    Comp(d, o, sh[k], sh[k + 1], sh[k + 2], a);
                }
            }
        }

        /// <summary>Modes in which the parts of the canvas the shape does not touch are wiped as well.</summary>
        static bool Unbounded(int op) { return op == OP_SRC_IN || op == OP_DST_IN || op == OP_SRC_OUT || op == OP_DST_ATOP || op == OP_COPY; }

        static double Snap(double v) { double r = SM.Round(v); return SM.Abs(v - r) < 1e-7 ? r : v; }

        /// <summary>A rectangle in user space, with the current paint. hard: no soft edges (a pixel is in when its middle is).</summary>
        void FillUserRect(double x, double y, double w, double h, bool hard = false)
        {
            if (w == 0 || h == 0) return;
            if (_b == 0 && _c == 0 && !Unbounded(_op))
            {
                double X0 = _a * x + _e, X1 = _a * (x + w) + _e, Y0 = _d * y + _f, Y1 = _d * (y + h) + _f, t;
                if (X0 > X1) { t = X0; X0 = X1; X1 = t; }
                if (Y0 > Y1) { t = Y0; Y0 = Y1; Y1 = t; }
                if (hard)
                {
                    if (!fin(X0, Y0, X1, Y1)) return;
                    X0 = SM.Floor(SM.Max(X0, -1) + 0.5); Y0 = SM.Floor(SM.Max(Y0, -1) + 0.5); X1 = SM.Floor(SM.Min(X1, W + 1) + 0.5); Y1 = SM.Floor(SM.Min(Y1, H + 1) + 0.5);
                }
                FillDeviceRect(X0, Y0, X1, Y1);
                return;
            }
            double[] q = _q;
            q[0] = _a * x + _c * y + _e; q[1] = _b * x + _d * y + _f;
            q[2] = _a * (x + w) + _c * y + _e; q[3] = _b * (x + w) + _d * y + _f;
            q[4] = _a * (x + w) + _c * (y + h) + _e; q[5] = _b * (x + w) + _d * (y + h) + _f;
            q[6] = _a * x + _c * (y + h) + _e; q[7] = _b * x + _d * (y + h) + _f;
            if (hard && !Unbounded(_op)) { FillQuadHard(q); return; }
            BeginEdges();
            for (int i = 0; i < 4; i++) { int j = (i + 1) & 3; AddEdge(q[i * 2], q[i * 2 + 1], q[j * 2], q[j * 2 + 1], 1); }
            RasterFill(false);
        }

        /// <summary>A four-sided convex shape in canvas pixels without soft edges: the pixels whose middle lies inside.</summary>
        void FillQuadHard(double[] q)
        {
            for (int i = 0; i < 8; i++) if (!fin(q[i])) return;
            double minY = SM.Min(SM.Min(q[1], q[3]), SM.Min(q[5], q[7])), maxY = SM.Max(SM.Max(q[1], q[3]), SM.Max(q[5], q[7]));
            int y0 = (int)SM.Ceiling(SM.Max(minY, 0) - 0.5), y1 = (int)SM.Ceiling(SM.Min(maxY, H) - 0.5);
            if (y0 < 0) y0 = 0; if (y1 > H) y1 = H;
            for (int y = y0; y < y1; y++)
            {
                double yc = y + 0.5, xl = double.PositiveInfinity, xr = double.NegativeInfinity;
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) & 3;
                    double ay = q[i * 2 + 1], by = q[j * 2 + 1];
                    if ((ay <= yc) == (by <= yc)) continue;
                    double x = q[i * 2] + (yc - ay) / (by - ay) * (q[j * 2] - q[i * 2]);
                    if (x < xl) xl = x; if (x > xr) xr = x;
                }
                if (!(xr > xl)) continue;
                int xa = (int)SM.Ceiling(SM.Max(xl, 0) - 0.5), xb = (int)SM.Ceiling(SM.Min(xr, W) - 0.5);
                if (xa < 0) xa = 0; if (xb > W) xb = W;
                BlendRow(y, xa, xb, null);
            }
        }

        /// <summary>A rectangle in canvas pixels; edges that fall inside a pixel cover it in part.</summary>
        void FillDeviceRect(double X0, double Y0, double X1, double Y1)
        {
            if (!fin(X0, Y0, X1, Y1)) return;
            X0 = Snap(X0); Y0 = Snap(Y0); X1 = Snap(X1); Y1 = Snap(Y1);
            if (X0 < 0) X0 = 0; if (Y0 < 0) Y0 = 0; if (X1 > W) X1 = W; if (Y1 > H) Y1 = H;
            if (!(X1 > X0) || !(Y1 > Y0)) return;
            int ix0 = (int)SM.Floor(X0), ix1 = (int)SM.Ceiling(X1), iy0 = (int)SM.Floor(Y0), iy1 = (int)SM.Ceiling(Y1);
            bool fracX = X0 != ix0 || X1 != ix1;
            if (fracX)
                for (int x = ix0; x < ix1; x++) _cov[x] = (float)(SM.Min(X1, x + 1) - SM.Max(X0, x));
            for (int y = iy0; y < iy1; y++)
            {
                double cy = SM.Min(Y1, y + 1) - SM.Max(Y0, y);
                if (cy >= 1) BlendRow(y, ix0, ix1, fracX ? _cov : null);
                else
                {
                    if (fracX) for (int x = ix0; x < ix1; x++) _cov2[x] = (float)(_cov[x] * cy);
                    else { float c = (float)cy; for (int x = ix0; x < ix1; x++) _cov2[x] = c; }
                    BlendRow(y, ix0, ix1, _cov2);
                }
            }
        }

        // -------------------------------------------------------------------------------------------------
        // edges
        // -------------------------------------------------------------------------------------------------
        void BeginEdges() { _ne = 0; _eMinY = double.PositiveInfinity; _eMaxY = double.NegativeInfinity; }

        void Push(double ax, double ay, double bx, double by, int dir)
        {
            if (by - ay < 1e-12) return;
            int n = _ne;
            if (n == _ex0.Length)
            {
                int m = n * 2;
                Array.Resize(ref _ex0, m); Array.Resize(ref _ey0, m); Array.Resize(ref _ex1, m); Array.Resize(ref _ey1, m); Array.Resize(ref _esl, m);
                Array.Resize(ref _ekey, m); Array.Resize(ref _edir, m); Array.Resize(ref _eord, m);
            }
            _ex0[n] = ax; _ey0[n] = ay; _ex1[n] = bx; _ey1[n] = by; _esl[n] = (bx - ax) / (by - ay); _edir[n] = dir;
            if (ay < _eMinY) _eMinY = ay; if (by > _eMaxY) _eMaxY = by;
            _ne = n + 1;
        }

        /// <summary>One side of a shape, in canvas pixels. It is cut to the canvas here.</summary>
        void AddEdge(double ax, double ay, double bx, double by, int dir)
        {
            if (!fin(ax, ay, bx, by) || ay == by) return;
            if (ay > by) { double t = ax; ax = bx; bx = t; t = ay; ay = by; by = t; dir = -dir; }
            if (by <= 0 || ay >= H) return;
            double sl = (bx - ax) / (by - ay);
            if (ay < 0) { ax -= ay * sl; ay = 0; }
            if (by > H) { bx = ax + (H - ay) * sl; by = H; }
            ClipX(ax, ay, bx, by, dir);
        }

        void ClipX(double ax, double ay, double bx, double by, int dir)
        {
            if (ax <= 0 && bx <= 0) { Push(0, ay, 0, by, dir); return; }
            if (ax >= W && bx >= W) { Push(W, ay, W, by, dir); return; }
            if (ax < 0 || bx < 0)
            {
                double ym = ay + (0 - ax) / (bx - ax) * (by - ay);
                if (ax < 0) { Push(0, ay, 0, ym, dir); ClipX(0, ym, bx, by, dir); } else { ClipX(ax, ay, 0, ym, dir); Push(0, ym, 0, by, dir); }
                return;
            }
            if (ax > W || bx > W)
            {
                double ym = ay + (W - ax) / (bx - ax) * (by - ay);
                if (ax > W) { Push(W, ay, W, ym, dir); Push(W, ym, bx, by, dir); } else { Push(ax, ay, W, ym, dir); Push(W, ym, W, by, dir); }
                return;
            }
            Push(ax, ay, bx, by, dir);
        }

        /// <summary>The path as it is filled: every part closed.</summary>
        void PathEdges(PathBuf pb)
        {
            double[] p = pb.p;
            for (int s = 0; s < pb.ns; s++)
            {
                int i0 = pb.start[s], i1 = pb.End(s);
                if (i1 - i0 < 3) continue;
                for (int j = i0; j < i1; j++)
                {
                    int k = j + 1 < i1 ? j + 1 : i0;
                    AddEdge(p[j * 2], p[j * 2 + 1], p[k * 2], p[k * 2 + 1], 1);
                }
            }
        }

        // -------------------------------------------------------------------------------------------------
        // the scanline filler: exact area coverage, true winding rule
        // -------------------------------------------------------------------------------------------------
        void RasterFill(bool evenOdd)
        {
            bool unb = Unbounded(_op);
            _mask = unb ? new float[W * H + 1] : null;
            int n = _ne;
            if (n > 0 && W > 0 && H > 0)
            {
                for (int i = 0; i < n; i++) { _ekey[i] = _ey0[i]; _eord[i] = i; }
                Array.Sort(_ekey, _eord, 0, n);
                int next = 0, nAct = 0;
                int yS = (int)SM.Floor(_eMinY), yE = (int)SM.Ceiling(_eMaxY);
                if (yS < 0) yS = 0; if (yE > H) yE = H;
                _evenOdd = evenOdd;
                for (int y = yS; y < yE; y++)
                {
                    double top = y, bot = y + 1;
                    for (int i = 0; i < nAct;) { if (_ey1[_act[i]] <= top) _act[i] = _act[--nAct]; else i++; }
                    while (next < n && _ekey[next] < bot)
                    {
                        if (nAct == _act.Length) Array.Resize(ref _act, nAct * 2);
                        _act[nAct++] = _eord[next++];
                    }
                    if (nAct == 0) { if (next >= n) break; continue; }
                    _nAct = nAct;
                    if (_sIdx.Length < nAct) { _sIdx = new int[nAct * 2]; _sXa = new double[nAct * 2]; _sXb = new double[nAct * 2]; }
                    if (_bp.Length < nAct * 2 + 2) _bp = new double[nAct * 4 + 2];
                    // inside this row of pixels, cut where a side starts or ends
                    int nb = 0;
                    _bp[nb++] = top;
                    for (int i = 0; i < nAct; i++)
                    {
                        int e = _act[i];
                        if (_ey0[e] > top) _bp[nb++] = _ey0[e];
                        if (_ey1[e] < bot) _bp[nb++] = _ey1[e];
                    }
                    _bp[nb++] = bot;
                    if (nb > 2) Array.Sort(_bp, 0, nb);
                    _rowMin = int.MaxValue; _rowMax = -1;
                    for (int k = 0; k < nb - 1; k++)
                    {
                        double ya = _bp[k], yb = _bp[k + 1];
                        if (yb - ya > 1e-9) Slab(ya, yb, 0);
                    }
                    if (_rowMax >= _rowMin)
                    {
                        int xa = _rowMin, xb = _rowMax, xp = xb > W - 1 ? W - 1 : xb;
                        double s = 0;
                        for (int x = xa; x <= xp; x++)
                        {
                            s += _acc[x];
                            double c = s < 0 ? -s : s;
                            _cov[x] = c > 1 ? 1f : (float)c;
                        }
                        Array.Clear(_acc, xa, xb - xa + 1);
                        if (xa <= xp)
                        {
                            if (unb) Array.Copy(_cov, xa, _mask, y * W + xa, xp - xa + 1);
                            else BlendRow(y, xa, xp + 1, _cov);
                        }
                    }
                }
            }
            if (unb)
            {
                for (int y = 0; y < H; y++)
                {
                    Array.Copy(_mask, y * W, _cov, 0, W);
                    BlendRow(y, 0, W, _cov);
                }
                _mask = null;
            }
        }

        /// <summary>A thin band of one pixel row in which no side starts or ends. Sides that cross inside it split it again.</summary>
        void Slab(double ya, double yb, int depth)
        {
            int m = 0;
            for (int i = 0; i < _nAct; i++)
            {
                int e = _act[i];
                if (_ey0[e] <= ya + 1e-12 && _ey1[e] >= yb - 1e-12)
                {
                    double xa = _ex0[e] + (ya - _ey0[e]) * _esl[e], xb = _ex0[e] + (yb - _ey0[e]) * _esl[e];
                    if (xa < 0) xa = 0; else if (xa > W) xa = W;
                    if (xb < 0) xb = 0; else if (xb > W) xb = W;
                    // keep them ordered left to right (by the middle of the band)
                    double key = xa + xb; int j = m;
                    while (j > 0 && _sXa[j - 1] + _sXb[j - 1] > key) { _sXa[j] = _sXa[j - 1]; _sXb[j] = _sXb[j - 1]; _sIdx[j] = _sIdx[j - 1]; j--; }
                    _sXa[j] = xa; _sXb[j] = xb; _sIdx[j] = e; m++;
                }
            }
            if (m == 0) return;
            if (depth < 10)
            {
                for (int i = 0; i < m - 1; i++)
                {
                    double da = _sXa[i] - _sXa[i + 1], db = _sXb[i] - _sXb[i + 1];
                    if (da > 1e-9 || db > 1e-9)
                    {
                        double den = da - db;
                        if (den != 0)
                        {
                            double t = da / den;
                            if (t > 1e-4 && t < 1 - 1e-4)
                            {
                                double ym = ya + t * (yb - ya);
                                Slab(ya, ym, depth + 1); Slab(ym, yb, depth + 1);
                                return;
                            }
                        }
                    }
                }
            }
            double dy = yb - ya;
            int w = 0;
            for (int i = 0; i < m; i++)
            {
                int w2 = _evenOdd ? (w ^ 1) : w + _edir[_sIdx[i]];
                if ((w != 0) != (w2 != 0)) Accum(_sXa[i], _sXb[i], w2 != 0 ? dy : -dy);
                w = w2;
            }
        }

        /// <summary>Adds d times "the part of each pixel that lies right of this piece of a side" to the row.</summary>
        void Accum(double xa, double xb, double d)
        {
            double xl = xa < xb ? xa : xb, xr = xa < xb ? xb : xa;
            int il = (int)xl, ir = (int)SM.Ceiling(xr);
            double[] acc = _acc;
            if (il < _rowMin) _rowMin = il;
            if (ir <= il + 1)
            {
                double xm = 0.5 * (xa + xb) - il;
                acc[il] += d * (1 - xm);
                acc[il + 1] += d * xm;
                if (il + 1 > _rowMax) _rowMax = il + 1;
                return;
            }
            double s = 1 / (xr - xl);
            double x0f = xl - il, a0 = 0.5 * s * (1 - x0f) * (1 - x0f);
            double x1f = xr - ir + 1, am = 0.5 * s * x1f * x1f;
            acc[il] += d * a0;
            if (ir == il + 2) acc[il + 1] += d * (1 - a0 - am);
            else
            {
                double a1 = s * (1.5 - x0f);
                acc[il + 1] += d * (a1 - a0);
                double ds = d * s;
                for (int xi = il + 2; xi < ir - 1; xi++) acc[xi] += ds;
                double a2 = a1 + (ir - il - 3) * s;
                acc[ir - 1] += d * (1 - a2 - am);
            }
            acc[ir] += d * am;
            if (ir > _rowMax) _rowMax = ir;
        }

        // -------------------------------------------------------------------------------------------------
        // outlines of lines
        // -------------------------------------------------------------------------------------------------
        static int CapCode(string s) { return s == "round" ? CAP_ROUND : s == "square" ? CAP_SQUARE : CAP_BUTT; }
        static int JoinCode(string s) { return s == "round" ? JOIN_ROUND : s == "bevel" ? JOIN_BEVEL : JOIN_MITER; }

        /// <summary>The path as it is stroked: many small convex pieces whose union is the line.</summary>
        void StrokeEdges(PathBuf pb)
        {
            bool ident = _a == 1 && _b == 0 && _c == 0 && _d == 1 && _e == 0 && _f == 0;
            if (!ident && !Invert()) return;
            _ema = _a; _emb = _b; _emc = _c; _emd = _d; _eme = _e; _emf = _f; _emKy = 1; _emClip = false;
            double hw = _lw / 2, ds = CtmScale();
            int cap = CapCode(_cap), join = JoinCode(_join);
            double[] p = pb.p;
            for (int s = 0; s < pb.ns; s++)
            {
                int i0 = pb.start[s], i1 = pb.End(s), cnt = i1 - i0;
                if (_sp.Length < cnt * 2) _sp = new double[cnt * 2 + 64];
                if (ident) Array.Copy(p, i0 * 2, _sp, 0, cnt * 2);
                else
                    for (int i = 0; i < cnt; i++)
                    {
                        double x = p[(i0 + i) * 2], y = p[(i0 + i) * 2 + 1];
                        _sp[i * 2] = _ia * x + _ic * y + _ie; _sp[i * 2 + 1] = _ib * x + _id * y + _if;
                    }
                StrokePoly(_sp, cnt, pb.closed[s], hw, cap, cap, join, _miter, ds);
            }
        }

        static double ArcStep(double devRadius)
        {
            double step = devRadius > CURVE_TOL * 2 ? 2 * SM.Acos(1 - CURVE_TOL / devRadius) : SM.PI / 4;
            return step > SM.PI / 4 ? SM.PI / 4 : step;
        }

        double[] NeedQ(int points)
        {
            if (_q.Length < points * 2) _q = new double[points * 2 + 32];
            return _q;
        }

        /// <summary>s holds cnt points (x then y); it is tidied in place.</summary>
        void StrokePoly(double[] s, int cnt, bool closed, double hw, int capA, int capB, int join, double miterLimit, double devScale)
        {
            if (cnt == 0 || !(hw > 0)) return;
            int m = 0;
            for (int i = 0; i < cnt; i++)
            {
                double x = s[i * 2], y = s[i * 2 + 1];
                if (m > 0) { double ex = x - s[m * 2 - 2], ey = y - s[m * 2 - 1]; if (ex * ex + ey * ey < 1e-18) continue; }
                s[m * 2] = x; s[m * 2 + 1] = y; m++;
            }
            if (closed && m > 1) { double ex = s[0] - s[m * 2 - 2], ey = s[1] - s[m * 2 - 1]; if (ex * ex + ey * ey < 1e-18) m--; }
            double step = ArcStep(hw * devScale);
            double[] q;
            if (m == 1)
            {
                // a line of no length shows only as its caps
                if (cnt < 2 && !closed) return;
                if (capA == CAP_ROUND)
                {
                    int k = (int)SM.Ceiling(2 * SM.PI / step);
                    q = NeedQ(k);
                    for (int i = 0; i < k; i++) { double a = 2 * SM.PI * i / k; q[i * 2] = s[0] + hw * SM.Cos(a); q[i * 2 + 1] = s[1] + hw * SM.Sin(a); }
                    EmitPoly(q, k);
                }
                else if (capA == CAP_SQUARE || capA == CAP_LONG)
                {
                    q = NeedQ(4);
                    q[0] = s[0] - hw; q[1] = s[1] - hw; q[2] = s[0] + hw; q[3] = s[1] - hw; q[4] = s[0] + hw; q[5] = s[1] + hw; q[6] = s[0] - hw; q[7] = s[1] + hw;
                    EmitPoly(q, 4);
                }
                return;
            }
            int segs = closed ? m : m - 1;
            if (_dir.Length < m * 2) _dir = new double[m * 2 + 64];
            double[] dir = _dir;
            for (int i = 0; i < segs; i++)
            {
                int j = i + 1 < m ? i + 1 : 0;
                double dx = s[j * 2] - s[i * 2], dy = s[j * 2 + 1] - s[i * 2 + 1], len = SM.Sqrt(dx * dx + dy * dy);
                dir[i * 2] = dx / len; dir[i * 2 + 1] = dy / len;
            }
            for (int i = 0; i < segs; i++)
            {
                int j = i + 1 < m ? i + 1 : 0;
                double nx = -dir[i * 2 + 1] * hw, ny = dir[i * 2] * hw;
                q = NeedQ(4);
                q[0] = s[i * 2] + nx; q[1] = s[i * 2 + 1] + ny; q[2] = s[j * 2] + nx; q[3] = s[j * 2 + 1] + ny;
                q[4] = s[j * 2] - nx; q[5] = s[j * 2 + 1] - ny; q[6] = s[i * 2] - nx; q[7] = s[i * 2 + 1] - ny;
                EmitPoly(q, 4);
            }
            int jA = closed ? 0 : 1, jB = closed ? m : m - 1;
            for (int i = jA; i < jB; i++)
            {
                int sp = i > 0 ? i - 1 : m - 1;
                Join(s[i * 2], s[i * 2 + 1], dir[sp * 2], dir[sp * 2 + 1], dir[i * 2], dir[i * 2 + 1], hw, join, miterLimit, step, devScale);
            }
            if (!closed)
            {
                Cap(s[0], s[1], dir[0], dir[1], hw, capA, step);
                Cap(s[m * 2 - 2], s[m * 2 - 1], -dir[segs * 2 - 2], -dir[segs * 2 - 1], hw, capB, step);
            }
        }

        /// <summary>The end of a line at (px, py); (dx, dy) points from the end into the line.</summary>
        void Cap(double px, double py, double dx, double dy, double hw, int type, double step)
        {
            if (type == CAP_BUTT) return;
            double nx = -dy * hw, ny = dx * hw;
            double[] q;
            if (type == CAP_ROUND)
            {
                int k = (int)SM.Ceiling(SM.PI / step);
                if (k < 2) k = 2;
                q = NeedQ(k + 1);
                double a0 = SM.Atan2(ny, nx);
                for (int i = 0; i <= k; i++) { double a = a0 + SM.PI * i / k; q[i * 2] = px + hw * SM.Cos(a); q[i * 2 + 1] = py + hw * SM.Sin(a); }
                EmitPoly(q, k + 1);
                return;
            }
            double ext = type == CAP_LONG ? hw * 3 : hw;
            q = NeedQ(4);
            q[0] = px + nx; q[1] = py + ny; q[2] = px - nx; q[3] = py - ny;
            q[4] = px - nx - dx * ext; q[5] = py - ny - dy * ext; q[6] = px + nx - dx * ext; q[7] = py + ny - dy * ext;
            EmitPoly(q, 4);
        }

        /// <summary>The corner at (px, py) between a piece going along d1 and the next one going along d2.</summary>
        void Join(double px, double py, double d1x, double d1y, double d2x, double d2y, double hw, int join, double miterLimit, double step, double devScale)
        {
            double cross = d1x * d2y - d1y * d2x, dot = d1x * d2x + d1y * d2y;
            if (dot > 0 && SM.Abs(cross) * hw * devScale < 0.01) return; // as good as straight
            double sg = cross > 0 ? -hw : hw;
            double o1x = -d1y * sg, o1y = d1x * sg, o2x = -d2y * sg, o2y = d2x * sg;
            double[] q;
            if (join == JOIN_MITER && dot > -0.999999 && 2 / (1 + dot) <= miterLimit * miterLimit)
            {
                double k = 1 / (1 + dot);
                q = NeedQ(4);
                q[0] = px; q[1] = py; q[2] = px + o1x; q[3] = py + o1y; q[4] = px + (o1x + o2x) * k; q[5] = py + (o1y + o2y) * k; q[6] = px + o2x; q[7] = py + o2y;
                EmitPoly(q, 4);
                return;
            }
            if (join == JOIN_ROUND)
            {
                double a1 = SM.Atan2(o1y, o1x), da = SM.Atan2(o2y, o2x) - a1;
                while (da > SM.PI) da -= 2 * SM.PI;
                while (da < -SM.PI) da += 2 * SM.PI;
                if (dot < -0.999999)
                {
                    // a full turn back: the round end points the way the line was going
                    da = SM.PI;
                    if (SM.Cos(a1 + da / 2) * d1x + SM.Sin(a1 + da / 2) * d1y < 0) da = -SM.PI;
                }
                int n = (int)SM.Ceiling(SM.Abs(da) / step);
                if (n < 1) n = 1;
                q = NeedQ(n + 2);
                q[0] = px; q[1] = py;
                for (int i = 0; i <= n; i++) { double a = a1 + da * i / n; q[i * 2 + 2] = px + hw * SM.Cos(a); q[i * 2 + 3] = py + hw * SM.Sin(a); }
                EmitPoly(q, n + 2);
                return;
            }
            q = NeedQ(3);
            q[0] = px; q[1] = py; q[2] = px + o1x; q[3] = py + o1y; q[4] = px + o2x; q[5] = py + o2y;
            EmitPoly(q, 3);
        }

        /// <summary>A convex piece in the space the outline was built in.</summary>
        void EmitPoly(double[] q, int n)
        {
            if (_emKy != 1) for (int i = 0; i < n; i++) q[i * 2 + 1] *= _emKy;
            EmitPiece(q, n);
        }

        /// <summary>Cuts a convex piece to the band (text only), moves it to canvas pixels and hands its sides to the filler.</summary>
        void EmitPiece(double[] q, int n)
        {
            if (_emClip)
            {
                if (_q2.Length < n * 4 + 16) { _q2 = new double[n * 4 + 32]; _q3 = new double[n * 4 + 32]; }
                n = CutY(q, n, _q2, _emLo, true);
                n = CutY(_q2, n, _q3, _emHi, false);
                q = _q3;
            }
            if (n < 3) return;
            if (_tp.Length < n * 2) _tp = new double[n * 2 + 32];
            double[] t = _tp;
            for (int i = 0; i < n; i++)
            {
                double x = q[i * 2], y = q[i * 2 + 1];
                t[i * 2] = _ema * x + _emc * y + _eme; t[i * 2 + 1] = _emb * x + _emd * y + _emf;
            }
            double area = 0;
            for (int i = 0; i < n; i++) { int j = i + 1 < n ? i + 1 : 0; area += t[i * 2] * t[j * 2 + 1] - t[j * 2] * t[i * 2 + 1]; }
            if (!(SM.Abs(area) > 1e-14)) return;
            int dir = area < 0 ? -1 : 1; // every piece turns the same way, so that overlapping pieces add up to one shape
            for (int i = 0; i < n; i++) { int j = i + 1 < n ? i + 1 : 0; AddEdge(t[i * 2], t[i * 2 + 1], t[j * 2], t[j * 2 + 1], dir); }
        }

        /// <summary>Keeps the part of a convex polygon with y >= lim (keepAbove) or y &lt;= lim.</summary>
        static int CutY(double[] p, int n, double[] o, double lim, bool keepAbove)
        {
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i + 1 < n ? i + 1 : 0;
                double ax = p[i * 2], ay = p[i * 2 + 1], bx = p[j * 2], by = p[j * 2 + 1];
                bool ia = keepAbove ? ay >= lim : ay <= lim, ib = keepAbove ? by >= lim : by <= lim;
                if (ia) { o[m * 2] = ax; o[m * 2 + 1] = ay; m++; }
                if (ia != ib) { double t = (lim - ay) / (by - ay); o[m * 2] = ax + (bx - ax) * t; o[m * 2 + 1] = lim; m++; }
            }
            return m;
        }

        // -------------------------------------------------------------------------------------------------
        // text: a small built-in sans font
        // -------------------------------------------------------------------------------------------------
        // Every glyph is a skeleton of lines and arcs drawn with a flat pen (thick uprights, thinner cross strokes).
        // Units: 100 = the font size. y = 0 is where the pen's middle stands for a stroke that sits on the baseline,
        // 57 for one that touches the capital height, 37 for the x-height, 59 for ascenders, -20 for descenders.
        // "W|commands": W is the width of the skeleton. Commands:
        //   M x y  start a stroke (square end)   m: its end runs long, to be cut by the band K   B: flat end, no overhang
        //   L x y  line to (square end if last)  l: runs long                                    b: flat end
        //   A cx cy rx ry a0 a1  arc in degrees, counter-clockwise when a1 > a0 (square end if last)   a: flat end
        //   Z close the stroke   D x y a dot   P x y n dx dy ... a filled shape of n points around (x, y)
        //   K lo hi  cut the strokes that follow to the band lo..hi (N: stop cutting)   S k  pen k times as thick
        static readonly string[] GLYPHS =
        {
            /*   */ "2|",
            /* ! */ "0|M 0 57 L 0 22.5 D 0 2.5",
            /* " */ "18|S 0.8 M 0 58 L 0 46 M 18 58 L 18 46",
            /* # */ "42|S 0.6 M 10 -3 L 17 60 M 26 -3 L 33 60 M 2 38 L 42 38 M 0 19 L 40 19",
            /* $ */ "34|S 0.75 A 17 43 15 12 25 270 A 17 15.5 17 15.5 90 -155 M 17 66 L 17 -9",
            /* % */ "54|S 0.6 A 11 43 11 14 0 360 Z A 43 14 11 14 0 360 Z K 0 57 m 12 0 l 42 57",
            /* & */ "44|S 0.85 M 44 0 L 12 37 A 20 45 10 12 200 -20 L 8.5 28 A 17 15 17 15 120 340 L 42 28",
            /* ' */ "0|S 0.8 M 0 58 L 0 46",
            /* ( */ "12|S 0.8 A 32 22 32 50 132 228",
            /* ) */ "12|S 0.8 A -20 22 32 50 48 -48",
            /* * */ "24|S 0.5 M 12 60 L 12 30 M -1 52.5 L 25 37.5 M -1 37.5 L 25 52.5",
            /* + */ "34|S 0.8 M 0 28 L 34 28 M 17 11 L 17 45",
            /* , */ "0|D 0 2.5 P 0 2.5 5 8 -7 8 -11 0 -22 -6 -22 1 -7",
            /* - */ "18|M 0 20 L 18 20",
            /* . */ "0|D 0 2.5",
            /* / */ "22|S 0.8 K 0 57 m 0 0 l 22 57",
            /* 0 */ "30|A 15 28.5 15 28.5 0 360 Z",
            /* 1 */ "30|M 20 0 L 20 57 L 4 42",
            /* 2 */ "30|K 0 57 A 15 42 15 15 165 -40 l 2 0 N M 0 0 L 30 0",
            /* 3 */ "30|A 14 43 14 14 155 -90 B 14 29 A 15 14.5 15 14.5 90 -155",
            /* 4 */ "33|K 0 57 M 24 0 L 24 57 M 33 16 L 0 16 l 21.5 57",
            /* 5 */ "30|M 28 57 L 5 57 L 3 31 A 14 18 16 18 133 -150",
            /* 6 */ "30|A 15 17 15 17 0 360 Z M 0 17 A 17 29 17 28 180 52",
            /* 7 */ "30|K 0 57 M 0 57 L 30 57 l 9 0",
            /* 8 */ "30|A 15 43 13 14 0 360 Z A 15 14.5 15 14.5 0 360 Z",
            /* 9 */ "30|A 15 40 15 17 0 360 Z M 30 40 A 13 28 17 28 0 -128",
            /* : */ "0|D 0 2.5 D 0 34.5",
            /* ; */ "0|D 0 34.5 D 0 2.5 P 0 2.5 5 8 -7 8 -11 0 -22 -6 -22 1 -7",
            /* < */ "30|S 0.8 M 30 48 L 0 28 L 30 8",
            /* = */ "34|S 0.8 M 0 19 L 34 19 M 0 37 L 34 37",
            /* > */ "30|S 0.8 M 0 48 L 30 28 L 0 8",
            /* ? */ "27|A 14 44 13 13 165 -45 L 15.76 27.38 A 20 23.14 6 6 135 180 D 14 2.5",
            /* @ */ "60|S 0.5 A 30 22 12 13 0 360 Z M 42 35 L 42 15 A 51 15 9 9 180 360 A 30 22 30 33 0 300",
            /* A */ "46|K 0 57 m 0 0 l 23 57 m 46 0 l 23 57 N M 7 17 L 39 17",
            /* B */ "38|M 0 30 L 22 30 A 22 43.5 13.5 13.5 -90 90 L 0 57 L 0 0 L 23 0 A 23 15 15 15 -90 90",
            /* C */ "40|A 23 28.5 23 28.5 50 310",
            /* D */ "40|M 0 0 L 0 57 L 14 57 A 14 28.5 26 28.5 90 -90 Z",
            /* E */ "34|M 34 57 L 0 57 L 0 0 L 34 0 M 0 29.5 L 31 29.5",
            /* F */ "32|M 32 57 L 0 57 L 0 0 M 0 28.5 L 28 28.5",
            /* G */ "46|A 23 28.5 23 28.5 50 345 L 46 27 L 28 27",
            /* H */ "40|M 0 0 L 0 57 M 40 0 L 40 57 M 0 29.5 L 40 29.5",
            /* I */ "0|M 0 0 L 0 57",
            /* J */ "28|M 28 57 L 28 14 A 14 14 14 14 0 -180",
            /* K */ "42|M 0 0 L 0 57 K 0 57 m 42 57 b 0 24 B 13 34.2 l 44 0",
            /* L */ "32|M 0 57 L 0 0 L 32 0",
            /* M */ "50|K 0 57 M 0 0 L 0 57 M 50 0 L 50 57 m 4 57 l 25 0 m 46 57 l 25 0",
            /* N */ "40|K 0 57 M 0 0 L 0 57 M 40 0 L 40 57 m 3 57 l 37 0",
            /* O */ "46|A 23 28.5 23 28.5 0 360 Z",
            /* P */ "38|M 0 0 L 0 57 L 22 57 A 22 42 15 15 90 -90 L 0 27",
            /* Q */ "46|A 23 28.5 23 28.5 0 360 Z M 29 13 L 45 -2",
            /* R */ "40|M 0 0 L 0 57 L 22 57 A 22 42 15 15 90 -90 L 0 27 K 0 57 B 22 27 l 40 0",
            /* S */ "38|A 19 43 17 14 25 270 A 19 14.5 19 14.5 90 -155",
            /* T */ "40|M 0 57 L 40 57 M 20 57 L 20 0",
            /* U */ "40|M 0 57 L 0 20 A 20 20 20 20 180 360 L 40 57",
            /* V */ "44|K 0 57 m 0 57 l 22 0 m 44 57 l 22 0",
            /* W */ "62|K 0 57 m 0 57 l 16 0 m 31 57 l 16 0 m 31 57 l 46 0 m 62 57 l 46 0",
            /* X */ "42|K 0 57 m 0 0 l 42 57 m 0 57 l 42 0",
            /* Y */ "42|K 0 57 m 0 57 b 21 26 m 42 57 b 21 26 N M 21 26 L 21 0",
            /* Z */ "38|K 0 57 M 0 57 L 38 57 M 0 0 L 38 0 m 2 0 l 36 57",
            /* [ */ "12|S 0.8 M 12 60 L 0 60 L 0 -17 L 12 -17",
            /* \ */ "22|S 0.8 K 0 57 m 0 57 l 22 0",
            /* ] */ "12|S 0.8 M 0 60 L 12 60 L 12 -17 L 0 -17",
            /* ^ */ "30|S 0.7 M 0 30 L 15 58 L 30 30",
            /* _ */ "40|S 0.6 M -12 -17 L 52 -17",
            /* ` */ "10|S 0.7 M 0 60 L 10 48",
            /* a */ "30|M 30 18.5 A 15 18.5 15 18.5 0 360 Z M 30 37 L 30 0",
            /* b */ "30|M 0 59 L 0 0 M 30 18.5 A 15 18.5 15 18.5 0 360 Z",
            /* c */ "27|A 15 18.5 15 18.5 50 310",
            /* d */ "30|M 30 59 L 30 0 M 30 18.5 A 15 18.5 15 18.5 0 360 Z",
            /* e */ "30|M 0 19 L 30 19 A 15 18.5 15 18.5 2 315",
            /* f */ "20|M 22 59 L 17 59 A 17 49 9 10 90 180 L 8 0 M 0 37 L 20 37",
            /* g */ "30|M 30 18.5 A 15 18.5 15 18.5 0 360 Z M 30 37 L 30 -6 A 16 -6 14 14 0 -150",
            /* h */ "28|M 0 59 L 0 0 M 0 23 A 14 23 14 14 180 0 L 28 0",
            /* i */ "0|M 0 0 L 0 37 D 0 54.5",
            /* j */ "10|M 10 37 L 10 -8 A 0 -8 10 12 0 -110 D 10 54.5",
            /* k */ "30|M 0 59 L 0 0 K 0 37 m 28 37 b 0 12 B 11 21.8 l 30 0",
            /* l */ "0|M 0 59 L 0 0",
            /* m */ "46|M 0 37 L 0 0 M 0 24 A 11.5 24 11.5 13 180 0 L 23 0 M 23 24 A 34.5 24 11.5 13 180 0 L 46 0",
            /* n */ "28|M 0 37 L 0 0 M 0 23 A 14 23 14 14 180 0 L 28 0",
            /* o */ "31|A 15.5 18.5 15.5 18.5 0 360 Z",
            /* p */ "30|M 0 37 L 0 -20 M 30 18.5 A 15 18.5 15 18.5 0 360 Z",
            /* q */ "30|M 30 37 L 30 -20 M 30 18.5 A 15 18.5 15 18.5 0 360 Z",
            /* r */ "19|M 0 37 L 0 0 M 0 22 A 15 22 15 15 180 65",
            /* s */ "26|A 13 27.5 12 9.5 25 270 A 13 9 13 9 90 -155",
            /* t */ "20|M 8 52 L 8 10 A 18 10 10 10 180 270 L 22 0 M 0 37 L 20 37",
            /* u */ "28|M 0 37 L 0 14 A 14 14 14 14 180 360 M 28 37 L 28 0",
            /* v */ "32|K 0 37 m 0 37 l 16 0 m 32 37 l 16 0",
            /* w */ "48|K 0 37 m 0 37 l 12 0 m 24 37 l 12 0 m 24 37 l 36 0 m 48 37 l 36 0",
            /* x */ "30|K 0 37 m 0 0 l 30 37 m 0 37 l 30 0",
            /* y */ "32|K -20 37 m 0 37 b 15 3 m 32 37 l 7 -20",
            /* z */ "28|K 0 37 M 0 37 L 28 37 M 0 0 L 28 0 m 2 0 l 26 37",
            /* { */ "14|S 0.7 M 14 60 L 10 60 A 10 53 4 7 90 180 L 6 28 L 0 21.5 L 6 15 L 6 -10 A 10 -10 4 7 180 270 L 14 -17",
            /* | */ "0|S 0.8 M 0 60 L 0 -18",
            /* } */ "14|S 0.7 M 0 60 L 4 60 A 4 53 4 7 90 0 L 8 28 L 14 21.5 L 8 15 L 8 -10 A 4 -10 4 7 0 -90 L 0 -17",
            /* ~ */ "32|S 0.7 A 8 27 8 7 180 0 A 24 27 8 7 180 360",
        };
        static double[] glyphW;
        static string[][] glyphCmd;
        /// <summary>Room left and right of a glyph, in glyph units.</summary>
        const double SIDE = 8;
        /// <summary>Font metrics in parts of the font size (those of the common sans fonts).</summary>
        const double ASCENT = 0.905, DESCENT = 0.212, CAP_HEIGHT = 0.72;

        static void LoadGlyphs()
        {
            if (glyphW != null) return;
            int n = GLYPHS.Length;
            double[] w = new double[n]; glyphCmd = new string[n][];
            for (int i = 0; i < n; i++)
            {
                string g = GLYPHS[i]; int bar = g.IndexOf('|');
                w[i] = double.Parse(g.Substring(0, bar), CultureInfo.InvariantCulture);
                glyphCmd[i] = g.Substring(bar + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            }
            glyphW = w;
        }
        static int GlyphIndex(char ch) { return ch >= 32 && ch <= 126 ? ch - 32 : '?' - 32; }

        /// <summary>Half the pen width, how flat the pen is, and the scale that brings capitals to their height.</summary>
        void FontPen(out double hw, out double ky, out double scale)
        {
            if (_fontBold) { hw = 7; ky = 0.75; } else { hw = 4.5; ky = 0.85; }
            scale = CAP_HEIGHT * 100 / (57 + 2 * hw * ky);
        }

        /// <summary>The width of the text in glyph units.</summary>
        double TextUnits(string text, double hw)
        {
            LoadGlyphs();
            double w = 0;
            for (int i = 0; i < text.Length; i++) w += glyphW[GlyphIndex(text[i])] + 2 * hw + 2 * SIDE;
            return w;
        }

        public TextMetrics measureText(string text)
        {
            double hw, ky, sc; FontPen(out hw, out ky, out sc);
            double w = string.IsNullOrEmpty(text) ? 0 : TextUnits(text, hw) * sc * _fontPx / 100;
            return new TextMetrics
            {
                width = w, actualBoundingBoxLeft = 0, actualBoundingBoxRight = w, actualBoundingBoxAscent = CAP_HEIGHT * _fontPx,
                actualBoundingBoxDescent = 0, fontBoundingBoxAscent = ASCENT * _fontPx, fontBoundingBoxDescent = DESCENT * _fontPx,
            };
        }

        static bool ParseFont(string f, out double px, out bool bold, out bool italic)
        {
            px = 10; bold = false; italic = false;
            if (f == null) return false;
            string[] parts = f.Trim().ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p == "bold" || p == "bolder") { bold = true; continue; }
                if (p == "italic" || p == "oblique") { italic = true; continue; }
                if (p == "normal" || p == "lighter" || p == "small-caps") continue;
                if (!(char.IsDigit(p[0]) || p[0] == '.')) return false;
                int slash = p.IndexOf('/');
                if (slash >= 0) p = p.Substring(0, slash);
                int e = p.Length;
                while (e > 0 && !(char.IsDigit(p[e - 1]) || p[e - 1] == '.')) e--;
                string unit = p.Substring(e);
                double v;
                if (!double.TryParse(p.Substring(0, e), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
                if (unit == "") { bold = v >= 600; continue; } // a weight such as 700
                double k = unit == "px" ? 1 : unit == "pt" ? 4.0 / 3 : unit == "em" || unit == "rem" ? 16 : unit == "%" ? 0.16 : 0;
                if (k == 0 || !(v >= 0)) return false;
                px = v * k;
                return i + 1 < parts.Length; // a family has to follow
            }
            return false;
        }

        /// <summary>Draws text with the built-in font. With maxWidth, text that is wider is squeezed to fit.</summary>
        public void fillText(string text, double x, double y, double maxWidth = double.NaN)
        {
            if (string.IsNullOrEmpty(text) || !fin(x, y) || !(_fontPx > 0)) return;
            if (!SetPaint(false)) return;
            double hw, ky, sc; FontPen(out hw, out ky, out sc);
            double u = _fontPx / 100 * sc; // one glyph unit in user space
            double width = TextUnits(text, hw) * u, xs = 1;
            if (!double.IsNaN(maxWidth))
            {
                if (!(maxWidth > 0)) return;
                if (width > maxWidth) xs = maxWidth / width;
            }
            double ox = x;
            if (_align == "center") ox = x - width * xs / 2; else if (_align == "right" || _align == "end") ox = x - width * xs;
            double by = y;
            if (_baseline == "top") by = y + ASCENT * _fontPx;
            else if (_baseline == "hanging") by = y + CAP_HEIGHT * _fontPx;
            else if (_baseline == "middle") by = y + (ASCENT - DESCENT) / 2 * _fontPx;
            else if (_baseline == "ideographic" || _baseline == "bottom") by = y - DESCENT * _fontPx;
            double ital = _fontItalic ? 0.2 : 0, devScale = CtmScale() * u, pen = 0;
            BeginEdges();
            for (int i = 0; i < text.Length; i++)
            {
                int gi = GlyphIndex(text[i]);
                // glyph (gx, gy) -> user: x = ox + xs*u*(pen + SIDE + hw + gx + ital*(gy + hw*ky)),  y = by - u*(gy + hw*ky)
                double A = xs * u, Cc = xs * u * ital, E = ox + xs * u * (pen + SIDE + hw + ital * hw * ky), Dd = -u, F = by - u * hw * ky;
                _ema = _a * A; _emc = _a * Cc + _c * Dd; _eme = _a * E + _c * F + _e;
                _emb = _b * A; _emd = _b * Cc + _d * Dd; _emf = _b * E + _d * F + _f;
                DrawGlyph(glyphCmd[gi], hw, ky, devScale);
                pen += glyphW[gi] + 2 * hw + 2 * SIDE;
            }
            _emKy = 1; _emClip = false;
            RasterFill(false);
            Touch();
        }

        static double Num(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        void GlyphPoint(ref int n, double x, double y)
        {
            if (_gp.Length < n * 2 + 2) Array.Resize(ref _gp, _gp.Length * 2);
            _gp[n * 2] = x; _gp[n * 2 + 1] = y; n++;
        }

        void GlyphStroke(ref int n, bool closed, double hw, int capA, int capB, double devScale)
        {
            if (n > 0) StrokePoly(_gp, n, closed, hw, capA, capB, JOIN_MITER, 1.5, devScale);
            n = 0;
        }

        void DrawGlyph(string[] t, double hw, double ky, double devScale)
        {
            double S = 1;
            int capA = CAP_SQUARE, capB = CAP_SQUARE, n = 0, i = 0;
            _emKy = ky; _emClip = false;
            double[] q;
            while (i < t.Length)
            {
                char c = t[i++][0];
                switch (c)
                {
                    case 'M': case 'm': case 'B':
                        GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                        capA = c == 'M' ? CAP_SQUARE : c == 'm' ? CAP_LONG : CAP_BUTT; capB = CAP_SQUARE;
                        GlyphPoint(ref n, Num(t[i]), Num(t[i + 1]) / ky); i += 2;
                        break;
                    case 'L': case 'l': case 'b':
                        capB = c == 'L' ? CAP_SQUARE : c == 'l' ? CAP_LONG : CAP_BUTT;
                        GlyphPoint(ref n, Num(t[i]), Num(t[i + 1]) / ky); i += 2;
                        break;
                    case 'A': case 'a':
                        {
                            double cx = Num(t[i]), cy = Num(t[i + 1]), rx = Num(t[i + 2]), ry = Num(t[i + 3]), a0 = Num(t[i + 4]) * SM.PI / 180, a1 = Num(t[i + 5]) * SM.PI / 180;
                            i += 6;
                            if (n == 0) capA = CAP_SQUARE;
                            capB = c == 'A' ? CAP_SQUARE : CAP_BUTT;
                            int k = (int)SM.Ceiling(SM.Abs(a1 - a0) / ArcStep(SM.Max(rx, ry) * devScale));
                            if (k < 2) k = 2;
                            for (int j = 0; j <= k; j++)
                            {
                                double a = a0 + (a1 - a0) * j / k;
                                GlyphPoint(ref n, cx + rx * SM.Cos(a), (cy + ry * SM.Sin(a)) / ky);
                            }
                        }
                        break;
                    case 'Z':
                        GlyphStroke(ref n, true, hw * S, capA, capB, devScale);
                        capA = capB = CAP_SQUARE;
                        break;
                    case 'D':
                        {
                            GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                            capA = capB = CAP_SQUARE;
                            double x = Num(t[i]), y = Num(t[i + 1]), h = 1.1 * hw * S; i += 2;
                            q = NeedQ(4);
                            q[0] = x - h; q[1] = y - h; q[2] = x + h; q[3] = y - h; q[4] = x + h; q[5] = y + h; q[6] = x - h; q[7] = y + h;
                            EmitPiece(q, 4);
                        }
                        break;
                    case 'P':
                        {
                            GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                            capA = capB = CAP_SQUARE;
                            double x = Num(t[i]), y = Num(t[i + 1]), f = hw * S / 7.3; int cnt = (int)Num(t[i + 2]); i += 3;
                            q = NeedQ(cnt);
                            for (int j = 0; j < cnt; j++) { q[j * 2] = x + Num(t[i]) * f; q[j * 2 + 1] = y + Num(t[i + 1]) * f; i += 2; }
                            EmitPiece(q, cnt);
                        }
                        break;
                    case 'K':
                        GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                        capA = capB = CAP_SQUARE;
                        _emClip = true; _emLo = Num(t[i]) - hw * ky; _emHi = Num(t[i + 1]) + hw * ky; i += 2;
                        break;
                    case 'N':
                        GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                        capA = capB = CAP_SQUARE;
                        _emClip = false;
                        break;
                    case 'S':
                        GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
                        capA = capB = CAP_SQUARE;
                        S = Num(t[i++]);
                        break;
                }
            }
            GlyphStroke(ref n, false, hw * S, capA, capB, devScale);
        }
    }
}
