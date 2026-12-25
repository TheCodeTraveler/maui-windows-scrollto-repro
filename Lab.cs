using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Grid = Microsoft.Maui.Controls.Grid;
using DataTemplate = Microsoft.Maui.Controls.DataTemplate;
using ItemsUpdatingScrollMode = Microsoft.Maui.Controls.ItemsUpdatingScrollMode;
using ListViewSelectionMode = Microsoft.UI.Xaml.Controls.ListViewSelectionMode;
using ScrollView = Microsoft.UI.Xaml.Controls.ScrollView;
using WListView = Microsoft.UI.Xaml.Controls.ListView;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WElement = Microsoft.UI.Xaml.FrameworkElement;

namespace ScrollLab;

[Microsoft.UI.Xaml.Data.Bindable]
public sealed partial class Row(int number, bool isTall)
{
	public int Number { get; } = number;
	public string Text { get; } = $"Row {number}";
	public bool IsTall { get; } = isTall;
	public double Height => IsTall ? 150 : 30;
	public Microsoft.UI.Xaml.Visibility DetailVisibility => IsTall ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
}

/// <summary>Logs every measure of a row, which shows a height that a later pass replaces.</summary>
public sealed partial class TracedRow : VerticalStackLayout
{
	protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
	{
		var size = base.MeasureOverride(widthConstraint, heightConstraint);
		Lab.Trace($"measure row {(BindingContext as Row)?.Number} in {widthConstraint:F0}x{heightConstraint:F0} = {size.Height:F0}");
		return size;
	}
}

public static class Lab
{
	const int rowCount = 100;
	static readonly int[] targets = [0, 50, 0, 75, 20, 75, 33];
	static readonly Stopwatch clock = Stopwatch.StartNew();
	static readonly List<string> trace = [];
	static readonly string outputPath = Environment.GetEnvironmentVariable("LAB_OUT") ?? "lab.txt";
	static readonly double seconds = double.Parse(Environment.GetEnvironmentVariable("LAB_SECONDS") ?? "60", CultureInfo.InvariantCulture);
	static readonly int[] pauses = [.. (Environment.GetEnvironmentVariable("LAB_PAUSES") ?? "0").Split(',').Select(static text => int.Parse(text, CultureInfo.InvariantCulture))];
	static readonly bool isFirstScrollOnly = Environment.GetEnvironmentVariable("LAB_MODE") is "first";
	static bool isTracing;

	public static string Arm { get; } = Environment.GetEnvironmentVariable("LAB_ARM") ?? "maui-mixed";

	public static void Write(string line) => File.AppendAllText(outputPath, line + Environment.NewLine, Encoding.UTF8);

	public static void Trace(string line)
	{
		if (isTracing && trace.Count < 400)
		{
			trace.Add(string.Create(CultureInfo.InvariantCulture, $"{clock.Elapsed.TotalMilliseconds:F1} {line}"));
		}
	}

