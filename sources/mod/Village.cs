using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.World;

namespace Foueville
{
	// Le village du spawn : 3 maisons au départ, puis une ou plusieurs à chaque boss battu.
	public class Village : ModSystem
	{
		public const int RayonVillage = 38;

		private record Maison(string Etape, string Pnj, int Plan, int Bois, int Pierre, int X, int Z);

		// Plans de 3D Terraria : 1 chalet, 2 longue maison, 3 cottage en pierre, 4 véranda, 5 tour de guet, 7 lodge.
		private static readonly Maison[] Maisons =
		{
			new("Départ", "Guide", 1, ItemID.Wood, ItemID.GrayBrick, 0, -18),
			new("Départ", "Marchand", 4, ItemID.BorealWood, ItemID.RedBrick, -19, -18),
			new("Départ", "Infirmière", 3, ItemID.Pearlwood, ItemID.RedBrick, 19, -18),
			new("Roi Slime", "Peintre", 4, ItemID.PalmWood, ItemID.BlueBrick, -16, 8),
			new("Œil de Cthulhu", "Dryade", 1, ItemID.RichMahogany, ItemID.StoneBlock, 16, 8),
			new("Boss du mal", "Tavernier", 2, ItemID.Wood, ItemID.RedBrick, 0, 18),
			new("Reine des abeilles", "Sorcier", 5, ItemID.RichMahogany, ItemID.MudstoneBlock, 16, -8),
			new("Squeletron", "Tailleur", 3, ItemID.BorealWood, ItemID.BlueBrick, -19, 18),
			new("Squeletron", "Mécanicienne", 7, ItemID.PalmWood, ItemID.IronBrick, 19, 18),
			new("Cerfclope", "Zoologiste", 1, ItemID.BorealWood, ItemID.SnowBrick, -16, -8)
		};

		private static readonly Queue<IEnumerator<bool>> _travaux = new();
		public static bool Occupe => _travaux.Count > 0;
		public static int Total => Maisons.Length;
		public static int Debout => Maisons.Count(m => Etat.Batis.Contains(m.Etape));

		public override void ClearWorld() { _travaux.Clear(); _dus.Clear(); (Batisseur, _depuis, _tour, _attendu) = (-1, 0, 0, false); }

		// ---- Maisons gagnées mais pas encore construites : on attend que le village soit chargé.
		// Un serveur dédié n'a pas le terrain sous la main : il confie le chantier à un joueur qui se trouve près du village.
		private static readonly List<string> _dus = new();
		public static int Batisseur = -1; // ce joueur a le droit de modifier le village le temps du chantier
		private static int _depuis, _tour, _repos;
		private static bool _attendu;

		public static string Dus => string.Join("/", _dus);

		private static bool Charge(string etape) => Jeu.Pret && Maisons.Where(m => m.Etape == etape).All(m =>
		{
			for (int dx = -16; dx <= 16; dx += 8)
				for (int dz = -16; dz <= 16; dz += 8)
					if (!Jeu.G.World.IsLoaded(Etat.X + m.X + dx, Etat.Z + m.Z + dz)) return false;
			return true;
		});

		private static string Noms(string etape) => string.Join(" et ", Maisons.Where(m => m.Etape == etape).Select(m => m.Pnj));

		private static void Annoncer(string t, Color c)
		{
			if (Main.dedServ) Terraria.Chat.ChatHelper.BroadcastChatMessage(Terraria.Localization.NetworkText.FromLiteral(t), c);
			else Jeu.Dire(t, c);
		}

