#if ANDROID
using Microsoft.AspNetCore.Components.WebView;
#endif

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
#if ANDROID
		blazorWebView.UrlLoading += (_, args) =>
		{
			if (args.Url.Host == "expired.badssl.com")
				args.UrlLoadingStrategy = UrlLoadingStrategy.OpenInWebView;
		};
#endif
	}
}