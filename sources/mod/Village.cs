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
using TerraVoxel.Net;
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

		public override void ClearWorld() { _travaux.Clear(); _dus.Clear(); (Batisseur, _depuis, _tour, _attendu) = (-1, 0, 0, false); _tente = _siege = false; }

		// ---- Maisons gagnées mais pas encore construites : on attend que le village soit chargé.
		// Un serveur dédié n'a pas le terrain sous la main : il confie le chantier à un joueur qui se trouve près du village.
		private static readonly List<string> _dus = new();
		public static int Batisseur = -1; // ce joueur a le droit de modifier le village le temps du chantier
		private static int _depuis, _tour, _repos;
		private static bool _attendu, _tente;

		// Où se trouvent les maisons déjà bâties (leur porte), pour la fumée et les oiseaux.
		public static IEnumerable<(int X, int Z)> Baties => Maisons.Where(m => Etat.Batis.Contains(m.Etape)).Select(m => (Etat.X + m.X, Etat.Z + m.Z));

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
			// Un serveur tout neuf bâtit son village tout seul, avant que quelqu'un entre.
			if (Main.dedServ && !Etat.Fonde && !_tente)
			{
				_tente = true;
				if (TerraVoxel.Net.Game.NetGlue.Server == null)
					try { Foueville.Moi.Logger.Info("Village : " + FonderServeur()); } catch (Exception e) { Foueville.Moi.Logger.Error("Village : " + e); }
			}
			if (Main.dedServ && Etat.Fonde && !_tente && !Etat.Batis.Contains(Fontaine.Etape)) // un village d'avant la fontaine
			{
				_tente = true;
				if (TerraVoxel.Net.Game.NetGlue.Server == null)
					try { Foueville.Moi.Logger.Info("Fontaine : " + FontaineServeur()); } catch (Exception e) { Foueville.Moi.Logger.Error("Fontaine : " + e); }
			}
			if (Main.netMode == NetmodeID.SinglePlayer && !Main.gameMenu && Etat.Fonde && !Occupe && Main.GameUpdateCount % 60 == 0 && Jeu.Pret && !Etat.Batis.Contains(Fontaine.Etape) && Charge("Départ"))
			{
				_travaux.Enqueue(Bassin());
				_travaux.Enqueue(Faire(() =>
				{
					Etat.Batis.Add(Fontaine.Etape);
					byte[] ou = Arrivee(Jeu.G.World);
					typeof(VoxelGame).GetField("_spawnX", Jeu.Tout)?.SetValue(Jeu.G, BitConverter.ToInt32(ou, 0));
					typeof(VoxelGame).GetField("_spawnZ", Jeu.Tout)?.SetValue(Jeu.G, BitConverter.ToInt32(ou, 4));
					if (Math.Abs(Jeu.Pos.X - Etat.X) < 7 && Math.Abs(Jeu.Pos.Z - Etat.Z) < 7 && Jeu.Pos.Y < Etat.Sol + 12) Jeu.AllerAuSpawn(); // pas coincé dans la pierre
				}));
			}
			if (Main.dedServ && Siege.Voulu && !_siege && !Main.player.Any(p => p.active)) // personne n'est là : elle sera debout à leur arrivée
			{
				_siege = true;
				try { Foueville.Moi.Logger.Info("Siège : " + SiegeServeur()); } catch (Exception e) { Foueville.Moi.Logger.Error("Siège : " + e); }
			}
			Tour.Avancer();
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

		private static bool _siege;

		internal static bool SiegeCharge()
		{
			for (int dx = -48; dx <= 48; dx += 16)
				for (int dz = -48; dz <= 48; dz += 16)
					if (!Jeu.G.World.IsLoaded(Siege.X + dx, Siege.Z + dz)) return false;
			return true;
		}

		// La tour est bâtie au démarrage du serveur, avant l'arrivée du premier joueur.
		private static string SiegeServeur()
		{
			var coeur = Coeur();
			VoxelWorld la = coeur?.World;
			if (la?.Store == null) return "monde non enregistré";
			var chrono = Stopwatch.StartNew();
			VoxelWorld w = Ouvrir(la, Siege.X, Siege.Sol, Siege.Z);
			if (w == null) return "terrain trop long à charger";
			_serveur = w;
			Protection.Chantier = true;
			try
			{
				w.BeginEdits();
				for (var t = Siege.Batir(w, Bloc); t.MoveNext();) { }
				w.EndEdits();
				w.Save(true);
				coeur.Keep(true);
				Etat.Batis.Add(Siege.Etape);
			}
			finally { Protection.Chantier = false; _serveur = null; }
			return $"construit en {Siege.X},{Siege.Sol},{Siege.Z} en {chrono.Elapsed.TotalSeconds:0.0} s";
		}

		private static VoxelWorld _serveur;
		private static VoxelWorld Terrain3D => _serveur ?? Jeu.G.World;

		// 3D Terraria n'ouvre son monde qu'à l'arrivée du premier joueur : on l'ouvre un peu plus tôt.
		internal static NetServerCore Coeur()
		{
			if (TerraVoxel.Net.Game.NetGlue.Server == null) typeof(TerraVoxel.Net.Game.NetGlue).GetMethod("StartServer", Jeu.Tout).Invoke(null, null);
			return TerraVoxel.Net.Game.NetGlue.Server;
		}

		internal static VoxelWorld Ouvrir(VoxelWorld la, int x, int sol, int z)
		{
			TerrainGenerator g = la.Generator;
			var w = new VoxelWorld(la.Seed, 7, la.Store, g.HillsideCaves, g.CrimsonJaws, g.SurfaceCaves, g.SparsePalms, g.BrokenHills, g.Groves, g.TreeStands, true, g.Relics, (int)(typeof(TerrainGenerator).GetProperty("LandKind", Jeu.Tout)?.GetValue(g) ?? typeof(TerrainGenerator).GetField("LandKind", Jeu.Tout)?.GetValue(g) ?? 8));
			PropertyInfo loin = typeof(TerrainGenerator).GetProperty("HallowAcross", Jeu.Tout);
			loin?.SetValue(w.Generator, loin.GetValue(g));
			w.SetViewHeight(sol);
			bool Pret() { for (int dx = -64; dx <= 64; dx += 16) for (int dz = -64; dz <= 64; dz += 16) if (!w.IsLoaded(x + dx, sol, z + dz)) return false; return true; }
			var chrono = Stopwatch.StartNew();
			while (!Pret()) { if (chrono.Elapsed.TotalSeconds > 60) return null; w.Update(x, z); System.Threading.Thread.Sleep(5); }
			return w;
		}

		// Herbes, cailloux, plantes et bois mort : la nature repoussera.
		private static bool Sauvage(string cle) => cle == null || cle.Split(':') is not { Length: >= 2 } c || !int.TryParse(c[1], out int t) || t is 3 or 5 or 20 or 24 or 27 or 28 or 61 or 71 or 73 or 74 or 82 or 83 or 84 or 110 or 113 or 185 or 186 or 187 or 201 or 227 or 254 or 488 or 590 or 637;

		public static byte[] Spawn => Coeur().Spawn;
		public static VoxelWorld Relire(out int x, out int z) { (x, z) = (Etat.X, Etat.Z); return Ouvrir(Coeur().World, x, Etat.Sol, z); }

		// Serveur dédié : le village est bâti avant l'arrivée du premier joueur, directement dans le monde enregistré.
		public static string FonderServeur()
		{
			var coeur = Coeur();
			if (!Main.dedServ || coeur == null) return "pas de monde 3D";
			if (Etat.Fonde) return "déjà fondé";
			VoxelWorld la = coeur.World;
			if (la.Store == null) return "monde non enregistré";
			TerrainGenerator g = la.Generator;
			var a = new object[] { g, 0, 0 };
			byte[] lu = la.Store.ReadBlob("spawn");
			if (lu is { Length: 8 }) (a[1], a[2]) = (BitConverter.ToInt32(lu, 0), BitConverter.ToInt32(lu, 4));
			else typeof(VoxelGame).GetMethod("FindSpawn", Jeu.Tout).Invoke(null, a);
			var (x, z) = ((int)a[1], (int)a[2]);
			int sol = g.HeightAt(x, z);
			var chrono = Stopwatch.StartNew();
			VoxelWorld w = Ouvrir(la, x, sol, z);
			if (w == null) return "terrain trop long à charger";
			(_serveur, _rate) = (w, false);
			Protection.Chantier = true;
			try
			{
				(Etat.X, Etat.Z, Etat.Sol, Etat.Rayon) = (x, z, sol, RayonVillage);
				// Ce que des joueurs ont posé en bordure est remis en place après le terrassement.
				var gardes = new List<ObjectRef>();
				for (int dx = -48; dx <= 48; dx++)
					for (int dz = -48; dz <= 48; dz++)
						if (Math.Max(Math.Abs(dx), Math.Abs(dz)) > RayonVillage)
							for (int y = sol - 10; y < sol + 26; y++)
								if (w.TryGetObjectAt(x + dx, y, z + dz, out ObjectRef o) && !Sauvage(o.Kind?.Key) && !gardes.Any(q => q.X == o.X && q.Y == o.Y && q.Z == o.Z)) gardes.Add(o);
				w.BeginEdits();
				for (var t = Terrain(x, z, sol); t.MoveNext();) { }
				foreach (ObjectRef o in gardes) Foueville.Moi.Logger.Info($"Village : {o.Kind.Key} remis : {w.PlaceObject(o.Placed.Kind, o.X, o.Y, o.Z, o.Placed.Facing, o.Placed.Mount)}");
				foreach (Maison m in Maisons.Where(m => m.Etape == "Départ")) for (var t = Batir(m); t.MoveNext();) { }
				for (var t = Bassin(); t.MoveNext();) { }
				w.EndEdits();
				w.Save(true);
				coeur.Spawn = Arrivee(la);
				coeur.Keep(true);
				Etat.Fonde = Etat.BossVerrouilles = true;
				Etat.Batis.Clear();
				if (!_rate) Etat.Batis.Add("Départ");
				Etat.Batis.Add(Fontaine.Etape);
			}
			finally { Protection.Chantier = false; _serveur = null; }
			return $"village fondé en {x},{sol},{z} en {chrono.Elapsed.TotalSeconds:0.0} s{(_rate ? ", une maison a raté" : "")}";
		}

		// Les joueurs arrivent devant la fontaine.
		private static byte[] Arrivee(VoxelWorld w)
		{
			var o = new byte[8];
			BitConverter.TryWriteBytes(o.AsSpan(0, 4), Etat.X);
			BitConverter.TryWriteBytes(o.AsSpan(4, 4), Etat.Z - Fontaine.Recul);
			try { w.Store?.WriteBlob("spawn", o); } catch (Exception e) { Foueville.Moi.Logger.Warn("Arrivée : " + e.Message); }
			return o;
		}

		private static string FontaineServeur()
		{
			var coeur = Coeur();
			VoxelWorld la = coeur?.World;
			if (la?.Store == null) return "monde non enregistré";
			VoxelWorld w = Ouvrir(la, Etat.X, Etat.Sol, Etat.Z);
			if (w == null) return "terrain trop long à charger";
			_serveur = w;
			Protection.Chantier = true;
			try
			{
				w.BeginEdits();
				for (var t = Bassin(); t.MoveNext();) { }
				w.EndEdits();
				w.Save(true);
				coeur.Spawn = Arrivee(la);
				coeur.Keep(true);
				Etat.Batis.Add(Fontaine.Etape);
			}
			finally { Protection.Chantier = false; _serveur = null; }
			return $"construite en {Etat.X},{Etat.Sol},{Etat.Z}";
		}

		private static IEnumerator<bool> Bassin()
		{
			VoxelWorld w = Terrain3D;
			byte B(int o, byte sinon) { byte b = Bloc(o); return b == 0 ? sinon : b; }
			byte brique = B(ItemID.GrayBrick, BlockId.Stone), dalle = B(ItemID.StoneSlab, brique), marbre = B(ItemID.MarbleBlock, dalle), or = B(ItemID.GoldBrick, marbre), fond = B(ItemID.BlueBrick, brique);
			for (int dx = -6; dx <= 6; dx++)
			{
				for (int dz = -6; dz <= 6; dz++)
				{
					int x = Etat.X + dx, z = Etat.Z + dz;
					for (int h = 14; h > 0; h--)
					{
						w.RemoveObjectAt(x, Etat.Sol + h, z, out _);
						if (w.GetBlock(x, Etat.Sol + h, z) != 0) { w.SetLiquid(x, Etat.Sol + h, z, 0, 0); w.SetBlock(x, Etat.Sol + h, z, 0); }
					}
				}
				yield return true;
			}
			for (int tour = 0; tour < 2; tour++) // la pierre d'abord, l'eau quand tout est fermé
				for (int dx = -6; dx <= 6; dx++)
				{
					for (int dz = -6; dz <= 6; dz++)
						for (int h = 0; h <= 9; h++)
						{
							int x = Etat.X + dx, y = Etat.Sol + h, z = Etat.Z + dz;
							Fontaine.Bloc b = Fontaine.Plan(dx, dz, h);
							if (h == 0 && b != Fontaine.Bloc.Fond || b == Fontaine.Bloc.Vide) continue;
							if (b == Fontaine.Bloc.Eau) { if (tour == 1) w.SetLiquid(x, y, z, BlockId.Water, LiquidCell.Full); }
							else if (tour == 0) w.SetBlock(x, y, z, b switch { Fontaine.Bloc.Marbre => marbre, Fontaine.Bloc.Or => or, Fontaine.Bloc.Fond => fond, _ => dalle });
						}
					yield return true;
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

		internal static byte Bloc(int objet)
		{
			Item i = ContentSamples.ItemsByType[objet];
			return BlockItems.BlockFor(i);
		}

		private static IEnumerator<bool> Terrain(int cx, int cz, int sol)
		{
			VoxelWorld w = Terrain3D;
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
			int lampe = Meuble(ItemID.LampPost);
			foreach (var (dx, dz) in new[] { (-8, -8), (8, -8), (-8, 8), (8, 8), (-24, -13), (24, -13), (-24, 13), (24, 13) })
			{
				if (lampe >= 0)
					w.PlaceObject(lampe, cx + dx, sol + 1, cz + dz, 0, ObjectMount.Floor);
				yield return true;
			}
		}

		private static IEnumerator<bool> Batir(Maison m)
		{
			VoxelWorld w = Terrain3D;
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
				if (m.Etape == "Départ" && _serveur == null) Jeu.Dire($"Maison de {m.Pnj} : {erreur}", Jeu.Rouge);
			}
			yield return true;
		}

		private static int Meuble(int objet) => _serveur != null ? MeubleServeur(objet) : ObjectItems.KindFor(ContentSamples.ItemsByType[objet]);

		// Un serveur dédié n'a pas les images des meubles : on lui donne leur nom et leur taille, les joueurs retrouvent le reste.
		private static int MeubleServeur(int objet)
		{
			(string cle, int tuile, int large, int haut) = objet switch
			{
				ItemID.WoodenDoor => ("Terraria:10:0:wide", 10, 2, 3), ItemID.WoodenTable => ("Terraria:14:0", 14, 3, 2),
				ItemID.WoodenChair => ("Terraria:15:0", 15, 1, 2), ItemID.LampPost => ("Terraria:92:0", 92, 1, 6), _ => ("Terraria:4:0", 4, 1, 1)
			};
			int n = ObjectKinds.Find(cle);
			if (n >= 0 && ObjectKinds.Get(n) is { Tile: >= 0 }) return n;
			var piece = ((RoomNeed, int, int))typeof(ObjectItems).GetMethod("RoomOfName", Jeu.Tout).Invoke(null, new object[] { cle });
			bool torche = tuile == 4;
			return ObjectKinds.Add(new ObjectKind { Key = cle, Tile = tuile, Item = objet, Wide = large, Tall = haut, OnFloor = true, OnWall = torche, Room = piece.Item1, Door = tuile == 10, WideDoor = tuile == 10 });
		}
	}
}
