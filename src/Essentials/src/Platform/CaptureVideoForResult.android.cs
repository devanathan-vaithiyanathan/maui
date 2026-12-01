#nullable enable
using System;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Provider;
using AndroidX.Activity.Result.Contract;
using Microsoft.Maui.Media;
using AndroidUri = Android.Net.Uri;
using JavaObject = Java.Lang.Object;

namespace Microsoft.Maui.ApplicationModel;

/// <summary>
/// Preserves the camera's returned video URI as well as the result code for capture recovery.
/// </summary>
internal class CaptureVideoForResult : ActivityForResultRequest<CaptureVideoResultContract, CaptureVideoResult>
{
	static readonly Lazy<CaptureVideoForResult> LazyInstance = new(() => new CaptureVideoForResult());

	public static CaptureVideoForResult Instance => LazyInstance.Value;

	CaptureVideoForResult()
	{
	}

	protected override void OnActivityResultForActiveLaunch(CaptureVideoResult result)
		=> result.Completion = RecordActiveResultAsync(result);

	static async Task RecordActiveResultAsync(CaptureVideoResult result)
	{
		var success = result.ResultCode == (int)Result.Ok;
		result.AlreadyInGallery = success && MediaPickerImplementation.IsVideoSavedToGallery(result.Data?.Data);
		await MediaPickerRecoveryManager.RecordVideoCaptureCallbackResultAsync(success, result.Data?.Data).ConfigureAwait(false);
	}

	protected override void OnActivityResultForOrphanedLaunch(CaptureVideoResult result)
		=> MediaPickerRecoveryManager.RecoverOrphanedVideoCaptureResult(
			result.ResultCode == (int)Result.Ok, result.Data?.Data);
}

internal sealed class CaptureVideoResultContract : ActivityResultContract
{
	public override Intent CreateIntent(Context context, JavaObject? input)
	{
		var intent = new Intent(MediaStore.ActionVideoCapture);
		intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);

		if (input is AndroidUri outputUri && !outputUri.Equals(AndroidUri.Empty))
			intent.PutExtra(MediaStore.ExtraOutput, outputUri);

		return intent;
	}

	public override JavaObject ParseResult(int resultCode, Intent? intent)
		=> new CaptureVideoResult(resultCode, intent);
}

internal sealed class CaptureVideoResult(int resultCode, Intent? data) : JavaObject
{
	Task? completion;

	public int ResultCode { get; } = resultCode;

	public Intent? Data { get; } = data;

	public bool AlreadyInGallery { get; set; }

	public Task Completion
	{
		get => completion ?? throw new InvalidOperationException("The video capture callback has not started processing the result.");
		set => completion = value;
	}
}
