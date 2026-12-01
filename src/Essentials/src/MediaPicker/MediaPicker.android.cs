using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Provider;
using AndroidX.Activity;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Essentials;
using Microsoft.Maui.Storage;
using static AndroidX.Activity.Result.Contract.ActivityResultContracts;
using AndroidUri = Android.Net.Uri;

namespace Microsoft.Maui.Media
{
	partial class MediaPickerImplementation : IMediaPicker
	{
		const string MissingComponentActivityMessage =
			"The current Activity must inherit from AndroidX.Activity.ComponentActivity (for example, Microsoft.Maui.MauiAppCompatActivity) and call Microsoft.Maui.ApplicationModel.Platform.Init(Activity, Bundle) in OnCreate.";

		public bool IsCaptureSupported
			=> Application.Context?.PackageManager?.HasSystemFeature(PackageManager.FeatureCameraAny) ?? false;

		internal static Task<string> ProcessPhotoAsync(string imagePath, MediaPickerOptions options)
			=> ProcessImage(imagePath, options);

		// Recovery-sensitive MediaPicker paths must leave the original file intact until the
		// active recovery record has been cleared or promoted, so they opt out of the
		// MAUI-owned input cleanup that ProcessImage otherwise performs.
		internal static Task<string> ProcessPhotoPreservingSourceAsync(string imagePath, PersistedPhotoProcessingOptions options)
			=> ProcessImage(imagePath, options, preserveSource: true);

		internal static PersistedPhotoProcessingOptions GetPhotoProcessingOptions(MediaPickerOptions options)
			=> new(
				options?.MaximumWidth,
				options?.MaximumHeight,
				options?.CompressionQuality ?? 100,
				options?.RotateImage ?? false,
				options?.PreserveMetaData ?? true);

		internal static bool IsPhotoPickerAvailable
			=> PickVisualMedia.InvokeIsPhotoPickerAvailable(Platform.AppContext);

		[Obsolete("Switch to PickPhotoAsync which also allows multiple selections.")]
		public Task<FileResult> PickPhotoAsync(MediaPickerOptions options)
			=> PickAsync(options, true);

		public Task<List<FileResult>> PickPhotosAsync(MediaPickerOptions options)
			=> PickMultipleAsync(options, true);

		[Obsolete("Switch to PickVideosAsync which also allows multiple selections.")]
		public Task<FileResult> PickVideoAsync(MediaPickerOptions options)
			=> PickAsync(options, false);

		public Task<List<FileResult>> PickVideosAsync(MediaPickerOptions options)
			=> PickMultipleAsync(options, false);

		public async Task<FileResult> PickAsync(MediaPickerOptions options, bool photo)
			=> IsPhotoPickerAvailable
				? await PickUsingPhotoPicker(options, photo)
				: await PickUsingIntermediateActivity(options, photo);

		public async Task<List<FileResult>> PickMultipleAsync(MediaPickerOptions options, bool photo)
			=> IsPhotoPickerAvailable
				? await PickMultipleUsingPhotoPicker(options, photo)
				: await PickMultipleUsingIntermediateActivity(options, photo);

		public Task<FileResult> CapturePhotoAsync(MediaPickerOptions options)
			=> CaptureAsync(options, true);

		public Task<FileResult> CaptureVideoAsync(MediaPickerOptions options)
			=> CaptureAsync(options, false);

