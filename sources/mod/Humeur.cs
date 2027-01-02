using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Foueville
{
	// Le Grand Patron regarde tout ce qui se passe sur le serveur, et il râle. Il nomme aussi, chaque semaine, le pire employé.
	public class Humeur : ModSystem
	{
		// ---- Chez l'hôte ----

		private static int _calme = 60 * 60, _semaine = -1;
		private static bool _nuit, _pluie;
		private static readonly Dictionary<string, int> _morts = new();
		private static readonly Dictionary<string, long> _conges = new(); // ceux qui ont acheté un jour de congé
		private static readonly Dictionary<string, int> _dernier = new();
		public static string Pire = "";
		public static int PireMorts;

		private static long Heure => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		private static int Semaine => (int)((Heure / 86400 + 3) / 7); // du lundi au dimanche

		public override void ClearWorld() { _morts.Clear(); _conges.Clear(); _dernier.Clear(); (Pire, PireMorts, _semaine, _calme, _nuit, _pluie) = ("", 0, -1, 60 * 60, false, false); }

		public override void SaveWorldData(TagCompound t)
		{
			if (_semaine < 0) return;
			t["semaine"] = _semaine; t["pire"] = Pire; t["pireMorts"] = PireMorts;
			t["mortsNoms"] = _morts.Keys.ToList(); t["mortsNb"] = _morts.Values.ToList();
			t["congesNoms"] = _conges.Keys.ToList(); t["congesFin"] = _conges.Values.ToList();
		}

		public override void LoadWorldData(TagCompound t)
		{
			if (!t.ContainsKey("semaine")) return;
			(_semaine, Pire, PireMorts) = (t.GetInt("semaine"), t.GetString("pire"), t.GetInt("pireMorts"));
			void Lire<T>(string a, string b, Dictionary<string, T> d) { var n = t.GetList<string>(a); var v = t.GetList<T>(b); for (int i = 0; i < Math.Min(n.Count, v.Count); i++) d[n[i]] = v[i]; }
			Lire("mortsNoms", "mortsNb", _morts); Lire("congesNoms", "congesFin", _conges);
		}

		public override void NetSend(BinaryWriter w) { w.Write(Pire); w.Write((ushort)Math.Min(PireMorts, 60000)); }
		public override void NetReceive(BinaryReader r) { Pire = r.ReadString(); PireMorts = r.ReadUInt16(); }

		private static bool EnCombat => Main.netMode == NetmodeID.Server ? TerraVoxel.Net.Game.NetGlue.Server?.Mobs is { } m && m.Mobs.BossAbout != 0 : Jeu.BossPresent;

		// Il ne parle pas tout le temps : une chance sur tant, et un silence entre deux.
		public static void Dit(string cle, string nom = null, float chance = 1f, int silence = 240, bool force = false)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) return;
			if (!force && (_calme > 0 || EnCombat || Main.rand.NextFloat() > chance || nom != null && _conges.TryGetValue(nom, out long fin) && fin > Heure)) return;
			_calme = silence * 60;
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(9, p => { p.Write(cle); p.Write(nom ?? ""); });
			else Entendre(cle, nom);
		}

		public override void PostUpdateEverything()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || Main.gameMenu) return;
			if (_calme > 0) _calme--;
			if (Main.GameUpdateCount % 60 != 0 || !Main.player.Any(p => p.active)) return;
			bool nuit = !Main.dayTime, pluie = Main.raining;
			if (nuit && !_nuit) Dit("nuit", null, 0.12f);
			if (pluie && !_pluie) Dit("pluie", null, 0.25f);
			(_nuit, _pluie) = (nuit, pluie);
			if (_semaine == Semaine) return;
			bool neuf = _semaine < 0;
			_semaine = Semaine;
			if (neuf) return;
			var l = _morts.OrderByDescending(m => m.Value).ToList();
			_morts.Clear();
			Nommer(l.Count > 0 ? l[0].Key : "", l.Count > 0 ? l[0].Value : 0);
		}

		public static void Nommer(string nom, int morts)
		{
			(Pire, PireMorts) = (nom, morts);
			if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.WorldData);
			if (nom == "") return;
			Factions.Dire(-1, morts > 0 ? $"Pire employé de la semaine : {nom}, mort {morts} fois ! Il porte le cône jusqu'à lundi." : $"Pire employé de la semaine : {nom}, sur décision du Grand Patron !", new Color(236, 110, 255), true);
			Dit("pire", nom, force: true);
		}

		public static void Conge(string nom) => _conges[nom] = Heure + 86400;
		public static string Classement => string.Join(", ", _morts.OrderByDescending(m => m.Value).Take(3).Select(m => $"{m.Key} {m.Value}"));

		// Paquet 24 : un joueur raconte ce qui vient de lui arriver.
		public static void Recevoir(BinaryReader r, int de)
		{
			string quoi = r.ReadString();
			if (Main.netMode != NetmodeID.Server || de < 0 || de >= 255) return;
			if (quoi.StartsWith("!")) Missions.Executer(quoi[1..], de); else Raconter(quoi, Main.player[de].name);
		}

		private static void Raconter(string quoi, string nom)
		{
			if (quoi.StartsWith("mort"))
			{
				_morts.TryGetValue(nom, out int n); _morts[nom] = n + 1;
				if (_calme < 60 * 150) _calme = Math.Min(_calme, _dernier.GetValueOrDefault(nom) == (int)(Heure / 60) ? _calme : 0); // une mort bête passe avant le reste
				_dernier[nom] = (int)(Heure / 60);
				Dit(quoi == "mortautre" ? "mortautre" + Main.rand.Next(3) : quoi, nom, quoi == "mortautre" ? 0.25f : 0.6f, 180);
			}
			else if (quoi == "bati") Dit("bati" + Main.rand.Next(3), nom, 0.7f);
			else if (quoi is "creuse" or "dodo" or "afk") Dit(quoi, nom, quoi == "afk" ? 0.3f : 0.5f);
		}

		// ---- Chez le joueur ----

		public static void Dire(string quoi)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) { ModPacket p = Foueville.Moi.GetPacket(); p.Write((byte)24); p.Write(quoi); p.Send(); }
			else Raconter(quoi, Main.LocalPlayer.name);
		}

		public static void Entendre(string cle, string nom)
		{
			if (Main.dedServ || !Jeu.Pret || PatronScene.EnFilm || Cinema.EnCours) return;
			bool bavarde = cle.StartsWith("mort") || cle.StartsWith("bati") || cle is "creuse" or "dodo" or "afk" or "nuit" or "pluie" or "bonjour" or "guerre";
			if (bavarde && !Reglages.Moi.PatronBavard) return;
			PatronScene.Dire(cle, nom, true);
		}

		// Le cône sur la tête du pire employé, et son portrait près de la fontaine.
		private static object _cone, _cadre;
		public static void Vider() => (_cone, _cadre) = (null, null);

		private static List<Grappins.Quad> Cone()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, new Vector3(0f, 0.04f, 0f), new Vector3(0.42f, 0.05f, 0.42f), 0.125f);
			for (int i = 0; i < 5; i++) { float r = 0.30f - i * 0.055f; Grappins.Cube(f, new Vector3(0f, 0.17f + i * 0.17f, 0f), new Vector3(r, 0.085f, r), i is 1 or 3 ? 0.375f : 0.125f); }
			return f;
		}

		// Un panneau : le cadre, puis un visage en carrés, tiré de son skin s'il en a un.
		private static List<Grappins.Quad> Panneau()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, new Vector3(-0.75f, 0.9f, 0f), new Vector3(0.09f, 0.9f, 0.09f), 2.5f / 8f);
			Grappins.Cube(f, new Vector3(0.75f, 0.9f, 0f), new Vector3(0.09f, 0.9f, 0.09f), 2.5f / 8f);
			Grappins.Cube(f, new Vector3(0f, 2.55f, 0f), new Vector3(1.25f, 1.15f, 0.10f), 3.5f / 8f);
			foreach (float s in new[] { -1f, 1f })
			{
				Grappins.Cube(f, new Vector3(0f, 2.55f + 1.15f * s, 0f), new Vector3(1.33f, 0.08f, 0.15f), 0.5f / 8f);
				Grappins.Cube(f, new Vector3(1.25f * s, 2.55f, 0f), new Vector3(0.08f, 1.15f, 0.15f), 0.5f / 8f);
			}
			// Le portrait : une tête bien triste, sous son cône. Des deux côtés du panneau.
			string[] dessin =
			{
				"......OO......", ".....OOOO.....", ".....WWWW.....", "....OOOOOO....", "....WWWWWW....", "...OOOOOOOO...", "..HHHHHHHHHH..", "..HSSSSSSSSH..", "..SSSSSSSSSS..", "..SNBSSSSNBS..", "..SNBSSSSNBS..", "..SSSSSSSSSS..", "..SCSNNNNSSS..", "..SCNSSSSNSS..", "...SSSSSSSS...", "....CCCCCC....", "...CCCCCCCC..."
			};
			for (int y = 0; y < dessin.Length; y++)
				for (int x = 0; x < 14; x++)
				{
					int t = dessin[y][x] switch { 'O' => 4, 'W' => 1, 'H' => 5, 'S' => 6, 'N' => 3, 'B' => 7, 'C' => 7, _ => -1 };
					if (t < 0) continue;
					foreach (float s in new[] { -1f, 1f }) Grappins.Cube(f, new Vector3((x - 6.5f) * 0.125f, 3.5f - y * 0.118f, 0.11f * s), new Vector3(0.0625f, 0.059f, 0.02f), (t + 0.5f) / 8f);
				}
			return f;
		}

		public static Vector3 Mur => new(Etat.X + 7.5f, Etat.Sol + 1f, Etat.Z - 3.5f);

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (Pire == "" || !Jeu.Pret && !Main.dedServ) return;
			_cone ??= Vie.Corps(Cone(), 1f, new(255, 120, 30), new(250, 250, 250), new(74, 50, 34), new(36, 40, 66));
			if (Fontaine.Debout)
			{
				Vector3 p = Mur - oeil;
				if (p.LengthSquared() < 90f * 90f)
				{
					_cadre ??= Vie.Corps(Panneau(), 4f, new(236, 68, 255), new(250, 250, 250), new(74, 50, 34), new(30, 34, 58), new(255, 120, 30), new(92, 58, 34), new(244, 190, 150), new(55, 213, 252));
					dessin(_cadre, 0, Matrix.CreateRotationY(MathF.PI * 1.32f) * Matrix.CreateTranslation(p), Vector3.One);
					dessin(_cone, 0, Matrix.CreateScale(1.2f) * Matrix.CreateRotationY(Main.GlobalTimeWrappedHourly) * Matrix.CreateTranslation(p + Vector3.Up * (3.95f + 0.08f * MathF.Sin(Main.GlobalTimeWrappedHourly * 2f))), Vector3.One);
				}
			}
			if (Main.dedServ) return;
			foreach (Player j in Main.ActivePlayers)
			{
				if (j.name != Pire || j.dead) continue;
				bool moi = j.whoAmI == Main.myPlayer;
				if (moi && Jeu.G.Camera == TerraVoxel.Core.VoxelGame.CameraMode.FirstPerson) continue;
				if (Jeu.PosDe(j.whoAmI) is not { } q || Vector3.DistanceSquared(q, oeil) > 70f * 70f) continue;
				dessin(_cone, 0, Matrix.CreateRotationY(Main.GlobalTimeWrappedHourly * 0.6f) * Matrix.CreateTranslation(q + Vector3.Up * 2.02f - oeil), Vector3.One);
			}
		}

		// Ce qui est écrit sous le panneau, quand on s'approche.
		public static void Ecrire(Microsoft.Xna.Framework.Graphics.SpriteBatch sb)
		{
			if (Pire == "" || !Fontaine.Debout || Vector3.Distance(Jeu.Pos, Mur) > 11f || Confort.VersEcran(Mur + Vector3.Up * 5.6f) is not { } e) return;
			Dessin.Texte(sb, "PIRE EMPLOYÉ DE LA SEMAINE", e.X, e.Y - 24f, new Color(236, 110, 255), 0.9f, 0.5f);
			Dessin.Texte(sb, PireMorts > 0 ? $"{Pire}, mort {PireMorts} fois" : Pire, e.X, e.Y, Color.White, 1.1f, 0.5f);
		}
	}

	// Ce que fait chaque joueur, vu de chez lui.
	public class HumeurJoueur : ModPlayer
	{
		private int _poses, _creuses, _fenetre, _sommeil, _immobile, _type, _pile, _bonjour = -1;
		private Vector3 _ou;
		private bool _dort;
		public int Jour; // la dernière fois qu'il a dit bonjour
		public static int Creuses;

		public override void SaveData(TagCompound t) { if (Jour != 0) t["bonjour"] = Jour; }
		public override void LoadData(TagCompound t) => Jour = t.GetInt("bonjour");
		public override void OnEnterWorld() { int j = (int)(DateTime.Now - new DateTime(2026, 1, 1)).TotalDays; _bonjour = j != Jour ? 60 * 25 : -1; Jour = j; Creuses = 0; }

		public override void Kill(double degats, int sens, bool pvp, PlayerDeathReason d)
		{
			if (Player.whoAmI != Main.myPlayer || Main.dedServ || Jeu.Pret && CombatDuPatron.LePatron() != null) return;
			string texte = d?.GetDeathText(Player.name)?.ToString() ?? "";
			int autre = d?.SourceOtherIndex ?? -1;
			string q = pvp || d?.SourcePlayerIndex is >= 0 and < 255 && d.SourcePlayerIndex != Player.whoAmI ? "mortpvp"
				: autre == 0 ? "mortchute" : autre == 1 ? "mortnoye" : autre == 2 ? "mortlave"
				: d?.SourcePlayerIndex == Player.whoAmI ? "mortboum"
				: texte.Contains("slime", StringComparison.OrdinalIgnoreCase) ? "mortslime" : "mortautre";
			Humeur.Dire(q);
		}

		public override void PostUpdate()
		{
			if (Player.whoAmI != Main.myPlayer || Main.dedServ || !Jeu.Pret) return;
			if (_bonjour > 0 && --_bonjour == 0) Humeur.Entendre("bonjour", Player.name);
			Item o = Player.HeldItem;
			if (o.type == _type && o.stack < _pile && (o.createTile >= 0 || o.createWall > 0) && Player.itemAnimation > 0) _poses += _pile - o.stack;
			(_type, _pile) = (o.type, o.stack);
			if (++_fenetre >= 60 * 120)
			{
				if (_poses > 160 && !Etat.Contient((int)Jeu.Pos.X, (int)Jeu.Pos.Z)) Humeur.Dire("bati");
				else if (Creuses > 260) Humeur.Dire("creuse");
				(_fenetre, _poses, Creuses) = (0, 0, 0);
			}
			bool dort = Player.sleeping.isSleeping;
			if (dort && !_dort) _sommeil = 90;
			_dort = dort;
			if (_sommeil > 0 && --_sommeil == 0 && dort) Humeur.Dire("dodo");
			if (Vector3.DistanceSquared(_ou, Jeu.Pos) > 1f || Player.itemAnimation > 0) (_ou, _immobile) = (Jeu.Pos, 0);
			else if (++_immobile == 60 * 60 * 6) Humeur.Dire("afk");
			Missions.Suivre(Player);
		}
	}
}
