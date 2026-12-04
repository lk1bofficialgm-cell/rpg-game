// three.js Color in C#. Like three.js r152+, the r/g/b held here are LINEAR values:
// hex numbers and CSS strings are read as sRGB and converted on the way in.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using System.Globalization;
using SM = System.Math;

public static partial class THREE
{
    /// <summary>
    /// Anything that can stand for a colour: "#ff8800", "red", "rgb(255,0,0)", 0xff8800, or a Color.
    /// Lets ported code pass strings and numbers wherever three.js takes a ColorRepresentation.
    /// </summary>
    public struct ColorRepresentation
    {
        public string style; public int hex; public Color color; public int kind; // 0 none, 1 style, 2 hex, 3 color
        public bool isSet { get { return kind != 0; } }
        public static implicit operator ColorRepresentation(string s) { return new ColorRepresentation { style = s, kind = s == null ? 0 : 1 }; }
        public static implicit operator ColorRepresentation(int h) { return new ColorRepresentation { hex = h, kind = 2 }; }
        public static implicit operator ColorRepresentation(Color c) { return new ColorRepresentation { color = c, kind = c == null ? 0 : 3 }; }
    }

    public class HSL { public double h, s, l; }

    public class Color
    {
        public double r = 1, g = 1, b = 1;
        public Color() { }
        public Color(double r, double g, double b) { this.r = r; this.g = g; this.b = b; }
        public Color(ColorRepresentation c) { set(c); }
        public Color(string style) { setStyle(style); }
        public Color(int hex) { setHex(hex); }
        public Color(Color c) { copy(c); }

        public static double SRGBToLinear(double c) { return c < 0.04045 ? c * 0.0773993808 : SM.Pow(c * 0.9478672986 + 0.0521327014, 2.4); }
        public static double LinearToSRGB(double c) { return c < 0.0031308 ? c * 12.92 : 1.055 * SM.Pow(c, 0.41666) - 0.055; }

