namespace Tali.Mobile.Components;

/// <summary>Short, coordinated motion that respects the Android animation setting.</summary>
internal static class TaliMotion
{
    internal static bool Enabled
    {
        get
        {
#if ANDROID
            return Android.Provider.Settings.Global.GetFloat(
                Android.App.Application.Context.ContentResolver,
                Android.Provider.Settings.Global.AnimatorDurationScale, 1) > 0;
#else
            return true;
#endif
        }
    }

    internal static async Task ReadyAsync(VisualElement view)
    {
        if (view.IsLoaded && view.Width > 0 && view.Height > 0) return;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs args)
        {
            if (view.IsLoaded && view.Width > 0 && view.Height > 0) ready.TrySetResult();
        }
        view.Loaded += Check;
        view.SizeChanged += Check;
        try
        {
            Check(null, EventArgs.Empty);
            // Bound the layout wait if the page disappears before being measured.
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException) { }
        finally
        {
            view.Loaded -= Check;
            view.SizeChanged -= Check;
        }
    }

    internal static async Task ShowAsync(VisualElement surface, VisualElement? card = null)
    {
        await ReadyAsync(card ?? surface);
        if (Enabled)
            await Task.WhenAll(surface.FadeToAsync(1, 170, Easing.CubicOut),
                (card ?? surface).TranslateToAsync(0, 0, 170, Easing.CubicOut));
        surface.Opacity = 1;
        (card ?? surface).TranslationY = 0;
    }

    internal static async Task HideAsync(VisualElement surface, VisualElement? card = null)
    {
        if (Enabled)
            await Task.WhenAll(surface.FadeToAsync(0, 130, Easing.CubicInOut),
                (card ?? surface).TranslateToAsync(0, 6, 130, Easing.CubicInOut));
        surface.Opacity = 0;
        (card ?? surface).TranslationY = 0;
    }
}
