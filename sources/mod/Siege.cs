using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// Le siège de MiniCorp : une tour qui flotte dans le ciel à côté du village. Le combat du Grand Patron a lieu sur son toit.
	// Les blocs font partie du monde ; les néons, le logo et le ciel de la salle sont dessinés par-dessus.
	// Les dalles blanches et roses de la tour éclairent vraiment la pièce.
	public class Lampes : ModSystem
	{
		public override void Load()
		{
			if (Main.dedServ) return;
			Protection.Brancher(typeof(TerraVoxel.Core.ObjectItems), "LightOfBlock", (Func<Func<int, Vector3>, int, Vector3>)((orig, tuile) =>
				tuile == TileID.DiamondGemspark ? new Vector3(1.05f, 1.02f, 0.96f) : tuile == TileID.AmethystGemspark ? new Vector3(0.80f, 0.30f, 0.92f) : orig(tuile)), typeof(int));
		}
	}

	// Dans une faille, on ne voit que le niveau : ni carte, ni inventaire, ni infos par-dessus. Le nom commence par Z pour passer après tous les autres.
	public class ZEcranDeFaille : ModSystem
	{
		private static readonly HashSet<string> Garder = new() { "Foueville: Deux", "Vanilla: Player Chat", "Vanilla: Cursor", "Vanilla: Ingame Options", "Vanilla: Interface Logic 1", "Vanilla: Interface Logic 2", "Vanilla: Interface Logic 3", "Vanilla: Interface Logic 4" };
		public override void ModifyInterfaceLayers(List<Terraria.UI.GameInterfaceLayer> couches)
		{
			if (!Failles.Dedans || Fenetres.Menu) return;
			foreach (var c in couches) if (!Garder.Contains(c.Name)) c.Active = false;
		}
	}

	public static class Siege
	{
		public const string Etape = "Siège";
		public const int Loin = 104, Rayon = 37;

		public static int X => Etat.X + Loin;
		public static int Z => Etat.Z;
		public static int Sol => Math.Min(Etat.Sol + 105, 214);
		public static bool Debout => Etat.Fonde && Etat.Batis.Contains(Etape);
		public static bool Allume => Debout;
		public static bool Force; // pour l'essai
		public static bool Voulu => Etat.Fonde && !Etat.Batis.Contains(Etape) && Etat.Batis.Contains(Fontaine.Etape) && (NPC.downedMoonlord || Force); // elle n'apparaît qu'après le Seigneur de la Lune
		public static Vector3 Centre => new(X + 0.5f, Sol + 1f, Z + 0.5f);

		public static bool Contient(int x, int y, int z)
		{
			if (!Debout) return false;
			int dx = x - X, dz = z - Z;
			return dx * dx + dz * dz <= 40 * 40 && y >= Sol - 52 && y <= Sol + 40;
		}

		// La coque sous le toit : elle s'affine, descend tout droit, puis finit en pointe.
		private static float Coque(int k) => k < 9 ? 33f - 1.55f * k : k < 33 ? 20f : 20f - (k - 33) * 1.45f;

		public enum Bloc { Vide, Dalle, Bord, Mur, Vitre, Fenetre, Rose, Sol }

		// Cinq étages dans la tour, l'un au-dessus de l'autre : l'accueil en bas, la salle du conseil juste sous le toit.
		private static readonly int[] Sols = { 33, 27, 21, 15, 9 };
		public static Vector3 Etage(int n) => new(X + 0.5f, Sol - Sols[n], Z + 0.5f); // le milieu de l'étage, là où on pose les pieds
		public static int EtageDe(Vector3 p)
		{
			float dx = p.X - X - 0.5f, dz = p.Z - Z - 0.5f;
			if (!Debout || dx * dx + dz * dz > 33f * 33f) return -1;
			for (int n = 0; n < Sols.Length; n++) { float h = p.Y - (Sol - Sols[n]); if (h > -0.6f && h < (n == 4 ? 7.5f : 5f)) return n; }
			return -1;
		}

		private static Bloc Dedans(int dx, int dz, int k, float r)
		{
			if (k > 33 || k < 1) return Bloc.Vide;
			if (k is 33 or 27 or 21 or 15 or 9) return ((dx % 6 + 6) % 6 == 3 && (dz % 6 + 6) % 6 == 3) ? (dx + dz) % 4 == 0 ? Bloc.Rose : Bloc.Fenetre : Bloc.Sol; // le sol, et la lumière de l'étage d'en dessous
			int n = k > 27 ? 0 : k > 21 ? 1 : k > 15 ? 2 : k > 9 ? 3 : 4, h = Sols[n] - k, ax = Math.Abs(dx), az = Math.Abs(dz);
			if (dx * dx + (az - 14) * (az - 14) < 12 || r > 17.5f && n < 4) return Bloc.Vide; // les ascenseurs restent libres
			switch (n)
			{
				case 0: // l'accueil : un comptoir rond et quatre piliers
					if (h == 1 && r > 4.3f && r < 5.6f && dz > -3) return Bloc.Bord;
					return (ax is 10 or 11) && (az is 6 or 7) ? h == 3 ? Bloc.Rose : Bloc.Mur : Bloc.Vide;
				case 1: // les bureaux : des rangées et leurs cloisons
					if (r > 16.5f || ax < 2) return Bloc.Vide;
					if ((ax % 6 is 2 or 3) && az % 5 == 2) return h == 1 ? Bloc.Bord : Bloc.Vide;
					return ax % 6 == 4 && (az % 5 is 1 or 2) ? h <= 2 ? Bloc.Vitre : Bloc.Vide : Bloc.Vide;
				case 2: // la machine à café, énorme, au milieu
					if (ax <= 2 && az <= 2) return h <= 4 ? ax == 0 && az == 2 && h == 2 || az == 0 && ax == 2 && h == 2 ? Bloc.Rose : h == 3 ? Bloc.Bord : Bloc.Mur : Bloc.Vide;
					return h == 1 && (ax is 9 or 10) && (az is 3 or 4) ? Bloc.Bord : Bloc.Vide;
				case 3: // la comptabilité : des allées d'armoires
					return az % 5 == 2 && r < 16f && (dx + 40 + az / 5 * 4) % 9 > 2 && h <= 3 ? h == 2 ? Bloc.Bord : Bloc.Mur : Bloc.Vide;
				default: // la salle du conseil : la très longue table
					return h == 1 && ax <= 1 && az <= 8 ? Bloc.Vitre : Bloc.Vide;
			}
		}

		// Ce qu'il y a à « h » blocs au-dessus du toit (négatif : en dessous).
		public static Bloc Plan(int dx, int dz, int h)
		{
			float r = MathF.Sqrt(dx * dx + dz * dz);
			if (h == 0 || h == -1) return r > Rayon + 0.3f ? Bloc.Vide : r > 34.6f ? Bloc.Bord : h == 0 && (Math.Abs(r - 18f) < 0.55f || Math.Abs(r - 27.5f) < 0.5f) ? Bloc.Bord : Bloc.Dalle;
			if (h == 1) return r > 36.2f && r <= Rayon + 0.3f ? Bloc.Vitre : Bloc.Vide;
			if (h > 0) return Bloc.Vide;
			int k = -h - 1;
			if (k > 45) return k < 51 && r < 1.2f ? Bloc.Rose : Bloc.Vide;
			float c = Coque(k), plus = Coque(k - 1), moins = k >= 45 ? 0f : Coque(k + 1);
			if (r > c + 0.3f) return Bloc.Vide;
			if (r < Math.Min(c, moins) - 1.1f && r < plus - 1.9f) return Dedans(dx, dz, k, r);
			if (k is > 9 and < 32 && k % 5 is 1 or 2 && k is > 9 and < 32)
			{
				float a = (MathF.Atan2(dz, dx) / MathF.Tau + 1f) * 20f % 1f;
				if (a is > 0.22f and < 0.78f) return k / 5 % 3 == 1 ? Bloc.Rose : Bloc.Fenetre;
			}
			return k is 9 or 33 ? Bloc.Bord : Bloc.Mur;
		}

		public const int Bas = -52, Haut = 30;

		// Pose les couches de « de » à « a » (comptées depuis le toit). « touche » reçoit les colonnes changées.
		public static IEnumerator<bool> Batir(VoxelWorld w, Func<int, byte> bloc, int de = Bas, int a = Haut, Action<int, int, int> touche = null)
		{
			byte B(int o, byte sinon) { byte b = bloc(o); return b == 0 ? sinon : b; }
			byte sol = B(ItemID.MarbleBlock, BlockId.Stone), dalle = B(ItemID.ObsidianBrick, BlockId.Stone), bord = B(ItemID.CobaltBrick, dalle), mur = B(ItemID.DemoniteBrick, dalle), vitre = B(ItemID.Glass, bord), bleu = B(ItemID.DiamondGemsparkBlock, bord), rose = B(ItemID.AmethystGemsparkBlock, bleu);
			for (int dx = -Rayon - 2; dx <= Rayon + 2; dx++)
			{
				for (int dz = -Rayon - 2; dz <= Rayon + 2; dz++)
					for (int h = a; h >= de; h--)
					{
						int x = X + dx, y = Sol + h, z = Z + dz;
						byte veut = Plan(dx, dz, h) switch { Bloc.Dalle => dalle, Bloc.Sol => sol, Bloc.Bord => bord, Bloc.Mur => mur, Bloc.Vitre => vitre, Bloc.Fenetre => bleu, Bloc.Rose => rose, _ => 0 };
						if (h > 0) w.RemoveObjectAt(x, y, z, out _);
						if (w.GetBlock(x, y, z) != veut) { if (h > 0) w.SetLiquid(x, y, z, 0, 0); w.SetBlock(x, y, z, veut); touche?.Invoke(x, y, z); }
					}
				yield return true;
			}
		}
	}
}
