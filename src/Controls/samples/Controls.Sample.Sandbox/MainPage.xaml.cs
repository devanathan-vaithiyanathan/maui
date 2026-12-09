namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	double _temperatureOffset = -1.75;
	int _offGridValueChanges;
	int _offGridDragStarts;
	int _offGridDragCompletions;

	public MainPage()
	{
		BindingContext = this;
		InitializeComponent();

		OffGridSlider.ValueChanged += (_, e) => ReportEvent(OffGridValueEvents,
			FormattableString.Invariant($"ValueChanged #{++_offGridValueChanges}: {e.OldValue:R} to {e.NewValue:R}"));
		OffGridSlider.DragStarted += (_, _) => ReportEvent(OffGridDragEvents,
			FormattableString.Invariant($"DragStarted #{++_offGridDragStarts} at {OffGridSlider.Value:R}"));
		OffGridSlider.DragCompleted += (_, _) => ReportEvent(OffGridDragEvents,
			FormattableString.Invariant($"DragCompleted #{++_offGridDragCompletions} at {OffGridSlider.Value:R} ({_offGridDragStarts} starts)"));
	}

	public double TemperatureOffset
	{
		get => _temperatureOffset;
		set
		{
			if (_temperatureOffset == value)
				return;

			_temperatureOffset = value;
			OnPropertyChanged();
		}
	}

	void OnRequestBelowMidpoint(object? sender, EventArgs e) => OffGridSlider.Value = 9.49;

	void OnRequestMidpoint(object? sender, EventArgs e) => OffGridSlider.Value = 9.5;

	void OnRequestOffsetMidpoint(object? sender, EventArgs e) => TemperatureOffset = -1.75;

	void OnRequestFour(object? sender, EventArgs e) => RuntimeSlider.Value = 4;

	void OnToggleStep(object? sender, EventArgs e)
	{
		if (RuntimeSlider.StepSize.HasValue)
		{
			RuntimeSlider.ClearValue(Slider.StepSizeProperty);
			ToggleStepButton.Text = "Enable step 3";
		}
		else
		{
			RuntimeSlider.StepSize = 3;
			ToggleStepButton.Text = "Clear step";
		}
	}

	void OnToggleMinimum(object? sender, EventArgs e) =>
		RuntimeSlider.Minimum = RuntimeSlider.Minimum == 0 ? 2 : 0;

	static void ReportEvent(Label label, string message)
	{
		label.Text = message;
		Console.WriteLine($"SANDBOX: {message}");
	}
}