	public static async Task Run(Grid host)
	{
		Write($"ARM {Arm} mode {(isFirstScrollOnly ? "first" : "sequence")} pauses {string.Join(",", pauses)} MAUI {typeof(CollectionView).Assembly.GetName().Version} WinUI {typeof(WListView).Assembly.GetName().Version} OS {Environment.OSVersion.Version}");
		var jumps = new Dictionary<string, (int Total, int Missed)>();
		var overshoots = new Dictionary<string, int>();
		var byPause = new SortedDictionary<int, (int Total, int Missed)>();
		var step = 0;
		var repaired = 0;
		var missed = 0;
		var total = 0;
		var details = 0;
		var end = clock.Elapsed + TimeSpan.FromSeconds(seconds);

		for (var run = 0; clock.Elapsed < end; run++)
		{
			var isNative = Arm.StartsWith("native", StringComparison.Ordinal);
			var rows = Enumerable.Range(0, rowCount).Select(static number => new Row(number, Arm.Contains("uniform", StringComparison.Ordinal) is false && number % 3 is 0)).ToList();
			View view = isNative ? CreateNativeHost(rows) : CreateCollectionView(rows);
			host.Children.Add(view);
			var list = new ListProbe(view, isNative);
			if (!await WaitUntil(() => list.IsReady, 5000))
			{
				Write("NOT READY " + list.DescribeTree());
				await Task.Delay(200);
				host.Children.Clear();
				continue;
			}

			if (Arm.Contains("noplaceholders", StringComparison.Ordinal))
			{
				list.HidePlaceholders();
			}

			list.StartTracing();
			var previous = -1;
			foreach (var target in isFirstScrollOnly ? [75] : targets)
			{
				var pause = pauses[step++ % pauses.Length];
				if (pause > 0)
				{
					await Task.Delay(pause);
				}

				trace.Clear();
				isTracing = true;
				Trace($"scroll to {target}");
				list.ScrollTo(target);
				var didHit = await WaitUntil(() => list.IsAtTop(target), 700);
				Trace("wait over");
				isTracing = false;
				var key = $"{previous}->{target}";
				var count = jumps.GetValueOrDefault(key);
				jumps[key] = (count.Total + 1, count.Missed + (didHit ? 0 : 1));
				total++;
				var countOfPause = byPause.GetValueOrDefault(pause);
				byPause[pause] = (countOfPause.Total + 1, countOfPause.Missed + (didHit ? 0 : 1));

				if (!didHit)
				{
					missed++;
					var endState = list.Describe();
					var overshoot = $"first row {list.FirstVisibleRow() - target:+0;-0;0}";
					overshoots[overshoot] = overshoots.GetValueOrDefault(overshoot) + 1;
					list.ScrollTo(target);
					var isRepaired = await WaitUntil(() => list.IsAtTop(target), 2000);
					repaired += isRepaired ? 1 : 0;
					if (details++ < 8)
					{
						Write($"MISS run {run} {key}: after {pause} ms: {endState} | second scroll {(isRepaired ? "repaired it" : "did not repair it")}: {list.Describe()}");
						foreach (var line in trace)
						{
							Write("    " + line);
						}
					}
				}
				else if (run is 1 && details < 100)
				{
					Write($"HIT run {run} {key}: {list.Describe()}");
					foreach (var line in trace)
					{
						Write("    " + line);
					}
				}

				previous = target;
			}

			list.StopTracing();
			host.Children.Clear();
			await Task.Delay(30);
		}

		Write($"RESULT {Arm} mode {(isFirstScrollOnly ? "first" : "sequence")}: missed {missed} of {total}, second scroll repaired {repaired}");
		Write("PAUSES " + string.Join(", ", byPause.Select(static item => $"{item.Key} ms {item.Value.Missed}/{item.Value.Total}")));
		Write("JUMPS " + string.Join(", ", jumps.Select(static jump => $"{jump.Key} {jump.Value.Missed}/{jump.Value.Total}")));
		Write("WHERE " + string.Join(", ", overshoots.OrderByDescending(static item => item.Value).Select(static item => $"{item.Key}: {item.Value}")));
	}

	static async Task<bool> WaitUntil(Func<bool> condition, int timeout)
	{
		var wait = Stopwatch.StartNew();
		var hits = 0;
		while (wait.ElapsedMilliseconds < timeout)
		{
			hits = condition() ? hits + 1 : 0;
			if (hits is 2)
			{
				return true;
			}

			await Task.Delay(15);
		}

		return false;
	}

	static CollectionView CreateCollectionView(List<Row> rows) => new()
	{
		WidthRequest = 300,
		HeightRequest = 500,
		ItemsUpdatingScrollMode = Arm is "maui-mixed-keepoffset" ? ItemsUpdatingScrollMode.KeepScrollOffset : ItemsUpdatingScrollMode.KeepItemsInView,
		ItemsSource = rows,
		ItemTemplate = new DataTemplate(static () =>
		{
			var detail = new BoxView { Color = Colors.Red, HeightRequest = 120 };
			detail.SetBinding(VisualElement.IsVisibleProperty, static (Row row) => row.IsTall);
			var label = new Label { HeightRequest = 30 };
			label.SetBinding(Label.TextProperty, static (Row row) => row.Text);
			return new TracedRow { Children = { label, detail } };
		})
	};

	static ContentView CreateNativeHost(List<Row> rows) => new() { WidthRequest = 300, HeightRequest = 500, Content = new NativeListView { Rows = rows } };

