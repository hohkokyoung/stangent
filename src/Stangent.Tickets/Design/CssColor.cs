using System.Globalization;
using System.Text.RegularExpressions;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429: a CSS colour as sRGB (0–1) with alpha. Hex, <c>rgb()</c>/<c>rgba()</c>, <c>hsl()</c>/<c>hsla()</c>, <c>oklch()</c>
/// and a few names. Enough for swatches, WCAG contrast and grouping near-identical values; not a full CSS Color 4 parser.
/// </summary>
public readonly partial record struct CssColor(double R, double G, double B, double A)
{
    static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = "#ffffff", ["black"] = "#000000", ["red"] = "#ff0000", ["green"] = "#008000", ["blue"] = "#0000ff",
        ["gray"] = "#808080", ["grey"] = "#808080", ["silver"] = "#c0c0c0", ["orange"] = "#ffa500", ["yellow"] = "#ffff00",
        ["transparent"] = "#00000000",
    };

    /// <summary>Every colour literal in <paramref name="text"/> (hex, the functions above), with where it starts.</summary>
    public static IEnumerable<(string Text, int Index)> Literals(string text)
    {
        foreach (Match m in LiteralPattern().Matches(text)) yield return (m.Value, m.Index);
    }

    public static bool TryParse(string text, out CssColor color)
    {
        color = default;
        var s = text.Trim();
        if (Named.TryGetValue(s, out var hex)) s = hex;
        if (s.StartsWith('#'))
        {
            var h = s[1..];
            if (h.Length is 3 or 4) h = string.Concat(h.Select(c => $"{c}{c}"));
            if (h.Length is not (6 or 8) || !h.All(Uri.IsHexDigit)) return false;
            double P(int i) => int.Parse(h.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
            color = new(P(0), P(2), P(4), h.Length == 8 ? P(6) : 1);
            return true;
        }
        var f = Function().Match(s);
        if (!f.Success) return false;
        var name = f.Groups[1].Value.ToLowerInvariant();
        var parts = Regex.Split(f.Groups[2].Value.Trim(), @"[\s,/]+").Where(p => p.Length > 0).ToArray();
        if (parts.Length < 3) return false;
        double Num(string p, double percentOf = 1)
        {
            if (p.EndsWith('%')) return double.Parse(p[..^1], CultureInfo.InvariantCulture) / 100 * percentOf;
            return double.Parse(Regex.Replace(p, "(deg|turn|rad)$", ""), CultureInfo.InvariantCulture);
        }
        double Hue(string p)
        {
            var n = Num(p);
            return p.EndsWith("turn", StringComparison.Ordinal) ? n * 360 : p.EndsWith("rad", StringComparison.Ordinal) && !p.EndsWith("grad", StringComparison.Ordinal) ? n * 180 / Math.PI : n;
        }
        try
        {
            var a = parts.Length > 3 ? Num(parts[3]) : 1;
            switch (name)
            {
                case "rgb" or "rgba":
                    color = new(Num(parts[0], 255) / 255, Num(parts[1], 255) / 255, Num(parts[2], 255) / 255, a);
                    return true;
                case "hsl" or "hsla":
                    color = FromHsl(Hue(parts[0]), Num(parts[1], 1) * (parts[1].EndsWith('%') ? 1 : 0.01), Num(parts[2], 1) * (parts[2].EndsWith('%') ? 1 : 0.01), a);
                    return true;
                case "oklch":
                    color = FromOklch(Num(parts[0]), parts[1].EndsWith('%') ? Num(parts[1]) * 0.4 : Num(parts[1]), Hue(parts[2]), a);
                    return true;
            }
        }
        catch (FormatException) { }
        return false;
    }

    static CssColor FromHsl(double h, double s, double l, double a)
    {
        h = ((h % 360) + 360) % 360 / 360;
        double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        if (s == 0) return new(l, l, l, a);
        var q2 = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p2 = 2 * l - q2;
        return new(Hue(p2, q2, h + 1.0 / 3), Hue(p2, q2, h), Hue(p2, q2, h - 1.0 / 3), a);
    }

    static CssColor FromOklch(double l, double c, double hDeg, double alpha)
    {
        var h = hDeg * Math.PI / 180;
        var (L, a, b) = (l, c * Math.Cos(h), c * Math.Sin(h));
        var l_ = L + 0.3963377774 * a + 0.2158037573 * b;
        var m_ = L - 0.1055613458 * a - 0.0638541728 * b;
        var s_ = L - 0.0894841775 * a - 1.2914855480 * b;
        var (l3, m3, s3) = (l_ * l_ * l_, m_ * m_ * m_, s_ * s_ * s_);
        var r = 4.0767416621 * l3 - 3.3077115913 * m3 + 0.2309699292 * s3;
        var g = -1.2684380046 * l3 + 2.6097574011 * m3 - 0.3413193965 * s3;
        var bl = -0.0041960863 * l3 - 0.7034186147 * m3 + 1.7076147010 * s3;
        return new(Gamma(r), Gamma(g), Gamma(bl), alpha);
    }

    static double Gamma(double x)
    {
        var v = x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
        return Math.Clamp(v, 0, 1);
    }

    static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    /// <summary>The WCAG 2 contrast ratio of two opaque colours (alpha ignored).</summary>
    public static double Contrast(CssColor x, CssColor y)
    {
        var (a, b) = (x.Luminance, y.Luminance);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>OKLab coordinates, for telling near-identical colours apart the way the eye does.</summary>
    public (double L, double A, double B) Oklab
    {
        get
        {
            var (r, g, b) = (Linear(R), Linear(G), Linear(B));
            var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        }
    }

    public static double Distance(CssColor x, CssColor y)
    {
        var (a, b) = (x.Oklab, y.Oklab);
        return Math.Sqrt(Math.Pow(a.L - b.L, 2) + Math.Pow(a.A - b.A, 2) + Math.Pow(a.B - b.B, 2)) + Math.Abs(x.A - y.A);
    }

    public string Hex => A >= 0.999
        ? $"#{To(R)}{To(G)}{To(B)}"
        : $"#{To(R)}{To(G)}{To(B)}{To(A)}";

    static string To(double v) => ((int)Math.Round(Math.Clamp(v, 0, 1) * 255)).ToString("x2");

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b|\b(?:rgba?|hsla?|oklch)\([^)]*\)")]
    private static partial Regex LiteralPattern();

    [GeneratedRegex(@"^(rgba?|hsla?|oklch)\((.*)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex Function();
}
