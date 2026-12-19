using System;
using System.Collections.Generic;
using ace_run.Models;

namespace ace_run.Services;

/// <summary>Physical pixels. Deliberately not <c>Windows.Graphics.SizeInt32</c> — see <see cref="WindowPlacement"/>.</summary>
public readonly record struct PixelSize(int Width, int Height);

/// <inheritdoc cref="PixelSize"/>
public readonly record struct PixelPoint(int X, int Y);

/// <inheritdoc cref="PixelSize"/>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

/// <summary>Title bar column widths and row height, in DIPs.</summary>
public readonly record struct TitleBarInsets(double Left, double Right, double Height);

/// <summary>
/// Sizing and positioning arithmetic for windows.
/// </summary>
/// <remarks>
/// The values are physical pixels, which is what <c>AppWindow</c> deals in — every XAML
/// dimension is in DIPs, and mixing the two is the bug this whole file exists to make
/// testable. Plain records rather than the <c>Windows.Graphics</c> structs so the logic layer
/// stays free of the projection; the callers convert at the boundary.
/// </remarks>
public static class WindowPlacement
{
    // Default window size, in DIPs. A nav-pane + content silhouette; wide enough for the rail
    // plus a comfortable multi-column tile grid.
    public const int DefaultWidthDip = 1120;
    public const int DefaultHeightDip = 760;
    public const int MinWidthDip = 720;
    public const int MinHeightDip = 480;

    /// <summary>
    /// The two halves of every DIP/pixel conversion the app performs.
    /// </summary>
    /// <remarks>
    /// Hand-written because Windows ships no converter for this. The Win32 DPI surface is all
    /// queries (<c>GetDpiForWindow</c>, <c>GetSystemMetricsForDpi</c>) and per-struct
    /// adjustments; its only conversion entry points, <c>LogicalToPhysicalPointForPerMonitorDPI</c>
    /// and its inverse, take a <c>POINT</c> — a position anchored at a monitor origin, which is
    /// the wrong transform for a width. WinUI exposes the factor (<c>XamlRoot.RasterizationScale</c>)
    /// and nothing that applies it.
    ///
    /// Both directions live here rather than at the call sites so the rounding is defined once:
    /// a window size is converted to DIPs on save and back to pixels on restore, and two
    /// independently-written truncations would lose a pixel per cycle. Rounding round-trips
    /// exactly at every scale Windows offers.
    /// </remarks>
    public static int ToPixels(int dip, double scale) => (int)Math.Round(dip * scale);

    /// <inheritdoc cref="ToPixels"/>
    public static int ToDip(int pixels, double scale) => (int)Math.Round(pixels / scale);

    public static PixelSize MinimumSize(double scale)
        => new(ToPixels(MinWidthDip, scale), ToPixels(MinHeightDip, scale));

    /// <summary>
    /// The size to open at: what was saved if it is usable, otherwise the default, clamped so
    /// it fits the monitor.
    /// </summary>
    /// <remarks>
    /// The clamp is not defensive tidiness. A size saved on a 4K display would otherwise
    /// restore larger than a 1080p screen and put the controls out of reach, with no way back
    /// short of editing the config by hand.
    ///
    /// Both branches resolve to DIPs before the single conversion at the end, which is what
    /// makes the saved size mean the same thing on every display. A file written before the
    /// unit change carries physical pixels under <see cref="WindowState.Width"/> instead; it is
    /// converted with the *current* scale, which is right whenever the user is launching on the
    /// display they last used and no worse than the old behaviour when they are not. It happens
    /// once — the next save writes only the DIP pair.
    /// </remarks>
    public static PixelSize ResolveStartupSize(WindowState? saved, double scale, PixelSize workArea)
    {
        var widthDip = PickDip(saved?.WidthDip ?? 0, saved?.Width ?? 0, DefaultWidthDip, scale);
        var heightDip = PickDip(saved?.HeightDip ?? 0, saved?.Height ?? 0, DefaultHeightDip, scale);

        return new PixelSize(
            Math.Min(ToPixels(widthDip, scale), workArea.Width),
            Math.Min(ToPixels(heightDip, scale), workArea.Height));

        static int PickDip(int dip, int legacyPixels, int fallbackDip, double scale)
            => dip > 0 ? dip
             : legacyPixels > 0 ? ToDip(legacyPixels, scale)
             : fallbackDip;
    }

