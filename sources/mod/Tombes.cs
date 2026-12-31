using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.World;

namespace Foueville
{
	// Pas de pierre tombale au spawn : on n'en lance plus, et celles qui y traînent disparaissent.
	public class Tombes : ModSystem
	{
		private const int Marge = 12; // une tombe lancée roule sur quelques blocs
		private delegate void OrigLancer(VoxelGame jeu, int type, Vector2 vitesse, int sens, string mots);
		private int _t;
		public static int Enlevees;

		public override void Load() => Protection.Brancher(typeof(VoxelGame), "ThrowGrave", (Action<OrigLancer, VoxelGame, int, Vector2, int, string>)Lancer, typeof(int), typeof(Vector2), typeof(int), typeof(string));

		private static bool Pres(float x, float z) => Etat.ZoneExiste && Math.Abs(x - Etat.X) <= Etat.Rayon + Marge && Math.Abs(z - Etat.Z) <= Etat.Rayon + Marge;

		private static void Lancer(OrigLancer orig, VoxelGame jeu, int type, Vector2 vitesse, int sens, string mots)
		{
			if (!Pres(jeu.Player.Position.X, jeu.Player.Position.Z))
				orig(jeu, type, vitesse, sens, mots);
		}

		public override void PostUpdateEverything()
		{
			if (++_t % 120 != 0 || !Jeu.Pret || !Etat.ZoneExiste || Main.netMode == NetmodeID.MultiplayerClient)
				return;
			VoxelWorld w = Jeu.G.World;
			foreach (Column c in w.Columns)
			{
				if (Math.Abs((c.Cx << 4) + 8 - Etat.X) > Etat.Rayon + 16 || Math.Abs((c.Cz << 4) + 8 - Etat.Z) > Etat.Rayon + 16)
					continue;
				foreach (PlacedObject o in c.Objects)
				{
					int x = (c.Cx << 4) + o.X, z = (c.Cz << 4) + o.Z;
					if (!Etat.Contient(x, z) || !ChestRules.TryRead(ObjectKinds.Get(o.Kind), out int tuile, out _) || tuile != TileID.Tombstones)
						continue;
					Protection.Chantier = true;
					try { if (w.RemoveObjectAt(x, o.Y, z, out _)) Enlevees++; }
					finally { Protection.Chantier = false; }
				}
			}
		}
	}
}