		public async Task<FileResult> CaptureAsync(MediaPickerOptions options, bool photo)
		{
			if (!IsCaptureSupported)
			{
				throw new FeatureNotSupportedException();
			}

			await Permissions.EnsureGrantedAsync<Permissions.Camera>();
			// Only request storage write permission when saving to gallery on older Android versions
			if (options?.SaveToGallery == true && !OperatingSystem.IsAndroidVersionAtLeast(29))
				await Permissions.EnsureGrantedAsync<Permissions.StorageWrite>();

			var captureIntent = new Intent(photo ? MediaStore.ActionImageCapture : MediaStore.ActionVideoCapture);

			if (!PlatformUtils.IsIntentSupported(captureIntent))
				throw new FeatureNotSupportedException($"Either there was no camera on the device or '{captureIntent.Action}' was not added to the <queries> element in the app's manifest file. See more: https://developer.android.com/about/versions/11/privacy/package-visibility");

			captureIntent.AddFlags(global::Android.Content.ActivityFlags.GrantReadUriPermission);
			captureIntent.AddFlags(global::Android.Content.ActivityFlags.GrantWriteUriPermission);

			try
			{
				var activity = ActivityStateManager.Default.GetCurrentActivity(true);

				string capturePath = null;
				var alreadyInGallery = false;

				var useActivityResultCapture = activity is ComponentActivity;

				if (photo)
				{
					capturePath = useActivityResultCapture
						? await CapturePhotoWithActivityResultAsync((ComponentActivity)activity, options)
						: await ProcessPhotoAsync(await CapturePhotoAsync(captureIntent), options);
				}
				else
				{
					(capturePath, alreadyInGallery) = useActivityResultCapture
						? await CaptureVideoWithActivityResultAsync((ComponentActivity)activity, options)
						: await CaptureVideoAsync(captureIntent, options?.SaveToGallery == true);
				}

				// Save to gallery if requested
				if (capturePath is not null && options?.SaveToGallery == true && !alreadyInGallery)
				{
					await SaveToGalleryAsync(capturePath, photo);
				}

				// Return the file that we just captured
				return capturePath is not null ? new FileResult(capturePath) : null;
			}
			catch (OperationCanceledException)
			{
				return null;
			}
		}

		static async Task<string> CapturePhotoWithActivityResultAsync(ComponentActivity launchingActivity, MediaPickerOptions options)
		{
			var fileName = Guid.NewGuid().ToString("N") + FileExtensions.Jpg;
			var captureFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, fileName);
			var outputUri = FileProvider.GetUriForFile(captureFile);

			var processingOptions = GetPhotoProcessingOptions(options);
			var pendingOperation = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[captureFile.AbsolutePath],
				processingOptions);

