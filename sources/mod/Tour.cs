using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Net;
using TerraVoxel.World;

namespace Foueville
{
	// Le Seigneur de la Lune est tombé : la tour de MiniCorp pousse dans le ciel, devant tout le monde, de sa pointe jusqu'au toit.
	public class Tour : ModSystem
	{
		private const int Couches = 3, Pas = 24, Attente = 60 * 13; // elle attend la fin de son apparition
		private static int _delai = -1, _h;
		private static VoxelWorld _monde;
		private static readonly Dictionary<(int, int, int), SectionSnapshot> _avant = new();
		private static float _tremble; private static int _n;
		public static float Monte = -1f; // chez le joueur : où en est la construction, de 0 à 1

		public override void ClearWorld() => Oublier();
		private static void Oublier() { (_delai, _h, _monde, Monte, _tremble) = (-1, 0, null, -1f, 0f); _avant.Clear(); Siege.Force = false; }

		// Chez l'hôte, à chaque instant.
		internal static void Avancer()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || Main.gameMenu) return;
			if (!Siege.Voulu) { if (_monde != null) Oublier(); return; }
			bool solo = Main.netMode == NetmodeID.SinglePlayer;
			if (solo && (!Jeu.Pret || Village.Occupe)) return;
			if (_delai < 0) (_delai, _h) = (Siege.Force ? 60 : Attente, Siege.Bas);
			if (_delai > 0) { _delai--; return; }
			if (_monde == null)
			{
				if (solo) { if (!Village.SiegeCharge()) return; _monde = Jeu.G.World; } // en solo, elle attend qu'on soit assez près
				else
				{
					var coeur = Village.Coeur();
					if (coeur?.World?.Store == null) { _delai = 600; return; }
					_monde = Village.Ouvrir(coeur.World, Siege.X, Siege.Sol, Siege.Z);
					if (_monde == null) { _delai = 600; return; }
				}
				Dire(0);
			}
			if (Main.GameUpdateCount % Pas != 0) return;
			int a = Math.Min(Siege.Haut, _h + Couches - 1);
			if (_h > 2) a = Siege.Haut; // au-dessus du toit il n'y a que de l'air à dégager
			var change = new HashSet<(int, int, int)>();
			Protection.Chantier = true;
			_monde.BeginEdits();
			try
			{
				void Touche(int x, int y, int z)
				{
					var c = (x >> 4, z >> 4, Morceau(y));
					change.Add(c);
				}
				if (!solo) // l'état d'avant, pour n'envoyer que ce qui change
					for (int cx = Siege.X - 40 >> 4; cx <= Siege.X + 40 >> 4; cx++)
						for (int cz = Siege.Z - 40 >> 4; cz <= Siege.Z + 40 >> 4; cz++)
							for (int cy = Morceau(Siege.Sol + _h); cy <= Morceau(Siege.Sol + a); cy++)
								if (!_avant.ContainsKey((cx, cz, cy)) && _monde.NetSnapshot(cx, cz, cy) is { } p) _avant[(cx, cz, cy)] = p;
				for (var t = Siege.Batir(_monde, Village.Bloc, _h, a, Touche); t.MoveNext();) { }
			}
			finally { _monde.EndEdits(); Protection.Chantier = false; }
			if (!solo)
				foreach (var c in change)
				{
					SectionSnapshot apres = _monde.NetSnapshot(c.Item1, c.Item2, c.Item3);
					if (apres == null || !_avant.TryGetValue(c, out var avant)) continue;
					Village.Coeur().Happen(SectionDiff.Between(avant, apres, VoxelWorld.NetKindKey));
					_avant[c] = apres; _n++;
				}
			_h = a + 1;
			if (_h <= Siege.Haut) return;
			Etat.Batis.Add(Siege.Etape);
			if (!solo) { Village.Coeur()?.Keep(false); Etat.Partager(); }
			Foueville.Moi.Logger.Info($"Siège : debout, {_n} morceaux envoyés, {_avant.Count} suivis");
			Dire(1);
			Oublier();
		}

		// Le monde est découpé en morceaux plus hauts qu'un cube de 16.
		private static int Morceau(int y) { int s = 0; while (s < 15 && y >= Column.SectionTop(s)) s++; return s; }

		private static void Dire(byte quoi)
		{
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(8, p => p.Write(quoi));
			else Voir(quoi);
		}

		public static float Duree => (float)Math.Ceiling((3 - Siege.Bas) / (float)Couches) * Pas / 60f;

		// Chez le joueur : la terre gronde pendant qu'elle monte, puis tout s'allume.
		public static void Voir(byte quoi)
		{
			if (Main.dedServ || !Jeu.Pret) return;
			if (quoi == 0)
			{
				(Monte, _tremble) = (0f, Duree + 1f);
				SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Monte") { Volume = 1f });
				Ecran.Annoncer("Regardez le ciel...");
				return;
			}
			(Monte, _tremble) = (-1f, 0f);
			SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Boum") { Volume = 1f });
			SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Cloche") { Volume = 1f, Pitch = -0.3f });
			PatronScene.Secouer(1f);
			PatronScene.Dire("tour", null, true);
			Jeu.Dire("Le siège de MiniCorp est sorti du ciel, à côté du village. Un ascenseur brille au pied de la place.", new Color(236, 110, 255));
		}

		public override void PostUpdateEverything()
		{
			if (Main.dedServ || _tremble <= 0f || !Jeu.Pret) return;
			_tremble -= 1f / 60f;
			Monte = Math.Min(1f, Monte + 1f / 60f / Duree);
			float loin = Vector2.Distance(new(Jeu.Pos.X, Jeu.Pos.Z), new(Siege.X, Siege.Z));
			if (loin < 260f) PatronScene.Secouer(0.5f * (1f - loin / 260f));
			if (Main.GameUpdateCount % 40 == 0) SoundEngine.PlaySound(SoundID.DD2_EtherianPortalOpen with { Volume = 0.6f, Pitch = -0.6f + Monte });
		}
	}
}
