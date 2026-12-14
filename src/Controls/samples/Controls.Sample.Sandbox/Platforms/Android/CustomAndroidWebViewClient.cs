using Android.Net.Http;
using Android.Webkit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;

namespace Maui.Controls.Sample.Platform;

// Custom client from https://github.com/dotnet/maui/issues/29835.
// None of these overrides are invoked for a BlazorWebView.
public class CustomAndroidWebViewClient : MauiWebViewClient
{
	public CustomAndroidWebViewClient(WebViewHandler handler) : base(handler)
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

		if (view is not null && url.StartsWith("baiduboxapp://", StringComparison.OrdinalIgnoreCase))
		{
			view.LoadUrl(url);
			return true;
		}

		return base.ShouldOverrideUrlLoading(view, request);
	}

	public override void OnReceivedSslError(global::Android.Webkit.WebView? view, SslErrorHandler? handler, SslError? error)
	{
		Log($"OnReceivedSslError: {error?.Url}");
		handler?.Proceed();
	}

	static void Log(string message) =>
		global::Android.Util.Log.Info("Issue29835", $"[Issue29835] CustomAndroidWebViewClient.{message}");
}
