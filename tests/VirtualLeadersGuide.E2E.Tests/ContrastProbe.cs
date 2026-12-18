using Microsoft.Playwright;

namespace VirtualLeadersGuide.E2E.Tests;

/// <summary>Measures how readable an element is, from the colours the browser actually resolved for it.</summary>
/// <remarks>
/// Paints the element's ancestor backgrounds, then its text colour, onto a 1x1 canvas and reads sRGB bytes
/// back: computed values come out as <c>oklch()</c>/<c>color-mix()</c> forms that can't be parsed reliably. The
/// canvas starts magenta so a stack with no opaque background fails loudly rather than reading as black. The
/// element's own <c>opacity</c> is not applied, so assert that separately where it matters.
/// </remarks>
internal static class ContrastProbe
{
    /// <summary>WCAG's minimum contrast ratio for body text.</summary>
    public const double MinTextContrast = 4.5;

    /// <summary>WCAG's minimum contrast ratio for icons and other non-text content.</summary>
    public const double MinIconContrast = 3.0;

    /// <summary>Measures <paramref name="element"/>'s text colour against what is painted behind it.</summary>
    /// <param name="element">A locator matching exactly one element.</param>
    /// <returns>The WCAG contrast ratio, and the background's relative luminance.</returns>
    public static Task<Measurement> MeasureAsync(ILocator element) =>
        element.EvaluateAsync<Measurement>(
            """
            element => {
                const context = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
                const paint = color => { context.fillStyle = color; context.fillRect(0, 0, 1, 1); };
                const luminance = () => {
                    const [r, g, b] = Array.from(context.getImageData(0, 0, 1, 1).data).slice(0, 3)
                        .map(v => v / 255)
                        .map(v => v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4));
                    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
                };
                const layers = [];
                for (let node = element; node; node = node.parentElement) {
                    layers.unshift(getComputedStyle(node).backgroundColor);
                }
                paint('#ff00ff');
                layers.forEach(paint);
                const background = luminance();
                paint(getComputedStyle(element).color);
                const foreground = luminance();
                const contrast = (Math.max(foreground, background) + 0.05) / (Math.min(foreground, background) + 0.05);
                return { contrast, backgroundLuminance: background };
            }
            """);

    /// <summary>One element's readability, as <see cref="MeasureAsync"/> found it.</summary>
    internal sealed class Measurement
    {
        /// <summary>The WCAG contrast ratio between the text colour and the background, from 1 to 21.</summary>
        public double Contrast { get; set; }

        /// <summary>The background's relative luminance, from 0 (black) to 1 (white).</summary>
        public double BackgroundLuminance { get; set; }
    }
}
