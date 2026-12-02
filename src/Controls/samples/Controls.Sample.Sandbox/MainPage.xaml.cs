using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
		Title = "Windows CV2 repros";

		var menu = new VerticalStackLayout
		{
			Padding = 16,
			Spacing = 8,
			Children =
			{
				new Label
				{
					Text = "Windows CollectionView 2: choose an issue. Each page shows the steps and expected result.",
					TextColor = Colors.Black,
				},
				new Label
				{
					Text = "Run on Windows with the CV2 handler enabled. Some scenarios require a drag or may crash.",
					TextColor = Colors.DarkRed,
				},
				new Label
				{
					Text = "For a CV1 visual comparison, build with UseWindowsCollectionView2Handler=false. Adapter details are CV2-only.",
					TextColor = Colors.Black,
				},
			},
		};

		for (int index = 0; index < CollectionViewReproPage.Scenarios.Length; index++)
		{
			int scenario = index + 1;
			var button = new Button
			{
				AutomationId = $"Cv2Issue{scenario:D2}",
				Text = $"{scenario:D2}. {CollectionViewReproPage.Scenarios[index]}",
			};
			button.Clicked += async (_, _) => await Navigation.PushAsync(new CollectionViewReproPage(scenario));
			menu.Children.Add(button);
		}

		Content = new Grid
		{
			BackgroundColor = Colors.White,
			Children = { new ScrollView { Content = menu } },
		};
	}
}