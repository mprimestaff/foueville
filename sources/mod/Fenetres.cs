using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Physics;
using TerraVoxel.Core;

namespace Foueville
{
	// Les écrans ouverts par une touche : factions (G) et carte (J). Ils libèrent la souris et bloquent les coups.
	public class Fenetres : ModSystem
	{
		public enum Sorte { Rien, Factions, Carte, Admin, Menu }
		public static Sorte Ouverte { get; internal set; }
		private static ModKeybind _factions, _carte;
		private static int _page;

		private delegate void OrigCommandes(VoxelGame j, GraphicsDevice g, bool verrou, bool manette, TriggersSet k, out float x, out float y, out bool gauche, out bool droite);

		public static bool Menu => Ouverte != Sorte.Rien || Cinema.EnCours || Main.playerInventory || Main.hairWindow || Main.clothesWindow || Main.npcShop > 0 || Main.npcChatText != "" && (Main.LocalPlayer.talkNPC >= 0 || Main.LocalPlayer.sign >= 0)
			|| Main.CreativeMenu.Enabled || Main.InGameUI?.CurrentState != null || Main.LocalPlayer.tileEntityAnchor.InUse;

		public static string Pourquoi => $"fenetre={Ouverte} inv={Main.playerInventory} coiffeur={Main.hairWindow} habits={Main.clothesWindow} shop={Main.npcShop} texte={Main.npcChatText != ""} parle={Main.LocalPlayer.talkNPC} panneau={Main.LocalPlayer.sign} voyage={Main.CreativeMenu.Enabled} ui={Main.InGameUI?.CurrentState} ancre={Main.LocalPlayer.tileEntityAnchor.InUse} jeu={(bool)Jeu.Methode(typeof(VoxelGame), "IsInterfaceOpen").Invoke(null, null)} touche={Jeu.G.Cursor.FreedByKey} autres={Jeu.G.Cursor.OpenWindows}";

		private static void Commandes(OrigCommandes orig, VoxelGame j, GraphicsDevice g, bool verrou, bool manette, TriggersSet k, out float x, out float y, out bool gauche, out bool droite)
		{
			bool menu = Menu;
			orig(j, g, verrou && !menu, manette, k, out x, out y, out gauche, out droite);
			if (menu)
				(x, y, gauche, droite) = (0f, 0f, false, false);
		}
		private delegate void OrigInteract(VoxelGame jeu, bool creuse, bool utilise, bool construit, float dt, bool echange);

		public override void Load()
		{
			_factions = KeybindLoader.RegisterKeybind(Mod, "MenuFactions", "G");
			_carte = KeybindLoader.RegisterKeybind(Mod, "CarteFoueville", "J");
			if (Main.dedServ)
				return;
			// Tout menu ouvert libère la souris. On passe par deux grosses fonctions du jeu : les petites peuvent être recopiées par le compilateur, et le branchement n'y sert alors à rien.
			// La touche Alt libérait la souris jusqu'au prochain appui : chaque Alt+Tab la laissait coincée. Elle ne fait plus rien.
			Protection.Brancher(typeof(TerraVoxel.Physics.CursorRules), "Key", (Func<Func<TerraVoxel.Physics.CursorRules, bool, bool, bool, uint, bool>, TerraVoxel.Physics.CursorRules, bool, bool, bool, uint, bool>)((orig, c, a, b, d, t) =>
			{
				if (c.FreedByKey) c.Toggle();
				return false;
			}), typeof(bool), typeof(bool), typeof(bool), typeof(uint));
			Protection.Brancher(typeof(VoxelGame), "IsInterfaceOpen", (Func<Func<bool>, bool>)(orig => Menu || orig()));
			Protection.Brancher(typeof(VoxelGame), "MoveKeysFree", (Func<Func<bool>, bool>)(orig => Ouverte != Sorte.Carte && orig()));
			Protection.Brancher(typeof(VoxelGame), "ReadControls", Commandes, typeof(GraphicsDevice), typeof(bool), typeof(bool), typeof(TriggersSet), typeof(float).MakeByRefType(), typeof(float).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType());
			Protection.Brancher(typeof(VoxelGame), "Interact", (Action<OrigInteract, VoxelGame, bool, bool, bool, float, bool>)((orig, j, a, b, c, dt, e) =>
			{
				bool non = Ouverte != Sorte.Rien || Cinema.EnCours || Failles.Dedans;
				orig(j, a && !non, b && !non, c && !non, dt, e && !non);
			}), typeof(bool), typeof(bool), typeof(bool), typeof(float), typeof(bool));
		}