	public static WListView CreateNativeListView(List<Row> rows)
	{
		const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
		var list = new WListView
		{
			SelectionMode = ListViewSelectionMode.None,
			ItemTemplate = (Microsoft.UI.Xaml.DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
				$"<DataTemplate {ns}><StackPanel><TextBlock Height='30' Text='{{Binding Text}}'/><Border Height='120' Background='Red' Visibility='{{Binding DetailVisibility}}'/></StackPanel></DataTemplate>"),
			ItemsSource = rows
		};

		if (!Arm.Contains("defaultstyle", StringComparison.Ordinal))
		{
			var template = Arm.Contains("minheight0", StringComparison.Ordinal) ? string.Empty : "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListViewItem'><ContentPresenter/></ControlTemplate></Setter.Value></Setter>";
			list.ItemContainerStyle = (Microsoft.UI.Xaml.Style)Microsoft.UI.Xaml.Markup.XamlReader.Load(
				$"<Style {ns} TargetType='ListViewItem'><Setter Property='MinHeight' Value='0'/><Setter Property='Padding' Value='0'/>{template}</Style>");
		}

		if (Arm is "native-late-zero" or "native-late-grow")
		{
			list.ContainerContentChanging += (_, args) =>
			{
				if (args.InRecycleQueue || args.ItemContainer.ContentTemplateRoot is not WElement root || args.Item is not Row row)
				{
					return;
				}

				// The height of the row comes one layout pass late, like that of content that is bound after the container was measured
				root.Height = Arm is "native-late-zero" ? 0 : 30;
				root.DispatcherQueue.TryEnqueue(() =>
				{
					if (ReferenceEquals(root.DataContext, row))
					{
						root.Height = row.Height;
					}
				});
			};
		}

		return list;
	}
}

/// <summary>A MAUI view whose platform view is a plain WinUI ListView: MAUI has no part in its rows.</summary>
public sealed partial class NativeListView : View
{
	public List<Row> Rows { get; init; } = [];
}

public sealed partial class NativeListViewHandler() : Microsoft.Maui.Handlers.ViewHandler<NativeListView, WListView>(ViewMapper)
{
	protected override WListView CreatePlatformView() => Lab.CreateNativeListView(VirtualView.Rows);
}

/// <summary>Reads where the rows are, the same way for a ListView and for an ItemsView.</summary>
public sealed class ListProbe(View view, bool isNative)
{
	readonly List<(WElement Element, Microsoft.UI.Xaml.SizeChangedEventHandler Handler)> sizeHandlers = [];
	string lastSnapshot = string.Empty;
	WScrollViewer? scrollViewer;

	WListView? List => FindDescendant<WListView>((view.Handler?.PlatformView as WDependencyObject));
	WItemsView? ItemsView => FindDescendant<WItemsView>((view.Handler?.PlatformView as WDependencyObject));

	public bool IsReady => GetRows().Count > 2;

	public void HidePlaceholders()
	{
		if (List is WListView list)
		{
			list.ShowsScrollingPlaceholders = false;
		}
	}

	public string DescribeTree()
	{
		StringBuilder text = new();
		void Add(WDependencyObject? node, int depth)
		{
			if (node is null || depth > 9 || text.Length > 1500)
			{
				return;
			}

			text.Append(' ').Append(depth).Append(node.GetType().Name);
			for (var index = 0; index < Math.Min(VisualTreeHelper.GetChildrenCount(node), 4); index++)
			{
				Add(VisualTreeHelper.GetChild(node, index), depth + 1);
			}
		}

		Add(view.Handler?.PlatformView as WDependencyObject, 0);
		return text.ToString();
	}

	public void ScrollTo(int index)
	{
		if (isNative)
		{
			var list = List ?? throw new InvalidOperationException("No ListView");
			list.ScrollIntoView(list.Items[index], ScrollIntoViewAlignment.Leading);
		}
		else
		{
			((CollectionView)view).ScrollTo(index, position: ScrollToPosition.Start, animate: false);
		}
	}

	public bool IsAtTop(int index) => GetRows().Any(row => row.Number == index && Math.Abs(row.Top) < 1.5 && row.Height > 1);

	public int FirstVisibleRow() => GetRows().Where(static row => row.Top + row.Height > 1).Select(static row => row.Number).DefaultIfEmpty(-1000).First();

	public string Describe()
	{
		var rows = GetRows().Where(static row => row.Top + row.Height > -400 && row.Top < 520);
		return string.Create(CultureInfo.InvariantCulture, $"offset {Offset:F1}: {string.Join(" ", rows.Select(static row => string.Create(CultureInfo.InvariantCulture, $"{row.Number}@{row.Top:F0}+{row.Height:F0}")))}");
	}

