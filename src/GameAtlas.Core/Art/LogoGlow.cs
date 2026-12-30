namespace GameAtlas.Core.Art;

/// <summary>
/// #458: whether a logo is too dark to read on the backdrop. A part is lost when its contrast with what's behind it is
/// under 3:1 and nothing that can be seen is right beside it: a dark edge around bright letters isn't lost, nor are dark
/// letters with a light edge. Of 127 well-known logos, those that can't be read have 43 % and more lost, and those that
/// read well 31 % and less.
/// </summary>
public static class LogoGlow
{
    /// <summary>The width the logo is looked at.</summary>
    public const int Width = 200;
    public const double Lost = 0.37;
    /// <summary>The luminance of the darkened backdrop where the logo sits, at its lightest with ordinary art.</summary>
    private const double Behind = 0.0045;
    private const int Near = 3;

    public static bool Needed(ReadOnlySpan<byte> bgra, int width, int height) => LostShare(bgra, width, height) > Lost;

    /// <summary>The share of the logo's visible pixels that is lost. Pixels as BGRA with straight alpha.</summary>
    public static double LostShare(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) return 0;
        const double least = 3 * (Behind + 0.05) - 0.05;
        var light = new double[width * height];
        var seen = new bool[width * height];
        for (var n = 0; n < light.Length; n++)
        {
            var i = n * 4;
            var a = bgra[i + 3] / 255.0;
            if (a > 0) light[n] = Readability.Luminance(bgra[i + 2], bgra[i + 1], bgra[i]);
            seen[n] = light[n] * a * a + Behind * (1 - a) >= least;
        }
        int solid = 0, lost = 0;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var n = y * width + x;
                if (bgra[n * 4 + 3] < 128) continue;
                solid++;
                if (light[n] < least && !SeenNear(seen, x, y, width, height)) lost++;
            }
        return solid == 0 ? 0 : lost / (double)solid;
    }

    private static bool SeenNear(bool[] seen, int x, int y, int width, int height)
    {
        for (var v = Math.Max(0, y - Near); v <= Math.Min(height - 1, y + Near); v++)
            for (var u = Math.Max(0, x - Near); u <= Math.Min(width - 1, x + Near); u++)
                if (seen[v * width + u]) return true;
        return false;
    }
}