		public override void Unload() => _factions = _carte = null;
		public override void ClearWorld() => Ouverte = Sorte.Rien;

		public static void Ouvrir(Sorte s)
		{
			Saisie.Fermer();
			Ouverte = Ouverte == s ? Sorte.Rien : s;
			if (Ouverte == Sorte.Carte)
				Carte.Ouvrir();
		}

		public override void PostUpdateInput()
		{
			if (Main.dedServ || Main.gameMenu || Main.drawingPlayerChat || Main.editSign || Main.editChest || !Jeu.Pret)
				return;
			if (Saisie.Ouverte && !Main.LocalPlayer.dead) { Main.playerInventory = false; return; }
			if (Main.playerInventory && Ouverte != Sorte.Rien) // Échap ferme l'écran sans ouvrir l'inventaire
			{
				Ouverte = Sorte.Rien;
				Main.playerInventory = false;
			}
			if (Main.LocalPlayer.dead)
			{
				Ouverte = Sorte.Rien;
				Saisie.Fermer();
			}
			if (Admin.Ecrit) return;
			if (_factions.JustPressed) Ouvrir(Sorte.Factions);
			else if (_carte.JustPressed) Ouvrir(Sorte.Carte);
			if (Ouverte == Sorte.Carte)
				Carte.Souris();
		}


		private static readonly Color Bleu = new(43, 55, 120), VertB = new(44, 122, 60), RougeB = new(150, 48, 52), Pale = new(211, 218, 255);

		public static void Dessiner(SpriteBatch sb)
		{
			bool question = Saisie.Ouverte, clic = Main.mouseLeftRelease;
			if (question) Main.mouseLeftRelease = false; // rien ne réagit derrière la question
			Ecrans(sb);
			if (!question) return;
			Main.mouseLeftRelease = clic;
			Saisie.Dessiner(sb);
		}

		private static void Ecrans(SpriteBatch sb)
		{
			if (Ouverte == Sorte.Menu) { MenuJeu.Dessiner(sb); return; }
			if (Ouverte == Sorte.Carte) { Carte.Dessiner(sb); return; }
			if (Ouverte == Sorte.Admin) { Admin.Dessiner(sb); return; }
			if (Ouverte != Sorte.Factions) return;
			const int l = 900, h = 520;
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(14, 18, 46) * 0.55f);
			int x = (Main.screenWidth - l) / 2, y = Math.Max(8, (Main.screenHeight - h) / 2);
			var g = new Rectangle(x, y, 440, h);
			var d = new Rectangle(x + 452, y, l - 452, h);
			if (g.Contains(Main.mouseX, Main.mouseY) || d.Contains(Main.mouseX, Main.mouseY))
				Main.LocalPlayer.mouseInterface = true;
			Dessin.Panneau(sb, g);
			Dessin.Panneau(sb, d);
			Faction f = Factions.Mienne;
			if (f == null) SansFaction(sb, g); else Mienne(sb, g, f);
			Liste(sb, d, f);
		}

		private static void SansFaction(SpriteBatch sb, Rectangle r)
		{
			int x = r.X + 18, y = r.Y + 14;
			Dessin.Texte(sb, "Ta faction", x, y, Jeu.Or, 1.15f);
			string[] t = { "Tu n'en as pas encore.", "", "Une faction protège ton terrain :", "personne d'autre ne peut y casser,", "construire ou ouvrir tes coffres.", "", "Seule une guerre annoncée à l'avance", "permet de voler, sans rien casser." };
			for (int i = 0; i < t.Length; i++)
				Dessin.Texte(sb, t[i], x, y + 46 + i * 26, i == 0 ? Color.White : Pale, 0.95f);
			if (Dessin.Bouton(sb, new Rectangle(x, r.Bottom - 64, r.Width - 36, 44), "Créer une faction", VertB))
				Saisie.Demander("Créer une faction", "Son nom : 3 à 16 lettres ou chiffres, sans espace.", 16, t => Factions.Demander("creer", t));
			int yi = y + 46 + t.Length * 26 + 14;
			foreach (string nom in Factions.Invitations.Where(Factions.Toutes.ContainsKey).Take(3).ToList())
			{
				Dessin.Creux(sb, new Rectangle(x, yi, r.Width - 36, 44));
				Dessin.Texte(sb, nom + " t'invite", x + 14, yi + 11, Jeu.Or, 0.95f);
				if (Dessin.Bouton(sb, new Rectangle(r.Right - 156, yi + 5, 130, 34), "Rejoindre", VertB)) Factions.Demander("rejoindre", nom);
				yi += 50;
			}
		}

