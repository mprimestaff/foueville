using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Chat;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.IO;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net;
using TerraVoxel.Physics;
using TerraVoxel.Net.Game;

namespace Foueville
{
	// Menu admin (F4 ou /admin). Le jeu de l'admin demande, le serveur vérifie ses droits et exécute.
	public class Admin : ModSystem
	{
		public enum Acte : byte { Venir, Soigner, Geler, Muet, Droits, Expulser, Bannir, Heure, Pluie, Sauver, Annonce, Boss, Nettoyer, Rachat, Faille, Perso }
		private enum Onglet { Joueurs, Monde, Boss, Objets, Tenues, Moi }

		public static bool Batir, Invincible;
		public static int Essai = -1; // la tenue essayée, visible de soi seul
		private static ModKeybind _touche;
		private static Onglet _onglet;
		private static int _choisi = -1, _page, _sur = -1;
		private static string _surQuoi, _cherche = "", _filtre;
		private static bool _ecrit;
		internal static bool Ecrit => _ecrit && Fenetres.Ouverte == Fenetres.Sorte.Admin;
		private static readonly object _bosses = new();
		private static List<Item> _objets = new();
		private static readonly HashSet<int> _geles = new(), _muets = new();
		private static bool _gele;
		private static Vector3 _glace;

		private static readonly Color Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Rouge = new(150, 48, 52), Pale = new(211, 218, 255), Actif = new(86, 104, 190);

		public override void Load()
		{
			_touche = KeybindLoader.RegisterKeybind(Mod, "MenuAdmin", "F4");
			On_ChatCommandProcessor.ProcessIncomingMessage += Parler;
		}

		public override void Unload() { _touche = null; On_ChatCommandProcessor.ProcessIncomingMessage -= Parler; }
		public override void ClearWorld() { _geles.Clear(); _muets.Clear(); (Batir, Invincible, _gele, _choisi, _sur) = (false, false, false, -1, -1); Essai = -1; }

		public static void Ouvrir()
		{
			if (Etat.Chef) Fenetres.Ouvrir(Fenetres.Sorte.Admin);
			else Jeu.Dire("Réservé aux admins.", Jeu.Rouge);
		}

		public override void PostUpdateInput()
		{
			if (Fenetres.Ouverte != Fenetres.Sorte.Admin) _ecrit = false;
			if (!Main.dedServ && Essai >= 0 && !Main.gameMenu && !Main.drawingPlayerChat && !Saisie.Ouverte && Fenetres.Ouverte == Fenetres.Sorte.Rien)
			{
				int pas = Presse(Keys.Right) ? 1 : Presse(Keys.Left) ? -1 : 0;
				if (pas != 0) Essayer((Essai + pas + Garde.Tout.Length) % Garde.Tout.Length);
				else if (Presse(Keys.Down)) Essayer(-1);
			}
			if (!Main.dedServ && !Main.gameMenu && !Main.drawingPlayerChat && !_ecrit && !Saisie.Ouverte && Jeu.Pret && _touche.JustPressed)
				Ouvrir();
		}

		internal static bool EstMuet(int j) => _muets.Contains(j);

		private static void Parler(On_ChatCommandProcessor.orig_ProcessIncomingMessage orig, ChatCommandProcessor soi, ChatMessage m, int de)
		{
			if (_muets.Contains(de)) Factions.Dire(de, "Tu es muet pour l'instant.", Jeu.Rouge);
			else orig(soi, m, de);
		}

		// ---- Demander et exécuter ----

		private static void Demander(Acte a, int cible = -1, string texte = "", int nombre = 0)
		{
			Vector3 p = Jeu.Pos;
			if (Main.netMode == NetmodeID.SinglePlayer) { Executer(Main.myPlayer, a, cible, texte, nombre, p); return; }
			Envoyer(-1, a, cible, texte, nombre, p);
		}

		public static void DemanderBoss(int id) => Demander(Acte.Boss, nombre: id);

		public static void Annoncer(string t)
		{
			if (Etat.Chef) Demander(Acte.Annonce, texte: t);
			else Jeu.Dire("Réservé aux admins.", Jeu.Rouge);
		}