        public Color set(ColorRepresentation c)
        {
            if (c.kind == 1) setStyle(c.style); else if (c.kind == 2) setHex(c.hex); else if (c.kind == 3) copy(c.color);
            return this;
        }
        public Color set(string style) { return setStyle(style); }
        public Color set(int hex) { return setHex(hex); }
        public Color set(Color c) { return copy(c); }
        public Color setScalar(double s) { r = g = b = s; return this; }
        /// <summary>hex is an sRGB colour like 0xff8800.</summary>
        public Color setHex(int hex)
        {
            r = SRGBToLinear(((hex >> 16) & 255) / 255.0); g = SRGBToLinear(((hex >> 8) & 255) / 255.0); b = SRGBToLinear((hex & 255) / 255.0);
            return this;
        }
        /// <summary>Linear values, no conversion (three.js default).</summary>
        public Color setRGB(double r, double g, double b) { this.r = r; this.g = g; this.b = b; return this; }
        /// <summary>sRGB values in 0..1, converted to linear (three.js setRGB(r, g, b, SRGBColorSpace)).</summary>
        public Color setSRGB(double r, double g, double b) { this.r = SRGBToLinear(r); this.g = SRGBToLinear(g); this.b = SRGBToLinear(b); return this; }
        static double hue2rgb(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * 6 * (2.0 / 3 - t);
            return p;
        }
        /// <summary>HSL taken in the working (linear) space, like three.js setHSL with default arguments.</summary>
        public Color setHSL(double h, double s, double l)
        {
            h = MathUtils.euclideanModulo(h, 1); s = MathUtils.clamp(s, 0, 1); l = MathUtils.clamp(l, 0, 1);
            if (s == 0) { r = g = b = l; }
            else
            {
                double p = l <= 0.5 ? l * (1 + s) : l + s - (l * s), q = (2 * l) - p;
                r = hue2rgb(q, p, h + 1.0 / 3); g = hue2rgb(q, p, h); b = hue2rgb(q, p, h - 1.0 / 3);
            }
            return this;
        }
        public Color setStyle(string style)
        {
            if (string.IsNullOrEmpty(style)) return this;
            style = style.Trim();
            if (style[0] == '#')
            {
                string hx = style.Substring(1);
                if (hx.Length == 3 || hx.Length == 4)
                    return setSRGB(Convert.ToInt32(hx.Substring(0, 1), 16) / 15.0, Convert.ToInt32(hx.Substring(1, 1), 16) / 15.0, Convert.ToInt32(hx.Substring(2, 1), 16) / 15.0);
                if (hx.Length >= 6) return setHex(Convert.ToInt32(hx.Substring(0, 6), 16));
                return this;
            }
            int open = style.IndexOf('(');
            if (open > 0 && style.EndsWith(")"))
            {
                string name = style.Substring(0, open).Trim().ToLowerInvariant();
                var parts = style.Substring(open + 1, style.Length - open - 2).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
                if ((name == "rgb" || name == "rgba") && parts.Length >= 3)
                    return setSRGB(comp(parts[0], 255), comp(parts[1], 255), comp(parts[2], 255));
                if ((name == "hsl" || name == "hsla") && parts.Length >= 3)
                {
                    double h = num(parts[0].Replace("deg", "")) / 360.0, s = comp(parts[1], 100), l = comp(parts[2], 100);
                    setHSL(h, s, l); // computed as sRGB, then to linear
                    return setSRGB(r, g, b);
                }
                return this;
            }
            return setColorName(style);
        }
        static double num(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static double comp(string s, double max) { return s.EndsWith("%") ? MathUtils.clamp(num(s.TrimEnd('%')) / 100.0, 0, 1) : MathUtils.clamp(num(s) / max, 0, 1); }
        public Color setColorName(string name)
        {
            int hex; if (NAMES.TryGetValue(name.ToLowerInvariant(), out hex)) setHex(hex);
            return this;
        }
        public Color clone() { return new Color(r, g, b); }
        public Color copy(Color c) { r = c.r; g = c.g; b = c.b; return this; }
        public Color copySRGBToLinear(Color c) { r = SRGBToLinear(c.r); g = SRGBToLinear(c.g); b = SRGBToLinear(c.b); return this; }
        public Color copyLinearToSRGB(Color c) { r = LinearToSRGB(c.r); g = LinearToSRGB(c.g); b = LinearToSRGB(c.b); return this; }
        public Color convertSRGBToLinear() { return copySRGBToLinear(this); }
        public Color convertLinearToSRGB() { return copyLinearToSRGB(this); }
        /// <summary>The sRGB hex number of this colour.</summary>
        public int getHex()
        {
            int R = (int)SM.Floor(MathUtils.clamp(LinearToSRGB(r) * 255, 0, 255) + 0.5), G = (int)SM.Floor(MathUtils.clamp(LinearToSRGB(g) * 255, 0, 255) + 0.5), B = (int)SM.Floor(MathUtils.clamp(LinearToSRGB(b) * 255, 0, 255) + 0.5); // JS Math.round
            return R * 65536 + G * 256 + B;
        }
        public string getHexString() { return getHex().ToString("x6"); }
        public string getStyle()
        {
            int h = getHex();
            return "rgb(" + ((h >> 16) & 255) + "," + ((h >> 8) & 255) + "," + (h & 255) + ")";
        }
        /// <summary>HSL of the working (linear) values, like three.js getHSL with default arguments.</summary>
        public HSL getHSL(HSL target)
        {
            double max = SM.Max(r, SM.Max(g, b)), min = SM.Min(r, SM.Min(g, b));
            double hue = 0, saturation = 0, lightness = (min + max) / 2.0;
            if (min != max)
            {
                double delta = max - min;
                saturation = lightness <= 0.5 ? delta / (max + min) : delta / (2 - max - min);
                if (max == r) hue = (g - b) / delta + (g < b ? 6 : 0);
                else if (max == g) hue = (b - r) / delta + 2;
                else hue = (r - g) / delta + 4;
                hue /= 6;
            }
            target.h = hue; target.s = saturation; target.l = lightness;
            return target;
        }
        public Color offsetHSL(double h, double s, double l)
        {
            var a = getHSL(new HSL());
            return setHSL(a.h + h, a.s + s, a.l + l);
        }
        public Color add(Color c) { r += c.r; g += c.g; b += c.b; return this; }
        public Color addColors(Color a, Color c) { r = a.r + c.r; g = a.g + c.g; b = a.b + c.b; return this; }
        public Color addScalar(double s) { r += s; g += s; b += s; return this; }
        public Color sub(Color c) { r = SM.Max(0, r - c.r); g = SM.Max(0, g - c.g); b = SM.Max(0, b - c.b); return this; }
        public Color multiply(Color c) { r *= c.r; g *= c.g; b *= c.b; return this; }
        public Color multiplyScalar(double s) { r *= s; g *= s; b *= s; return this; }
        public Color lerp(Color c, double alpha) { r += (c.r - r) * alpha; g += (c.g - g) * alpha; b += (c.b - b) * alpha; return this; }
        public Color lerpColors(Color c1, Color c2, double alpha) { r = c1.r + (c2.r - c1.r) * alpha; g = c1.g + (c2.g - c1.g) * alpha; b = c1.b + (c2.b - c1.b) * alpha; return this; }
        public Color lerpHSL(Color c, double alpha)
        {
            var a = getHSL(new HSL()); var bb = c.getHSL(new HSL());
            return setHSL(MathUtils.lerp(a.h, bb.h, alpha), MathUtils.lerp(a.s, bb.s, alpha), MathUtils.lerp(a.l, bb.l, alpha));
        }
        public bool equals(Color c) { return c.r == r && c.g == g && c.b == b; }
        public Color fromArray(double[] a, int o = 0) { r = a[o]; g = a[o + 1]; b = a[o + 2]; return this; }
        public double[] toArray() { return new[] { r, g, b }; }
        public double[] toArray(double[] a, int o = 0) { a[o] = r; a[o + 1] = g; a[o + 2] = b; return a; }
        public Color fromBufferAttribute(BufferAttribute a, int i) { r = a.getX(i); g = a.getY(i); b = a.getZ(i); return this; }
        public override string ToString() { return "#" + getHexString(); }

        static readonly Dictionary<string, int> NAMES = new Dictionary<string, int> {
            { "black", 0x000000 }, { "white", 0xffffff }, { "red", 0xff0000 }, { "green", 0x008000 }, { "lime", 0x00ff00 }, { "blue", 0x0000ff },
            { "yellow", 0xffff00 }, { "cyan", 0x00ffff }, { "aqua", 0x00ffff }, { "magenta", 0xff00ff }, { "fuchsia", 0xff00ff }, { "gray", 0x808080 },
            { "grey", 0x808080 }, { "silver", 0xc0c0c0 }, { "maroon", 0x800000 }, { "olive", 0x808000 }, { "navy", 0x000080 }, { "purple", 0x800080 },
            { "teal", 0x008080 }, { "orange", 0xffa500 }, { "gold", 0xffd700 }, { "pink", 0xffc0cb }, { "brown", 0xa52a2a }, { "crimson", 0xdc143c },
            { "tomato", 0xff6347 }, { "salmon", 0xfa8072 }, { "coral", 0xff7f50 }, { "khaki", 0xf0e68c }, { "indigo", 0x4b0082 }, { "violet", 0xee82ee },
            { "tan", 0xd2b48c }, { "beige", 0xf5f5dc }, { "ivory", 0xfffff0 }, { "skyblue", 0x87ceeb }, { "steelblue", 0x4682b4 }, { "slategray", 0x708090 },
            { "darkgray", 0xa9a9a9 }, { "dimgray", 0x696969 }, { "lightgray", 0xd3d3d3 }, { "darkred", 0x8b0000 }, { "darkgreen", 0x006400 }, { "darkblue", 0x00008b },
            { "firebrick", 0xb22222 }, { "forestgreen", 0x228b22 }, { "royalblue", 0x4169e1 }, { "saddlebrown", 0x8b4513 }, { "sienna", 0xa0522d }, { "peru", 0xcd853f },
            { "wheat", 0xf5deb3 }, { "snow", 0xfffafa }, { "transparent", 0x000000 },
        };
    }
}
