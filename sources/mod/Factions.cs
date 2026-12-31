using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerraVoxel.Core;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;
using TerraVoxel.World;

namespace Foueville
{
	public class Faction
	{
		public string Nom, Chef;
		public byte Teinte;
		public readonly Dictionary<string, string> Membres = new(); // empreinte -> pseudo
		public readonly HashSet<long> Terres = new();
		public Color Couleur => Factions.Teintes[Teinte % Factions.Teintes.Length];
		public int Limite => Math.Min(Factions.MaxTerres, Factions.TerresParMembre * Membres.Count);
	}

	public class Guerre
	{
		public string A, B;
		public long Debut, Fin; // secondes, heure universelle
		public byte Annonce;
		public bool Concerne(string f) => f != null && (A == f || B == f);
		public string Contre(string f) => A == f ? B : A;
	}

	// Factions, territoires et guerres. L'hôte décide de tout ; les joueurs reçoivent une copie.
	public class Factions : ModSystem
	{
		public const int ParMembreOrigine = 4, MaxOrigine = 20;
		public static int TerresParMembre = ParMembreOrigine, MaxTerres = MaxOrigine; // réglable par un admin
		public static readonly Color[] Teintes = { new(232, 84, 84), new(84, 146, 240), new(98, 205, 110), new(240, 176, 64), new(182, 112, 236), new(76, 208, 208), new(240, 120, 190), new(190, 190, 200) };

		public static readonly Dictionary<string, Faction> Toutes = new(StringComparer.OrdinalIgnoreCase);
		public static readonly List<Guerre> Guerres = new();
		public static int DelaiGuerre = 24 * 3600, DureeGuerre = 3600;
		private static readonly Dictionary<long, Faction> _terres = new();
		private static readonly Dictionary<string, HashSet<string>> _invites = new();
		private static readonly HashSet<string> _paix = new();
		private static readonly HashSet<string> _admins = new();
		public const string Patron = "MiniPrimestaff";
		private static string _patron;
		private static readonly string[] _ids = new string[256];
		private static readonly uint[] _coups = new uint[256];
		private static long _decalage;
		public static int Version;

		public static long Maintenant => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + _decalage;
		public static long Cle(int cx, int cz) => ((long)cx << 32) | (uint)cz;
		public static (int cx, int cz) DeCle(long c) => ((int)(c >> 32), (int)(uint)c);
		public static Faction Ici(int x, int z) => _terres.Count == 0 ? null : _terres.GetValueOrDefault(Cle(x >> 4, z >> 4));
		public static Faction De(string id) => id == null ? null : Toutes.Values.FirstOrDefault(f => f.Membres.ContainsKey(id));
		public static Faction Mienne => De(Identite.Moi);
		public static string IdDe(int joueur) => Main.netMode == NetmodeID.SinglePlayer ? Identite.Moi : _ids[joueur];
		public static bool EnGuerre(Faction a, Faction b) => a != null && b != null && a != b && Guerres.Any(g => g.Concerne(a.Nom) && g.Concerne(b.Nom) && g.Debut <= Maintenant && Maintenant < g.Fin);

		// Personne ne casse chez les autres, même en guerre. Les coffres s'ouvrent aux ennemis pendant la guerre.
		public static bool PeutConstruire(string id, int x, int z) => Ici(x, z) is not { } f || id != null && f.Membres.ContainsKey(id);
		public static bool PeutOuvrir(string id, int x, int z) => PeutConstruire(id, x, z) || EnGuerre(Ici(x, z), De(id));

		public override void Load()
		{
			Protection.Brancher(typeof(NetServerCore), "ChestAsk", DemandeCoffre, typeof(NetServerCore).GetNestedType("Client", Jeu.Tout), typeof(int), typeof(int), typeof(int), typeof(bool));
			if (!Main.dedServ)
				Protection.Brancher(typeof(VoxelGame), "UseChest", OuvrirCoffre, typeof(ObjectRef));
		}

		private delegate void OrigCoffre(VoxelGame jeu, ObjectRef coffre);
		private delegate void OrigDemande(NetServerCore soi, object client, int x, int y, int z, bool bref);

		private static void OuvrirCoffre(OrigCoffre orig, VoxelGame jeu, ObjectRef coffre)
		{
			Faction f = Ici(coffre.X, coffre.Z);
			if (Protection.Chantier || PeutOuvrir(Identite.Moi, coffre.X, coffre.Z))
				orig(jeu, coffre);
			else
				Ecran.Annoncer($"Coffre de {f.Nom} : il ne s'ouvre aux autres que pendant une guerre.");
		}

