global using Microsoft.Maui;
global using Microsoft.Maui.Controls;
global using Microsoft.Maui.Graphics;

using Tali.Mobile.Models;

namespace Tali.Mobile.Services
{
    // Test-only platform boundaries; production login view and auth transport are linked unchanged.
    public static class SecureStorage
    {
        public static TestSecureStorage Default { get; } = new();
    }

    public sealed class TestSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public bool FailWrites { get; set; }
        public Exception? WriteError { get; set; }
        public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));
        public Task SetAsync(string key, string value)
        {
            if (WriteError is not null) throw WriteError;
            if (FailWrites) throw new InvalidOperationException("Synthetic secure storage failure");
            Values[key] = value;
            return Task.CompletedTask;
        }
        public bool Remove(string key) => Values.Remove(key);
    }

    public sealed class TaliStore
    {
        public TaliState Data { get; } = new();
        public Func<Task> Save { get; set; } = () => Task.CompletedTask;
        public Task LoadAsync() => Task.CompletedTask;
        public Task SaveAsync() => Save();
        public void ConfigureCloudSync(string url, string key, string businessId)
        {
            Data.Config.SupabaseUrl = url;
            Data.Config.SupabaseAnonKey = key;
            Data.Config.NegocioSyncId = businessId;
        }
    }
}

namespace Tali.Mobile.Components
{
    // Dialog animations and Android layout are outside this headless state/transport test.
    public sealed class TaliLoadingView : ContentView
    {
        public TaliLoadingView(string message) => Content = new Label { Text = message };
        public static View Error(string message, Func<Task> retry) => new Label { Text = message };
    }
    internal static class TaliOverlaySession
    {
        internal static bool Dismiss(Grid host) => false;
    }
    internal enum TaliAlertTone { Warning }
    internal static class TaliAlertDialog
    {
        internal static Task ShowAsync(ContentPage page, string title, string message, string cancel, TaliAlertTone tone)
            => Task.CompletedTask;
    }
}

namespace Tali.Mobile
{
    public static class Clipboard
    {
        public static TestClipboard Default { get; } = new();
        public sealed class TestClipboard
        {
            public string? Text { get; private set; }
            public Task SetTextAsync(string text) { Text = text; return Task.CompletedTask; }
        }
    }
    public static class AppInfo
    {
        public static TestAppInfo Current { get; } = new();
        public sealed class TestAppInfo
        {
            public string VersionString => "1.11";
            public string BuildString => "13";
        }
    }
}

namespace Java.Net
{
    public sealed class UnknownHostException : Exception;
}
namespace Javax.Net.Ssl
{
    public sealed class SSLHandshakeException : Exception;
}