		private static void Envoyer(int a, Acte acte, int cible, string texte, int nombre, Vector3 p)
		{
			ModPacket m = Foueville.Moi.GetPacket();
			m.Write((byte)10); m.Write((byte)acte); m.Write((short)cible); m.Write(texte); m.Write(nombre); m.Write(p.X); m.Write(p.Y); m.Write(p.Z);
			m.Send(a);
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			var a = (Acte)r.ReadByte(); int cible = r.ReadInt16(); string t = r.ReadString(); int n = r.ReadInt32(); Vector3 p = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
			if (Main.netMode == NetmodeID.MultiplayerClient) { Subir(a, n, p); return; }
			if (de is < 0 or > 254 || !Main.countsAsHostForGameplay[de])
			{
				Foueville.Moi.Logger.Warn($"{(de is >= 0 and < 255 ? Main.player[de].name : "?")} a demandé une action d'admin sans en avoir le droit.");
				return;
			}
			if (float.IsFinite(p.X + p.Y + p.Z)) Executer(de, a, cible, t.Length > 200 ? t[..200] : t, n, p);
		}

		private static void Executer(int qui, Acte a, int cible, string texte, int nombre, Vector3 p)
		{
			bool vise = a <= Acte.Bannir;
			Player j = cible is >= 0 and < 255 ? Main.player[cible] : null;
			if (vise && j?.active != true) return;
			void Dire(string t, bool bon = true) => Factions.Dire(qui, t, bon ? Jeu.Vert : Jeu.Rouge);
			if (a is Acte.Droits or Acte.Expulser or Acte.Bannir or Acte.Muet or Acte.Geler && (cible == qui || Factions.EstPatron(cible))) { Dire(cible == qui ? "Pas sur toi-même." : "On ne touche pas au patron.", false); return; }
			if (vise) Foueville.Moi.Logger.Info($"Admin : {Main.player[qui].name} -> {a} {j.name}");
			void Chez(int n) { if (Main.netMode == NetmodeID.Server) Envoyer(cible, a, cible, "", n, p); else Subir(a, n, p); }
			switch (a)
			{
				case Acte.Venir: Chez(0); Dire(j.name + " arrive."); break;
				case Acte.Soigner: Chez(0); Dire(j.name + " est soigné."); break;
				case Acte.Geler: { bool g = _geles.Add(cible); if (!g) _geles.Remove(cible); Chez(g ? 1 : 0); Dire(j.name + (g ? " est gelé." : " peut bouger.")); break; }
				case Acte.Muet: { bool g = _muets.Add(cible); if (!g) _muets.Remove(cible); Dire(j.name + (g ? " est muet." : " peut parler.")); break; }
				case Acte.Droits: Dire(Factions.AdminDe(cible)); break;
				case Acte.Expulser: if (Main.netMode == NetmodeID.Server) { NetMessage.BootPlayer(cible, NetworkText.FromLiteral("Un admin t'a expulsé.")); Dire(j.name + " est expulsé."); } break;
				case Acte.Bannir: if (Main.netMode == NetmodeID.Server) { Netplay.AddBan(cible); NetMessage.BootPlayer(cible, NetworkText.FromLiteral("Tu es banni de Foueville.")); Dire(j.name + " est banni."); } break;
				case Acte.Heure: (Main.dayTime, Main.time) = (nombre < 54000, nombre % 54000); Monde(); Dire("Heure changée."); break;
				case Acte.Pluie: if (nombre == 1) Main.StartRain(); else Main.StopRain(); Monde(); Dire(nombre == 1 ? "Il pleut." : "Il fait beau."); break;
				case Acte.Sauver: if (Main.netMode == NetmodeID.Server) { WorldFile.SaveWorld(); Dire("Monde enregistré."); } else Dire("En solo, le monde s'enregistre quand tu quittes."); break;
				case Acte.Boss: Dire(Appeler(qui, nombre) ? "Le boss arrive !" : "Il ne peut pas apparaître ici ou maintenant.", Etat.EventOuvert); break;
				case Acte.Rachat: { string non = global::Foueville.Rachat.Lancer(); if (non != null) Dire(non, false); break; }
				case Acte.Faille: Failles.Ouvrir(qui); break;
				case Acte.Perso: Dire(Persos.Accepter(texte)); break;
				case Acte.Nettoyer: if (Main.netMode == NetmodeID.Server) Menage.Prevoir(20); else Dire("Le nettoyage ne sert que sur un serveur."); break;
				case Acte.Annonce: if (texte.Trim() != "") Factions.Dire(-1, texte.Trim(), Jeu.Or, true); break;
			}
		}