		private static void Mienne(SpriteBatch sb, Rectangle r, Faction f)
		{
			int x = r.X + 18, y = r.Y + 14;
			bool chef = f.Chef == Identite.Moi;
			Dessin.Plein(sb, new Rectangle(x, y + 3, 20, 20), f.Couleur);
			Dessin.Texte(sb, f.Nom, x + 30, y, Jeu.Or, 1.15f);
			y += 38;
			Dessin.Texte(sb, $"Terrains : {f.Terres.Count} sur {f.Limite}", x, y);
			y += 32;
			Dessin.Texte(sb, $"Membres ({f.Membres.Count})", x, y, Jeu.Or);
			y += 28;
			foreach (var (id, nom) in f.Membres.OrderBy(m => m.Key != f.Chef).ThenBy(m => m.Value).Take(8))
			{
				bool la = Main.player.Any(p => p.active && p.name == nom);
				Dessin.Plein(sb, new Rectangle(x + 2, y + 7, 8, 8), la ? Jeu.Vert : new Color(110, 116, 150));
				Dessin.Texte(sb, nom + (id == f.Chef ? "  (chef)" : ""), x + 20, y, la ? Color.White : Pale, 0.95f);
				if (chef && id != f.Chef)
				{
					if (Dessin.BoutonSur(sb, new Rectangle(r.Right - 238, y - 1, 138, 24), "Nommer chef", Bleu, "chef " + nom)) Factions.Demander("chef", nom);
					if (Dessin.BoutonSur(sb, new Rectangle(r.Right - 94, y - 1, 76, 24), "Virer", RougeB, "virer " + nom)) Factions.Demander("virer", nom);
				}
				y += 25;
			}
			var (bx, _, bz) = Jeu.Bloc(Jeu.Pos);
			Faction ici = Factions.Ici(bx, bz);
			int w = (r.Width - 46) / 2, yb = r.Bottom - 168;
			Dessin.Texte(sb, "Ici : " + (ici != null ? ici.Nom : Etat.Contient(bx, bz) ? "le spawn" : "terrain libre"), x, yb - 30, Pale, 0.95f);
			if (chef)
			{
				if (ici == f ? Dessin.Bouton(sb, new Rectangle(x, yb, w, 40), "Rendre ce terrain", Bleu) : Dessin.Bouton(sb, new Rectangle(x, yb, w, 40), "Prendre ce terrain", VertB))
					Factions.Demander(ici == f ? "unclaim" : "claim");
				if (Dessin.Bouton(sb, new Rectangle(x + w + 10, yb, w, 40), "Inviter", Bleu))
					_invite = !_invite;
			}
			if (Dessin.Bouton(sb, new Rectangle(x, yb + 50, w, 40), chef ? "Choisir sur la carte" : "Voir la carte", Bleu))
			{
				Ouvrir(Sorte.Carte);
				Carte.Terrains = chef;
			}
			if (Dessin.BoutonSur(sb, new Rectangle(x + w + 10, yb + 50, w, 40), chef && f.Membres.Count > 1 ? "Dissoudre" : "Quitter", RougeB, "quitter"))
				Factions.Demander(chef && f.Membres.Count > 1 ? "dissoudre" : "quitter");
			if (Factions.EnGuerre(ici, f) && Dessin.Bouton(sb, new Rectangle(x, yb + 100, r.Width - 36, 40), "Assaut sur un coffre", RougeB))
			{
				Ouverte = Sorte.Rien;
				Assaut.Local.Lancer();
			}
		}

		private static bool _invite;

