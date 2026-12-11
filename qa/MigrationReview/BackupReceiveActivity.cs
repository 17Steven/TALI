using Android.App;
using Android.Content;
using Android.OS;

namespace Tali.Mobile;

// QA-only share target. Reads only a file explicitly shared through Android's chooser.
[Activity(Label = "Capturar respaldo local", Exported = true, ExcludeFromRecents = true)]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "*/*")]
public sealed class BackupReceiveActivity : Activity
{
    protected override async void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        try
        {
#pragma warning disable CS0618
            var uri = Intent?.GetParcelableExtra(Android.Content.Intent.ExtraStream) as Android.Net.Uri;
#pragma warning restore CS0618
            if (uri is null || uri.Scheme != "content") throw new InvalidDataException();
            using var input = ContentResolver!.OpenInputStream(uri) ?? throw new InvalidDataException();
            var target = Path.Combine(FilesDir!.AbsolutePath, "received-validation-backup.json");
            await using (var output = File.Create(target)) await input.CopyToAsync(output);
            Android.Util.Log.Info("TALI_MIGRATION_CAPTURE", "Shared validation backup saved locally; no network operation.");
        }
        catch { Android.Util.Log.Error("TALI_MIGRATION_CAPTURE", "Validation backup could not be captured."); }
        finally { Finish(); }
    }
}
