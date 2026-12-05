using System.Runtime.CompilerServices;


namespace Tali.Mobile.Components;

/// <summary>One visible dialog per host; completion happens only after its exit.</summary>
internal sealed class TaliOverlaySession : IDisposable
{
    private static readonly ConditionalWeakTable<Grid, TaliOverlaySession> Active = new();
    private readonly Grid _host;
    private Grid? _overlay;
    private View? _card;
    private Func<Task>? _cancel;
    private Task _entrance = Task.CompletedTask;
    private bool _closing;

    private TaliOverlaySession(Grid host) => _host = host;

    internal static TaliOverlaySession? TryCreate(Grid host)
    {
        if (Active.TryGetValue(host, out _)) return null;
        var session = new TaliOverlaySession(host);
        Active.Add(host, session);
        return session;
    }

    internal static bool Dismiss(Grid host)
    {
        if (!Active.TryGetValue(host, out var session)) return false;
        if (!session._closing && session._cancel is not null) _ = session._cancel();
        return true;
    }

    internal Task OpenAsync(Grid overlay, View card, Func<Task> cancel)
    {
        _overlay = overlay;
        _card = card;
        _cancel = cancel;
        overlay.Opacity = 0;
        card.Opacity = 1;
        card.Scale = 1;
        card.TranslationY = TaliMotion.Enabled ? 8 : 0;
        overlay.IsEnabled = false;
        _host.Add(overlay);
        overlay.ZIndex = 2000;
        _entrance = EnterAsync();
        return _entrance;
    }

    private async Task EnterAsync()
    {
        await TaliMotion.ShowAsync(_overlay!, _card);
        _overlay!.IsEnabled = !_closing;
    }

    internal async Task<bool> CloseAsync()
    {
        if (_closing) return false;
        _closing = true;
        try
        {
            await _entrance;
            if (_overlay is not null)
            {
                _overlay.IsEnabled = false;
                await DismissKeyboardAsync(_overlay);
                await TaliMotion.HideAsync(_overlay, _card);
            }
            return true;
        }
        finally { Dispose(); }
    }

    private static async Task DismissKeyboardAsync(Grid overlay)
    {
#if ANDROID
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        var focused = activity?.CurrentFocus;
        if (focused is not null)
        {
            var input = activity!.GetSystemService(Android.Content.Context.InputMethodService)
                as Android.Views.InputMethods.InputMethodManager;
            input?.HideSoftInputFromWindow(focused.WindowToken, Android.Views.InputMethods.HideSoftInputFlags.None);
            focused.ClearFocus();
        }
        foreach (var view in overlay.GetVisualTreeDescendants().OfType<VisualElement>()) view.Unfocus();
        var decor = activity?.Window?.DecorView;
        // Observe actual IME visibility, not a cosmetic fixed close delay.
        if (decor is not null)
        {
            var deadline = Environment.TickCount64 + 600;
            while (AndroidX.Core.View.ViewCompat.GetRootWindowInsets(decor)?.IsVisible(AndroidX.Core.View.WindowInsetsCompat.Type.Ime()) == true
                && Environment.TickCount64 < deadline)
                await Task.Delay(16);
        }
#else
        await Task.CompletedTask;
#endif
    }

    public void Dispose()
    {
        if (_overlay is not null) _host.Remove(_overlay);
        Active.Remove(_host);
        _cancel = null;
    }
}