		private static void Envoyer(byte quoi, string etape, int a = -1)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)13); p.Write(quoi); p.Write(etape);
			p.Send(a);
		}

		private static void Suivre()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || _dus.Count == 0 || Main.GameUpdateCount % 60 != 0) return;
			if (_repos > 0) { _repos--; return; }
			string etape = _dus[0];
			if (!Main.dedServ)
			{
				if (Occupe) return;
				if (Charge(etape)) { _dus.RemoveAt(0); _attendu = false; Construire(etape); return; }
			}
			else if (Batisseur >= 0)
			{
				if (++_depuis > 90 || !Main.player[Batisseur].active) Batisseur = -1; // parti ou coincé : un autre s'en chargera
				return;
			}
			else
				for (int i = 0; i < 255; i++)
				{
					_tour = (_tour + 1) % 255;
					if (!Main.player[_tour].active) continue;
					Envoyer(0, etape, _tour);
					break;
				}
			if (_attendu || ++_depuis < 4) return;
			(_attendu, _depuis) = (true, 0);
			Annoncer($"{etape} : victoire ! La maison de {Noms(etape)} se construira dès que quelqu'un passera au village.", Jeu.Vert);
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			byte quoi = r.ReadByte();
			string etape = r.ReadString();
			if (!Main.dedServ)
			{
				if (quoi != 0 || Occupe || !Etat.Fonde || !Charge(etape)) return;
				Envoyer(1, etape);
				Construire(etape, true);
			}
			else if (quoi == 1 && Batisseur < 0 && _dus.Contains(etape)) (Batisseur, _depuis) = (de, 0);
			else if (quoi is 2 or 3 && de == Batisseur)
			{
				Batisseur = -1;
				if (quoi == 3) _repos = 5;
				if (quoi == 3 || !_dus.Remove(etape)) return;
				(_attendu, _depuis) = (false, 0);
				Etat.Batis.Add(etape);
				Etat.Partager();
				Annoncer($"{etape} : victoire ! Nouvelle maison au village : {Noms(etape)}. {Debout} sur {Total}.", Jeu.Vert);
			}
		}

		public override void PostUpdateEverything()
		{
			Suivre();
			if (_travaux.Count == 0 || !Jeu.Pret)
				return;
			VoxelWorld monde = Jeu.G.World;
			var chrono = Stopwatch.StartNew();
			Protection.Chantier = true;
			monde.BeginEdits();
			try
			{
				while (_travaux.Count > 0 && chrono.ElapsedMilliseconds < 8)
				{
					if (!_travaux.Peek().MoveNext())
						_travaux.Dequeue();
				}
			}
			catch (Exception e)
			{
				_travaux.Clear();
				Foueville.Moi.Logger.Error("Village : " + e);
				Banc.Noter("ERREUR village: " + e);
				Jeu.Dire("Le chantier du village s'est arrêté (voir client.log).", Jeu.Rouge);
			}
			finally
			{
				monde.EndEdits();
				Protection.Chantier = false;
			}
		}

		public static void Fonder()
		{
			var (x, z) = Jeu.SpawnDuMonde();
			for (int dx = -48; dx <= 48; dx += 16)
				for (int dz = -48; dz <= 48; dz += 16)
					if (!Jeu.G.World.IsLoaded(x + dx, z + dz))
					{
						Jeu.Dire("Va au spawn et attends que le terrain soit chargé, puis réessaie.", Jeu.Rouge);
						return;
					}
			int sol = Jeu.G.World.Generator.HeightAt(x, z);
			_travaux.Enqueue(Terrain(x, z, sol));
			_travaux.Enqueue(Faire(() =>
			{
				(Etat.X, Etat.Z, Etat.Sol, Etat.Rayon) = (x, z, sol, RayonVillage);
				Etat.Fonde = Etat.BossVerrouilles = true;
				Etat.Batis.Clear();
			}));
			Construire("Départ");
			_travaux.Enqueue(Faire(() => Jeu.AllerAuSpawn()));
			Jeu.Dire("Construction du village de Foueville...", Jeu.Or);
		}

		public static void Victoire(string boss)
		{
			if (!Etat.Batis.Contains(boss) && !_dus.Contains(boss) && Maisons.Any(m => m.Etape == boss))
				_dus.Add(boss);
		}

		private static bool _rate;
		private static void Construire(string etape, bool pourServeur = false)
		{
			_travaux.Enqueue(Faire(() => _rate = false));
			foreach (Maison m in Maisons.Where(m => m.Etape == etape))
				_travaux.Enqueue(Batir(m));
			_travaux.Enqueue(Faire(() =>
			{
				if (pourServeur) { Envoyer(_rate ? (byte)3 : (byte)2, etape); return; }
				if (_rate && etape != "Départ") { _dus.Add(etape); _repos = 5; return; } // le terrain finit de charger : on réessaie dans 5 secondes
				Etat.Batis.Add(etape);
				Etat.Partager();
				string noms = Noms(etape);
				Jeu.Dire(etape == "Départ" ? "Le village est prêt : 3 maisons sur " + Total + "." : $"{etape} : victoire ! Nouvelle maison au village : {noms}. {Debout} sur {Total}.", Jeu.Vert);
				SoundEngine.PlaySound(SoundID.AchievementComplete);
			}));
		}

		private static IEnumerator<bool> Faire(Action a)
		{
			a();
			yield break;
		}

		private static byte Bloc(int objet)
		{
			Item i = ContentSamples.ItemsByType[objet];
			return BlockItems.BlockFor(i);
		}

		private static IEnumerator<bool> Terrain(int cx, int cz, int sol)
		{
			VoxelWorld w = Jeu.G.World;
			byte pierre = Bloc(ItemID.GrayBrick), dalle = Bloc(ItemID.StoneSlab);
			if (pierre == 0) pierre = BlockId.Stone;
			if (dalle == 0) dalle = pierre;
			const int bord = 10;
			for (int dx = -RayonVillage - bord; dx <= RayonVillage + bord; dx++)
			{
				for (int dz = -RayonVillage - bord; dz <= RayonVillage + bord; dz++)
				{
					int x = cx + dx, z = cz + dz;
					// Au bord, la pente rejoint doucement le terrain d'origine.
					int hors = Math.Max(0, Math.Max(Math.Abs(dx), Math.Abs(dz)) - RayonVillage);
					int haut = Math.Clamp(w.HighestSolid(x, z), sol - 60, sol + 60);
					int but = hors == 0 ? sol : Math.Clamp(w.Generator.HeightAt(x, z), sol - hors, sol + hors);
					for (int y = Math.Max(haut, sol) + 26; y > but; y--)
					{
						if (w.RemoveObjectAt(x, y, z, out _))
							continue;
						if (w.GetBlock(x, y, z) != 0)
							w.SetBlock(x, y, z, 0);
					}
					bool allee = hors == 0 && (Math.Abs(dx) <= 2 || Math.Abs(dz) <= 2 || Math.Abs(dz) >= 14 && Math.Abs(dz) <= 17 && Math.Abs(dx) <= 26 || Math.Abs(dx) >= 13 && Math.Abs(dx) <= 15 && Math.Abs(dz) <= 14);
					bool place = dx * dx + dz * dz <= 100;
					for (int y = but; y > but - 8; y--)
					{
						byte veut = y < but ? BlockId.Dirt : place ? ((dx * dx + dz * dz) % 7 < 3 ? dalle : pierre) : allee ? pierre : BlockId.Grass;
						if (y == but || !w.IsSolid(x, y, z))
							w.SetBlock(x, y, z, veut);
					}
				}
				yield return true;
			}
			int lampe = ObjectItems.KindFor(ContentSamples.ItemsByType[ItemID.LampPost]);
			foreach (var (dx, dz) in new[] { (-8, -8), (8, -8), (-8, 8), (8, 8), (-24, -13), (24, -13), (-24, 13), (24, 13) })
			{
				if (lampe >= 0)
					w.PlaceObject(lampe, cx + dx, sol + 1, cz + dz, 0, ObjectMount.Floor);
				yield return true;
			}
		}

		private static IEnumerator<bool> Batir(Maison m)
		{
			VoxelWorld w = Jeu.G.World;
			int px = Etat.X + m.X, pz = Etat.Z + m.Z, sol = Etat.Sol;
			bool cote = Math.Abs(m.Z) < 14;
			int face = ObjectShape.FacingAlong(cote ? -m.X : 0, cote ? 0 : -m.Z);
			Type type = typeof(VoxelWorld).Assembly.GetType("TerraVoxel.World.StarterHouse", true);
			object plan = Activator.CreateInstance(type, Jeu.Tout, null, new object[] { px, sol, pz, face, Meuble(ItemID.WoodenDoor), Meuble(ItemID.WoodenTable), Meuble(ItemID.WoodenChair), Meuble(ItemID.Torch), m.Plan }, null);
			var blocs = (byte[])type.GetField("BlockOf", Jeu.Tout).GetValue(plan);
			blocs[1] = Bloc(m.Bois);
			blocs[2] = Bloc(m.Pierre);
			// On creuse l'épaisseur du plancher pour que la porte soit au niveau de l'allée.
			object dessin = type.GetField("Design", Jeu.Tout).GetValue(plan);
			MethodInfo cellule = type.GetMethod("Cell", Jeu.Tout);
			int porte = (int)dessin.GetType().GetProperty("Door", Jeu.Tout).GetValue(dessin);
			int large = (int)Jeu.Lire(dessin, "Width"), fond = (int)Jeu.Lire(dessin, "Depth"), haut = (int)Jeu.Lire(dessin, "Height");
			for (int u = 0; u < large; u++)
			{
				for (int d = 0; d < fond; d++)
					for (int h = 0; h < haut; h++)
					{
						var c = (Vector3)cellule.Invoke(plan, new object[] { u - porte, h, d });
						int x = (int)c.X, y = (int)c.Y, z = (int)c.Z;
						w.RemoveObjectAt(x, y, z, out _);
						if (w.GetBlock(x, y, z) != 0)
							w.SetBlock(x, y, z, 0);
					}
				yield return true;
			}
			Func<int, int, int, bool> personne = (_, _, _) => false;
			var erreur = (string)type.GetMethod("Build", Jeu.Tout).Invoke(plan, new object[] { w, personne, null });
			Banc.Noter($"maison {m.Pnj}: {erreur ?? "ok"}");
			if (erreur != null)
			{
				_rate = true;
				Foueville.Moi.Logger.Warn($"Maison {m.Pnj} : {erreur}");
				if (m.Etape == "Départ") Jeu.Dire($"Maison de {m.Pnj} : {erreur}", Jeu.Rouge);
			}
			yield return true;
		}

		private static int Meuble(int objet) => ObjectItems.KindFor(ContentSamples.ItemsByType[objet]);
	}
}
