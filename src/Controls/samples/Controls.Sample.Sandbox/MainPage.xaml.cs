namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public List<KeyValuePair<string, KeyValuePairItemModel>> Items { get; } =
	[
		new("first", new KeyValuePairItemModel("First Model")),
		new("second", new KeyValuePairItemModel("Second Model")),
	];

	public MainPage()
	{
		InitializeComponent();
		BindingContext = this;
	}
}

public record KeyValuePairItemModel(string Name);