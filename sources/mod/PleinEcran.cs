using System;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.ModLoader;

namespace Foueville
{
	// Plein écran sans bordure : une fenêtre sans cadre, à la taille exacte de l'écran. On change de fenêtre sans que le jeu se réduise.
	// F11 comme dans Minecraft (l'ancien F11 de Terraria, qui cachait l'interface, est retiré).
	public class PleinEcran : ModSystem
	{
		private static bool _appui, _pose;
		private static int _attente = 30;
		public static bool Actif { get; private set; }

		public override void Load()
		{
			if (Main.dedServ) return;
			_attente = 30;
			_pose = Main.SavePath.Contains("_tests"); // la copie de test reste en fenêtre
			Protection.Brancher(typeof(Main), "DoUpdate_F11_ToggleUI", (Action<Action>)(orig => Chaque()));
		}

		private static void Chaque()
		{
			if (!_pose && --_attente <= 0)
			{
				_pose = true;
				if (Reglages.Moi.PleinEcran) Mettre(true);
			}
			bool a = Main.keyState.IsKeyDown(Keys.F11) && Main.hasFocus;
			if (a && !_appui) Basculer();
			_appui = a;
		}

		public static void Basculer()
		{
			Mettre(!Actif);
			Reglages.Moi.PleinEcran = Actif;
			Reglages.Garder();
		}

		public static void Mettre(bool oui)
		{
			try
			{
				if (Main.graphics.IsFullScreen) Main.SetFullScreen(false);
				DisplayMode e = Main.instance.GraphicsDevice.Adapter.CurrentDisplayMode;
				Main.screenMaximized = false;
				PropertyInfo bord = Main.instance.Window.GetType().GetProperty("IsBorderlessEXT");
				bord?.SetValue(Main.instance.Window, oui);
				if (oui) Main.SetDisplayMode(e.Width, e.Height, false);
				else Main.SetDisplayMode(e.Width * 3 / 4, e.Height * 3 / 4, false);
				Main.graphics.ApplyChanges();
				Centrer();
				Actif = oui;
			}
			catch (Exception x) { Foueville.Moi.Logger.Warn("Plein écran : " + x); }
		}

		// La fenêtre reste sur l'écran où elle se trouve.
		private static void Centrer()
		{
			Type sdl = Main.instance.Window.GetType().Assembly.GetType("SDL2.SDL");
			MethodInfo ecran = sdl?.GetMethod("SDL_GetWindowDisplayIndex"), place = sdl?.GetMethod("SDL_SetWindowPosition");
			if (ecran == null || place == null) return;
			int n = Math.Max(0, (int)ecran.Invoke(null, new object[] { Main.instance.Window.Handle })), milieu = 0x2FFF0000 | n;
			place.Invoke(null, new object[] { Main.instance.Window.Handle, milieu, milieu });
		}
	}
}