    /// <summary>
    /// The size to persist when the window closes, in DIPs — or null to leave the saved one as
    /// it is.
    /// </summary>
    /// <param name="live">What <c>AppWindow.Size</c> reports right now.</param>
    /// <param name="normal">
    /// The size the window has in its restored state — <c>GetWindowPlacement</c>'s
    /// <c>rcNormalPosition</c> — or null when it could not be read.
    /// </param>
    /// <param name="restored">
    /// Whether the window is in its restored state, neither minimized nor maximized.
    /// </param>
    /// <remarks>
    /// The live size is only the user's size in the restored state. Minimized, it is the
    /// taskbar stub — 160×28 DIP, which is what a minimized close used to write, and which the
    /// next launch could only clamp back up to the minimum. Maximized, it is the work area plus
    /// the resize border hanging off-screen: a size the user never chose, and one that hides
    /// the size they did choose to come back to. Both states keep that chosen size in
    /// <paramref name="normal"/>, so that is what gets stored.
    ///
    /// <paramref name="normal"/> rather than skipping the save. The size is only written on
    /// close, so skipping would also drop any resize made earlier in the same session, and a
    /// first session would leave nothing saved at all. If it cannot be read, skipping is the
    /// fallback — the previous save is a size the user chose, the live one is not.
    ///
    /// The restored state keeps using <paramref name="live"/>, as before. The two can differ
    /// there — Windows keeps a snapped window's pre-snap rect as its normal one — and this
    /// change is about the states where the live size was plainly wrong, not about that one.
    ///
    /// Only the size is taken from <c>rcNormalPosition</c>; its origin is in workspace
    /// coordinates, which shifts the position and leaves the width and height alone. It is in
    /// the same physical pixels as <c>AppWindow.Size</c> for a per-monitor-aware window.
    /// </remarks>
    public static WindowState? ResolveSavedSize(PixelSize live, PixelSize? normal, bool restored, double scale)
    {
        if (scale <= 0) return null;

        var size = restored ? live : normal;
        if (size is not { Width: > 0, Height: > 0 } usable) return null;

        return new WindowState
        {
            WidthDip = ToDip(usable.Width, scale),
            HeightDip = ToDip(usable.Height, scale),
        };
    }

    /// <summary>
    /// Centres <paramref name="size"/> over <paramref name="anchor"/>, then clamps it into
    /// <paramref name="workArea"/>.
    /// </summary>
    /// <remarks>
    /// The inner <c>Math.Max</c> in each clamp guards the case where the window is larger than
    /// the work area: the upper bound would otherwise fall below the lower one and
    /// <see cref="Math.Clamp(int,int,int)"/> would throw. In that case the window is pinned to
    /// the top-left of the work area, which is the only placement that keeps its title bar
    /// reachable.
    /// </remarks>
    public static PixelPoint CenterIn(PixelRect anchor, PixelSize size, PixelRect workArea)
    {
        var x = anchor.X + (anchor.Width - size.Width) / 2;
        var y = anchor.Y + (anchor.Height - size.Height) / 2;

        x = Math.Clamp(x, workArea.X, Math.Max(workArea.X, workArea.X + workArea.Width - size.Width));
        y = Math.Clamp(y, workArea.Y, Math.Max(workArea.Y, workArea.Y + workArea.Height - size.Height));

        return new PixelPoint(x, y);
    }
}

/// <summary>
/// The caption-strip reserve, converted from the physical pixels the OS reports into the DIPs
/// a XAML column is measured in.
/// </summary>
/// <remarks>
/// This division is the entire reason the app draws its own title bar row instead of using
/// WASDK's <c>TitleBar</c> control, which assigns the physical-pixel inset straight into a DIP
/// column and so reserves 216 DIP for a 144 DIP strip at 150% scaling — around 120 DIP of dead
/// title bar that no public property can reach.
/// </remarks>
public static class TitleBarMetrics
{
    /// <summary>The SDK's tall title bar, in DIPs — what PreferredHeightOption.Tall asks for.</summary>
    public const double TallTitleBarHeightDip = 48;

    /// <param name="heightPx">
    /// The caption height in physical pixels. Zero when the OS has not reported one yet, which
    /// falls back to <see cref="TallTitleBarHeightDip"/> — a zero height would collapse the row.
    /// </param>
    /// <remarks>
    /// Both insets are computed, not just the right one: right-to-left layouts and left-handed
    /// caption buttons move the strip to the left, and a right-only reserve would then push the
    /// workspace picker under the close button.
    /// </remarks>
    public static TitleBarInsets ComputeInsets(int leftPx, int rightPx, int heightPx, double scale)
        => new(leftPx / scale,
               rightPx / scale,
               heightPx > 0 ? heightPx / scale : TallTitleBarHeightDip);
}

/// <summary>A realized tile's bounds relative to the grid, in DIPs.</summary>
public readonly record struct TileBounds(double X, double Y, double Width, double Height);

/// <summary>
/// Where a dropped item lands in the grid.
/// </summary>
public static class DropGeometry
{
    /// <summary>
    /// The insertion index for a pointer at (<paramref name="x"/>, <paramref name="y"/>).
    /// </summary>
    /// <param name="count">Items in the collection, realized or not.</param>
    /// <param name="boundsAt">
    /// Bounds of the tile at an index, or null when it is scrolled out and has no container.
    /// Skipping those is safe: the pointer can only be over a realized one. A delegate rather
    /// than a list because this runs on every DragOver.
    /// </param>
    /// <remarks>
    /// Reading order, so the row is decided before the column. The gap between rows belongs to
    /// the row below — it is past the bottom of one and above the top of the next, which is
    /// exactly where the two branches hand over. Falling out of the loop means the pointer is
    /// past the last tile, so the item appends.
    /// </remarks>
    public static int ResolveInsertIndex(double x, double y, int count, Func<int, TileBounds?> boundsAt)
    {
        for (var index = 0; index < count; index++)
        {
            if (boundsAt(index) is not { } tile) continue;

            if (y > tile.Y + tile.Height) continue;
            if (y < tile.Y) return index;

            if (x > tile.X + tile.Width / 2) continue;
            return index;
        }

        return count;
    }
}
