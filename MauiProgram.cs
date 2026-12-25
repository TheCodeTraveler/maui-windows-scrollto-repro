using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;

namespace ScrollLab;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<LabApp>().ConfigureMauiHandlers(static handlers =>
		{
			handlers.AddHandler<NativeListView, NativeListViewHandler>();
			if (Lab.Arm is "maui-cv2")
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			}
			else
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}
		});
		return builder.Build();
	}
}

public sealed partial class LabApp : Application
{
	protected override Window CreateWindow(IActivationState? activationState) => new(new LabPage()) { Width = 700, Height = 760 };
}

public sealed partial class LabPage : ContentPage
{
	bool hasStarted;

	public LabPage() => Content = new Grid();

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (hasStarted)
		{
			return;
		}

		hasStarted = true;
		try
		{
			await Lab.Run((Grid)Content);
		}
		catch (Exception exception)
		{
			Lab.Write($"CRASH {exception}");
			Environment.Exit(3);
		}

		Environment.Exit(0);
	}
}