			try
			{
				var result = await CapturePhotoForResult.Instance.Launch(launchingActivity, outputUri);

				if (result?.BooleanValue() != true || !MediaPickerRecoveryManager.IsFileAvailable(captureFile.AbsolutePath))
				{
					return null;
				}

				return await ProcessPhotoPreservingSourceAsync(captureFile.AbsolutePath, processingOptions);
			}
			finally
			{
				// The live task completed or failed, so prevent the same capture from being published as recovered later.
				MediaPickerRecoveryManager.ClearActiveOperation(pendingOperation.Id);
			}
		}

		internal static (string Path, AndroidUri Uri) CreateVideoCaptureOutput(bool saveToGallery)
		{
			// A camera-owned result can be published to MediaStore, so require gallery opt-in.
			// Keep app-owned output on Android 12 to avoid pending MediaStore ownership errors.
			if (saveToGallery && (!OperatingSystem.IsAndroidVersionAtLeast(31) || OperatingSystem.IsAndroidVersionAtLeast(33)))
			{
				return (null, AndroidUri.Empty);
			}

			var fileName = Guid.NewGuid().ToString("N") + FileExtensions.Mp4;
			var captureFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, fileName);
			return (captureFile.AbsolutePath, FileProvider.GetUriForFile(captureFile));
		}

		async Task<(string Path, bool AlreadyInGallery)> CaptureVideoWithActivityResultAsync(ComponentActivity launchingActivity, MediaPickerOptions options)
		{
			var (capturePath, outputUri) = CreateVideoCaptureOutput(options?.SaveToGallery == true);
			var pendingOperation = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				RecoveredMediaPickerResultKind.CaptureVideo,
				capturePath is null ? [] : [capturePath],
				PersistedPhotoProcessingOptions.Default);

			try
			{
				var result = await CaptureVideoForResult.Instance.Launch(launchingActivity, outputUri);
				await result.Completion;

				if (result.ResultCode != (int)Result.Ok)
				{
					return (null, false);
				}

				var acceptedPaths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(
					pendingOperation.Id, throwOnMaterializationFailure: true);
				var path = acceptedPaths.FirstOrDefault();
				return (MediaPickerRecoveryManager.IsFileAvailable(path) ? path : null, result.AlreadyInGallery);
			}
			finally
			{
				// The live task completed or failed, so prevent the same capture from being published as recovered later.
				MediaPickerRecoveryManager.ClearActiveOperation(pendingOperation.Id);
			}
		}

		async Task<FileResult> PickUsingIntermediateActivity(MediaPickerOptions options, bool photo)
		{
			var intent = new Intent(Intent.ActionGetContent);
			intent.SetType(photo ? FileMimeTypes.ImageAll : FileMimeTypes.VideoAll);

			var pickerIntent = Intent.CreateChooser(intent, options?.Title);

			if (pickerIntent is null)
			{
				return null;
			}

			try
			{
				string path = null;
				void OnResult(Intent intent)
				{
					// The uri returned is only temporary and only lives as long as the Activity that requested it,
					// so this means that it will always be cleaned up by the time we need it because we are using
					// an intermediate activity.

					path = FileSystemUtils.EnsurePhysicalPath(intent.Data);
				}

				await IntermediateActivity.StartAsync(pickerIntent, PlatformUtils.requestCodeMediaPicker, onResult: OnResult);

				if (path is not null)
				{
					if (photo)
					{
						// Apply rotation and/or compression if needed
						path = await ProcessImage(path, options);
					}

					return new FileResult(path);
				}

				return null;
			}
			catch (OperationCanceledException)
			{
				return null;
			}
		}

		async Task<FileResult> PickUsingPhotoPicker(
			MediaPickerOptions options,
			bool photo,
			RecoveredMediaPickerResultKind? operationKind = null)
		{
			var launchingActivity = ActivityStateManager.Default.GetCurrentActivity(true) as ComponentActivity
				?? throw new InvalidOperationException(MissingComponentActivityMessage);

			var pickVisualMediaRequest = new PickVisualMediaRequest.Builder()
				.SetMediaType(photo ? ActivityResultContracts.PickVisualMedia.ImageOnly.Instance : ActivityResultContracts.PickVisualMedia.VideoOnly.Instance)
				.Build();

			var processingOptions = GetPhotoProcessingOptions(options);
			var pendingOperation = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				operationKind ?? (photo ? RecoveredMediaPickerResultKind.PickPhoto : RecoveredMediaPickerResultKind.PickVideo),
				[],
				processingOptions);

			try
			{
				var androidUri = await PickVisualMediaForResult.Instance.Launch(launchingActivity, pickVisualMediaRequest);

				if (androidUri?.Equals(AndroidUri.Empty) ?? true)
				{
					return null;
				}

				var acceptedPaths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(pendingOperation.Id, throwOnMaterializationFailure: true);
				var path = acceptedPaths.FirstOrDefault() ?? await FileSystemUtils.EnsurePhysicalPathAsync(androidUri);

				if (photo)
				{
					path = await ProcessPhotoPreservingSourceAsync(path, processingOptions);
				}

				return new FileResult(path);
			}
			finally
			{
				// The live task completed or failed, so prevent the same pick from being published as recovered later.
				MediaPickerRecoveryManager.ClearActiveOperation(pendingOperation.Id);
			}
		}

		async Task<List<FileResult>> PickMultipleUsingPhotoPicker(MediaPickerOptions options, bool photo)
		{
			var launchingActivity = ActivityStateManager.Default.GetCurrentActivity(true) as ComponentActivity
				?? throw new InvalidOperationException(MissingComponentActivityMessage);

			// Android has a limitation that you need to use a different request for single and multiple picks.
			// If the selection limit is 1, we can use the single pick method,
			// otherwise we need to use the multiple pick method.
			int selectionLimit = options?.SelectionLimit ?? 1;
			if (selectionLimit == 1)
			{
				var singleResult = await PickUsingPhotoPicker(
					options,
					photo,
					photo ? RecoveredMediaPickerResultKind.PickPhotos : RecoveredMediaPickerResultKind.PickVideos);
				return singleResult is not null ? [singleResult] : [];
			}

			var pickVisualMediaRequestBuilder = new PickVisualMediaRequest.Builder()
				.SetMediaType(photo ? ActivityResultContracts.PickVisualMedia.ImageOnly.Instance : ActivityResultContracts.PickVisualMedia.VideoOnly.Instance);

			// Only set the limit for 2 and up. For single selection (limit == 1) is handled above,
			// and limit == 0 should be treated as unlimited.
			if (selectionLimit >= 2)
			{
				pickVisualMediaRequestBuilder.SetMaxItems(selectionLimit);
			}

			var processingOptions = GetPhotoProcessingOptions(options);
			var pendingOperation = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				photo ? RecoveredMediaPickerResultKind.PickPhotos : RecoveredMediaPickerResultKind.PickVideos,
				[],
				processingOptions);

			try
			{
				var pickVisualMediaRequest = pickVisualMediaRequestBuilder.Build();
				var androidUris = await PickMultipleVisualMediaForResult.Instance.Launch(launchingActivity, pickVisualMediaRequest);

				if (androidUris?.IsEmpty ?? true)
					return [];

				var acceptedPaths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(pendingOperation.Id, throwOnMaterializationFailure: true);

				var resultList = new List<FileResult>();

				foreach (var acceptedPath in acceptedPaths)
				{
					var path = acceptedPath;

					if (photo)
						path = await ProcessPhotoPreservingSourceAsync(path, processingOptions);

					resultList.Add(new FileResult(path));
				}

				return resultList;
			}
			finally
			{
				// The live task completed or failed, so prevent the same pick from being published as recovered later.
				MediaPickerRecoveryManager.ClearActiveOperation(pendingOperation.Id);
			}
		}

		async Task<string> CapturePhotoAsync(Intent captureIntent)
		{
			// Create the temporary file
			var fileName = Guid.NewGuid().ToString("N") + FileExtensions.Jpg;
			var captureFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, fileName);

			// Set up the content:// uri
			AndroidUri outputUri = null;

			void OnCreate(Intent intent)
			{
				// Android requires that using a file provider to get a content:// uri for a file to be called
				// from within the context of the actual activity which may share that uri with another intent
				// it launches.
				outputUri ??= FileProvider.GetUriForFile(captureFile);

				intent.PutExtra(MediaStore.ExtraOutput, outputUri);
			}

			await IntermediateActivity.StartAsync(captureIntent, PlatformUtils.requestCodeMediaCapture, OnCreate);

			return captureFile.AbsolutePath;
		}

		async Task<(string Path, bool AlreadyInGallery)> CaptureVideoAsync(Intent captureIntent, bool saveToGallery)
		{
			var (capturePath, outputUri) = CreateVideoCaptureOutput(saveToGallery);
			if (capturePath is not null)
			{
				void OnCreate(Intent intent)
				{
					intent.PutExtra(MediaStore.ExtraOutput, outputUri);
				}

				await IntermediateActivity.StartAsync(captureIntent, PlatformUtils.requestCodeMediaCapture, OnCreate);

				return (capturePath, false);
			}

			Task<string> copyTask = null;
			var alreadyInGallery = false;

			void OnResult(Intent intent)
			{
				alreadyInGallery = IsVideoSavedToGallery(intent.Data);
				copyTask = CopyCapturedVideoToCacheAsync(intent.Data);
			}

			// Start the capture process
			await IntermediateActivity.StartAsync(captureIntent, PlatformUtils.requestCodeMediaCapture, onResult: OnResult);

			return (copyTask is null ? null : await copyTask, alreadyInGallery);
		}

		internal static async Task<string> CopyCapturedVideoToCacheAsync(AndroidUri uri)
		{
			if (uri is null || uri.Equals(AndroidUri.Empty))
				throw new IOException("The camera did not return a video URI.");

			// Open before the first await: the receiving activity may lose its temporary URI grant.
			using var input = string.Equals(uri.Scheme, FileSystemUtils.UriSchemeFile, StringComparison.OrdinalIgnoreCase)
				? File.OpenRead(FileSystemUtils.EnsurePhysicalPath(uri))
				: Application.Context.ContentResolver.OpenInputStream(uri)
					?? throw new IOException("Unable to open the captured video.");
			var captureFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, Guid.NewGuid().ToString("N") + FileExtensions.Mp4);
			var path = captureFile.AbsolutePath;

			try
			{
				await Task.Run(async () =>
				{
					using var output = File.Create(path);
					await input.CopyToAsync(output).ConfigureAwait(false);
				}).ConfigureAwait(false);

				if (!MediaPickerRecoveryManager.IsFileAvailable(path))
					throw new IOException("The camera returned an empty video.");

				return path;
			}
			catch (Exception copyException)
			{
				try
				{
					File.Delete(path);
				}
				catch (Exception cleanupException)
				{
					throw new System.AggregateException("Unable to copy the captured video and remove the incomplete cache file.", copyException, cleanupException);
				}

				throw;
			}
		}

		internal static bool IsVideoSavedToGallery(AndroidUri uri)
		{
			if (uri is null ||
				!string.Equals(uri.Scheme, FileSystemUtils.UriSchemeContent, StringComparison.OrdinalIgnoreCase) ||
				!string.Equals(uri.Authority, MediaStore.Authority, StringComparison.Ordinal))
				return false;

			var segments = uri.PathSegments;
			if (segments.Count != 4 || segments[0] == "internal" || segments[1] != "video" || segments[2] != "media")
				return false;

			var column = OperatingSystem.IsAndroidVersionAtLeast(29) ? MediaStore.IMediaColumns.IsPending : IBaseColumns.Id;
			using var cursor = Application.Context.ContentResolver.Query(uri, [column], null, null, null)
				?? throw new IOException("Unable to inspect the captured video's gallery entry.");
			if (!cursor.MoveToFirst())
				throw new IOException("The captured video's gallery entry is no longer available.");

			return !OperatingSystem.IsAndroidVersionAtLeast(29) || cursor.GetInt(0) == 0;
		}

		/// <summary>
		/// Saves the captured media file to the device's gallery.
		/// On API 29+, uses MediaStore with scoped storage and IsPending flag. On older versions, copies to public external storage and scans the copied file.
		/// </summary>
		static async Task SaveToGalleryAsync(string filePath, bool isPhoto)
		{
			var context = Application.Context ?? throw new InvalidOperationException("An Android application context is required to save media to the gallery.");
			var fileName = System.IO.Path.GetFileName(filePath);
			var extension = System.IO.Path.GetExtension(filePath)?.ToLowerInvariant();
			var mimeType = GetMimeType(extension, isPhoto);

			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				await SaveToMediaStoreAsync(context, filePath, fileName, mimeType, isPhoto);
				return;
			}

			SaveToExternalStorageAndScan(context, filePath, fileName, mimeType, isPhoto);
		}

		[SupportedOSPlatform("android29.0")]
		static async Task SaveToMediaStoreAsync(Context context, string filePath, string fileName, string mimeType, bool isPhoto)
		{
			var contentResolver = context.ContentResolver ?? throw new InvalidOperationException("An Android content resolver is required to save media to the gallery.");
			var contentValues = new ContentValues();
			contentValues.Put(MediaStore.IMediaColumns.DisplayName, fileName);
			contentValues.Put(MediaStore.IMediaColumns.MimeType, mimeType);
			contentValues.Put(MediaStore.IMediaColumns.RelativePath,
				isPhoto ? global::Android.OS.Environment.DirectoryPictures : global::Android.OS.Environment.DirectoryMovies);
			contentValues.Put(MediaStore.IMediaColumns.IsPending, 1);

			var collection = isPhoto
				? MediaStore.Images.Media.ExternalContentUri
				: MediaStore.Video.Media.ExternalContentUri;

			var insertUri = contentResolver.Insert(collection, contentValues)
				?? throw new IOException("Unable to create a MediaStore entry for the captured media.");

			try
			{
				using (var outputStream = contentResolver.OpenOutputStream(insertUri) ?? throw new IOException("Unable to open the MediaStore entry for writing."))
				using (var inputStream = File.OpenRead(filePath))
				{
					await inputStream.CopyToAsync(outputStream);
				}

				contentValues.Clear();
				contentValues.Put(MediaStore.IMediaColumns.IsPending, 0);

				if (contentResolver.Update(insertUri, contentValues, null, null) == 0)
				{
					throw new IOException("Unable to publish the captured media to the gallery.");
				}
			}
			catch (Exception saveException)
			{
				try
				{
					contentResolver.Delete(insertUri, null, null);
				}
				catch (Exception cleanupException)
				{
					throw new System.AggregateException("Failed to save media to the gallery and clean up the pending MediaStore entry.", saveException, cleanupException);
				}

				throw;
			}
		}

		static void SaveToExternalStorageAndScan(Context context, string filePath, string fileName, string mimeType, bool isPhoto)
		{
			var directory = global::Android.OS.Environment.GetExternalStoragePublicDirectory(
				isPhoto ? global::Android.OS.Environment.DirectoryPictures : global::Android.OS.Environment.DirectoryMovies);

			if (directory?.AbsolutePath is not string directoryPath || string.IsNullOrEmpty(directoryPath))
			{
				throw new IOException("Unable to find the public gallery directory for the captured media.");
			}

			Directory.CreateDirectory(directoryPath);

			var destinationPath = System.IO.Path.Combine(directoryPath, fileName);
			if (!string.Equals(filePath, destinationPath, StringComparison.Ordinal))
			{
				File.Copy(filePath, destinationPath, overwrite: true);
			}

			global::Android.Media.MediaScannerConnection.ScanFile(
				context,
				new[] { destinationPath },
				new[] { mimeType },
				null);
		}

		static string GetMimeType(string extension, bool isPhoto)
		{
			return extension switch
			{
				".jpg" or ".jpeg" => "image/jpeg",
				".png" => "image/png",
				".heic" or ".heif" => "image/heif",
				".webp" => "image/webp",
				".gif" => "image/gif",
				".mp4" => "video/mp4",
				".3gp" => "video/3gpp",
				".mkv" => "video/x-matroska",
				".webm" => "video/webm",
				_ => isPhoto ? "image/jpeg" : "video/mp4",
			};
		}

		async Task<List<FileResult>> PickMultipleUsingIntermediateActivity(MediaPickerOptions options, bool photo)
		{
			var intent = new Intent(Intent.ActionGetContent);
			intent.SetType(photo ? FileMimeTypes.ImageAll : FileMimeTypes.VideoAll);

			if (options is not null)
			{
				intent.PutExtra(Intent.ExtraAllowMultiple, options.SelectionLimit > 1 || options.SelectionLimit == 0);

				// Set a maximum when 2 or more. When the limit is 1 we only allow a single one and 0 should allow unlimited.
				if (options.SelectionLimit >= 2 && OperatingSystem.IsAndroidVersionAtLeast(33))
				{
					intent.PutExtra(MediaStore.ExtraPickImagesMax, options.SelectionLimit);
				}
			}

			var pickerIntent = Intent.CreateChooser(intent, options?.Title);

			if (pickerIntent is null)
			{
				return [];
			}

			try
			{
				var resultList = new List<FileResult>();
				void OnResult(Intent resultIntent)
				{
					// The uri returned is only temporary and only lives as long as the Activity that requested it,
					// so this means that it will always be cleaned up by the time we need it because we are using
					// an intermediate activity.

					if (resultIntent.ClipData is null)
					{
						// Single selection result
						if (resultIntent.Data is not null)
						{
							var path = FileSystemUtils.EnsurePhysicalPath(resultIntent.Data);
							resultList.Add(new FileResult(path));
						}
					}
					else
					{
						for (var i = 0; i < resultIntent.ClipData.ItemCount; i++)
						{
							var uri = resultIntent.ClipData.GetItemAt(i)?.Uri;
							if (uri is not null)
							{
								var path = FileSystemUtils.EnsurePhysicalPath(uri);
								resultList.Add(new FileResult(path));
							}
						}
					}
				}

				await IntermediateActivity.StartAsync(pickerIntent, PlatformUtils.requestCodeMediaPicker, onResult: OnResult);

				// Process images if necessary
				if (photo)
				{
					var tempResultList = resultList.Select(fr => fr.FullPath).ToList();
					resultList.Clear();

					foreach (var path in tempResultList)
					{
						// Apply rotation and/or compression if needed
						var processedPath = await ProcessImage(path, options);

						resultList.Add(new FileResult(processedPath));
					}
				}

				return resultList;
			}
			catch (OperationCanceledException)
			{
				return [];
			}
		}

		internal static Task<string> ProcessImage(string imagePath, MediaPickerOptions options)
			=> ProcessImage(imagePath, GetPhotoProcessingOptions(options));

		internal static async Task<string> ProcessImage(string imagePath, PersistedPhotoProcessingOptions options, bool preserveSource = false)
		{
			if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
				return imagePath;

			var needsRotation = options.RotateImage;
			var needsProcessing = ImageProcessor.IsProcessingNeeded(options.MaximumWidth, options.MaximumHeight, options.CompressionQuality);

			// Nothing to do - return the picked path untouched.
			if (!needsRotation && !needsProcessing)
				return imagePath;

			try
			{
				var inputFileName = System.IO.Path.GetFileName(imagePath);

				// Compose the transforms without mutating the input: rotation and compression are
				// chained through in-memory streams and only the final result is written - once - to
				// a new MAUI-owned cache file (GetTemporaryFile preserves the original filename, see
				// #33258). External/user-owned sources (the gallery original, an SD card, another
				// app's storage) are therefore never deleted or overwritten. If the input was itself
				// a MAUI-owned temporary cache file (a camera capture, or a content:// URI that
				// EnsurePhysicalPath copied into our cache), it is removed after the output is written
				// (below) so we don't leave an orphaned duplicate behind - unless the caller opted
				// into preserving it because a recovery record still points at it.
				Stream currentStream = File.OpenRead(imagePath);
				try
				{
					if (needsRotation)
					{
						var rotatedStream = await ImageProcessor.RotateImageAsync(currentStream, inputFileName);
						currentStream.Dispose();
						currentStream = rotatedStream;
						currentStream.Position = 0;
					}

					if (needsProcessing)
					{
						var processedStream = await ImageProcessor.ProcessImageAsync(
							currentStream,
							options.MaximumWidth,
							options.MaximumHeight,
							options.CompressionQuality,
							inputFileName,
							false, // rotation, if any, has already been applied above
							options.PreserveMetaData);

						if (processedStream is not null)
						{
							currentStream.Dispose();
							currentStream = processedStream;
							currentStream.Position = 0;
						}
					}

					// Preserve the original filename (see #33258), but honor a format change
					// (e.g. PNG -> JPEG) by swapping the extension.
					var outputExtension = ImageProcessor.DetermineOutputExtension(currentStream, options.CompressionQuality, inputFileName);
					var originalExtension = System.IO.Path.GetExtension(inputFileName);
					var outputFileName = inputFileName;
					if (!string.Equals(outputExtension, originalExtension, StringComparison.OrdinalIgnoreCase))
					{
						outputFileName = System.IO.Path.ChangeExtension(inputFileName, outputExtension);
					}

					var outputFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, outputFileName);
					var outputPath = outputFile.AbsolutePath;

					try
					{
						using (var outputStream = File.Create(outputPath))
						{
							currentStream.Position = 0;
							await currentStream.CopyToAsync(outputStream);
						}
					}
					catch
					{
						try
						{ File.Delete(outputPath); }
						catch { }

						throw;
					}

					// The output is now fully written and closed. If the input was a MAUI-owned
					// temporary cache file, delete it so we don't accumulate an orphaned duplicate.
					// External/user-owned sources are never under our cache folder, so they are left
					// untouched. Deleting only after the output is written avoids any data-loss window.
					if (!preserveSource &&
						FileSystemUtils.IsMauiOwnedTemporaryFile(imagePath) &&
						!string.Equals(imagePath, outputPath, StringComparison.Ordinal))
					{
						try
						{ File.Delete(imagePath); }
						catch { }
					}

					return outputPath;
				}
				finally
				{
					currentStream.Dispose();
				}
			}
			catch
			{
				// If processing fails, leave the picked source untouched and return its path.
			}

			return imagePath;
		}
	}
}
