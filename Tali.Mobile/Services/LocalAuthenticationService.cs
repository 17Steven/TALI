using System.Security.Cryptography;
using System.Runtime.Versioning;

#if ANDROID
using Android.Hardware.Biometrics;
using Android.OS;
using Microsoft.Maui.ApplicationModel;
#endif

namespace Tali.Mobile.Services;

public enum BiometricAuthenticationResult
{
    Succeeded,
    Failed,
    Unavailable
}

public interface ILocalAuthenticationService
{
    Task<bool> HasPinAsync();
    Task SetPinAsync(string pin);
    Task<bool> VerifyPinAsync(string pin);
    Task<BiometricAuthenticationResult> AuthenticateWithBiometricsAsync();
}

public sealed class LocalAuthenticationService : ILocalAuthenticationService
{
    private const string PinKey = "tali.local-login.pin.v1";
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 100_000;

    public async Task<bool> HasPinAsync()
        => !string.IsNullOrWhiteSpace(await SecureStorage.Default.GetAsync(PinKey));

    public async Task SetPinAsync(string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pin);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Hash(pin, salt, Iterations);
        var encoded = string.Join(':', Iterations, Convert.ToBase64String(salt), Convert.ToBase64String(hash));

        await SecureStorage.Default.SetAsync(PinKey, encoded);
    }

    public async Task<bool> VerifyPinAsync(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin)) return false;

        var encoded = await SecureStorage.Default.GetAsync(PinKey);
        if (string.IsNullOrWhiteSpace(encoded)) return false;

        var parts = encoded.Split(':');
        if (parts.Length != 3
            || !int.TryParse(parts[0], out var iterations)
            || iterations < 10_000)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expectedHash = Convert.FromBase64String(parts[2]);
            var actualHash = Hash(pin, salt, iterations);
            return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public Task<BiometricAuthenticationResult> AuthenticateWithBiometricsAsync()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return Task.FromResult(BiometricAuthenticationResult.Unavailable);
        return AuthenticateOnAndroidAsync();
#else
        return Task.FromResult(BiometricAuthenticationResult.Unavailable);
#endif
    }

    private static byte[] Hash(string pin, byte[] salt, int iterations)
        => Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, HashSize);

#if ANDROID
    [SupportedOSPlatform("android28.0")]
    private static Task<BiometricAuthenticationResult> AuthenticateOnAndroidAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(28) || Platform.CurrentActivity is not Android.App.Activity activity)
        {
            return Task.FromResult(BiometricAuthenticationResult.Unavailable);
        }

        var executor = activity.MainExecutor;
        if (executor is null)
        {
            return Task.FromResult(BiometricAuthenticationResult.Unavailable);
        }

        var completion = new TaskCompletionSource<BiometricAuthenticationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var prompt = new BiometricPrompt.Builder(activity)
            .SetTitle("Desbloquear TALI")
            .SetSubtitle("Confirmá tu identidad para refrescar la sesión Supabase")
            .SetNegativeButton("Usar contraseña", executor, new NegativeButtonListener(completion))
            .Build();

        prompt.Authenticate(new CancellationSignal(), executor, new AuthenticationCallback(completion));
        return completion.Task;
    }

    private sealed class NegativeButtonListener(TaskCompletionSource<BiometricAuthenticationResult> completion) : Java.Lang.Object, Android.Content.IDialogInterfaceOnClickListener
    {
        public void OnClick(Android.Content.IDialogInterface? dialog, int which)
            => completion.TrySetResult(BiometricAuthenticationResult.Failed);
    }

    private sealed class AuthenticationCallback(TaskCompletionSource<BiometricAuthenticationResult> completion) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result)
            => completion.TrySetResult(BiometricAuthenticationResult.Succeeded);

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
            => completion.TrySetResult(BiometricAuthenticationResult.Failed);
    }
#endif
}
