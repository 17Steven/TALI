namespace Tali.Mobile.Models;

// Keep a selected destination fully visible without resetting a user's scroll position.
public static class NavigationViewport
{
    public static double RevealOffset(double current, double viewport, double content, double left, double width)
    {
        if (viewport <= 0 || content <= 0 || width <= 0) return current;
        var offset = current;
        if (left < current) offset = left;
        else if (left + width > current + viewport) offset = left + width - viewport;
        return Math.Clamp(offset, 0, Math.Max(0, content - viewport));
    }
}
