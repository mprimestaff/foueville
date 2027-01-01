using System;
using System.Reflection;
using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Quatre réglages tout faits, du petit portable au gros PC. En automatique, le jeu descend d'un cran tout seul quand il rame.
	public class Performance : ModSystem
	{
		public static readonly string[] Noms = { "Très léger", "Léger", "Normal", "Beau" };
		private static double _depuis, _somme;
		private static int _images, _repos;
		private static long _avant;

		public static int Palier => Math.Clamp(Reglages.Moi.Palier, 0, 3);
		// En dessous de « Normal », nos propres animations passent aussi au régime léger (voir Sculptures).
		public static bool Econome => !Main.dedServ && Palier < 2;

		private static void Garder(ModConfig c) { try { c.SaveChanges(); } catch (Exception e) { Foueville.Moi.Logger.Warn("Performance : " + e.Message); } }

		public static void Choisir(int n, bool main = true)
		{
			n = Math.Clamp(n, 0, 3);
			var v = ModContent.GetInstance<VoxelConfig>();
			v.Preset = n switch { 0 or 1 => GraphicsPreset.Low, 2 => GraphicsPreset.High, _ => GraphicsPreset.Ultra };
			v.Shaders = n switch { 0 => ShaderLevel.Off, 1 or 2 => ShaderLevel.Low, _ => ShaderLevel.High };
			v.ResolutionScale = n switch { 0 => 60, 1 => 80, _ => 100 };
			v.RenderDistance = n switch { 0 => 4, 1 => 6, 2 => 10, _ => 18 };
			v.DynamicRenderDistance = true;
			v.LoD = n == 0 ? FarDetail.High : FarDetail.Low;
			v.Culling = true;
			v.GroundPlants = n switch { 0 => 0, 1 => 25, 2 => 50, _ => 100 };
			v.ModelDetailDistance = n switch { 0 => 24, 1 => 48, 2 => 72, _ => 0 };
			v.PlantDistance = n switch { 0 => 6, 1 => 10, 2 => 20, _ => 32 };
			v.RainParticles = n > 0;
			v.ThreeDClouds = n > 1;
			v.ChippedBlockEdges = n > 1;
			v.ThinOutlines = n > 1 && v.ThinOutlines;
			v.MovingDrops = n > 0;
			v.MenuBackground3D = n > 1;
			Garder(v);
			Reshade(n);
			Reglages.Moi.Palier = n;
			if (main) Reglages.Moi.PalierAuto = false;
			Reglages.Garder();
			Remettre();
		}

		// Le mod « HD Reshade » a sa propre qualité ; on la règle sans dépendre de lui.
		private static void Reshade(int n)
		{
			try
			{
				if (!ModLoader.TryGetMod("Terraria3DHDReshade", out Mod m)) return;
				Type t = m.Code.GetType("Terraria3DHDReshade.GraphicsConfig");
				if (t == null) return;
				var c = (ModConfig)typeof(ModContent).GetMethod("GetInstance").MakeGenericMethod(t).Invoke(null, null);
				foreach (MemberInfo q in t.GetMember("Quality"))
				{
					Type e = (q as FieldInfo)?.FieldType ?? (q as PropertyInfo)?.PropertyType;
					if (e?.IsEnum != true) continue;
					Array val = Enum.GetValues(e);
					string but = n < 2 ? "Low" : n == 2 ? "Medium" : "High";
					object w = Enum.IsDefined(e, but) ? Enum.Parse(e, but) : val.GetValue(Math.Min(val.Length - 1, n));
					(q as FieldInfo)?.SetValue(c, w); (q as PropertyInfo)?.SetValue(c, w);
				}
				t.GetField("Enabled")?.SetValue(c, n > 0); // le plus petit réglage coupe tous ses effets
				Garder(c);
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Reshade : " + e.Message); }
		}

		private static void Remettre() => (_depuis, _somme, _images, _repos, _avant) = (0, 0, 0, 900, 0);
		public override void OnWorldLoad() => Remettre();

		public override void PostDrawInterface(Microsoft.Xna.Framework.Graphics.SpriteBatch sb)
		{
			if (Main.dedServ || !Reglages.Moi.PalierAuto || Palier == 0 || !Jeu.Pret || !Main.instance.IsActive || Main.gamePaused) { _avant = 0; return; }
			long m = System.Diagnostics.Stopwatch.GetTimestamp();
			double d = _avant == 0 ? 0 : System.Diagnostics.Stopwatch.GetElapsedTime(_avant, m).TotalSeconds;
			_avant = m;
			if (_repos > 0) { _repos--; return; } // laisse le monde se charger
			if (d <= 0 || d > 0.5) return;
			(_somme, _images) = (_somme + d, _images + 1);
			if (_somme < 25) return;
			double fps = _images / _somme;
			(_somme, _images) = (0, 0);
			if (fps >= 42) { _depuis = 0; return; }
			if (++_depuis < 2) return; // deux mesures de suite, pour ne pas réagir à un combat
			Choisir(Palier - 1, false);
			Jeu.Dire($"Le jeu ramait ({fps:0} images par seconde) : réglages passés en « {Noms[Palier]} ». Pour changer : {Clavier.Touche("Foueville/MenuJeu")}, puis Image.", Jeu.Or);
		}
	}
}
