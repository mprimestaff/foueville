using System;
using System.IO;
using System.Runtime.InteropServices;
using Terraria;
using Terraria.ModLoader;

namespace Foueville
{
	// Glisser une image de skin sur la fenêtre du jeu suffit : au menu elle va sur l'écran du personnage, en partie elle est mise tout de suite.
	public class Depot : ModSystem
	{
		private static SDL2.SDL.SDL_EventFilter _ecoute; // gardé ici, sinon le ramasse-miettes l'enlève pendant que SDL s'en sert

		public override void Load()
		{
			if (Main.dedServ)
				return;
			try
			{
				_ecoute = Evenement;
				SDL2.SDL.SDL_AddEventWatch(_ecoute, IntPtr.Zero);
			}
			catch (Exception e) { Mod.Logger.Warn("Glisser-déposer indisponible : " + e.Message); _ecoute = null; }
		}

		public override void Unload()
		{
			if (_ecoute == null)
				return;
			try { SDL2.SDL.SDL_DelEventWatch(_ecoute, IntPtr.Zero); } catch (Exception) { }
			_ecoute = null;
		}

		private static int Evenement(IntPtr rien, IntPtr e)
		{
			try
			{
				if ((uint)Marshal.ReadInt32(e) == (uint)SDL2.SDL.SDL_EventType.SDL_DROPFILE && Marshal.PtrToStructure<SDL2.SDL.SDL_DropEvent>(e).file is var f && f != IntPtr.Zero && Marshal.PtrToStringUTF8(f) is { } chemin)
					Main.QueueMainThreadAction(() => Poser(chemin));
			}
			catch (Exception) { }
			return 1;
		}

		public static void Poser(string f)
		{
			if (!f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			{
				Dire("Un skin est une image .png.", null);
				return;
			}
			Skins.Skin s = null;
			try { if (new FileInfo(f).Length < 400_000) s = Skins.LirePng(File.ReadAllBytes(f)); }
			catch (Exception e) { Foueville.Moi.Logger.Warn("Skin déposé illisible : " + e.Message); }
			Dire(s != null ? "Skin mis !" : "Ce n'est pas un skin Minecraft : il faut une image de 64 sur 64.", s);
		}

		private static void Dire(string t, Skins.Skin s)
		{
			if (Main.gameMenu) { Accueil.SkinPose(s, t); return; }
			if (s != null) Skins.Changer(s);
			Ecran.Annoncer(t);
		}
	}
}
