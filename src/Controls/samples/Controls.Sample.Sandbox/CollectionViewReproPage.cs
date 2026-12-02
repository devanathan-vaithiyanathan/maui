#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample;

internal sealed class CollectionViewReproPage : ContentPage
{
	internal static readonly string[] Scenarios =
	{
		"Remove a null group",
		"Replace a grouped item with null",
		"Indexless add and remove",
		"Move a range of grouped items",
		"Use the same group twice",
		"Adding a group emits Reset",
		"Grouped grid minimum row heights",
		"Initially empty grouped source",
		"Ungrouped enumerable items",
		"Grouped source without an ItemTemplate",
		"Reorder fixed-size collections",
		"Reorder equal items in different groups",
		"Disconnect after a queued scroll",
		"Recycled selection visual state",
		"Null and inactive selection states",
		"Select an item not in the source",
		"MeasureFirstItem after replacing the source",
		"Opacity after disabling and enabling",
		"Replace header and footer views with strings",
		"ScrollTo with enumerable-only groups",
	};

	readonly Label _instructions = new() { TextColor = Colors.Black };
	readonly Label _handler = new() { TextColor = Colors.DarkBlue, FontSize = 12 };
	readonly Label _result = new() { TextColor = Colors.Black, FontSize = 13 };
	readonly HorizontalStackLayout _actions = new() { Spacing = 6 };
	readonly Grid _content = new();