		// Le boss naît sur le serveur : tout le monde le voit et le combat, et sa défaite compte pour le village.
		internal static bool Appeler(int qui, int id)
		{
			if (id == Patron.Id) return PatronScene.Convoquer(qui); // lui, on va le voir au siège
			if (Main.netMode != NetmodeID.Server)
				return (bool)Jeu.Methode(typeof(VoxelGame), "SummonBoss", typeof(int), typeof(Vector3?)).Invoke(Jeu.G, new object[] { id, null });
			NetMobServer m = NetGlue.Server?.Mobs;
			if (m == null || !m.TryEyes(qui, out NetMobServer.Eyes yeux) || !yeux.HasState || yeux.World == null) return false;
			int Sorte(int n) => (int)Jeu.Methode(typeof(VoxelGame), "NetServerKindOf", typeof(NetMobServer), typeof(int)).Invoke(null, new object[] { m, n });
			object verrou = typeof(NetGlue).GetField("Gate", Jeu.Tout)?.GetValue(null) ?? m;
			lock (verrou)
			{
				int sorte = Sorte(id);
				Vector3 pieds = yeux.Feet;
				Vector3 la;
				if (id == NPCID.WallofFlesh) la = WallFight.Start(pieds, m.Mobs.Players);
				else if (!m.Mobs.FindSpawnSpot(yeux.World, pieds, Vector3.UnitX, m.Mobs.KindAt(sorte), out la))
					la = m.Mobs.BossBehind(yeux.World, pieds, Vector3.UnitX, m.Mobs.KindAt(sorte));
				Vector3 second = new(2f * pieds.X - la.X, la.Y + 4f, 2f * pieds.Z - la.Z);
				if (Vector3.DistanceSquared(second, la) < 32f) second.X += 10f;
				return m.Mobs.SpawnEncounter(sorte, la, id == 125 ? Sorte(126) : -1, second);
			}
		}

		private static void Monde() { if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.WorldData); }

		// Ce que le joueur visé subit chez lui.
		private static void Subir(Acte a, int n, Vector3 p)
		{
			if (!Jeu.Pret) return;
			switch (a)
			{
				case Acte.Venir: Jeu.Aller(p); if (_gele) _glace = p; Jeu.Dire("Un admin t'a fait venir.", Jeu.Or); break;
				case Acte.Soigner: Soigner(); break;
				case Acte.Geler: (_gele, _glace) = (n == 1, Jeu.Pos); Jeu.Dire(_gele ? "Un admin t'a gelé." : "Tu peux bouger.", Jeu.Or); break;
			}
		}

		private static void Soigner()
		{
			Player j = Main.LocalPlayer;
			if (j.dead) return;
			(j.statLife, j.statMana) = (j.statLifeMax2, j.statManaMax2);
			for (int i = 0; i < Player.MaxBuffs; i++) if (j.buffType[i] > 0 && Main.debuff[j.buffType[i]] && !BuffID.Sets.NurseCannotRemoveDebuff[j.buffType[i]]) j.DelBuff(i--);
		}

		public override void PostUpdateEverything()
		{
			if (Main.dedServ)
			{
				_geles.RemoveWhere(i => !Main.player[i].active); _muets.RemoveWhere(i => !Main.player[i].active);
				return;
			}
			if (!Jeu.Pret) return;
			if (!Etat.Chef) (Batir, Invincible) = (false, false);
			if (Invincible) Main.LocalPlayer.statLife = Main.LocalPlayer.statLifeMax2;
			if (_gele) { Jeu.G.Player.Position = _glace; Jeu.G.Player.Velocity = Vector3.Zero; }
		}

		// ---- L'écran ----

		private static bool B(SpriteBatch sb, int x, int y, int l, string t, Color c) => Dessin.Bouton(sb, new Rectangle(x, y, l, 40), t, c);

		// Les gestes graves demandent un second clic.
		private static bool Sur(SpriteBatch sb, int x, int y, int l, string t, int cible)
		{
			bool arme = _sur == cible && _surQuoi == t;
			if (!B(sb, x, y, l, arme ? "Sûr ?" : t, Rouge)) return false;
			if (arme) { _sur = -1; return true; }
			(_sur, _surQuoi) = (cible, t);
			return false;
		}

