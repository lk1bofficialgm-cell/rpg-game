// JavaScript look-alikes, so game code ported from the TypeScript web version reads almost the same.
// Pure C# (no UnityEngine here): storage and time are plugged in by the Unity side at start-up.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Embervale
{
    /// <summary>JS Math. Inside namespace Embervale the name `Math` means this class, not System.Math.</summary>
    public static class Math
    {
        public const double PI = System.Math.PI;
        public const double E = System.Math.E;
        public const double SQRT2 = 1.4142135623730951;
        static Random rng = new Random();
        public static void seed(int s) { rng = new Random(s); }
        public static double random() { return rng.NextDouble(); }
        public static double sin(double a) { return System.Math.Sin(a); }
        public static double cos(double a) { return System.Math.Cos(a); }
        public static double tan(double a) { return System.Math.Tan(a); }
        public static double asin(double a) { return System.Math.Asin(a); }
        public static double acos(double a) { return System.Math.Acos(a); }
        public static double atan(double a) { return System.Math.Atan(a); }
        public static double atan2(double y, double x) { return System.Math.Atan2(y, x); }
        public static double sqrt(double a) { return System.Math.Sqrt(a); }
        public static double cbrt(double a) { return a < 0 ? -System.Math.Pow(-a, 1.0 / 3.0) : System.Math.Pow(a, 1.0 / 3.0); }
        public static double abs(double a) { return System.Math.Abs(a); }
        public static double floor(double a) { return System.Math.Floor(a); }
        public static double ceil(double a) { return System.Math.Ceiling(a); }
        /// <summary>JS rounding: halves go up (Math.round(-0.5) is -0, Math.round(2.5) is 3).</summary>
        public static double round(double a) { return System.Math.Floor(a + 0.5); }
        public static double trunc(double a) { return System.Math.Truncate(a); }
        public static double sign(double a) { return a > 0 ? 1 : a < 0 ? -1 : 0; }
        public static double pow(double a, double b) { return System.Math.Pow(a, b); }
        public static double exp(double a) { return System.Math.Exp(a); }
        public static double log(double a) { return System.Math.Log(a); }
        public static double log2(double a) { return System.Math.Log(a, 2); }
        public static double log10(double a) { return System.Math.Log10(a); }
        public static double min(double a, double b) { return a < b ? a : b; }
        public static double max(double a, double b) { return a > b ? a : b; }
        public static double min(double a, double b, double c) { return min(min(a, b), c); }
        public static double max(double a, double b, double c) { return max(max(a, b), c); }
        public static double min(params double[] v) { double m = double.PositiveInfinity; foreach (var x in v) if (x < m) m = x; return m; }
        public static double max(params double[] v) { double m = double.NegativeInfinity; foreach (var x in v) if (x > m) m = x; return m; }
        public static double min(IEnumerable<double> v) { double m = double.PositiveInfinity; foreach (var x in v) if (x < m) m = x; return m; }
        public static double max(IEnumerable<double> v) { double m = double.NegativeInfinity; foreach (var x in v) if (x > m) m = x; return m; }
        /// <summary>Like V8's Math.hypot: scale by the largest value, Kahan summation, so results match the browser to the last bit.</summary>
        public static double hypot(double a, double b)
        {
            a = System.Math.Abs(a); b = System.Math.Abs(b);
            double max = a > b ? a : b;
            if (double.IsPositiveInfinity(max)) return max;
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            if (max == 0) return 0;
            double sum = 0, comp = 0;
            { double n = a / max; double summand = n * n - comp; double pre = sum + summand; comp = (pre - sum) - summand; sum = pre; }
            { double n = b / max; double summand = n * n - comp; double pre = sum + summand; comp = (pre - sum) - summand; sum = pre; }
            return System.Math.Sqrt(sum) * max;
        }
        public static double hypot(double a, double b, double c) { return System.Math.Sqrt(a * a + b * b + c * c); }
        public static int imul(int a, int b) { return unchecked(a * b); }
        public static double fround(double a) { return (float)a; }
    }

    /// <summary>Small helpers that stand in for common JS idioms.</summary>
    public static class JS
    {
        /// <summary>Whole-number floor, for array indexes: arr[JS.i(x)] is arr[Math.floor(x)].</summary>
        public static int i(double v) { return (int)System.Math.Floor(v); }
        /// <summary>JS `%` on numbers (keeps the sign of the left side, like C# on doubles).</summary>
        public static double mod(double a, double b) { return a % b; }
        /// <summary>JS `>>> 0`: to unsigned 32-bit.</summary>
        public static uint u32(double v) { return unchecked((uint)(long)v); }
        /// <summary>JS `| 0`: to signed 32-bit.</summary>
        public static int i32(double v) { return unchecked((int)(long)v); }
        public static double clamp(double v, double a, double b) { return v < a ? a : v > b ? b : v; }
        public static double lerp(double a, double b, double t) { return a + (b - a) * t; }
        /// <summary>JS number to text: whole numbers print without ".0".</summary>
        public static string str(double v)
        {
            // ECMAScript Number::toString: shortest round-trip digits, plain notation from 1e-6 up to 1e21, "1e-7" / "1.5e+21" outside
            if (double.IsNaN(v)) return "NaN";
            if (double.IsPositiveInfinity(v)) return "Infinity";
            if (double.IsNegativeInfinity(v)) return "-Infinity";
            if (v == 0) return "0";
            if (v == System.Math.Floor(v) && System.Math.Abs(v) < 1e15) return ((long)v).ToString(CultureInfo.InvariantCulture);
            // shortest digits that round-trip
            string shortest = System.Math.Abs(v).ToString("R", CultureInfo.InvariantCulture);
            string digits; int exp;
            int ei = shortest.IndexOfAny(new[] { 'E', 'e' });
            string mant = ei >= 0 ? shortest.Substring(0, ei) : shortest;
            int e10 = ei >= 0 ? int.Parse(shortest.Substring(ei + 1), CultureInfo.InvariantCulture) : 0;
            int dot = mant.IndexOf('.');
            string intPart = dot >= 0 ? mant.Substring(0, dot) : mant, frac = dot >= 0 ? mant.Substring(dot + 1) : "";
            digits = (intPart + frac).TrimStart('0');
            int lead = (intPart + frac).Length - (intPart + frac).TrimStart('0').Length;
            exp = intPart.Length + e10 - lead; // value = 0.digits * 10^exp
            digits = digits.TrimEnd('0');
            if (digits.Length == 0) return "0";
            int k = digits.Length, n = exp;
            var sb = new StringBuilder();
            if (v < 0) sb.Append('-');
            if (k <= n && n <= 21) { sb.Append(digits).Append('0', n - k); }
            else if (0 < n && n <= 21) { sb.Append(digits, 0, n).Append('.').Append(digits, n, k - n); }
            else if (-6 < n && n <= 0) { sb.Append("0.").Append('0', -n).Append(digits); }
            else
            {
                int e = n - 1;
                sb.Append(digits[0]);
                if (k > 1) sb.Append('.').Append(digits, 1, k - 1);
                sb.Append('e').Append(e >= 0 ? "+" : "-").Append(System.Math.Abs(e).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
        public static string toFixed(double v, int digits) { return v.ToString("F" + digits, CultureInfo.InvariantCulture); }
        public static double parseFloat(string s)
        {
            double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
        }
        public static double Number(string s) { return string.IsNullOrWhiteSpace(s) ? 0 : parseFloat(s.Trim()); }
        public static int parseInt(string s, int radix = 10)
        {
            try { return Convert.ToInt32(s.Trim(), radix); } catch { return 0; }
        }
        public static string padStart(string s, int len, char c) { return s.PadLeft(len, c); }
        /// <summary>Shuffle in place (stands in for `arr.sort(() => Math.random() - 0.5)`).</summary>
        public static void shuffle<T>(IList<T> list)
        {
            for (int n = list.Count - 1; n > 0; n--) { int k = (int)(Math.random() * (n + 1)); T t = list[n]; list[n] = list[k]; list[k] = t; }
        }
        public static T pick<T>(IList<T> list) { return list[(int)(Math.random() * list.Count)]; }
        /// <summary>Seconds since start-up, like performance.now() / 1000. Set by the platform.</summary>
        public static Func<double> clock = () => Environment.TickCount / 1000.0;
        /// <summary>performance.now(): milliseconds.</summary>
        public static double now() { return clock() * 1000.0; }
        /// <summary>Date.now(): wall-clock milliseconds since 1970-01-01 UTC (whole numbers, like JS).</summary>
        public static double dateNow() { return (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        public static Action<string> log = (s) => Console.WriteLine(s);
        public static Action<string> warn = (s) => Console.WriteLine("WARN " + s);
    }

    /// <summary>window.localStorage. The Unity side backs it with PlayerPrefs.</summary>
    public static class localStorage
    {
        public static Func<string, string> backendGet;
        public static Action<string, string> backendSet;
        public static Action<string> backendRemove;
        static readonly Dictionary<string, string> mem = new Dictionary<string, string>();
        /// <summary>Returns null when the key is missing, like the browser.</summary>
        public static string getItem(string key)
        {
            if (backendGet != null) return backendGet(key);
            string v; return mem.TryGetValue(key, out v) ? v : null;
        }
        public static void setItem(string key, string value)
        {
            if (backendSet != null) backendSet(key, value); else mem[key] = value;
        }
        public static void removeItem(string key)
        {
            if (backendRemove != null) backendRemove(key); else mem.Remove(key);
        }
        public static Action backendClear;
        /// <summary>Removes every key (the bot runner starts from a clean slate).</summary>
        public static void clear()
        {
            if (backendClear != null) backendClear(); else mem.Clear();
        }
    }

    /// <summary>
    /// A parsed JSON value that is safe to dig into: missing keys give an "undefined" value instead of throwing.
    ///   J s = JSON.parse(text);  s["gear"][0]["slot"].str   s["hp"].num   s["flags"].has("x")   s.isNull
    /// Build values with J.obj(), J.arr(), and the implicit conversions from double / string / bool.
    /// </summary>
    public sealed class J
    {
        public enum Kind { Undefined, Null, Bool, Number, String, Array, Object }
        public Kind kind;
        double n; string s; bool b;
        public List<J> list; public Dictionary<string, J> map; public List<string> keyOrder;
        public static readonly J undefined = new J { kind = Kind.Undefined };
        public static readonly J nul = new J { kind = Kind.Null };

        public static J obj() { return new J { kind = Kind.Object, map = new Dictionary<string, J>(), keyOrder = new List<string>() }; }
        public static J arr() { return new J { kind = Kind.Array, list = new List<J>() }; }
        public static J arr(IEnumerable<J> items) { var a = arr(); a.list.AddRange(items); return a; }
        public static implicit operator J(double v) { return new J { kind = Kind.Number, n = v }; }
        public static implicit operator J(int v) { return new J { kind = Kind.Number, n = v }; }
        public static implicit operator J(string v) { return v == null ? nul : new J { kind = Kind.String, s = v }; }
        public static implicit operator J(bool v) { return new J { kind = Kind.Bool, b = v }; }

        public bool isUndefined { get { return kind == Kind.Undefined; } }
        public bool isNull { get { return kind == Kind.Null || kind == Kind.Undefined; } }
        public bool isArray { get { return kind == Kind.Array; } }
        public bool isObject { get { return kind == Kind.Object; } }
        public bool isNumber { get { return kind == Kind.Number; } }
        public bool isString { get { return kind == Kind.String; } }
        public bool isBool { get { return kind == Kind.Bool; } }
        /// <summary>JS truthiness.</summary>
        public bool truthy { get { return kind == Kind.Bool ? b : kind == Kind.Number ? (n != 0 && !double.IsNaN(n)) : kind == Kind.String ? s.Length > 0 : kind == Kind.Array || kind == Kind.Object; } }
        public double num { get { return kind == Kind.Number ? n : kind == Kind.Bool ? (b ? 1 : 0) : kind == Kind.String ? JS.Number(s) : 0; } }
        public int integer { get { return (int)num; } }
        public string str { get { return kind == Kind.String ? s : kind == Kind.Number ? JS.str(n) : kind == Kind.Bool ? (b ? "true" : "false") : null; } }
        public bool boolean { get { return truthy; } }
        public double numOr(double d) { return kind == Kind.Number ? n : d; }
        public string strOr(string d) { return kind == Kind.String ? s : d; }
        public bool boolOr(bool d) { return kind == Kind.Bool ? b : d; }
        public int Count { get { return kind == Kind.Array ? list.Count : kind == Kind.Object ? map.Count : 0; } }
        public int length { get { return Count; } }

        public J this[string key]
        {
            get { J v; return kind == Kind.Object && map.TryGetValue(key, out v) ? v : undefined; }
            set { if (kind != Kind.Object) throw new InvalidOperationException("not an object"); if (!map.ContainsKey(key)) keyOrder.Add(key); map[key] = value ?? nul; }
        }
        public J this[int index]
        {
            get { return kind == Kind.Array && index >= 0 && index < list.Count ? list[index] : undefined; }
            set { if (kind != Kind.Array) throw new InvalidOperationException("not an array"); while (list.Count <= index) list.Add(nul); list[index] = value ?? nul; }
        }
        public bool has(string key) { return kind == Kind.Object && map.ContainsKey(key); }
        public void remove(string key) { if (kind == Kind.Object && map.Remove(key)) keyOrder.Remove(key); }
        public J push(J v) { if (kind != Kind.Array) throw new InvalidOperationException("not an array"); list.Add(v ?? nul); return this; }
        public J set(string key, J v) { this[key] = v; return this; }
        public IEnumerable<string> keys { get { return kind == Kind.Object ? (IEnumerable<string>)keyOrder : new string[0]; } }
        public IEnumerable<J> items { get { return kind == Kind.Array ? (IEnumerable<J>)list : new J[0]; } }
        public override string ToString() { return JSON.stringify(this); }
    }

    public static class JSON
    {
        /// <summary>Parse JSON text. Bad text gives J.undefined (use JSON.tryParse to tell the difference).</summary>
        public static J parse(string text)
        {
            J v; return tryParse(text, out v) ? v : J.undefined;
        }
        public static bool tryParse(string text, out J value)
        {
            value = J.undefined;
            if (text == null) return false;
            try
            {
                int i = 0;
                value = read(text, ref i);
                ws(text, ref i);
                return i >= text.Length;
            }
            catch { value = J.undefined; return false; }
        }
        static void ws(string t, ref int i) { while (i < t.Length && (t[i] == ' ' || t[i] == '\n' || t[i] == '\r' || t[i] == '\t')) i++; }
        static J read(string t, ref int i)
        {
            ws(t, ref i);
            if (i >= t.Length) throw new FormatException();
            char c = t[i];
            if (c == '{')
            {
                var o = J.obj(); i++;
                ws(t, ref i);
                if (t[i] == '}') { i++; return o; }
                for (;;)
                {
                    ws(t, ref i);
                    string k = readString(t, ref i);
                    ws(t, ref i);
                    if (t[i] != ':') throw new FormatException(); i++;
                    o[k] = read(t, ref i);
                    ws(t, ref i);
                    if (t[i] == ',') { i++; continue; }
                    if (t[i] == '}') { i++; return o; }
                    throw new FormatException();
                }
            }
            if (c == '[')
            {
                var a = J.arr(); i++;
                ws(t, ref i);
                if (t[i] == ']') { i++; return a; }
                for (;;)
                {
                    a.list.Add(read(t, ref i));
                    ws(t, ref i);
                    if (t[i] == ',') { i++; continue; }
                    if (t[i] == ']') { i++; return a; }
                    throw new FormatException();
                }
            }
            if (c == '"') return readString(t, ref i);
            if (string.CompareOrdinal(t, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(t, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(t, i, "null", 0, 4) == 0) { i += 4; return J.nul; }
            int s = i;
            while (i < t.Length && (char.IsDigit(t[i]) || t[i] == '-' || t[i] == '+' || t[i] == '.' || t[i] == 'e' || t[i] == 'E')) i++;
            if (s == i) throw new FormatException();
            return double.Parse(t.Substring(s, i - s), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        static string readString(string t, ref int i)
        {
            if (t[i] != '"') throw new FormatException();
            i++;
            var sb = new StringBuilder();
            for (;;)
            {
                char c = t[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                c = t[i++];
                switch (c)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(t.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
        public static string stringify(J v)
        {
            var sb = new StringBuilder();
            write(v ?? J.nul, sb);
            return sb.ToString();
        }
        public static string quote(string s)
        {
            var sb = new StringBuilder();
            writeString(s, sb);
            return sb.ToString();
        }
        static void writeString(string s, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
        static void write(J v, StringBuilder sb)
        {
            switch (v.kind)
            {
                case J.Kind.Undefined: case J.Kind.Null: sb.Append("null"); break;
                case J.Kind.Bool: sb.Append(v.boolean ? "true" : "false"); break;
                case J.Kind.Number: { double n = v.num; sb.Append(double.IsNaN(n) || double.IsInfinity(n) ? "null" : JS.str(n)); break; }
                case J.Kind.String: writeString(v.str, sb); break;
                case J.Kind.Array:
                    sb.Append('[');
                    for (int k = 0; k < v.list.Count; k++) { if (k > 0) sb.Append(','); write(v.list[k], sb); }
                    sb.Append(']');
                    break;
                case J.Kind.Object:
                    sb.Append('{');
                    bool first = true;
                    foreach (var key in v.keyOrder)
                    {
                        var item = v.map[key];
                        if (item.kind == J.Kind.Undefined) continue;
                        if (!first) sb.Append(',');
                        first = false;
                        writeString(key, sb); sb.Append(':'); write(item, sb);
                    }
                    sb.Append('}');
                    break;
            }
        }
    }
}
