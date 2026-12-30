using System.Numerics;
using GameAtlas.App.Services;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #458: what's behind a logo, from the logo's own alpha: a soft light glow when it's too dark to read on the backdrop
/// (<see cref="GameAtlas.Core.Art.LogoGlow"/>), else the dark shadow (#22) where there is one. Static; the host lies behind
/// the image, at the same place.
/// </summary>
internal sealed class LogoLight
{
    // White, close to far: blur radius, opacity.
    private static readonly (float Blur, byte Alpha)[] Glow = [(4, 0xF2), (16, 0xBF), (56, 0x8C)];

    private readonly List<SpriteVisual> _light = [];
    private SpriteVisual? _dark;
    private bool _on;

    public LogoLight(FrameworkElement host, Image image, bool shadow)
    {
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
                    (drop.BlurRadius, drop.Offset, drop.Color, drop.Mask) = (blur, offset, color, image.GetAlphaMask());
                    var sprite = c.CreateSpriteVisual();
                    sprite.Shadow = drop;
                    sprite.Size = new Vector2((float)image.ActualWidth, (float)image.ActualHeight);
                    all.Children.InsertAtTop(sprite);
                    return sprite;
                }
                foreach (var (blur, alpha) in Glow.Reverse()) _light.Add(Add(blur, Vector3.Zero, Color.FromArgb(alpha, 255, 255, 255)));
                if (shadow) _dark = Add(18, new Vector3(0, 3, 0), Color.FromArgb(0xB3, 0, 0, 0));
                ElementCompositionPreview.SetElementChildVisual(host, all);
                Show();
            }
            catch (Exception ex) { CrashLog.Write("Logo light", ex); } // cosmetic only
        }
        image.SizeChanged += (_, e) =>
        {
            var size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
            foreach (var s in _light) s.Size = size;
            if (_dark is not null) _dark.Size = size;
        };
        if (host.IsLoaded) Attach();
        else host.Loaded += (_, _) => Attach();
    }

    /// <summary>Set before the logo shows, so nothing changes in sight.</summary>
    public bool On { set { _on = value; Show(); } }

    private void Show()
    {
        foreach (var s in _light) s.IsVisible = _on;
        if (_dark is not null) _dark.IsVisible = !_on;
    }
}
