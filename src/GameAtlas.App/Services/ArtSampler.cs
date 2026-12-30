using GameAtlas.Core.Art;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>
/// Decodes artwork at a tiny size to read its pixels: the backdrop's brightness (readability scrim) and a tile's
/// accent colour (focus glow, #18). Results are cached; failures give null and callers use their defaults.
/// </summary>
public static class ArtSampler
{
    private static readonly Dictionary<string, Color?> Accents = [];

    internal static async Task<IRandomAccessStream> OpenAsync(string source)
    {
        source = await ArtFiles.LocalAsync(source);
        return ArtFiles.IsWeb(source)
            ? await RandomAccessStreamReference.CreateFromUri(new Uri(source)).OpenReadAsync()
            : File.OpenRead(source).AsRandomAccessStream();
    }

    /// <summary>BGRA pixels of the image scaled to <paramref name="width"/> wide, or null if it can't be read.</summary>
    public static async Task<(byte[] Pixels, int Width, int Height)?> SampleAsync(string? source, uint width = 48, bool alpha = false)
    {
        if (string.IsNullOrEmpty(source)) return null;
        try
        {
            using (var stream = await OpenAsync(source))
            {
                var decoder = await BitmapDecoder.CreateAsync(stream);
                var h = Math.Max(1u, (uint)Math.Round(width * (double)decoder.PixelHeight / Math.Max(1, decoder.PixelWidth)));
                var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, alpha ? BitmapAlphaMode.Straight : BitmapAlphaMode.Ignore,
                    new BitmapTransform { ScaledWidth = width, ScaledHeight = h, InterpolationMode = BitmapInterpolationMode.Linear },
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                return (data.DetachPixelData(), (int)width, (int)h);
            }
        }
        catch (Exception) { return null; }
    }

    private static readonly Dictionary<string, ((double, double, double, double)? Bounds, bool Glow)> Logos = [];

    /// <summary>
    /// A logo looked at once: its visible part (fractions of the image), null when there's nothing to trim, and whether
    /// it's too dark for the backdrop (#458).
    /// </summary>
    public static async Task<((double X0, double Y0, double X1, double Y1)? Bounds, bool Glow)> LogoAsync(string? source)
    {
        if (string.IsNullOrEmpty(source)) return (null, false);
        if (Logos.TryGetValue(source, out var known)) return known;
        ((double, double, double, double)?, bool) seen = (null, false);
        if (await SampleAsync(source, LogoGlow.Width, alpha: true) is { } s)
            seen = await Task.Run(() => (Readability.AlphaBounds(s.Pixels, s.Width, s.Height), LogoGlow.Needed(s.Pixels, s.Width, s.Height)));
        Logos[source] = seen;
        return seen;
    }

    /// <summary>The art's accent colour, or null for grey art or art that can't be read.</summary>
    public static async Task<Color?> AccentAsync(string? source)
    {
        if (string.IsNullOrEmpty(source)) return null;
        if (Accents.TryGetValue(source, out var known)) return known;
        Color? accent = null;
        if (await SampleAsync(source, 32) is { } s && Readability.AccentColor(s.Pixels, s.Width, s.Height) is { } c)
            accent = Color.FromArgb(255, c.R, c.G, c.B);
        Accents[source] = accent;
        return accent;
    }
}
