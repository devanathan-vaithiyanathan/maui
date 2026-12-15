using System.Collections;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	int _commandRuns;

	public ICommand ReportClickCommand { get; }
	public IEnumerable Animals { get; }
	public string CommandStatus { get; private set; } = "Command runs: 0";

	public MainPage()
	{
		ReportClickCommand = new Command<string>(source =>
		{
			CommandStatus = $"Command runs: {++_commandRuns} ({source})";
			OnPropertyChanged(nameof(CommandStatus));
			Console.WriteLine($"SANDBOX: {CommandStatus}");
		});

		Animals = new ObservableCollection<AnimalGroup>
		{
			new("Bears", [new("American black bear"), new("Asian black bear")], ReportClickCommand),
			new("Monkeys", [new("Baboon"), new("Capuchin monkey"), new("Blue monkey")], ReportClickCommand),
		};

		InitializeComponent();
		BindingContext = this;
	}

	private void CollectionView_SelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		DisplayAlertAsync("Selection Changed", $"Selected items: {e.CurrentSelection.Count}", "OK");
	}
}

internal sealed record Animal(string Name);

internal sealed class AnimalGroup(string name, IEnumerable<Animal> animals, ICommand reportClickCommand)
	: ObservableCollection<Animal>(animals)
{
	public string Name { get; } = name;
	public ICommand ReportClickCommand { get; } = reportClickCommand;
}