		private static void DemandeCoffre(OrigDemande orig, NetServerCore soi, object client, int x, int y, int z, bool bref)
		{
			int qui = (int)Jeu.Lire(client, "Id");
			if (!Main.dedServ || PeutOuvrir(_ids[qui], x, z))
			{
				orig(soi, client, x, y, z, bref);
				return;
			}
			Foueville.Moi.Logger.Info($"Coffre {x} {y} {z} refusé à {Main.player[qui].name}");
			var w = new NetWriter(NetMsg.ChestGrant);
			w.W.Write(x); w.W.Write(y); w.W.Write(z); w.W.Write(false); w.W.Write(false);
			w.Blob(null);
			Jeu.Methode(typeof(NetServerCore), "Send", typeof(int), typeof(byte[])).Invoke(soi, new object[] { qui, w.ToArray() });
		}

		// ---- Monde ----

		public override void ClearWorld()
		{
			Toutes.Clear(); Guerres.Clear(); _terres.Clear(); Invitations.Clear(); _invites.Clear(); _paix.Clear(); _admins.Clear();
			_patron = null;
			Array.Clear(_ids);
			(DelaiGuerre, DureeGuerre, _decalage) = (24 * 3600, 3600, 0);
			(TerresParMembre, MaxTerres) = (ParMembreOrigine, MaxOrigine);
			Version++;
		}

		private static void Ranger()
		{
			_terres.Clear();
			foreach (Faction f in Toutes.Values)
				foreach (long c in f.Terres)
					_terres[c] = f;
			Version++;
		}

		public override void SaveWorldData(TagCompound t)
		{
			if (_patron != null)
				t["patron"] = _patron;
			if (_admins.Count > 0)
				t["admins"] = _admins.ToList();
			if (Toutes.Count == 0 && DelaiGuerre == 24 * 3600 && DureeGuerre == 3600 && TerresParMembre == ParMembreOrigine && MaxTerres == MaxOrigine)
				return;
			using var m = new MemoryStream();
			Ecrire(new BinaryWriter(m));
			t["factions"] = m.ToArray();
		}

		public override void LoadWorldData(TagCompound t)
		{
			_patron = t.TryGet("patron", out string pa) ? pa : null;
			_admins.UnionWith(t.GetList<string>("admins"));
			if (!t.TryGet("factions", out byte[] d) || d.Length == 0)
				return;
			using var m = new MemoryStream(d);
			Lire(new BinaryReader(m), false);
			// Une guerre qui aurait eu lieu serveur éteint est repoussée, pas perdue.
			foreach (Guerre g in Guerres)
				if (g.Debut < Maintenant)
				{
					long duree = Math.Max(600, g.Fin - Math.Max(g.Debut, g.Annonce >= 4 ? Maintenant : g.Debut));
					(g.Debut, g.Fin, g.Annonce) = (Maintenant + 600, Maintenant + 600 + duree, 1);
				}
		}

		private static void Ecrire(BinaryWriter w)
		{
			w.Write((byte)2);
			w.Write(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
			w.Write(DelaiGuerre); w.Write(DureeGuerre);
			w.Write((short)TerresParMembre); w.Write((short)MaxTerres);
			w.Write((short)Toutes.Count);
			foreach (Faction f in Toutes.Values)
			{
				w.Write(f.Nom); w.Write(f.Chef); w.Write(f.Teinte);
				w.Write((short)f.Membres.Count);
				foreach (var (id, nom) in f.Membres) { w.Write(id); w.Write(nom); }
				w.Write((short)f.Terres.Count);
				foreach (long c in f.Terres) w.Write(c);
			}
			w.Write((short)Guerres.Count);
			foreach (Guerre g in Guerres) { w.Write(g.A); w.Write(g.B); w.Write(g.Debut); w.Write(g.Fin); w.Write(g.Annonce); }
		}

		private static void Lire(BinaryReader r, bool reseau)
		{
			byte version = r.ReadByte();
			long heure = r.ReadInt64();
			if (reseau)
				_decalage = heure - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			DelaiGuerre = r.ReadInt32(); DureeGuerre = r.ReadInt32();
			(TerresParMembre, MaxTerres) = version >= 2 ? (r.ReadInt16(), r.ReadInt16()) : (ParMembreOrigine, MaxOrigine);
			Toutes.Clear(); Guerres.Clear();
			for (int n = r.ReadInt16(); n > 0; n--)
			{
				var f = new Faction { Nom = r.ReadString(), Chef = r.ReadString(), Teinte = r.ReadByte() };
				for (int k = r.ReadInt16(); k > 0; k--) { string id = r.ReadString(); f.Membres[id] = r.ReadString(); }
				for (int k = r.ReadInt16(); k > 0; k--) f.Terres.Add(r.ReadInt64());
				Toutes[f.Nom] = f;
			}
			for (int n = r.ReadInt16(); n > 0; n--)
				Guerres.Add(new Guerre { A = r.ReadString(), B = r.ReadString(), Debut = r.ReadInt64(), Fin = r.ReadInt64(), Annonce = r.ReadByte() });
			Ranger();
		}

		// ---- Réseau ----

		public static void Partager(int a = -1)
		{
			Ranger();
			if (Main.netMode != NetmodeID.Server)
				return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)3);
			Ecrire(p);
			p.Send(a);
		}

