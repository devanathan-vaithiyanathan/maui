using System.Collections.ObjectModel;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	readonly Label _statusLabel;

	public MainPage()
	{
		InitializeComponent();

		_statusLabel = new Label
		{
			AutomationId = "StatusLabel",
			Text = "Tap a button in the group footer",
			FontSize = 16,
			Margin = new Thickness(10)
		};

		var footerCommand = new Command<AnimalGroup>(group =>
			_statusLabel.Text = $"Footer button tapped: {group?.Name}");

		var headerCommand = new Command<AnimalGroup>(group =>
			_statusLabel.Text = $"Header button tapped: {group?.Name}");

		var itemCommand = new Command<string>(item =>
			_statusLabel.Text = $"Item button tapped: {item}");

		var groups = new ObservableCollection<AnimalGroup>
		{
			new AnimalGroup("Bears", new[] { "Grizzly", "Polar", "Panda" }),
			new AnimalGroup("Cats", new[] { "Lion", "Tiger", "Cheetah" }),
			new AnimalGroup("Dogs", new[] { "Beagle", "Husky", "Poodle" }),
		};

		var collectionView = new CollectionView
		{
			AutomationId = "GroupedCollectionView",
			IsGrouped = true,
			ItemsSource = groups,
			GroupHeaderTemplate = new DataTemplate(() =>
			{
				var label = new Label { FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, nameof(AnimalGroup.Name));

				var button = new Button { Text = "Header Button" };
				button.SetBinding(Button.AutomationIdProperty, new Binding(nameof(AnimalGroup.Name), stringFormat: "HeaderButton_{0}"));
				button.SetBinding(Button.CommandParameterProperty, new Binding("."));
				button.Command = headerCommand;

				return new HorizontalStackLayout
				{
					Spacing = 10,
					Padding = new Thickness(10),
					BackgroundColor = Colors.LightBlue,
					Children = { label, button }
				};
			}),
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, ".");

				var button = new Button { Text = "Item Button" };
				button.SetBinding(Button.CommandParameterProperty, new Binding("."));
				button.Command = itemCommand;

				return new HorizontalStackLayout
				{
					Spacing = 10,
					Padding = new Thickness(20, 5),
					Children = { label, button }
				};
			}),
			GroupFooterTemplate = new DataTemplate(() =>
			{
				var label = new Label { VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, new Binding(nameof(AnimalGroup.Name), stringFormat: "Footer of {0}"));

				var button = new Button { Text = "Footer Button" };
				button.SetBinding(Button.AutomationIdProperty, new Binding(nameof(AnimalGroup.Name), stringFormat: "FooterButton_{0}"));
				button.SetBinding(Button.CommandParameterProperty, new Binding("."));
				button.Command = footerCommand;

				return new HorizontalStackLayout
				{
					Spacing = 10,
					Padding = new Thickness(10),
					BackgroundColor = Colors.LightPink,
					Children = { label, button }
				};
			})
		};

		var grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Star)
			}
		};
		grid.Add(_statusLabel, 0, 0);
		grid.Add(collectionView, 0, 1);

		Content = grid;
	}
}

public class AnimalGroup : ObservableCollection<string>
{
	public string Name { get; }

	public AnimalGroup(string name, IEnumerable<string> animals) : base(animals)
	{
		Name = name;
	}
}