		// Les joueurs connectés qui n'ont pas de faction, à inviter d'un clic.
		private static void Inviter(SpriteBatch sb, Rectangle r)
		{
			int x = r.X + 18, y = r.Y + 14;
			Dessin.Texte(sb, "Inviter un joueur", x, y, Jeu.Or, 1.15f);
			y += 40;
			var libres = Main.player.Where(p => p.active && p.whoAmI != Main.myPlayer && !Factions.Toutes.Values.Any(f => f.Membres.ContainsValue(p.name))).OrderBy(p => p.name).Take(8).ToList();
			if (libres.Count == 0) Dessin.Texte(sb, "Personne à inviter : tous ont une faction.", x, y, Pale, 0.95f);
			foreach (Player p in libres)
			{
				Dessin.Creux(sb, new Rectangle(x, y, r.Width - 36, 42));
				Dessin.Texte(sb, p.name, x + 14, y + 10);
				if (Dessin.Bouton(sb, new Rectangle(r.Right - 148, y + 5, 124, 32), "Inviter", VertB)) Factions.Demander("inviter", p.name);
				y += 48;
			}
			if (Dessin.Bouton(sb, new Rectangle(x, r.Bottom - 58, r.Width - 36, 40), "Retour", Bleu)) _invite = false;
		}

		private static void Liste(SpriteBatch sb, Rectangle r, Faction moi)
		{
			if (_invite && moi?.Chef == Identite.Moi) { Inviter(sb, r); return; }
			_invite = false;
			int x = r.X + 18, y = r.Y + 14;
			Dessin.Texte(sb, "Guerres", x, y, Jeu.Or, 1.15f);
			y += 34;
			if (Factions.Guerres.Count == 0)
			{
				Dessin.Texte(sb, "Aucune guerre prévue.", x, y, Pale, 0.95f);
				y += 28;
			}
			foreach (Guerre g in Factions.Guerres.OrderBy(g => g.Debut).Take(3))
			{
				bool enCours = g.Debut <= Factions.Maintenant;
				Dessin.Texte(sb, $"{g.A} contre {g.B}", x, y);
				Dessin.Texte(sb, enCours ? $"fin dans {Factions.Duree(g.Fin - Factions.Maintenant)}" : $"dans {Factions.Duree(g.Debut - Factions.Maintenant)}", r.Right - 18, y, enCours ? Jeu.Rouge : Jeu.Or, 0.95f, 1f);
				y += 28;
				if (moi != null && moi.Chef == Identite.Moi && g.Concerne(moi.Nom))
				{
					if (Dessin.BoutonSur(sb, new Rectangle(x, y, r.Width - 36, 32), "Proposer ou accepter la paix", VertB, "paix")) Factions.Demander("paix");
					y += 40;
				}
			}
			y += 12;
			var autres = Factions.Toutes.Values.OrderByDescending(f => f.Membres.Count).ToList();
			Dessin.Texte(sb, $"Factions ({autres.Count})", x, y, Jeu.Or, 1.15f);
			y += 38;
			const int parPage = 6;
			int pages = Math.Max(1, (autres.Count + parPage - 1) / parPage);
			_page = Math.Clamp(_page, 0, pages - 1);
			bool chef = moi != null && moi.Chef == Identite.Moi;
			foreach (Faction f in autres.Skip(_page * parPage).Take(parPage))
			{
				Dessin.Creux(sb, new Rectangle(x, y, r.Width - 36, 42));
				Dessin.Plein(sb, new Rectangle(x + 12, y + 12, 18, 18), f.Couleur);
				Dessin.Texte(sb, f.Nom, x + 40, y + 10);
				bool bouton = chef && f != moi && f.Terres.Count > 0 && moi.Terres.Count > 0 && !Factions.Guerres.Any(g => g.Concerne(f.Nom) || g.Concerne(moi.Nom));
				if (!bouton)
					Dessin.Texte(sb, $"{f.Membres.Count} membre{(f.Membres.Count > 1 ? "s" : "")}, {f.Terres.Count} terrain{(f.Terres.Count > 1 ? "s" : "")}", r.Right - 32, y + 11, Pale, 0.85f, 1f);
				else if (Dessin.BoutonSur(sb, new Rectangle(r.Right - 148, y + 5, 124, 32), "Guerre", RougeB, "guerre " + f.Nom))
					Factions.Demander("guerre", f.Nom);
				y += 48;
			}
			if (pages > 1)
			{
				if (Dessin.Bouton(sb, new Rectangle(x, r.Bottom - 46, 44, 28), "<", Bleu)) _page = (_page + pages - 1) % pages;
				if (Dessin.Bouton(sb, new Rectangle(r.Right - 62, r.Bottom - 46, 44, 28), ">", Bleu)) _page = (_page + 1) % pages;
			}
		}
	}
}