		public static void RecevoirTout(BinaryReader r)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient)
				Lire(r, true);
		}

		// Envoie un message à un joueur, ou à tous avec -1.
		internal static void Dire(int a, string t, Color c, bool bandeau = false)
		{
			if (Main.netMode == NetmodeID.SinglePlayer)
			{
				Jeu.Dire(t, c);
				return;
			}
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)5); p.Write(t); p.WriteRGB(c); p.Write(bandeau);
			p.Send(a);
			if (a < 0)
				Console.WriteLine(t);
		}

		public static void RecevoirMessage(BinaryReader r)
		{
			string t = r.ReadString(); Color c = r.ReadRGB(); bool bandeau = r.ReadBoolean();
			Jeu.Dire(t, c);
			if (bandeau)
				Ecran.Annoncer(t);
		}

		public static void Demander(string verbe, string reste = "")
		{
			var (x, _, z) = Jeu.Bloc(Jeu.Pos);
			if (Main.netMode == NetmodeID.SinglePlayer)
			{
				Executer(Main.myPlayer, verbe, reste, x, z);
				return;
			}
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)4); p.Write(verbe); p.Write(reste); p.Write(x); p.Write(z);
			p.Send();
		}

		public static void RecevoirDemande(BinaryReader r, int de)
		{
			string verbe = r.ReadString(), reste = r.ReadString();
			int x = r.ReadInt32(), z = r.ReadInt32();
			if (Main.netMode != NetmodeID.Server)
				return;
			if (PosServeur(de) is { } p) // la position connue de l'hôte prime sur celle que le joueur annonce
				(x, _, z) = Jeu.Bloc(p);
			Executer(de, verbe, reste, x, z);
		}

		private static Vector3? PosServeur(int j)
		{
			if (NetGlue.Server == null || Jeu.Lire(NetGlue.Server, "_clients") is not IDictionary d || !d.Contains(j) || !(bool)Jeu.Lire(d[j], "HasState"))
				return null;
			var s = (NetPlayerState)Jeu.Lire(d[j], "State");
			return new Vector3(s.X, s.Y, s.Z);
		}

		public static void RecevoirIdentite(BinaryReader r, int de)
		{
			string secret = r.ReadString();
			if (Main.netMode != NetmodeID.Server)
				return;
			_ids[de] = secret.Length is > 10 and < 100 ? Identite.Empreinte(secret) : null;
			if (De(_ids[de]) is { } f)
				f.Membres[_ids[de]] = Main.player[de].name;
			Partager(de);
			// Le pseudo du patron donne les droits d'admin. N'importe qui peut se renommer : le premier qui entre avec ce nom le garde, les autres sont refusés.
			if (Main.player[de].name.Trim().Equals(Patron, StringComparison.OrdinalIgnoreCase) && _ids[de] != _patron)
			{
				if (_patron != null || _ids[de] == null)
				{
					NetMessage.BootPlayer(de, Terraria.Localization.NetworkText.FromLiteral("Ce pseudo est réservé."));
					return;
				}
				_patron = _ids[de];
				Foueville.Moi.Logger.Info($"{Patron} est reconnu et devient admin.");
			}
			if (_ids[de] != null && (_ids[de] == _patron || _admins.Contains(_ids[de])))
				DonnerDroits(de, true);
		}

		// Invitations reçues par ce joueur, pour le bouton « Rejoindre ».
		public static readonly HashSet<string> Invitations = new(StringComparer.OrdinalIgnoreCase);
		private static void Inviter(int j, string f)
		{
			if (Main.netMode != NetmodeID.Server) return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)12); p.Write(f);
			p.Send(j);
		}
		public static void RecevoirInvitation(BinaryReader r)
		{
			string f = r.ReadString();
			if (Main.netMode == NetmodeID.MultiplayerClient) Invitations.Add(f);
		}

		// Une case choisie sur la carte arrive sous la forme « x z ».
		public const int PremierTerrain = 8;
		private static bool Case(string t, out int cx, out int cz)
		{
			cx = cz = 0;
			string[] m = t.Split(' ');
			return m.Length == 2 && int.TryParse(m[0], out cx) && int.TryParse(m[1], out cz) && Math.Abs(cx) < 1 << 24 && Math.Abs(cz) < 1 << 24;
		}

		// Pourquoi cette faction ne peut pas prendre ce terrain, ou rien si elle le peut. Le serveur et la carte utilisent la même règle.
		public static string Refus(Faction f, int cx, int cz)
		{
			if (_terres.GetValueOrDefault(Cle(cx, cz)) is { } deja) return deja == f ? "Ce terrain est déjà à vous." : $"Ce terrain est à {deja.Nom}.";
			for (int a = -1; a <= 2; a++)
				for (int b = -1; b <= 2; b++)
					if (Etat.Contient((cx + a << 4) - (a == 2 ? 1 : 0), (cz + b << 4) - (b == 2 ? 1 : 0))) return "Trop près du spawn.";
			if (f.Terres.Count >= f.Limite) return f.Limite >= MaxTerres ? $"Limite atteinte : {MaxTerres} terrains par faction." : $"Limite atteinte : {f.Limite} terrains ({TerresParMembre} par membre).";
			if (f.Terres.Count > 0 && !Voisins.Any(v => f.Terres.Contains(Cle(cx + v.Item1, cz + v.Item2)))) return "Le terrain doit toucher les vôtres.";
			return null;
		}
		public static readonly (int, int)[] Voisins = { (1, 0), (-1, 0), (0, 1), (0, -1) };

		private static void DonnerDroits(int j, bool oui)
		{
			Main.countsAsHostForGameplay[j] = oui;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)8); p.Write(oui);
			p.Send(j);
		}

		public static void RecevoirDroits(BinaryReader r)
		{
			bool oui = r.ReadBoolean();
			if (Main.netMode != NetmodeID.MultiplayerClient)
				return;
			Main.countsAsHostForGameplay[Main.myPlayer] = oui;
			Jeu.Dire(oui ? "Tu es admin de Foueville : touche F4 pour gérer." : "Tu n'es plus admin.", Jeu.Or);
		}

		// Depuis la console du serveur : admin <joueur>
		public static string Admin(string nom)
		{
			if (nom == "oublier")
			{
				_patron = null;
				return $"Le prochain {Patron} qui se connecte sera l'admin.";
			}
			Player p = Main.player.FirstOrDefault(q => q.active && q.name.Equals(nom, StringComparison.OrdinalIgnoreCase));
			string id = p == null ? null : _ids[p.whoAmI];
			if (id == null)
				return "Ce joueur n'est pas connecté.";
			return AdminDe(p.whoAmI);
		}

		public static bool EstPatron(int j) => j is >= 0 and < 255 && _patron != null && _ids[j] == _patron;

		public static string AdminDe(int j)
		{
			if (_ids[j] is not { } id)
				return "Ce joueur n'est pas reconnu.";
			bool oui = _admins.Add(id);
			if (!oui)
				_admins.Remove(id);
			DonnerDroits(j, oui);
			return Main.player[j].name + (oui ? " est admin." : " n'est plus admin.");
		}

		public override void PostUpdateEverything()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || Main.GameUpdateCount % 60 != 0)
				return;
			if (Main.dedServ)
				for (int i = 0; i < 255; i++)
					if (!Main.player[i].active)
						_ids[i] = null;
			bool change = false;
			for (int i = Guerres.Count - 1; i >= 0; i--)
			{
				Guerre g = Guerres[i];
				long avant = g.Debut - Maintenant;
				string noms = g.A + " contre " + g.B;
				byte etape = (byte)(avant <= 0 ? 4 : avant <= 60 ? 3 : avant <= 600 ? 2 : avant <= 3600 ? 1 : 0);
				if (Maintenant >= g.Fin)
				{
					Guerres.RemoveAt(i);
					Dire(-1, $"Guerre terminée : {noms}. Les coffres sont de nouveau fermés.", Jeu.Vert, true);
					change = true;
				}
				else if (etape > g.Annonce)
				{
					g.Annonce = etape;
					Dire(-1, etape == 4 ? $"La guerre commence : {noms} ! Fin dans {Duree(g.Fin - Maintenant)}." : $"Guerre {noms} dans {Duree(avant)}.", Jeu.Rouge, true);
					change = true;
				}
			}
			if (change)
				Partager();
		}

		public static string Duree(long s) => s >= 7200 ? $"{(s + 1800) / 3600} h" : s >= 3600 ? $"1 h {(s - 3600) / 60:00}" : s >= 60 ? $"{(s + 59) / 60} min" : $"{Math.Max(0, s)} s";

		// ---- Règles ----

		private static void Executer(int qui, string verbe, string reste, int x, int z)
		{
			string id = IdDe(qui), moi = Main.player[qui].name;
			void Non(string t) => Dire(qui, t, Jeu.Rouge);
			void Oui(string t) => Dire(qui, t, Jeu.Vert);
			if (id == null)
			{
				Non("Ton personnage n'est pas encore reconnu. Réessaie dans un instant.");
				return;
			}
			reste = reste.Trim();
			Faction f = De(id);
			bool chef = f?.Chef == id;
			Faction autre = reste.Length > 0 ? Toutes.GetValueOrDefault(reste) : null;

			if (verbe is "creer" or "rejoindre")
			{
				if (f != null) { Non($"Tu es déjà dans {f.Nom}."); return; }
			}
			else if (verbe == "limites")
			{
				string[] m = reste.Split(' ');
				if (Main.netMode == NetmodeID.Server && !Main.countsAsHostForGameplay[qui]) Non("Réservé aux admins.");
				else if (m.Length == 2 && int.TryParse(m[0], out int pm) && int.TryParse(m[1], out int mx))
				{
					(TerresParMembre, MaxTerres) = (Math.Clamp(pm, 1, 50), Math.Clamp(mx, 1, 500));
					Partager();
				}
				return;
			}
			else if (verbe == "delai")
			{
				string[] m = reste.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				if (Main.netMode == NetmodeID.Server && !Main.countsAsHostForGameplay[qui]) Non("Réservé à celui qui héberge la partie.");
				else if (m.Length != 2 || !int.TryParse(m[0], out int d) || !int.TryParse(m[1], out int l) || d < 0 || l < 1 || d > 20160 || l > 1440) Non("Il faut deux nombres : les minutes d'annonce, puis la durée.");
				else
				{
					(DelaiGuerre, DureeGuerre) = (d * 60, l * 60);
					Partager();
					Oui($"Guerres : annoncées {Duree(DelaiGuerre)} avant, durée {Duree(DureeGuerre)}.");
				}
				return;
			}
			else if (f == null) { Non("Tu n'as pas de faction. Crée-en une dans le menu Factions."); return; }

			if (verbe is "inviter" or "virer" or "guerre" or "paix" or "dissoudre" or "claim" or "unclaim" or "chef" && !chef)
			{
				Non("Réservé au chef de la faction.");
				return;
			}
			long ici = Cle(x >> 4, z >> 4);
			switch (verbe)
			{
				case "creer":
					if (reste.Length is < 3 or > 16 || !reste.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')) Non("Le nom doit faire 3 à 16 lettres ou chiffres, sans espace.");
					else if (autre != null) Non("Ce nom est déjà pris.");
					else
					{
						f = new Faction { Nom = reste, Chef = id, Teinte = (byte)Enumerable.Range(0, Teintes.Length).OrderBy(t => Toutes.Values.Count(o => o.Teinte == t)).First() };
						f.Membres[id] = moi;
						Toutes[reste] = f;
						Partager();
						Dire(-1, $"{moi} a fondé la faction {reste}.", Jeu.Or);
					}
					break;
				case "inviter":
				{
					Player p = Main.player.FirstOrDefault(q => q.active && q.whoAmI != qui && q.name.Equals(reste, StringComparison.OrdinalIgnoreCase));
					string pid = p == null ? null : IdDe(p.whoAmI);
					if (pid == null) Non("Joueur introuvable : " + reste);
					else if (De(pid) != null) Non(p.name + " a déjà une faction.");
					else
					{
						if (!_invites.TryGetValue(f.Nom, out var l)) _invites[f.Nom] = l = new HashSet<string>();
						l.Add(pid);
						Oui(p.name + " est invité.");
						Dire(p.whoAmI, $"{moi} t'invite dans {f.Nom}. Ouvre le menu Factions pour accepter.", Jeu.Or, true);
						Inviter(p.whoAmI, f.Nom);
					}
					break;
				}
				case "rejoindre":
					if (autre == null) Non("Cette faction n'existe pas.");
					else if (!_invites.TryGetValue(autre.Nom, out var inv) || !inv.Remove(id)) Non($"{autre.Nom} ne t'a pas invité.");
					else if (Guerres.Any(g => g.Concerne(autre.Nom))) Non("Impossible : cette faction a une guerre prévue.");
					else
					{
						autre.Membres[id] = moi;
						Partager();
						Dire(-1, $"{moi} rejoint {autre.Nom}.", Jeu.Or);
					}
					break;
				case "quitter":
					if (chef && f.Membres.Count > 1) Non("Donne d'abord ta place à un autre membre.");
					else if (Guerres.Any(g => g.Concerne(f.Nom))) Non("Impossible tant qu'une guerre est prévue ou en cours.");
					else
					{
						f.Membres.Remove(id);
						if (f.Membres.Count == 0) Toutes.Remove(f.Nom);
						Partager();
						Dire(-1, $"{moi} quitte {f.Nom}.", Jeu.Or);
					}
					break;
				case "virer":
				case "chef":
				{
					string m = f.Membres.FirstOrDefault(k => k.Key != id && k.Value.Equals(reste, StringComparison.OrdinalIgnoreCase)).Key;
					if (m == null) Non("Ce joueur n'est pas dans ta faction.");
					else
					{
						if (verbe == "chef") f.Chef = m;
						else f.Membres.Remove(m);
						Partager();
						Dire(-1, verbe == "chef" ? $"{reste} dirige maintenant {f.Nom}." : $"{reste} est exclu de {f.Nom}.", Jeu.Or);
					}
					break;
				}
				case "dissoudre":
					if (Guerres.Any(g => g.Concerne(f.Nom))) Non("Impossible tant qu'une guerre est prévue ou en cours.");
					else
					{
						Toutes.Remove(f.Nom);
						Partager();
						Dire(-1, $"La faction {f.Nom} est dissoute.", Jeu.Or);
					}
					break;
				case "claim":
				{
					bool carte = Case(reste, out int cx, out int cz);
					if (!carte) (cx, cz) = (x >> 4, z >> 4);
					string non = Refus(f, cx, cz);
					if (non != null) Non(non);
					else if (carte && f.Terres.Count == 0 && Math.Max(Math.Abs(cx - (x >> 4)), Math.Abs(cz - (z >> 4))) > PremierTerrain) Non("Ton premier terrain doit être près de toi.");
					else
					{
						f.Terres.Add(Cle(cx, cz));
						Partager();
						Oui($"Terrain pris ({f.Terres.Count} sur {f.Limite}). Il fait 16 x 16 blocs.");
					}
					break;
				}
				case "unclaim":
					if (Guerres.Any(g => g.Concerne(f.Nom))) Non("Impossible tant qu'une guerre est prévue ou en cours.");
					else if (!f.Terres.Remove(Case(reste, out int ux, out int uz) ? Cle(ux, uz) : ici)) Non("Ce terrain n'est pas à vous.");
					else { Partager(); Oui("Terrain rendu."); }
					break;
				case "guerre":
					if (autre == null || autre == f) Non("Choisis une autre faction qui existe.");
					else if (Guerres.Any(g => g.Concerne(f.Nom) || g.Concerne(autre.Nom))) Non("Une de vos deux factions a déjà une guerre prévue.");
					else if (f.Terres.Count == 0 || autre.Terres.Count == 0) Non("Il faut que les deux factions aient un territoire.");
					else
					{
						Guerres.Add(new Guerre { A = f.Nom, B = autre.Nom, Debut = Maintenant + DelaiGuerre, Fin = Maintenant + DelaiGuerre + DureeGuerre, Annonce = (byte)(DelaiGuerre <= 60 ? 3 : DelaiGuerre <= 600 ? 2 : DelaiGuerre <= 3600 ? 1 : 0) });
						_paix.Clear();
						Partager();
						Dire(-1, $"{f.Nom} déclare la guerre à {autre.Nom} ! Elle commence dans {Duree(DelaiGuerre)} et dure {Duree(DureeGuerre)}.", Jeu.Rouge, true);
					}
					break;
				case "paix":
				{
					Guerre g = Guerres.FirstOrDefault(k => k.Concerne(f.Nom));
					if (g == null) { Non("Aucune guerre en cours ou prévue."); break; }
					_paix.Add(f.Nom);
					if (_paix.Contains(g.A) && _paix.Contains(g.B))
					{
						Guerres.Remove(g);
						_paix.Clear();
						Partager();
						Dire(-1, $"{g.A} et {g.B} font la paix.", Jeu.Vert, true);
					}
					else Dire(-1, $"{f.Nom} propose la paix à {g.Contre(f.Nom)}. L'autre chef peut accepter dans le menu Factions.", Jeu.Or);
					break;
				}
				case "assaut": // prévient les défenseurs
				{
					Faction la = Ici(x, z);
					if (EnGuerre(la, f))
						for (int i = 0; i < 255; i++)
							if (Main.player[i].active && la.Membres.ContainsKey(IdDe(i) ?? ""))
								Dire(i, $"{moi} ({f.Nom}) force l'accès à un de vos coffres !", Jeu.Rouge, true);
					break;
				}
				default:
					Non("Action inconnue.");
					break;
			}
		}

		// ---- Combat entre joueurs, seulement entre factions en guerre et hors du spawn ----

		public static void Frapper(int cible, int degats, Vector3 pousse)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)7); p.Write((byte)cible); p.Write((byte)Main.myPlayer); p.Write(degats); p.Write(pousse.X); p.Write(pousse.Y); p.Write(pousse.Z);
			p.Send();
		}

		public static bool Ennemi(int j) => j >= 0 && j < 255 && Main.player[j].active && !Main.player[j].dead && EnGuerre(Mienne, Toutes.Values.FirstOrDefault(f => f.Membres.ContainsValue(Main.player[j].name)));

		public static void RecevoirCoup(BinaryReader r, int de)
		{
			int cible = r.ReadByte(), par = r.ReadByte(), degats = r.ReadInt32();
			var v = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
			if (Main.netMode == NetmodeID.Server)
			{
				Vector3? a = PosServeur(de), b = PosServeur(cible);
				if (!Main.player[cible].active || a == null || b == null || Main.GameUpdateCount - _coups[de] < 5 || !EnGuerre(De(_ids[de]), De(_ids[cible]))
					|| Vector3.Distance(a.Value, b.Value) > 100f || Etat.Contient((int)a.Value.X, (int)a.Value.Z) || Etat.Contient((int)b.Value.X, (int)b.Value.Z) || !(v.LengthSquared() < 10000f))
					return;
				_coups[de] = Main.GameUpdateCount;
				ModPacket p = Foueville.Moi.GetPacket();
				p.Write((byte)7); p.Write((byte)cible); p.Write((byte)de); p.Write(Math.Clamp(degats, 1, 400)); p.Write(v.X); p.Write(v.Y); p.Write(v.Z);
				p.Send(cible);
				return;
			}
			if (Jeu.Pret && cible == Main.myPlayer && !Main.LocalPlayer.dead)
				Combat.Subir(par, degats, v);
		}
	}

	// Reconnaît un joueur sans se fier à son pseudo : un secret rangé dans son personnage, dont on ne montre que l'empreinte.
	public class Identite : ModPlayer
	{
		private string _secret;
		public static string Moi => Main.gameMenu ? null : Empreinte(Main.LocalPlayer.GetModPlayer<Identite>().Secret);
		private string Secret => _secret ??= Guid.NewGuid().ToString("N");
		private static string _dernier, _empreinte;

		public static string Empreinte(string s)
		{
			if (s != _dernier)
				(_dernier, _empreinte) = (s, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("foueville" + s)))[..20]);
			return _empreinte;
		}

		public override void SaveData(TagCompound t) => t["secret"] = Secret;
		public override void LoadData(TagCompound t) => _secret = t.TryGet("secret", out string s) ? s : null;

		public override void OnEnterWorld()
		{
			if (Main.netMode != NetmodeID.MultiplayerClient)
				return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)6); p.Write(Secret);
			p.Send();
		}
	}

	public class CmdFaction : CommandeSimple
	{
		public override string Command => "f";
		public override string Usage => "/f creer | inviter | rejoindre | quitter | claim | unclaim | guerre | paix | assaut | chef | virer | dissoudre";
		public override string Description => "Factions, territoires et guerres";

		public override bool IsCaseSensitive => true; // sinon le jeu met les noms en minuscules

		protected override void Faire(string[] a)
		{
			if (a.Length == 0 || a[0] == "menu")
				Fenetres.Ouvrir(Fenetres.Sorte.Factions);
			else if (a[0].Equals("assaut", StringComparison.OrdinalIgnoreCase))
				Assaut.Local.Lancer();
			else
				Factions.Demander(a[0].ToLowerInvariant().Replace("é", "e"), string.Join(" ", a, 1, a.Length - 1));
		}
	}

	public class CmdAdmin : ModCommand
	{
		public override CommandType Type => CommandType.Console;
		public override string Command => "admin";
		public override string Usage => "admin <joueur> | admin oublier";
		public override string Description => "Donne ou retire les droits d'admin de Foueville";
		public override void Action(CommandCaller c, string input, string[] a) => c.Reply(a.Length == 0 ? Usage : Factions.Admin(string.Join(" ", a)));
	}

	// Pendant une guerre on ne casse rien : pour atteindre un coffre muré, on tient 10 secondes sur le territoire ennemi.
	public class Assaut : ModPlayer
	{
		private const int Temps = 600, Portee = 24;
		private int _reste;
		private Vector3 _depart;
		public static Assaut Local => Main.LocalPlayer.GetModPlayer<Assaut>();
		public float Avance => _reste > 0 ? 1f - _reste / (float)Temps : 0f;

		public void Lancer()
		{
			var (x, y, z) = Jeu.Bloc(Jeu.Pos);
			Faction la = Factions.Ici(x, z);
			if (!Factions.EnGuerre(la, Factions.Mienne)) Jeu.Dire("Il faut être chez une faction avec qui vous êtes en guerre.", Jeu.Rouge);
			else if (_reste > 0) return;
			else if (Trouver(x, y, z, la) == null) Jeu.Dire($"Aucun coffre accessible à moins de {Portee} blocs.", Jeu.Rouge);
			else
			{
				(_reste, _depart) = (Temps, Jeu.Pos);
				Factions.Demander("assaut");
				Jeu.Dire("Assaut lancé : tiens 10 secondes sans bouger. Les défenseurs sont prévenus.", Jeu.Or);
			}
		}

		private static Vector3? Trouver(int x, int y, int z, Faction la)
		{
			var tout = new List<ObjectRef>();
			VoxelWorld w = Jeu.G.World;
			w.ObjectsNear(x, y, z, Portee, Portee, tout);
			foreach (ObjectRef o in tout.Where(o => ChestRules.IsChest(o.Kind) && Factions.Ici(o.X, o.Z) == la).OrderBy(o => Vector3.DistanceSquared(Jeu.Pos, new Vector3(o.X, o.Y, o.Z))))
				for (int d = 1; d <= 3; d++)
					foreach (var (dx, dz) in new[] { (0, d), (0, -d), (d, 0), (-d, 0), (d, d), (-d, -d), (d, -d), (-d, d) })
						for (int dy = 0; dy >= -1; dy--)
							if (Factions.Ici(o.X + dx, o.Z + dz) == la && !w.IsSolid(o.X + dx, o.Y + dy, o.Z + dz) && !w.IsSolid(o.X + dx, o.Y + dy + 1, o.Z + dz) && w.IsSolid(o.X + dx, o.Y + dy - 1, o.Z + dz) && !w.ObjectAt(o.X + dx, o.Y + dy, o.Z + dz))
								return new Vector3(o.X + dx + 0.5f, o.Y + dy, o.Z + dz + 0.5f);
			return null;
		}

		public override void OnHurt(Player.HurtInfo info)
		{
			if (_reste > 0 && Player.whoAmI == Main.myPlayer)
				Rater("tu as été touché");
		}

		private void Rater(string t) { _reste = 0; Jeu.Dire($"Assaut raté : {t}.", Jeu.Rouge); }

		public override void PostUpdate()
		{
			if (_reste <= 0 || Player.whoAmI != Main.myPlayer || !Jeu.Pret)
				return;
			var (x, y, z) = Jeu.Bloc(Jeu.Pos);
			Faction la = Factions.Ici(x, z);
			if (Player.dead) _reste = 0;
			else if (Vector3.DistanceSquared(_depart, Jeu.Pos) > 1.5f) Rater("tu as bougé");
			else if (!Factions.EnGuerre(la, Factions.Mienne)) Rater("la guerre est finie");
			else if (--_reste == 0)
			{
				if (Trouver(x, y, z, la) is { } p)
				{
					Jeu.Aller(p);
					Jeu.Dire("Tu es près d'un coffre. Sers-toi !", Jeu.Vert);
				}
				else Rater("plus de coffre accessible");
			}
		}
	}
}

