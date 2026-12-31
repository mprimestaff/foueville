using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;

namespace Foueville
{
	// Le PvP façon Minecraft : actif partout, sans bouton. Le spawn est neutre et on ne blesse pas sa propre faction.
	// Les coups, les tirs et les explosions sont ceux de 3D Terraria ; on lui dit seulement qui a le droit de se battre.
	public class Combat : ModSystem
	{
		private delegate void OrigDebout(VoxelGame g);

		public override void Load()
		{
			Protection.Brancher(typeof(VoxelGame), "MayFight", (Func<Func<int, int, bool>, int, int, bool>)((orig, a, b) => Permis(a, b)), typeof(int), typeof(int));
			// 3D Terraria ne regarde les adversaires que si le PvP de Terraria est allumé : on l'allume juste le temps de ce calcul.
			if (!Main.dedServ)
				Protection.Brancher(typeof(VoxelGame), "RivalsStand", (Action<OrigDebout, VoxelGame>)((orig, g) =>
				{
					Player j = Main.LocalPlayer;
					bool avant = j.hostile;
					j.hostile = true;
					try { orig(g); }
					finally { j.hostile = avant; }
				}));
		}

		public static bool Permis(int a, int b)
		{
			if (a == b || a is < 0 or > 254 || b is < 0 or > 254) return false;
			Player x = Main.player[a], y = Main.player[b];
			if (x is not { active: true, dead: false, ghost: false } || y is not { active: true, dead: false, ghost: false }) return false;
			if (Menage.Boss) return false; // un boss est là : tout le monde se bat contre lui
			Faction f = Factions.DeJoueur(a);
			if (f != null && f == Factions.DeJoueur(b)) return false;
			return !Neutre(a) && !Neutre(b);
		}

		private static bool Neutre(int j)
		{
			Vector3? p = Main.dedServ ? Factions.PosServeur(j) : Jeu.PosDe(j);
			return p is not { } q || Etat.Contient((int)MathF.Floor(q.X), (int)MathF.Floor(q.Z));
		}

		// Ancien message des coups de guerre : on le lit encore, pour ne rien décaler.
		public static void Subir(int par, int degats, Vector3 v) { }
	}
}