	public CollectionViewReproPage(int scenario)
	{
		if (scenario < 1 || scenario > Scenarios.Length)
			throw new ArgumentOutOfRangeException(nameof(scenario));

		Title = $"{scenario:D2}. {Scenarios[scenario - 1]}";
		var layout = new Grid
		{
			Padding = 12,
			RowSpacing = 6,
			BackgroundColor = Colors.White,
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Star),
			},
		};
		layout.Add(_instructions, 0, 0);
		layout.Add(_handler, 0, 1);
		layout.Add(_actions, 0, 2);
		layout.Add(_result, 0, 3);
		layout.Add(_content, 0, 4);
		Content = layout;

		switch (scenario)
		{
			case 1: NullGroupRemoval(); break;
			case 2: ReplaceWithNull(); break;
			case 3: IndexlessChanges(); break;
			case 4: RangeMove(); break;
			case 5: SharedGroup(); break;
			case 6: GroupReset(); break;
			case 7: GroupedGrid(); break;
			case 8: InitiallyEmptyGroups(); break;
			case 9: EnumerableItems(); break;
			case 10: NoItemTemplate(); break;
			case 11: FixedSizeReorder(); break;
			case 12: EqualItemsReorder(); break;
			case 13: QueuedScrollDisconnect(); break;
			case 14: RecycledSelection(); break;
			case 15: NullAndInactiveSelection(); break;
			case 16: MissingSelectedItem(); break;
			case 17: FirstItemSize(); break;
			case 18: DisabledOpacity(); break;
			case 19: ReplacedHeaderFooter(); break;
			case 20: EnumerableGroupScroll(); break;
		}
	}

	void Show(CollectionView view, string instructions, Action? runOnLoad = null)
	{
		_instructions.Text = instructions;
		_result.Text = "Waiting for the CollectionView to load.";
		_content.Add(view);

		void UpdateHandler()
		{
			string name = view.Handler?.GetType().FullName ?? "(not connected)";
			_handler.Text = $"Handler: {name}";
		}

		view.HandlerChanged += (_, _) => UpdateHandler();
		bool started = false;
		view.Loaded += (_, _) =>
		{
			UpdateHandler();
			if (started)
				return;

			started = true;
			if (!OperatingSystem.IsWindows())
			{
				Report("This scenario must be run on Windows.");
				return;
			}

			if (runOnLoad is null)
			{
				Report("Follow the steps above after the list appears.");
				return;
			}

			if (!Dispatcher.Dispatch(runOnLoad))
				Report("Could not dispatch the scenario on the UI thread.");
		};
	}

	void AddAction(string text, Action action)
	{
		var button = new Button { Text = text, FontSize = 12 };
		button.Clicked += (_, _) =>
		{
			if (!OperatingSystem.IsWindows())
			{
				Report("This scenario must be run on Windows.");
				return;
			}

			action();
		};
		_actions.Children.Add(button);
	}

	void Report(string text)
	{
		_result.Text = text;
		System.Diagnostics.Debug.WriteLine($"SANDBOX: {Title}: {text}");
	}

	void Observe(Action action, Func<string> describe)
	{
		string? failure = null;
		try
		{
			action();
		}
		catch (ArgumentException exception)
		{
			failure = $"{exception.GetType().Name}: {exception.Message}";
		}
		catch (InvalidOperationException exception)
		{
			failure = $"{exception.GetType().Name}: {exception.Message}";
		}
		catch (NotSupportedException exception)
		{
			failure = $"{exception.GetType().Name}: {exception.Message}";
		}

		Report((failure is null ? "" : $"Exception: {failure}\n") + describe());
	}

	void NullGroupRemoval()
	{
		var groups = new ObservableCollection<object?> { new ReproGroup("Group", "A"), null };
		var view = GroupedView(groups);

		void Run()
		{
			if (!groups.Contains(null))
				groups.Add(null);
			Observe(() => groups.Remove(null), () =>
				$"Expected: removing the null group succeeds.\nSource group count: {groups.Count}; adapter: {AdapterItems(view)}");
		}

		AddAction("Repeat", Run);
		Show(view, "A null group is removed automatically. Expected: no exception. CV2 may throw ArgumentNullException.", Run);
	}

	void ReplaceWithNull()
	{
		var group = new ReproGroup("Group", "A", "B");
		var view = GroupedView(new ObservableCollection<object> { group });

		void Run()
		{
			if (group[1] is null)
				group[1] = "B";
			Observe(() => group[1] = null, () =>
				$"Expected adapter: [A, <null>]\nSource: {Describe(group)}; adapter: {AdapterItems(view)}");
		}

		AddAction("Repeat", Run);
		Show(view, "The second item is replaced with null. Expected: the second row and adapter show null.", Run);
	}

	void IndexlessChanges()
	{
		ReproGroup group = new("Group", "A", "B", "C");
		var view = GroupedView(new ObservableCollection<object> { group });

		void Reset()
		{
			group = new ReproGroup("Group", "A", "B", "C");
			view.ItemsSource = new ObservableCollection<object> { group };
		}

		void Add()
		{
			Reset();
			Observe(() => group.InsertWithoutIndex(0, "X"), () =>
				$"Expected adapter: [X, A, B, C]\nSource: {Describe(group)}; adapter: {AdapterItems(view)}");
		}

		void Remove()
		{
			Reset();
			Observe(() => group.RemoveWithoutIndex("B"), () =>
				$"Expected adapter: [A, C]\nSource: {Describe(group)}; adapter: {AdapterItems(view)}");
		}

		AddAction("Indexless add", Add);
		AddAction("Indexless remove", Remove);
		Show(view, "The group sends a collection-change notification without an index. Compare the source and adapter order.", Add);
	}

	void RangeMove()
	{
		ReproGroup group = new("Group", "A", "B", "C", "D", "E", "F");
		var view = GroupedView(new ObservableCollection<object> { group });

		void Run()
		{
			group = new ReproGroup("Group", "A", "B", "C", "D", "E", "F");
			view.ItemsSource = new ObservableCollection<object> { group };
			Observe(() => group.MoveRange(1, 2, 4), () =>
				$"Expected adapter: [A, D, E, F, B, C]\nSource: {Describe(group)}; adapter: {AdapterItems(view)}");
		}

		AddAction("Repeat", Run);
		Show(view, "Move B and C together to the end using one range Move notification.", Run);
	}

	void SharedGroup()
	{
		ReproGroup shared = new("Shared", "A");
		ObservableCollection<object> groups = new() { shared, shared };
		var view = GroupedView(groups);

		void Reset()
		{
			shared = new ReproGroup("Shared", "A");
			groups = new ObservableCollection<object> { shared, shared };
			view.ItemsSource = groups;
		}

		void Add()
		{
			Reset();
			Observe(() => shared.Add("B"), () =>
				$"Expected adapter: [A, B, A, B]\nGroup: {Describe(shared)} (used twice); adapter: {AdapterItems(view)}");
		}

		void RemoveOne()
		{
			Reset();
			Observe(() =>
			{
				groups.RemoveAt(0);
				shared.Add("B");
			}, () => $"Expected adapter: [A, B]\nRemaining group: {Describe(shared)}; adapter: {AdapterItems(view)}");
		}

		AddAction("Add to both", Add);
		AddAction("Remove one", RemoveOne);
		Show(view, "Both groups reference the same collection. Mutating it should update both occurrences; removing one should not unsubscribe the other.", Add);
	}

	void GroupReset()
	{
		var groups = new ObservableCollection<object> { new ReproGroup("First", "A", "B") };
		var view = GroupedView(groups);

		void Run()
		{
			if (!TryGetAdapter(view, out var adapter, out var error))
			{
				groups.Add(new ReproGroup($"Added {groups.Count}", "C"));
				Report($"{error}. A group was added, but its adapter notifications cannot be inspected here.");
				return;
			}

			if (adapter is not INotifyCollectionChanged notifications)
			{
				Report($"Adapter {adapter.GetType().Name} does not expose collection-change notifications.");
				return;
			}

			var events = new List<string>();
			NotifyCollectionChangedEventHandler listener = (_, args) => events.Add(args.Action.ToString());
			notifications.CollectionChanged += listener;
			try
			{
				groups.Add(new ReproGroup($"Added {groups.Count}", "C"));
			}
			finally
			{
				notifications.CollectionChanged -= listener;
			}
			Report($"Expected: incremental Add. Observed adapter events: {(events.Count == 0 ? "(none)" : string.Join(", ", events))}\nAdapter: {AdapterItems(view)}");
		}

		AddAction("Add group", Run);
		Show(view, "Adding a group records the actual adapter notification. A Reset may affect scroll or selection; check those separately on Windows.", Run);
	}

	void GroupedGrid()
	{
		var groups = new ObservableCollection<object>
		{
			new ReproGroup("Header A", "A1", "A2", "A3", "A4"),
			new ReproGroup("Header B", "B1", "B2", "B3", "B4"),
		};
		var view = GroupedView(groups);
		view.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
		view.ItemTemplate = TextTemplate(20, Colors.LightGreen, "ItemCell");
		view.GroupHeaderTemplate = TextTemplate(12, Colors.LightBlue, "HeaderCell");

		void Inspect() => Report("Requested: header 12 DIP, item 20 DIP, spacing 0.\n" + DescribeRealizedSizes(view));

		AddAction("Inspect sizes", Inspect);
		Show(view, "Compare the blue 12-DIP headers and green 20-DIP rows with the visible allocated bands. Inspect again after layout.", Inspect);
	}

	void InitiallyEmptyGroups()
	{
		var groups = new ObservableCollection<object>();
		var view = GroupedView(groups);

		void Run()
		{
			groups = new ObservableCollection<object>();
			view.ItemsSource = groups;
			Observe(() => groups.Add(new ReproGroup("Added group", "A", "B")), () =>
				$"Expected: group header and rows A, B.\nAdapter: {AdapterItems(view)}");
		}

		AddAction("Repeat", Run);
		Show(view, "The grouped source starts empty. A group is added after the handler is created; it should be rendered as a group.", Run);
	}

	void EnumerableItems()
	{
		var items = new ObservableCollection<int[]> { new[] { 1, 2 }, new[] { 3, 4 } };
		var view = FlatView(items);

		void Inspect() => Report($"Expected: one row per array.\nSource: {Describe(items)} (count {items.Count}); adapter: {AdapterItems(view)}");
		void Add()
		{
			items.Add(new[] { 5, 6 });
			Inspect();
		}

		AddAction("Add array", Add);
		AddAction("Inspect", Inspect);
		Show(view, "IsGrouped is false. Each array is one item, not a group; adding an array should update the view.", Inspect);
	}

	void NoItemTemplate()
	{
		var group = new ReproGroup("Group header", "A", "B");
		var view = new CollectionView
		{
			IsGrouped = true,
			ItemsSource = new ObservableCollection<object> { group },
			GroupHeaderTemplate = TextTemplate(32, Colors.LightBlue, "HeaderCell"),
		};

		void Run()
		{
			group.Add($"New {group.Count}");
			Report($"Expected: group header and all source items, including the new item.\nSource: {Describe(group)}; adapter: {AdapterItems(view)}");
		}

		AddAction("Add item", Run);
		Show(view, "No ItemTemplate is supplied. The group header should remain visible and later group changes should update the view.", Run);
	}

	void FixedSizeReorder()
	{
		var view = FlatView(new[] { "Fixed A", "Fixed B", "Fixed C" });
		view.CanReorderItems = true;
		var source = new ReproGroup("Mutable source", "Move me", "Source 2");
		var destination = new[] { "Fixed target 1", "Fixed target 2" };

		void Flat()
		{
			view.CanReorderItems = false;
			view.ItemsSource = null;
			view.IsGrouped = false;
			view.ItemsSource = new[] { "Fixed A", "Fixed B", "Fixed C" };
			view.CanReorderItems = true;
			Report("Drag Fixed A below Fixed C. Expected: cancel safely; arrays cannot be resized.");
		}

		void Grouped()
		{
			source = new ReproGroup("Mutable source", "Move me", "Source 2");
			view.CanReorderItems = false;
			view.ItemsSource = null;
			view.IsGrouped = true;
			view.GroupHeaderTemplate = TextTemplate(30, Colors.LightBlue, "HeaderCell");
			view.CanMixGroups = true;
			view.ItemsSource = new ObservableCollection<object> { source, destination };
			view.CanReorderItems = true;
			Report("Drag Move me below Fixed target 1. Expected: cancel without removing it from the mutable source.");
		}

		void Inspect() => Report($"Mutable group: {Describe(source)}; fixed target: {Describe(destination)}\nAdapter: {AdapterItems(view)}");
		view.ReorderCompleted += (_, _) => Inspect();
		AddAction("Flat array", Flat);
		AddAction("Grouped array", Grouped);
		AddAction("Inspect", Inspect);
		Show(view, "WARNING: dragging may terminate the app. Drag Fixed A below Fixed C, or choose Grouped array and drag Move me below Fixed target 1. The grouped item may be removed before insertion fails.");
	}

	void EqualItemsReorder()
	{
		var first = new EqualItem("same-key", "A's item");
		var second = new EqualItem("same-key", "B's item");
		var groupA = new ReproGroup("Group A", first, "A other");
		var groupB = new ReproGroup("Group B", second, "B other");
		var view = GroupedView(new ObservableCollection<object> { groupA, groupB });
		view.CanReorderItems = true;
		view.CanMixGroups = true;

		void Inspect() => Report($"Expected: A's item remains in group A.\nGroup A: {Describe(groupA)}; group B: {Describe(groupB)}");
		view.ReorderCompleted += (_, _) => Inspect();
		AddAction("Inspect", Inspect);
		Show(view, "Drag B's item below B other. The two labelled items are distinct objects that compare equal. Check whether A's item moved instead.");
	}

	void QueuedScrollDisconnect()
	{
		var view = FlatView(new ObservableCollection<string> { "A", "B", "C" });
		view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

		void Run()
		{
			if (view.Handler is not IElementHandler handler)
			{
				Report("The CollectionView handler is not connected.");
				return;
			}

			MethodInfo? method = FindMethod(handler.GetType(), "ApplyItemsUpdatingScrollMode");
			if (method is null)
			{
				Report("The current handler does not expose the CV2 scroll method.");
				return;
			}

			if (handler.PlatformView?.GetType().GetProperty("IsLoaded")?.GetValue(handler.PlatformView) is not true)
			{
				Report("The native view is not loaded yet. Wait for the list and try again.");
				return;
			}

			Report("Queueing the real CV2 scroll callback, then disconnecting. A later exception may terminate the app.");
			method.Invoke(handler, null);
			handler.DisconnectHandler();
		}

		AddAction("Queue and disconnect", Run);
		Show(view, "WARNING: this can terminate the app. The button invokes CV2's scroll-update method, then disconnects before its queued callback runs.");
	}

	void RecycledSelection()
	{
		var items = Enumerable.Range(0, 100).Select(i => $"Item {i:D2}").ToList();
		var view = FlatView(items, selectedStates: true);
		view.SelectionMode = SelectionMode.Single;

		void Inspect() => Report($"SelectedItem: {Display(view.SelectedItem)}\n{DescribeSelectionStates(view)}");
		void Select()
		{
			view.SelectedItem = items[0];
			Inspect();
		}
		void Scroll()
		{
			view.ScrollTo(70, position: ScrollToPosition.Start, animate: false);
			Report("Scrolled to item 70. Inspect after the rows have been recycled.");
		}
		void Toggle()
		{
			foreach (var row in RealizedRows(view))
			{
				row.IsEnabled = false;
				row.IsEnabled = true;
			}
			Inspect();
		}

		AddAction("Select first", Select);
		AddAction("Scroll to 70", Scroll);
		AddAction("Toggle rows", Toggle);
		Show(view, "Select item 00, scroll to 70, then toggle realized rows. Only the selected item should have the blue Selected state.");
	}

	void NullAndInactiveSelection()
	{
		var view = FlatView(new object?[] { null, "A", "B" }, selectedStates: true);
		view.SelectionMode = SelectionMode.Single;

		void Inspect() => Report($"Mode: {view.SelectionMode}; SelectedItem: {Display(view.SelectedItem)}\n{DescribeSelectionStates(view)}");
		void DisableSelection()
		{
			view.SelectedItem = "A";
			view.SelectionMode = SelectionMode.None;
			Inspect();
		}

		AddAction("Mode None", DisableSelection);
		AddAction("Inspect", Inspect);
		Show(view, "Initially no item is selected; the blank null row should not be blue. Then choose Mode None: no row should remain selected.", Inspect);
	}

	void MissingSelectedItem()
	{
		var view = FlatView(new[] { "A", "B", "C" }, selectedStates: true);
		view.SelectionMode = SelectionMode.Single;

		void Inspect() => Report($"Managed SelectedItem: {Display(view.SelectedItem)}; native SelectedItem: {NativeSelectedItem(view)}");
		void SelectA()
		{
			view.SelectedItem = "A";
			Inspect();
		}
		void SelectMissing()
		{
			view.SelectedItem = "Not in source";
			Inspect();
		}

		AddAction("Select A", SelectA);
		AddAction("Select missing", SelectMissing);
		AddAction("Inspect", Inspect);
		Show(view, "Select A, then select an item absent from the source. Expected: the native selection no longer points at A.");
	}

	void FirstItemSize()
	{
		var view = new CollectionView
		{
			ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
			ItemsSource = Enumerable.Range(1, 6).Select(i => new SizedItem($"Small {i}", 40)).ToList(),
			ItemTemplate = SizedTemplate(),
		};

		void Inspect() => Report("Expected: each current row has the requested height.\n" + DescribeRealizedSizes(view));
		void Replace()
		{
			view.ItemsSource = Enumerable.Range(1, 6).Select(i => new SizedItem($"Tall {i}", 100)).ToList();
			Report("Replaced 40-DIP items with 100-DIP items. Inspect after layout; rows should not be clipped or spaced using the old height.");
		}

		AddAction("Replace source", Replace);
		AddAction("Inspect sizes", Inspect);
		Show(view, "Wait for the 40-DIP rows to render, replace the source with 100-DIP rows using the same template, and inspect.");
	}

	void DisabledOpacity()
	{
		var view = FlatView(new[] { "A", "B", "C" });
		view.Opacity = 0.5;

		void Run()
		{
			string before = NativeProperty(view, "Opacity");
			view.IsEnabled = false;
			view.IsEnabled = true;
			Report($"Expected native opacity: 0.5 before and after re-enabling.\nManaged: {view.Opacity}; native before: {before}; native after: {NativeProperty(view, "Opacity")}");
		}

		AddAction("Repeat", Run);
		Show(view, "Opacity is 0.5. The view is disabled and re-enabled; its native opacity should remain 0.5.", Run);
	}

	void ReplacedHeaderFooter()
	{
		var oldHeader = new Label { Text = "Original header view", TextColor = Colors.Black };
		var oldFooter = new Label { Text = "Original footer view", TextColor = Colors.Black };
		var view = FlatView(new[] { "A", "B" });
		view.Header = oldHeader;
		view.Footer = oldFooter;

		void Run()
		{
			view.Header = oldHeader;
			view.Footer = oldFooter;
			view.Header = "Replacement header text";
			view.Footer = "Replacement footer text";
			var children = ((IElementController)view).LogicalChildren;
			Report($"Expected: both old views are removed.\nOld header: logical child={children.Contains(oldHeader)}, parent={oldHeader.Parent?.GetType().Name ?? "null"}; " +
				$"old footer: logical child={children.Contains(oldFooter)}, parent={oldFooter.Parent?.GetType().Name ?? "null"}");
		}

		AddAction("Repeat", Run);
		Show(view, "Replace the header and footer View instances with strings. The old views should no longer be logical children.", Run);
	}

	void EnumerableGroupScroll()
	{
		var groups = Enumerable.Range(1, 3)
			.Select(g => new EnumerableGroup($"Group {g}", Enumerable.Range(1, 25).Select(i => $"G{g} item {i:D2}")))
			.ToList();
		var view = GroupedView(groups);
		double offset = 0;
		int firstVisible = 0;
		string request = "No request yet.";
		view.Scrolled += (_, args) =>
		{
			offset = args.VerticalOffset;
			firstVisible = args.FirstVisibleItemIndex;
			Report($"{request}\nVertical offset: {offset:F0}; first visible index: {firstVisible}");
		};

		void ScrollByIndex()
		{
			request = "Requested group 3, item 16 by index; expected it near the top.";
			view.ScrollTo(15, 2, ScrollToPosition.Start, false);
			Report($"{request}\nLast vertical offset: {offset:F0}; first visible index: {firstVisible}");
		}

		void ScrollByItem()
		{
			request = "Requested G3 item 16 by item/group; expected it near the top.";
			view.ScrollTo("G3 item 16", groups[2], ScrollToPosition.Start, false);
			Report($"{request}\nLast vertical offset: {offset:F0}; first visible index: {firstVisible}");
		}

		AddAction("By index", ScrollByIndex);
		AddAction("By item", ScrollByItem);
		Show(view, "Each group implements IEnumerable but not IList. From the top, request group 3 item 16; the view should scroll to it.");
	}

	static CollectionView FlatView(IEnumerable items, bool selectedStates = false) => new()
	{
		ItemsSource = items,
		ItemTemplate = TextTemplate(44, Colors.White, "ItemCell", selectedStates),
	};

	static CollectionView GroupedView(IEnumerable groups) => new()
	{
		IsGrouped = true,
		ItemsSource = groups,
		ItemTemplate = TextTemplate(44, Colors.White, "ItemCell"),
		GroupHeaderTemplate = TextTemplate(30, Colors.LightBlue, "HeaderCell"),
	};

	static DataTemplate TextTemplate(double height, Color color, string id, bool selectedStates = false) => new(() =>
	{
		var label = new Label
		{
			Text = "<null>",
			TextColor = Colors.Black,
			FontSize = height <= 20 ? 10 : 14,
			VerticalTextAlignment = TextAlignment.Center,
			Margin = new Thickness(6, 0),
		};
		label.SetBinding(Label.TextProperty, new Binding(".", converter: DisplayConverter.Instance));
		var row = new Grid { AutomationId = id, HeightRequest = height, BackgroundColor = color, Children = { label } };
		if (selectedStates)
		{
			var states = new VisualStateGroup { Name = "CommonStates" };
			states.States.Add(new VisualState { Name = "Normal" });
			states.States.Add(new VisualState { Name = "Disabled" });
			var selected = new VisualState { Name = "Selected" };
			selected.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.CornflowerBlue });
			states.States.Add(selected);
			VisualStateManager.SetVisualStateGroups(row, new VisualStateGroupList { states });
		}
		return row;
	});

	static DataTemplate SizedTemplate() => new(() =>
	{
		var label = new Label { TextColor = Colors.Black, VerticalTextAlignment = TextAlignment.Center };
		label.SetBinding(Label.TextProperty, nameof(SizedItem.Name));
		var row = new Grid { AutomationId = "ItemCell", BackgroundColor = Colors.LightGreen, Children = { label } };
		row.SetBinding(VisualElement.HeightRequestProperty, nameof(SizedItem.Height));
		return row;
	});

	static IEnumerable<View> RealizedRows(CollectionView view) =>
		((IElementController)view).LogicalChildren.OfType<View>().Where(child => child.AutomationId == "ItemCell").ToArray();

	static string DescribeSelectionStates(CollectionView view)
	{
		var selectedProperty = typeof(VisualElement).GetProperty("IsItemSelected", BindingFlags.Instance | BindingFlags.NonPublic);
		var rows = RealizedRows(view).Select(row =>
		{
			string state = VisualStateManager.GetVisualStateGroups(row).FirstOrDefault()?.CurrentState?.Name ?? "(none)";
			bool? flag = selectedProperty?.GetValue(row) as bool?;
			return (row, state, flag);
		})
			.OrderByDescending(item => item.flag == true || item.state == "Selected")
			.Take(5)
			.Select(item => $"{Display(item.row.BindingContext)}: state={item.state}, flag={item.flag?.ToString() ?? "(unavailable)"}")
			.ToArray();
		return rows.Length == 0 ? "No realized rows yet; inspect again after layout." : string.Join("; ", rows);
	}

	static string DescribeRealizedSizes(CollectionView view)
	{
		var rows = ((IElementController)view).LogicalChildren.OfType<View>()
			.Where(child => child.AutomationId is "ItemCell" or "HeaderCell")
			.Take(4)
			.Select(row => $"{row.AutomationId}: requested={row.HeightRequest:F0}, MAUI height={row.Height:F0}, native {NativeHeightChain(row)}")
			.ToArray();
		return rows.Length == 0 ? "No realized rows yet; inspect again after layout." : string.Join("\n", rows);
	}

	static string NativeHeightChain(View view)
	{
		object? native = view.Handler?.PlatformView;
		var heights = new List<string>();
		for (int i = 0; i < 4 && native is not null; i++)
		{
			var type = native.GetType();
			var height = type.GetProperty("ActualHeight")?.GetValue(native);
			heights.Add($"{type.Name}={height ?? "?"}");
			native = type.GetProperty("Parent")?.GetValue(native);
		}
		return heights.Count == 0 ? "(unavailable)" : string.Join(" > ", heights);
	}

	static string NativeProperty(CollectionView view, string property)
	{
		object? native = view.Handler?.PlatformView;
		if (native is null)
			return "(handler unavailable)";
		PropertyInfo? info = native.GetType().GetProperty(property);
		return info is null ? $"({property} unavailable)" : Display(info.GetValue(native));
	}

	static string NativeSelectedItem(CollectionView view)
	{
		object? native = view.Handler?.PlatformView;
		if (native is null)
			return "(handler unavailable)";
		PropertyInfo? property = native.GetType().GetProperty("SelectedItem");
		if (property is null)
			return "(native SelectedItem unavailable)";
		return Display(UnwrapItem(property.GetValue(native)));
	}

	static string AdapterItems(CollectionView view)
	{
		if (!TryGetAdapter(view, out var adapter, out var error))
			return error;

		var items = new List<string>();
		foreach (object? item in adapter)
		{
			if (item is not null && item.GetType().Name == "ItemTemplateContext2")
			{
				var type = item.GetType();
				if ((bool?)type.GetProperty("IsHeader")?.GetValue(item) == true ||
					(bool?)type.GetProperty("IsFooter")?.GetValue(item) == true)
					continue;
			}
			items.Add(Display(UnwrapItem(item)));
		}
		return $"[{string.Join(", ", items)}]";
	}

	static object? UnwrapItem(object? item)
	{
		if (item is null || item.GetType().Name != "ItemTemplateContext2")
			return item;
		PropertyInfo? property = item.GetType().GetProperty("Item");
		return property is null ? "(adapter Item property unavailable)" : property.GetValue(item);
	}

	static bool TryGetAdapter(CollectionView view, out IEnumerable adapter, out string error)
	{
		object? handler = view.Handler;
		if (handler is null)
		{
			adapter = Array.Empty<object>();
			error = "(handler not connected)";
			return false;
		}

		for (Type? type = handler.GetType(); type is not null; type = type.BaseType)
		{
			var field = type.GetField("_collectionViewSource", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (field is null)
				continue;
			object? source = field.GetValue(handler);
			if (source?.GetType().GetProperty("Source")?.GetValue(source) is IEnumerable items)
			{
				adapter = items;
				error = "";
				return true;
			}
			break;
		}

		adapter = Array.Empty<object>();
		error = "(CV2 adapter unavailable; check the handler and wait for it to load)";
		return false;
	}

	static MethodInfo? FindMethod(Type type, string name)
	{
		for (Type? current = type; current is not null; current = current.BaseType)
		{
			var method = current.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (method is not null)
				return method;
		}
		return null;
	}

	static string Describe(IEnumerable values) => $"[{string.Join(", ", values.Cast<object?>().Select(Display))}]";

	static string Display(object? value) => value switch
	{
		null => "<null>",
		ReproGroup group => group.Name,
		EnumerableGroup group => group.Name,
		Array array => Describe(array),
		_ => value.ToString() ?? "<null text>",
	};

	sealed class DisplayConverter : IValueConverter
	{
		public static readonly DisplayConverter Instance = new();
		public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Display(value);
		public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
	}

	sealed class ReproGroup : ObservableCollection<object?>
	{
		public ReproGroup(string name, params object?[] items) : base(items) => Name = name;
		public string Name { get; }
		public override string ToString() => Name;

		public void InsertWithoutIndex(int index, object item)
		{
			Items.Insert(index, item);
			OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
			OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
		}

		public void RemoveWithoutIndex(object item)
		{
			if (!Items.Remove(item))
				throw new ArgumentException("Item was not found.", nameof(item));
			OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
			OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item));
		}

		public void MoveRange(int oldIndex, int count, int newIndex)
		{
			var moved = new List<object?>();
			for (int i = 0; i < count; i++)
			{
				moved.Add(Items[oldIndex]);
				Items.RemoveAt(oldIndex);
			}
			for (int i = 0; i < moved.Count; i++)
				Items.Insert(newIndex + i, moved[i]);
			OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
			OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, (IList)moved, newIndex, oldIndex));
		}
	}

	sealed class EnumerableGroup : IEnumerable<string>
	{
		readonly List<string> _items;
		public EnumerableGroup(string name, IEnumerable<string> items)
		{
			Name = name;
			_items = items.ToList();
		}
		public string Name { get; }
		public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		public override string ToString() => Name;
	}

	sealed class EqualItem
	{
		readonly string _key;
		readonly string _label;
		public EqualItem(string key, string label) { _key = key; _label = label; }
		public override bool Equals(object? obj) => obj is EqualItem other && string.Equals(_key, other._key, StringComparison.Ordinal);
		public override int GetHashCode() => _key.GetHashCode(StringComparison.Ordinal);
		public override string ToString() => _label;
	}

	sealed record SizedItem(string Name, double Height);
}
