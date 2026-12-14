using Android.Net.Http;
using Android.Webkit;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Maui.Controls.Sample.Platform;

public class CustomBlazorWebViewHandler : BlazorWebViewHandler
{
	protected override WebKitWebViewClient CreateWebViewClient() => new CustomAndroidWebViewClient(this);
}

class CustomAndroidWebViewClient : WebKitWebViewClient
{
	public CustomAndroidWebViewClient(BlazorWebViewHandler handler) : base(handler)
	{
		Log("Constructed");
	}

	public override WebResourceResponse? ShouldInterceptRequest(global::Android.Webkit.WebView? view, IWebResourceRequest? request)
	{
		Log($"ShouldInterceptRequest: {request?.Url}");
		return base.ShouldInterceptRequest(view, request);
	}

	public override bool ShouldOverrideUrlLoading(global::Android.Webkit.WebView? view, IWebResourceRequest? request)
	{
		var url = request?.Url?.ToString() ?? string.Empty;
		Log($"ShouldOverrideUrlLoading: {url}");

		if (url.StartsWith("baiduboxapp://", StringComparison.OrdinalIgnoreCase))
			return true;

		return base.ShouldOverrideUrlLoading(view, request);
	}

	public override void OnReceivedSslError(global::Android.Webkit.WebView? view, SslErrorHandler? handler, SslError? error)
	{
		Log($"OnReceivedSslError: {error?.Url}");
		base.OnReceivedSslError(view, handler, error);
	}

	static void Log(string message) =>
		global::Android.Util.Log.Info("Issue29835", $"[Issue29835] CustomAndroidWebViewClient.{message}");
}