	double Offset => (scrollViewer ??= List is WListView list ? FindDescendant<WScrollViewer>(list) : null)?.VerticalOffset ?? ItemsView?.ScrollView?.VerticalOffset ?? -1;

	public void StartTracing()
	{
		if (List is WListView list)
		{
			list.LayoutUpdated += OnLayoutUpdated;
			list.ContainerContentChanging += OnContainerContentChanging;
			_ = Offset;
			if (scrollViewer is not null)
			{
				scrollViewer.ViewChanged += OnViewChanged;
			}
		}
		else if (ItemsView is WItemsView itemsView)
		{
			itemsView.LayoutUpdated += OnLayoutUpdated;
		}
	}

	public void StopTracing()
	{
		if (List is WListView list)
		{
			list.LayoutUpdated -= OnLayoutUpdated;
			list.ContainerContentChanging -= OnContainerContentChanging;
		}
		else if (ItemsView is WItemsView itemsView)
		{
			itemsView.LayoutUpdated -= OnLayoutUpdated;
		}

		if (scrollViewer is not null)
		{
			scrollViewer.ViewChanged -= OnViewChanged;
		}

		foreach (var (element, handler) in sizeHandlers)
		{
			element.SizeChanged -= handler;
		}

		sizeHandlers.Clear();
	}

	void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args) => Lab.Trace($"view changed, offset {Offset.ToString("F1", CultureInfo.InvariantCulture)}, intermediate {args.IsIntermediate}");

	void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
	{
		Lab.Trace($"container {args.ItemIndex} {(args.InRecycleQueue ? "recycled" : "prepared")}");
		if (!args.InRecycleQueue && !sizeHandlers.Any(item => ReferenceEquals(item.Element, args.ItemContainer)))
		{
			var container = args.ItemContainer;
			void OnSizeChanged(object _, Microsoft.UI.Xaml.SizeChangedEventArgs size) => Lab.Trace($"container {sender.IndexFromContainer(container)} height {size.PreviousSize.Height.ToString("F0", CultureInfo.InvariantCulture)} -> {size.NewSize.Height.ToString("F0", CultureInfo.InvariantCulture)}");
			container.SizeChanged += OnSizeChanged;
			sizeHandlers.Add((container, OnSizeChanged));
		}
	}

	void OnLayoutUpdated(object? sender, object args)
	{
		var snapshot = Describe();
		if (snapshot != lastSnapshot)
		{
			lastSnapshot = snapshot;
			Lab.Trace("layout " + snapshot);
		}
	}

	List<(int Number, double Top, double Height)> GetRows()
	{
		List<(int, double, double)> rows = [];
		if (List is WListView list)
		{
			if (list.ItemsPanelRoot is not ItemsStackPanel panel || FindDescendant<WScrollViewer>(list) is not WScrollViewer viewer)
			{
				return rows;
			}

			for (var index = Math.Max(panel.FirstCacheIndex, 0); index <= panel.LastCacheIndex; index++)
			{
				if (list.ContainerFromIndex(index) is WElement container)
				{
					rows.Add((index, container.TransformToVisual(viewer).TransformPoint(default).Y, container.ActualHeight));
				}
			}
		}
		else if (ItemsView is WItemsView itemsView && FindDescendant<ItemsRepeater>(itemsView) is ItemsRepeater repeater && itemsView.ScrollView is ScrollView scrollView)
		{
			for (var index = 0; index < VisualTreeHelper.GetChildrenCount(repeater); index++)
			{
				if (VisualTreeHelper.GetChild(repeater, index) is WElement child && repeater.GetElementIndex(child) is >= 0 and var number)
				{
					rows.Add((number, child.TransformToVisual(scrollView).TransformPoint(default).Y, child.ActualHeight));
				}
			}

			rows.Sort(static (left, right) => left.Item1.CompareTo(right.Item1));
		}

		return rows;
	}

	static T? FindDescendant<T>(WDependencyObject? root) where T : class
	{
		if (root is null or T)
		{
			return root as T;
		}

		for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			if (FindDescendant<T>(VisualTreeHelper.GetChild(root, index)) is T found)
			{
				return found;
			}
		}

		return null;
	}
}
