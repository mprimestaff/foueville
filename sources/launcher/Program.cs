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
			var bleu = Avalonia.Media.Color.Parse("#37D5FC");
			var theme = new FluentTheme();
			theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = bleu, RegionColor = Avalonia.Media.Color.Parse("#0B0E17") };
			Styles.Add(theme);
			// La coche et le rond restent lisibles sur le cyan.
			var nuit = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#0B0E17"));
			foreach (string c in new[] { "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver" }) Resources[c] = nuit;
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
		[STAThread]
		private static void Main(string[] a)
		{
			if (Noyau.Renommer(Environment.ProcessPath, a)) return;
			Ouvrir(a);
		}

		private static void Ouvrir(string[] a) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(a);
	}
}
