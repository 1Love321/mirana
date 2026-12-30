using System.Numerics;
using GameAtlas.App.Services;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #458: what's behind a logo, from the logo's own alpha: a soft light glow when it's too dark to read on the backdrop
/// (<see cref="GameAtlas.Core.Art.LogoGlow"/>), else the dark shadow (#22) where there is one. Static; the host lies behind
/// the image, at the same place. The shape comes from the logo's file: the image's own alpha mask, taken before a logo had
/// loaded, stayed empty.
/// </summary>
internal sealed class LogoLight
{
    // White, close to far: blur radius, opacity.
    private static readonly (float Blur, byte Alpha)[] Glow = [(4, 0xF2), (16, 0xBF), (56, 0x8C)];

    private readonly Image _image;
    private readonly List<SpriteVisual> _light = [];
    private LoadedImageSurface? _surface;
    private int _run;
    private SpriteVisual? _dark;
    private readonly bool _shadow;
    private bool _on;

    public LogoLight(FrameworkElement host, Image image, bool shadow)
    {
        _image = image;
        _shadow = shadow;
        void Attach()
        {
            if (_light.Count > 0) return;
            try
            {
                var c = ElementCompositionPreview.GetElementVisual(host).Compositor;
                var all = c.CreateContainerVisual();
                SpriteVisual Add(float blur, Vector3 offset, Color color)
                {
                    var drop = c.CreateDropShadow();
                    (drop.BlurRadius, drop.Offset, drop.Color) = (blur, offset, color);
                    var sprite = c.CreateSpriteVisual();
                    sprite.Shadow = drop;
                    sprite.Size = new Vector2((float)image.ActualWidth, (float)image.ActualHeight);
                    all.Children.InsertAtTop(sprite);
                    return sprite;
                }
                foreach (var (blur, alpha) in Glow.Reverse()) _light.Add(Add(blur, Vector3.Zero, Color.FromArgb(alpha, 255, 255, 255)));
                if (shadow) _dark = Add(18, new Vector3(0, 3, 0), Color.FromArgb(0xB3, 0, 0, 0));
                ElementCompositionPreview.SetElementChildVisual(host, all);
                Mask();
            }
            catch (Exception ex) { CrashLog.Write("Logo light", ex); } // cosmetic only
        }
        image.SizeChanged += (_, _) => Size();
        if (host.IsLoaded) Attach();
        else host.Loaded += (_, _) => Attach();
    }

    /// <summary>Takes the logo's shape and turns the glow on or off. Awaited before the logo shows, so nothing changes in sight.</summary>
    public async Task SetAsync(string? source, bool glow)
    {
        var run = ++_run;
        _on = glow;
        var old = _surface;
        _surface = null;
        Show();
        old?.Dispose();
        if (string.IsNullOrEmpty(source) || !glow && !_shadow) return;
        try
        {
            using var stream = await ArtSampler.OpenAsync(source);
            if (run != _run) return;
            var surface = LoadedImageSurface.StartLoadFromStream(stream);
            var loaded = new TaskCompletionSource<bool>();
            surface.LoadCompleted += (_, e) => loaded.TrySetResult(e.Status == LoadedImageSourceLoadStatus.Success);
            var ok = await Task.WhenAny(loaded.Task, Task.Delay(2000)) == loaded.Task && await loaded.Task;
            if (run != _run || !ok)
            {
                surface.Dispose();
                if (!ok) CrashLog.Note("Logo light", "the logo's shape couldn't be read");
                return;
            }
            _surface = surface;
            Mask();
        }
        catch (Exception ex) { CrashLog.Write("Logo light", ex); } // cosmetic only
    }

    private void Mask()
    {
        if (_surface is not null)
            foreach (var s in All)
            {
                var brush = s.Compositor.CreateSurfaceBrush(_surface);
                brush.Stretch = CompositionStretch.Fill;
                ((DropShadow)s.Shadow).Mask = brush;
            }
        Size();
        Show();
    }

    private IEnumerable<SpriteVisual> All => _dark is null ? _light : _light.Append(_dark);

    private void Size()
    {
        foreach (var s in All) s.Size = new Vector2((float)_image.ActualWidth, (float)_image.ActualHeight);
    }

    private void Show()
    {
        foreach (var s in _light) s.IsVisible = _on && _surface is not null;
        if (_dark is not null) _dark.IsVisible = !_on && _surface is not null;
    }
}
