namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();

		var items = Enumerable.Range(1, 20).Select(i => $"Item {i}").ToList();
		foreach (var collectionView in new CollectionView[] { LegacyCollection, DefaultCollection })
		{
			collectionView.ItemsSource = items;
			collectionView.ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { Padding = new Thickness(8) };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			});
		}

		SetSelectionMode(SelectionMode.Single);
	}

	void OnModeClicked(object? sender, EventArgs e)
	{
		if (sender is Button { Text: { } text } && Enum.TryParse<SelectionMode>(text, out var mode))
		{
			SetSelectionMode(mode);
		}
	}

	void SetSelectionMode(SelectionMode mode)
	{
		LegacyCollection.SelectionMode = mode;
		DefaultCollection.SelectionMode = mode;
		ModeLabel.Text = $"Current SelectionMode: {mode}";
		UpdateSelectionLabel(LegacyCollection, LegacySelectionLabel);
		UpdateSelectionLabel(DefaultCollection, DefaultSelectionLabel);
	}

	void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (ReferenceEquals(sender, LegacyCollection))
			UpdateSelectionLabel(LegacyCollection, LegacySelectionLabel);
		else
			UpdateSelectionLabel(DefaultCollection, DefaultSelectionLabel);
	}

	static void UpdateSelectionLabel(CollectionView collectionView, Label label)
	{
		var selected = collectionView.SelectionMode == SelectionMode.Multiple
			? string.Join(", ", collectionView.SelectedItems)
			: collectionView.SelectedItem?.ToString();

		label.Text = $"Selected: {(string.IsNullOrEmpty(selected) ? "(none)" : selected)}";
	}
}

/// <summary>
/// CollectionView that the sandbox maps to the legacy Items (ListView-based) handler on Windows.
/// </summary>
public class LegacyCollectionView : CollectionView
{
}
