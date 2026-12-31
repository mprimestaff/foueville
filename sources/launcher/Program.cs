using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace FouevilleLauncher
{
	public class App : Application
	{
		public override void Initialize()
		{
			RequestedThemeVariant = ThemeVariant.Dark;
			Styles.Add(new FluentTheme());
		}

		public override void OnFrameworkInitializationCompleted()
		{
			if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
				d.MainWindow = new Fenetre();
			base.OnFrameworkInitializationCompleted();
		}
	}

	internal static class Program
	{
		[STAThread] private static void Main(string[] a) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(a);
	}
}
