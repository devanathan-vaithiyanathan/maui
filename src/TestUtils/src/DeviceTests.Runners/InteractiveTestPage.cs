#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Xunit;
using Xunit.Runner.Common;
using Xunit.Sdk;
using Xunit.v3;

namespace Microsoft.Maui.TestUtils.DeviceTests.Runners;

sealed class InteractiveTestPage : ContentPage
{
	readonly TestOptions _options;
	readonly SearchBar _search = new() { Placeholder = "Search tests by class or method" };
	readonly CollectionView _tests = new() { SelectionMode = SelectionMode.Single };
	readonly Button _run = new() { Text = "Run selected test", IsEnabled = false };
	readonly Label _status = new() { Text = "Discovering tests..." };
	readonly Label _outcome = new();
	readonly Editor _results = new() { IsReadOnly = true };
	List<ITestCase> _testCases = new();
	bool _discoveryStarted;

	internal InteractiveTestPage(TestOptions options)
	{
		_options = options;
		Title = "Device Tests";
		_tests.ItemTemplate = new DataTemplate(() =>
		{
			var label = new Label { Padding = new Thickness(8) };
			label.SetBinding(Label.TextProperty, Binding.Create(static (ITestCase test) => test.TestCaseDisplayName));
			return label;
		});
		_search.IsEnabled = false;
		_search.TextChanged += (_, _) => FilterTests();
		_tests.SelectionChanged += (_, _) =>
		{
			var selected = _tests.SelectedItem as ITestCase;
			_run.IsEnabled = selected is not null;
			_outcome.Text = string.Empty;
			_outcome.ClearValue(Label.TextColorProperty);
			_results.Text = string.Empty;
			_status.Text = selected is null ? "Select a test to run." : $"Selected: {selected.TestCaseDisplayName}";
		};
		_run.Clicked += async (_, _) => await RunSelectedTestAsync();
		Loaded += async (_, _) =>
		{
			if (_discoveryStarted)
				return;

			_discoveryStarted = true;
			await DiscoverTestsAsync();
		};

		var grid = new Grid
		{
			Padding = new Thickness(12),
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Star),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(new GridLength(160))
			}
		};
		grid.Add(_search, 0, 0);
		grid.Add(_status, 0, 1);
		grid.Add(_tests, 0, 2);
		grid.Add(_run, 0, 3);
		grid.Add(_outcome, 0, 4);
		grid.Add(_results, 0, 5);
		Content = grid;
	}

	async Task DiscoverTestsAsync()
	{
		try
		{
			TestContext.SetForInitialization(null, false, false);
			await using var framework = CreateTestFramework();
			var discoveryOptions = TestFrameworkOptions.ForDiscovery(new TestAssemblyConfiguration());
			// Enumerate theory data only when the selected method runs.
			discoveryOptions.SetPreEnumerateTheories(false);
			var discovered = new ConcurrentBag<ITestCase>();
			await framework.GetDiscoverer(_options.TestAssembly).Find(test =>
			{
				if (!IsExcluded(test))
					discovered.Add(test);
				return new ValueTask<bool>(true);
			}, discoveryOptions);

			_testCases = discovered.OrderBy(test => test.TestCaseDisplayName, StringComparer.OrdinalIgnoreCase).ToList();
			if (_testCases.Count == 0)
				throw new InvalidOperationException("No tests were discovered after applying excluded categories.");

			_search.IsEnabled = true;
			FilterTests();
		}
		catch (Exception exception)
		{
			ShowError("Test discovery failed", exception);
		}
	}

	bool IsExcluded(ITestCase test)
	{
		foreach (var category in _options.SkipCategories)
		{
			var separator = category.IndexOf('=', StringComparison.Ordinal);
			if (separator <= 0)
				throw new InvalidOperationException($"Invalid excluded test category: '{category}'. Expected key=value.");

			if (test.Traits.TryGetValue(category[..separator], out var values)
				&& values.Contains(category[(separator + 1)..], StringComparer.OrdinalIgnoreCase))
				return true;
		}
		return false;
	}

	void FilterTests()
	{
		var query = _search.Text?.Trim() ?? string.Empty;
		var visible = _testCases.Where(test =>
			test.TestCaseDisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
			|| (test.TestClassName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
			|| (test.TestMethodName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
		_tests.SelectedItem = null;
		_tests.ItemsSource = visible;
		_run.IsEnabled = false;
		_status.Text = $"{visible.Count} of {_testCases.Count} tests. Select a test to run.";
	}

	async Task RunSelectedTestAsync()
	{
		if (_tests.SelectedItem is not ITestCase selected)
			return;

		_search.IsEnabled = _tests.IsEnabled = _run.IsEnabled = false;
		_outcome.ClearValue(Label.TextColorProperty);
		_outcome.Text = "Running...";
		_results.Text = string.Empty;
		_status.Text = $"Running: {selected.TestCaseDisplayName}";
		try
		{
			var sink = new ResultSink();
			TestContext.SetForInitialization(sink, false, false);
			await using (var framework = CreateTestFramework())
			{
				var executionOptions = TestFrameworkOptions.ForExecution(new TestAssemblyConfiguration());
				executionOptions.SetParallelMode(ParallelMode.None);
				await framework.GetExecutor(_options.TestAssembly).RunTestCases(new[] { selected }, sink, executionOptions);
			}

			if (sink.Summary is not { } summary)
				throw new InvalidOperationException("The selected test run ended without an assembly completion result.");
			if (summary.TestsTotal == 0)
				throw new InvalidOperationException("The selected test run executed no tests.");

			if (summary.TestsFailed > 0 || !sink.Failures.IsEmpty)
			{
				_outcome.Text = "Failed";
				_outcome.TextColor = Colors.Red;
			}
			else if (summary.TestsSkipped == summary.TestsTotal)
				_outcome.Text = "Skipped";
			else if (summary.TestsNotRun == summary.TestsTotal)
				_outcome.Text = "Not run";
			else if (summary.TestsSkipped > 0 || summary.TestsNotRun > 0)
				_outcome.Text = "Incomplete";
			else
			{
				_outcome.Text = "Passed";
				_outcome.TextColor = Colors.Green;
			}
			_status.Text = $"Total: {summary.TestsTotal}, Failed: {summary.TestsFailed}, Skipped: {summary.TestsSkipped}, Not run: {summary.TestsNotRun}";
			_results.Text = string.Join(Environment.NewLine, sink.Failures);
			if (!sink.Failures.IsEmpty)
				_status.Text += " - see errors below.";
		}
		catch (Exception exception)
		{
			ShowError("Test execution failed", exception);
		}
		finally
		{
			_search.IsEnabled = _tests.IsEnabled = true;
			_run.IsEnabled = _tests.SelectedItem is ITestCase;
		}
	}

	static XunitTestFramework CreateTestFramework()
	{
#if WINDOWS
		return new WindowsUiTestFramework();
#else
		return new XunitTestFramework();
#endif
	}

	void ShowError(string message, Exception exception)
	{
		_outcome.Text = "Failed";
		_outcome.TextColor = Colors.Red;
		_status.Text = message;
		_results.Text = exception.ToString();
		Console.Error.WriteLine(exception);
	}

	sealed class ResultSink : IMessageSink
	{
		internal ITestAssemblyFinished? Summary { get; private set; }
		internal ConcurrentQueue<string> Failures { get; } = new();

		public bool OnMessage(IMessageSinkMessage message)
		{
			if (message is ITestAssemblyFinished finished)
				Summary = finished;

			if (message is IErrorMetadata error)
			{
				var details = string.Join(Environment.NewLine, error.Messages)
					+ Environment.NewLine + string.Join(Environment.NewLine, error.StackTraces);
				Failures.Enqueue(details);
				Console.Error.WriteLine(details);
			}
			return true;
		}
	}
}
