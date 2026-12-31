using System;
using System.Runtime;
using MonoMod.Cil;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Fluidité : moins d'ordres de dessin pour le terrain, moins d'à-coups quand de nouvelles zones arrivent.
	public class Vitesse : ModSystem
	{
		public static bool Active = true;
		private delegate void OrigEnvoi(VoxelRenderer r, VoxelWorld w, int budget);
		private static GCLatencyMode _mode;

		public override void Load()
		{
			if (Main.dedServ)
				return;
			MonoModHooks.Modify(typeof(VoxelRenderer).GetMethod("CollectVisible", Jeu.Tout), Grottes);
			Protection.Brancher(typeof(VoxelRenderer), "UploadMeshes", (Action<OrigEnvoi, VoxelRenderer, VoxelWorld, int>)((orig, r, w, b) => orig(r, w, Active && Jeu.Pret ? Math.Min(b, 120000) : b)), typeof(VoxelWorld), typeof(int));
		}

		public override void OnWorldLoad()
		{
			if (Main.dedServ)
				return;
			// Le ramasse-miettes travaille en fond au lieu d'arrêter le jeu.
			_mode = GCSettings.LatencyMode;
			GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
		}

		public override void OnWorldUnload()
		{
			if (!Main.dedServ && GCSettings.LatencyMode == GCLatencyMode.SustainedLowLatency)
				GCSettings.LatencyMode = GCLatencyMode.Interactive;
		}

		// Le jeu sait déjà quels tronçons sont cachés derrière la roche, mais ne s'en servait que sous la surface.
		// En plein air il dessinait donc aussi toutes les grottes sous les pieds : on applique la même règle partout.
		private static float Seuil(float base_) => Active ? float.MaxValue : base_;

		private static void Grottes(ILContext il)
		{
			var c = new ILCursor(il);
			if (c.TryGotoNext(MoveType.After, i => i.MatchLdcR4(-7f)))
				c.EmitDelegate(Seuil);
			else
				Foueville.Moi.Logger.Warn("Vitesse : le tri des grottes n'a pas trouvé sa place.");
		}
	}
}