		public static void Dessiner(SpriteBatch sb)
		{
			if (!Etat.Chef) { Fenetres.Ouvrir(Fenetres.Sorte.Admin); return; }
			const int l = 900, h = 540;
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(14, 18, 46) * 0.55f);
			var r = new Rectangle((Main.screenWidth - l) / 2, Math.Max(8, (Main.screenHeight - h) / 2), l, h);
			if (r.Contains(Main.mouseX, Main.mouseY)) Main.LocalPlayer.mouseInterface = true;
			Dessin.Panneau(sb, r);
			int x = r.X + 18, y = r.Y + 14;
			Dessin.Texte(sb, "Admin", x, y + 6, Jeu.Or, 1.15f);
			string[] noms = { "Joueurs", "Monde", "Boss", "Objets", "Tenues", "Moi" };
			for (int i = 0; i < noms.Length; i++)
				if (B(sb, x + 104 + i * 127, y, 121, noms[i], (int)_onglet == i ? Actif : Bleu)) (_onglet, _page, _sur, _ecrit) = ((Onglet)i, 0, -1, false);
			y += 56;
			var z = new Rectangle(x, y, l - 36, r.Bottom - y - 18);
			switch (_onglet)
			{
				case Onglet.Joueurs: Joueurs(sb, z); break;
				case Onglet.Monde: MondeOnglet(sb, z); break;
				case Onglet.Boss: Boss(sb, z); break;
				case Onglet.Objets: Objets(sb, z); break;
				case Onglet.Tenues: Tenues(sb, z); break;
				case Onglet.Moi: Moi(sb, z); break;
			}
		}

		private static void Joueurs(SpriteBatch sb, Rectangle z)
		{
			var tous = Main.player.Where(p => p.active && p.whoAmI < 255).OrderBy(p => p.name).ToList();
			const int par = 8;
			int pages = Math.Max(1, (tous.Count + par - 1) / par);
			_page = Math.Clamp(_page, 0, pages - 1);
			Dessin.Texte(sb, tous.Count == 1 ? "1 joueur connecté" : tous.Count + " joueurs connectés", z.X, z.Y, Jeu.Or);
			int y = z.Y + 32, lg = 430;
			if (_choisi < 0 || !Main.player[_choisi].active) _choisi = Main.myPlayer;
			foreach (Player p in tous.Skip(_page * par).Take(par))
			{
				var b = new Rectangle(z.X, y, lg, 42);
				if (Dessin.Bouton(sb, b, "", p.whoAmI == _choisi ? Actif : Bleu)) (_choisi, _sur) = (p.whoAmI, -1);
				Dessin.Texte(sb, p.name + (p.whoAmI == Main.myPlayer ? "  (toi)" : ""), b.X + 14, b.Y + 10, p.dead ? Jeu.Rouge : Color.White);
				string ou = p.dead ? "mort" : Jeu.PosDe(p.whoAmI) is { } q ? $"{p.statLife} vie   {(int)Vector3.Distance(q, Jeu.Pos)} blocs" : $"{p.statLife} vie";
				Dessin.Texte(sb, ou, b.Right - 14, b.Y + 11, Pale, 0.85f, 1f);
				y += 47;
			}
			if (pages > 1)
			{
				if (Dessin.Bouton(sb, new Rectangle(z.X, z.Bottom - 32, 44, 32), "<", Bleu)) _page = (_page + pages - 1) % pages;
				Dessin.Texte(sb, $"{_page + 1} / {pages}", z.X + lg / 2, z.Bottom - 26, Pale, 1f, 0.5f);
				if (Dessin.Bouton(sb, new Rectangle(z.X + lg - 44, z.Bottom - 32, 44, 32), ">", Bleu)) _page = (_page + 1) % pages;
			}
			Player c = Main.player[_choisi];
			int dx = z.X + lg + 24, w = (z.Right - dx - 10) / 2, dy = z.Y;
			// Un perso refusé parce qu'il a joué ailleurs : un admin peut le laisser revenir.
			if (Persos.Bloques.Count > 0)
			{
				var (nom, minutes) = Persos.Bloques[0];
				string t = $"{nom} est bloqué : {minutes} min de jeu ailleurs" + (Persos.Bloques.Count > 1 ? $" (et {Persos.Bloques.Count - 1} autre{(Persos.Bloques.Count > 2 ? "s" : "")})" : "");
				Dessin.Texte(sb, t, dx, z.Bottom - 74, Jeu.Rouge, Math.Min(0.95f, (z.Right - dx) / Math.Max(1f, Dessin.Large(t))));
				if (B(sb, dx, z.Bottom - 42, z.Right - dx, "Accepter son perso", Vert)) Demander(Acte.Perso, texte: nom);
			}
			Dessin.Texte(sb, c.name, dx, dy, Jeu.Or, 1.1f);
			var pos = Jeu.PosDe(_choisi);
			if (pos is { } o) { var (bx, by, bz) = Jeu.Bloc(o); Dessin.Texte(sb, $"{bx}  {by}  {bz}", z.Right, dy + 2, Pale, 0.9f, 1f); }
			dy += 38;
			bool moi = _choisi == Main.myPlayer;
			if (moi)
			{
				if (B(sb, dx, dy, w, "Me soigner", Vert)) Demander(Acte.Soigner, _choisi);
				if (B(sb, dx + w + 10, dy, w, "Aller au spawn", Bleu)) Jeu.AllerAuSpawn();
				return;
			}
			if (B(sb, dx, dy, w, "Aller à lui", Vert) && pos is { } va) { Jeu.Aller(va); Fenetres.Ouvrir(Fenetres.Sorte.Admin); }
			if (B(sb, dx + w + 10, dy, w, "Le faire venir", Vert)) Demander(Acte.Venir, _choisi);
			dy += 50;
			if (B(sb, dx, dy, w, "Soigner", Bleu)) Demander(Acte.Soigner, _choisi);
			if (B(sb, dx + w + 10, dy, w, "Geler / libérer", Bleu)) Demander(Acte.Geler, _choisi);
			dy += 50;
			if (B(sb, dx, dy, w, "Muet / parler", Bleu)) Demander(Acte.Muet, _choisi);
			if (Sur(sb, dx + w + 10, dy, w, "Droits admin", _choisi)) Demander(Acte.Droits, _choisi);
			dy += 70;
			if (Sur(sb, dx, dy, w, "Expulser", _choisi)) Demander(Acte.Expulser, _choisi);
			if (Sur(sb, dx + w + 10, dy, w, "Bannir", _choisi)) Demander(Acte.Bannir, _choisi);
		}

		private static void MondeOnglet(SpriteBatch sb, Rectangle z)
		{
			int w = (z.Width - 30) / 4, y = z.Y;
			void Titre(string t) { Dessin.Texte(sb, t, z.X, y, Jeu.Or); y += 30; }
			double heure = (Main.dayTime ? Main.time : Main.time + 54000) / 3600.0 + 4.5;
			Titre($"Heure : {(int)heure % 24:00} h {(int)(heure * 60) % 60:00}");
			foreach (var (i, t, n) in new[] { (0, "Matin", 0), (1, "Midi", 27000), (2, "Soir", 54000), (3, "Minuit", 70200) })
				if (B(sb, z.X + i * (w + 10), y, w, t, Bleu)) Demander(Acte.Heure, nombre: n);
			y += 60;
			Titre(Main.raining ? "Temps : pluie" : "Temps : beau");
			if (B(sb, z.X, y, w, "Beau temps", Bleu)) Demander(Acte.Pluie);
			if (B(sb, z.X + w + 10, y, w, "Pluie", Bleu)) Demander(Acte.Pluie, nombre: 1);
			y += 60;
			Titre(Etat.ZoneExiste ? $"Spawn protégé sur {Etat.Rayon} blocs" : "Spawn : aucune zone protégée");
			if (B(sb, z.X, y, w, "Moins grand", Bleu) && Etat.Rayon > 10) { Etat.Rayon -= 5; Etat.Partager(); }
			if (B(sb, z.X + w + 10, y, w, "Plus grand", Bleu) && Etat.ZoneExiste && Etat.Rayon < 200) { Etat.Rayon += 5; Etat.Partager(); }
			y += 60;
			Titre("Serveur");
			if (B(sb, z.X, y, w, "Annonce", Vert)) Saisie.Demander("Annonce", "Le message s'affiche chez tous les joueurs.", 120, Annoncer);
			if (B(sb, z.X + w + 10, y, w, "Enregistrer", Bleu)) Demander(Acte.Sauver);
			if (Etat.Fonde && B(sb, z.X + 2 * (w + 10), y, w, "Nettoyer le sol", Bleu)) Demander(Acte.Nettoyer);
			if (!Etat.Fonde && B(sb, z.X + 2 * (w + 10), y, w, "Fonder le village", Vert)) { Fenetres.Ouvrir(Fenetres.Sorte.Admin); if (!Village.Occupe) Village.Fonder(); }
			if (B(sb, z.X + 3 * (w + 10), y, w, "Délai des guerres", Bleu))
				Saisie.Demander("Délai des guerres", $"Minutes d'annonce, puis durée. Exemple : 1440 60. Maintenant : {Factions.DelaiGuerre / 60} {Factions.DureeGuerre / 60}", 11, t => Factions.Demander("delai", t));
			y += 60;
			int mx = Factions.MaxTerres;
			Titre($"Terrains par faction : {mx} au maximum");
			if (B(sb, z.X, y, w, "Moins", Bleu) && mx > 1) Factions.Demander("limites", $"{mx - 1}");
			if (B(sb, z.X + w + 10, y, w, "Plus", Bleu)) Factions.Demander("limites", $"{mx + 1}");
		}

		private static void Boss(SpriteBatch sb, Rectangle z)
		{
			bool ouvert = !BossEvent.Ferme;
			int y = z.Y;
			Dessin.Texte(sb, ouvert ? "Event ouvert : les boss peuvent apparaître." : "Pas d'event : aucun boss ne peut apparaître.", z.X, y + 10, ouvert ? Jeu.Vert : Pale);
			if (B(sb, z.Right - 220, y, 220, ouvert ? "Fermer l'event" : "Ouvrir l'event", ouvert ? Rouge : Vert))
			{
				(Etat.EventOuvert, Etat.BossVerrouilles) = (!ouvert, true);
				Etat.Partager();
				Demander(Acte.Annonce, texte: ouvert ? "L'event boss est terminé." : "Event boss ouvert !");
			}
			y += 58;
			Dessin.Texte(sb, ouvert ? "Faire apparaître près de toi" : "Ouvre l'event pour les faire apparaître.", z.X, y, Jeu.Or);
			y += 32;
			int w = (z.Width - 20) / 3;
			int fin = Sceaux.Tous.Length;
			if (B(sb, z.X + fin % 3 * (w + 10), y + fin / 3 * 50, w, "Attaque du village", Rouge)) { Fenetres.Ouvrir(Fenetres.Sorte.Admin); Demander(Acte.Rachat); }
			fin++;
			if (B(sb, z.X + fin % 3 * (w + 10), y + fin / 3 * 50, w, "Ouvrir une faille 2D", Vert)) { Fenetres.Ouvrir(Fenetres.Sorte.Admin); Demander(Acte.Faille); }
			for (int i = 0; i < Sceaux.Tous.Length; i++)
				if (B(sb, z.X + i % 3 * (w + 10), y + i / 3 * 50, w, Sceaux.Tous[i].Nom, ouvert ? Bleu : new Color(36, 42, 74)) && ouvert)
				{
					string non = Sceaux.Refus(Sceaux.Tous[i].Id, Jeu.G.World, Jeu.Pos);
					if (non != null) { Jeu.Dire($"{Sceaux.Tous[i].Nom} : {non}", Jeu.Rouge); continue; }
					Fenetres.Ouvrir(Fenetres.Sorte.Admin);
					Demander(Acte.Boss, nombre: Sceaux.Tous[i].Id);
				}
		}

		private static void Objets(SpriteBatch sb, Rectangle z)
		{
			var champ = new Rectangle(z.X, z.Y, 420, 40);
			Dessin.Creux(sb, champ);
			if (Main.mouseLeft && Main.mouseLeftRelease)
			{
				bool dedans = champ.Contains(Main.mouseX, Main.mouseY);
				if (dedans) Main.clrInput();
				_ecrit = dedans;
			}
			if (_ecrit)
			{
				PlayerInput.WritingText = true;
				Main.CurrentInputTextTakerOverride = _bosses;
				Main.instance.HandleIME();
				string s = Main.GetInputText(_cherche);
				if (s != _cherche && s.Length <= 40) (_cherche, _page) = (s, 0);
				if (Main.inputTextEnter || Main.inputTextEscape) _ecrit = false;
			}
			Dessin.Texte(sb, _cherche == "" && !_ecrit ? "Chercher un objet..." : _cherche + (_ecrit && Main.GameUpdateCount / 20 % 2 == 0 ? "|" : ""), champ.X + 14, champ.Y + 9, _cherche == "" && !_ecrit ? Pale * 0.7f : Color.White);
			Dessin.Texte(sb, "Clic : un. Clic droit : une pile.", z.Right, z.Y + 11, Pale, 0.9f, 1f);
			if (_filtre != _cherche)
			{
				_filtre = _cherche;
				string q = _cherche.Trim();
				_objets = ContentSamples.ItemsByType.Values.Where(o => o.type > 0 && !ItemID.Sets.Deprecated[o.type] && o.Name != "" && (q == "" || System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(o.Name, q, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0)).OrderBy(o => o.type).ToList();
			}
			const int c = 52, col = 16, lig = 6;
			int pages = Math.Max(1, (_objets.Count + col * lig - 1) / (col * lig));
			_page = Math.Clamp(_page, 0, pages - 1);
			if (z.Contains(Main.mouseX, Main.mouseY) && PlayerInput.ScrollWheelDeltaForUI != 0) _page = Math.Clamp(_page - Math.Sign(PlayerInput.ScrollWheelDeltaForUI), 0, pages - 1);
			for (int i = 0; i < col * lig && _page * col * lig + i < _objets.Count; i++)
			{
				Item o = _objets[_page * col * lig + i];
				var b = new Rectangle(z.X + i % col * (c + 2), z.Y + 54 + i / col * (c + 2), c, c);
				bool la = b.Contains(Main.mouseX, Main.mouseY);
				Dessin.CaseObjet(sb, b, la);
				Main.instance.LoadItem(o.type);
				Texture2D t = TextureAssets.Item[o.type].Value;
				Rectangle f = Main.itemAnimations[o.type]?.GetFrame(t) ?? t.Bounds;
				float k = Math.Min(1.4f, 34f / Math.Max(f.Width, f.Height));
				sb.Draw(t, b.Center.ToVector2(), f, Color.White, 0f, f.Size() / 2f, k, SpriteEffects.None, 0f);
				if (!la) continue;
				Inventaire.Bulle(o.Name);
				bool un = Main.mouseLeft && Main.mouseLeftRelease, pile = Main.mouseRight && Main.mouseRightRelease;
				if (un || pile) { Main.LocalPlayer.QuickSpawnItem(Main.LocalPlayer.GetSource_Misc("Foueville"), o.type, pile ? o.maxStack > 999 ? 999 : o.maxStack : 1); (Main.mouseLeftRelease, Main.mouseRightRelease) = (false, false); }
			}
			if (Dessin.Bouton(sb, new Rectangle(z.X, z.Bottom - 34, 44, 34), "<", Bleu)) _page = (_page + pages - 1) % pages;
			Dessin.Texte(sb, _objets.Count == 0 ? "Rien ne correspond." : $"Page {_page + 1} sur {pages}, {_objets.Count} objets", z.Center.X, z.Bottom - 26, Pale, 1f, 0.5f);
			if (Dessin.Bouton(sb, new Rectangle(z.Right - 44, z.Bottom - 34, 44, 34), ">", Bleu)) _page = (_page + 1) % pages;
		}

		private static bool Presse(Keys k) => Main.keyState.IsKeyDown(k) && Main.oldKeyState.IsKeyUp(k);

		private static void Essayer(int n)
		{
			Essai = n;
			Ecran.Annoncer(n < 0 ? "Tu as remis ta tenue." : $"{Garde.Tout[n].Nom} ({n + 1} sur {Garde.Tout.Length})");
		}

		// Toutes les armures et tenues, portées d'un clic. Rien n'entre dans l'inventaire et les autres joueurs ne voient rien.
		private static void Tenues(SpriteBatch sb, Rectangle z)
		{
			const int col = 5, lig = 9;
			int total = Garde.Tout.Length, pages = (total + col * lig - 1) / (col * lig), l = (z.Width - (col - 1) * 6) / col;
			_page = Math.Clamp(_page, 0, pages - 1);
			if (z.Contains(Main.mouseX, Main.mouseY) && PlayerInput.ScrollWheelDeltaForUI != 0) _page = Math.Clamp(_page - Math.Sign(PlayerInput.ScrollWheelDeltaForUI), 0, pages - 1);
			for (int i = 0; i < col * lig && _page * col * lig + i < total; i++)
			{
				int n = _page * col * lig + i;
				if (Dessin.Bouton(sb, new Rectangle(z.X + i % col * (l + 6), z.Y + i / col * 42, l, 37), Garde.Tout[n].Nom, n == Essai ? Actif : Bleu)) Essayer(n == Essai ? -1 : n);
			}
			Dessin.Texte(sb, "F5 pour te voir. Menu fermé : flèches gauche et droite pour changer, flèche du bas pour enlever.", z.Center.X, z.Bottom - 62, Pale, 0.85f, 0.5f);
			if (Dessin.Bouton(sb, new Rectangle(z.X, z.Bottom - 34, 44, 34), "<", Bleu)) _page = (_page + pages - 1) % pages;
			Dessin.Texte(sb, $"Page {_page + 1} sur {pages}, {total} tenues", z.Center.X, z.Bottom - 26, Pale, 1f, 0.5f);
			if (Dessin.Bouton(sb, new Rectangle(z.Right - 44, z.Bottom - 34, 44, 34), ">", Bleu)) _page = (_page + 1) % pages;
		}

		private static void Moi(SpriteBatch sb, Rectangle z)
		{
			int y = z.Y;
			bool Ligne(string nom, string texte, bool oui)
			{
				Dessin.Creux(sb, new Rectangle(z.X, y, z.Width, 60));
				Dessin.Texte(sb, nom, z.X + 18, y + 8);
				Dessin.Texte(sb, texte, z.X + 18, y + 32, Pale, 0.85f);
				bool clic = B(sb, z.Right - 160, y + 10, 146, oui ? "Activé" : "Désactivé", oui ? Vert : Bleu);
				y += 70;
				return clic;
			}
			if (Ligne("Voler", "Saut pour monter, s'accroupir pour descendre.", Jeu.G.Player.Flying)) { Jeu.G.Player.Flying = !Jeu.G.Player.Flying; Jeu.G.Player.ResetFall(); }
			if (Ligne("Invincible", "Aucun dégât, vie toujours pleine.", Invincible)) Invincible = !Invincible;
			if (Ligne("Construire partout", "Casser et poser au spawn et chez les factions.", Batir)) Batir = !Batir;
		}
	}

	public class AdminJoueur : ModPlayer
	{
		private bool Moi => Player.whoAmI == Main.myPlayer && !Main.dedServ && (Admin.Invincible || Cinema.EnCours);
		public override void FrameEffects()
		{
			if (Main.dedServ || Player.whoAmI != Main.myPlayer || Admin.Essai < 0 || Admin.Essai >= Garde.Tout.Length) return;
			var (_, tete, corps, jambes) = Garde.Tout[Admin.Essai];
			(Player.head, Player.body, Player.legs) = (tete > 0 ? tete : -1, corps > 0 ? corps : -1, jambes > 0 ? jambes : -1);
		}

		public override bool ImmuneTo(Terraria.DataStructures.PlayerDeathReason r, int c, bool e) => Moi;
		public override bool PreKill(double d, int s, bool p, ref bool son, ref bool sang, ref Terraria.DataStructures.PlayerDeathReason r) => !Moi;
	}

	public class CmdMenuAdmin : CommandeSimple { public override string Command => "admin"; public override string Description => "Ouvrir le menu admin (F4)"; protected override void Faire(string[] a) => Admin.Ouvrir(); }

	public class CmdAnnonce : CommandeSimple
	{
		public override string Command => "annonce";
		public override string Usage => "/annonce <texte>";
		public override string Description => "Afficher un message à tout le monde (admin)";
		public override bool IsCaseSensitive => true;
		protected override void Faire(string[] a) => Admin.Annoncer(string.Join(" ", a));
	}
}
