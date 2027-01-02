using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;

namespace Foueville
{
	// Une question avec un champ à remplir, posée par-dessus n'importe quel écran. Remplace les commandes à taper dans le chat.
	public static class Saisie
	{
		private static string _titre, _aide, _texte = "";
		private static int _max;
		private static Action<string> _suite;
		private static readonly object _jeton = new();
		public static bool Ouverte => _suite != null;

		public static void Demander(string titre, string aide, int max, Action<string> suite, string debut = "")
		{
			(_titre, _aide, _max, _suite, _texte) = (titre, aide, max, suite, debut);
			Main.clrInput();
		}

		public static void Fermer() => _suite = null;
		public static void Essai(string t) { _texte = t; Valider(); }

		private static void Valider()
		{
			Action<string> s = _suite;
			string t = _texte.Trim();
			if (t == "") return;
			_suite = null;
			s(t);
		}

		public static void Dessiner(SpriteBatch sb)
		{
			Main.LocalPlayer.mouseInterface = true;
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(10, 13, 34) * 0.6f);
			var r = new Rectangle((Main.screenWidth - 520) / 2, (Main.screenHeight - 190) / 2, 520, 190);
			Dessin.Panneau(sb, r);
			Dessin.Texte(sb, _titre, r.X + 20, r.Y + 16, Jeu.Or, 1.1f);
			Dessin.Texte(sb, _aide, r.X + 20, r.Y + 46, new Color(211, 218, 255), Math.Min(0.88f, 480f / Math.Max(1f, Dessin.Large(_aide))));
			var c = new Rectangle(r.X + 20, r.Y + 76, r.Width - 40, 40);
			Dessin.Creux(sb, c);
			PlayerInput.WritingText = true;
			Main.CurrentInputTextTakerOverride = _jeton;
			Main.instance.HandleIME();
			string s = Main.GetInputText(_texte);
			_texte = s.Length <= _max ? s : s[.._max];
			string t = _texte + (Main.GameUpdateCount / 20 % 2 == 0 ? "|" : "");
			Dessin.Texte(sb, t, c.X + 14, c.Y + 10, null, Math.Min(1f, (c.Width - 28) / Math.Max(1f, Dessin.Large(t))));
			bool ok = Dessin.Bouton(sb, new Rectangle(r.X + 20, r.Bottom - 58, 234, 40), "Valider", new Color(44, 122, 60)) || Main.inputTextEnter;
			bool non = Dessin.Bouton(sb, new Rectangle(r.Right - 254, r.Bottom - 58, 234, 40), "Annuler", new Color(150, 48, 52)) || Main.inputTextEscape;
			if (Main.mouseLeft) Main.mouseLeftRelease = false;
			if (ok) Valider(); else if (non) Fermer();
		}
	}

	// Le menu des joueurs : se déplacer, voir les autres, gérer ses repères. Tout ce qui demandait une commande.
	public class MenuJeu : ModSystem
	{
		private enum Onglet { Voyager, Joueurs, Reperes, Patron, Image, Voix, Aide }
		private static ModKeybind _touche;
		private static Onglet _onglet;
		private static int _page;
		private static readonly Color Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Rouge = new(150, 48, 52), Pale = new(211, 218, 255), Actif = new(86, 104, 190);

		public override void Load() => _touche = KeybindLoader.RegisterKeybind(Mod, "MenuJeu", "P");
		public override void Unload() => _touche = null;
		public override void ClearWorld() => Saisie.Fermer();

		public override void PostUpdateInput()
		{
			if (Main.dedServ || Main.gameMenu || Main.drawingPlayerChat || Main.editSign || Main.editChest || Main.playerInventory || Main.LocalPlayer.dead || !Jeu.Pret || Saisie.Ouverte || Admin.Ecrit) return;
			if (!_touche.JustPressed) return;
			if (Fenetres.Ouverte != Fenetres.Sorte.Menu) (_onglet, _page) = (Prive.NonLu ? Onglet.Joueurs : Onglet.Voyager, 0);
			Fenetres.Ouvrir(Fenetres.Sorte.Menu);
		}

		public static bool SurVoix => _onglet == Onglet.Voix;
		public static void Aller(int onglet) => (_onglet, _page) = ((Onglet)onglet, 0);
		private static bool B(SpriteBatch sb, int x, int y, int l, string t, Color c) => Dessin.Bouton(sb, new Rectangle(x, y, l, 40), t, c);
		private static void Fermer() => Fenetres.Ouvrir(Fenetres.Sorte.Menu);

		public static void Dessiner(SpriteBatch sb)
		{
			const int l = 760, h = 470;
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(14, 18, 46) * 0.55f);
			var r = new Rectangle((Main.screenWidth - l) / 2, Math.Max(8, (Main.screenHeight - h) / 2), l, h);
			if (r.Contains(Main.mouseX, Main.mouseY)) Main.LocalPlayer.mouseInterface = true;
			Dessin.Panneau(sb, r);
			string[] noms = { "Voyager", "Joueurs", "Repères", "Patron", "Image", "Voix", "Aide" };
			for (int i = 0; i < 7; i++)
				if (B(sb, r.X + 18 + i * 104, r.Y + 14, 100, noms[i], (int)_onglet == i ? Actif : Bleu)) { Aller(i); if (i == 3) Missions.Ouvrir(); }
			var z = new Rectangle(r.X + 18, r.Y + 72, l - 36, h - 90);
			switch (_onglet)
			{
				case Onglet.Voyager: Voyager(sb, z); break;
				case Onglet.Joueurs: Joueurs(sb, z); break;
				case Onglet.Reperes: Reperes(sb, z); break;
				case Onglet.Patron: Missions.Page(sb, z); break;
				case Onglet.Image: Image(sb, z); break;
				case Onglet.Voix: Voix.Page(sb, z); break;
				default: Aide(sb, z); break;
			}
		}

		private static void Voyager(SpriteBatch sb, Rectangle z)
		{
			Voyages v = Voyages.Local;
			int y = z.Y, w = 210;
			void Ligne(string nom, string quoi, string bouton, Color c, Action a)
			{
				var r = new Rectangle(z.X, y, z.Width, 58);
				Dessin.Creux(sb, r);
				Dessin.Texte(sb, nom, r.X + 16, r.Y + 8, Jeu.Or);
				Dessin.Texte(sb, quoi, r.X + 16, r.Y + 32, Pale, 0.82f);
				if (bouton != null && B(sb, r.Right - w - 9, r.Y + 9, w, bouton, c)) a();
				y += 66;
			}
			string Loin(Vector3 p) => $"À {(int)Vector3.Distance(p, Jeu.Pos)} blocs d'ici";
			Ligne("Spawn", "Le village de Foueville", "Y aller", Vert, () => { Fermer(); v.Spawn(); });
			if (v.MaisonIci is { } m) Ligne("Ta maison", Loin(m), "Y aller", Vert, () => { Fermer(); v.Maison(); });
			else Ligne("Ta maison", "Tu n'en as pas encore. Va où tu veux vivre, puis pose-la ici.", null, Vert, null);
			if (Dessin.BoutonSur(sb, new Rectangle(z.X, y, 330, 40), v.MaisonIci == null ? "Poser ma maison ici" : "Déplacer ma maison ici", Bleu, "maison", v.MaisonIci != null)) v.PoserMaison();
			y += 58;
			Dessin.Texte(sb, "Il faut rester immobile 3 secondes. Impossible en combat ou pendant un boss.", z.X, z.Bottom - 22, Pale * 0.85f, 0.85f);
		}

		private static void Joueurs(SpriteBatch sb, Rectangle z)
		{
			Prive.NonLu = false;
			var tous = Main.player.Where(p => p.active && p.whoAmI != Main.myPlayer).OrderBy(p => p.whoAmI != Prive.Dernier).ThenBy(p => p.name).ToList();
			if (tous.Count == 0) { Dessin.Texte(sb, "Personne d'autre n'est connecté pour l'instant.", z.X, z.Y + 6, Pale); return; }
			const int par = 6;
			int pages = (tous.Count + par - 1) / par, y = z.Y;
			_page = Math.Clamp(_page, 0, pages - 1);
			foreach (Player p in tous.Skip(_page * par).Take(par))
			{
				var r = new Rectangle(z.X, y, z.Width, 50);
				Dessin.Creux(sb, r);
				Faction f = Factions.Toutes.Values.FirstOrDefault(x => x.Membres.ContainsValue(p.name));
				Dessin.Plein(sb, new Rectangle(r.X + 12, r.Y + 13, 6, 24), f?.Couleur ?? new Color(90, 96, 130));
				Dessin.Texte(sb, p.name, r.X + 28, r.Y + 6, p.dead ? new Color(150, 150, 165) : Color.White, 0.95f);
				Dessin.Texte(sb, f?.Nom ?? "Sans faction", r.X + 28, r.Y + 28, Pale, 0.75f);
				int w = 126, bx = r.Right - 3 * (w + 6) - 2;
				if (B(sb, bx, r.Y + 5, w, "Aller à lui", Vert)) { Fermer(); Voyages.Local.Demander(p.name, false); }
				if (B(sb, bx + w + 6, r.Y + 5, w, "Faire venir", Bleu)) { Fermer(); Voyages.Local.Demander(p.name, true); }
				if (B(sb, bx + 2 * (w + 6), r.Y + 5, w, p.whoAmI == Prive.Dernier ? "Répondre" : "Écrire", Bleu)) Prive.Ouvrir(p.whoAmI);
				y += 56;
			}
			if (pages > 1)
			{
				if (Dessin.Bouton(sb, new Rectangle(z.X, z.Bottom - 32, 44, 32), "<", Bleu)) _page = (_page + pages - 1) % pages;
				Dessin.Texte(sb, $"{_page + 1} sur {pages}", z.Center.X, z.Bottom - 26, Pale, 1f, 0.5f);
				if (Dessin.Bouton(sb, new Rectangle(z.Right - 44, z.Bottom - 32, 44, 32), ">", Bleu)) _page = (_page + 1) % pages;
			}
		}

		public static void NouveauRepere() => Saisie.Demander("Nouveau repère", "Un nom pour l'endroit où tu es. Toi seul le verras.", 20, t => Voyages.Local.Repere(new[] { t }));

		private static void Reperes(SpriteBatch sb, Rectangle z)
		{
			if (B(sb, z.X, z.Y, 300, "Ajouter un repère ici", Vert)) NouveauRepere();
			var l = Voyages.Local.MesReperes.ToList();
			Dessin.Texte(sb, $"{l.Count} sur 10", z.Right, z.Y + 10, Pale, 0.9f, 1f);
			if (l.Count == 0) Dessin.Texte(sb, "Aucun repère. Ils s'affichent à l'écran et sur la carte.", z.X, z.Y + 58, Pale, 0.95f);
			for (int i = 0; i < l.Count; i++)
			{
				var (nom, p, c) = l[i];
				var r = new Rectangle(z.X + i % 2 * (z.Width / 2 + 4), z.Y + 54 + i / 2 * 58, z.Width / 2 - 4, 52);
				Dessin.Creux(sb, r);
				Dessin.Rond(sb, new Rectangle(r.X + 14, r.Y + 19, 14, 14), c, 2);
				Dessin.Texte(sb, nom, r.X + 38, r.Y + 6, null, Math.Min(0.95f, 190f / Math.Max(1f, Dessin.Large(nom))));
				Dessin.Texte(sb, $"{(int)Vector3.Distance(p, Jeu.Pos)} blocs", r.X + 38, r.Y + 28, Pale, 0.78f);
				if (Dessin.BoutonSur(sb, new Rectangle(r.Right - 112, r.Y + 6, 104, 40), "Enlever", Rouge, "repere " + nom)) Voyages.Local.Repere(new[] { "suppr", nom });
			}
		}

		// Qualité d'image et vitesse : quatre réglages tout faits.
		private static void Image(SpriteBatch sb, Rectangle z)
		{
			string[] quoi =
			{
				"Vieux portable : vue courte, image adoucie, ni ombres ni effets",
				"PC modeste : ombres simples, peu d'herbe",
				"Bon compromis pour la plupart des PC",
				"Vue lointaine, ombres et reflets"
			};
			for (int i = 0; i < 4; i++)
			{
				if (B(sb, z.X, z.Y + i * 50, 190, Performance.Noms[i], Performance.Palier == i ? Vert : Bleu)) Performance.Choisir(i);
				Dessin.Texte(sb, quoi[i], z.X + 206, z.Y + i * 50 + 9, null, 0.9f);
			}
			int y = z.Y + 214;
			if (B(sb, z.X, y, 190, Reglages.Moi.PalierAuto ? "Auto : oui" : "Auto : non", Reglages.Moi.PalierAuto ? Vert : Bleu)) { Reglages.Moi.PalierAuto = !Reglages.Moi.PalierAuto; Reglages.Garder(); }
			Dessin.Texte(sb, "Descend d'un cran tout seul si le jeu rame", z.X + 206, y + 9, null, 0.9f);
			if (B(sb, z.X, y + 50, 190, "Plein écran (F11)", PleinEcran.Actif ? Vert : Bleu)) PleinEcran.Basculer();
			Dessin.Texte(sb, "Sans bordure : on change de fenêtre sans réduire le jeu", z.X + 206, y + 59, null, 0.9f);
			Dessin.Texte(sb, Main.frameRate + " images par seconde", z.X, y + 112, Jeu.Or, 1f);
		}

		private static void Aide(SpriteBatch sb, Rectangle z)
		{
			string T(string n) => Clavier.Touche("Foueville/" + n);
			var l = new List<(string, string)>
			{
				(Clavier.Avancer, "Se déplacer"), (Clavier.Touche("Inventory"), "Inventaire et recettes"), (T("CarteFoueville"), "Carte en relief"), (T("MenuFactions"), "Factions et guerres"),
				(T("MenuJeu"), "Ce menu"), (T("ListeJoueurs"), "Joueurs connectés"), (T("Zoom"), "Zoom"), (T("OuvrirChat"), "Chat"), (T("Parler"), "Parler (maintenir)"), (T("ParlerFaction"), "Parler à sa faction"),
				(Clavier.Touche("Throw"), "Jeter l'objet en main"), (Clavier.Touche("Grapple"), "Grappin"), ("Clic molette", "Prendre le bloc visé, ou trier le sac"), ("F5", "Changer de vue"), ("Ctrl + creuser", "Casser 8 blocs d'un coup")
			};
			if (Etat.Chef) l.Add((T("MenuAdmin"), "Menu admin"));
			for (int i = 0; i < l.Count; i++)
			{
				var r = new Rectangle(z.X, z.Y + i * 21, 150, 20);
				Dessin.Rond(sb, r, Dessin.Bord);
				Dessin.Texte(sb, l[i].Item1, r.Center.X, r.Y + 2, Jeu.Or, 0.82f, 0.5f);
				Dessin.Texte(sb, l[i].Item2, r.Right + 16, r.Y + 1, null, 0.9f);
			}
			// Touches de déplacement, pour ceux dont le clavier n'est pas reconnu.
			int cx = z.Right - 190;
			Dessin.Texte(sb, "Se déplacer avec", cx, z.Y + 1, Jeu.Or, 0.95f);
			var choix = new[] { ("", "Automatique"), ("ZQSD", "ZQSD"), ("WASD", "WASD") };
			for (int i = 0; i < 3; i++)
				if (B(sb, cx, z.Y + 28 + i * 46, 190, choix[i].Item2, Clavier.Choix == choix[i].Item1 ? Vert : Bleu)) Clavier.Choisir(choix[i].Item1);
			if (Etat.Fonde && B(sb, cx, z.Y + 28 + 3 * 46 + 14, 190, "Revoir l'arrivée", Bleu)) Cinema.Revoir();
			if (B(sb, z.X, z.Bottom - 42, 340, "Skin d'un compte Minecraft", Bleu))
				Saisie.Demander("Skin Minecraft", "Le pseudo du compte Minecraft. Tu peux aussi glisser l'image du skin sur le jeu.", 16, CmdSkin.Chercher);
			if (Skins.AUnSkin(Main.myPlayer) && Dessin.BoutonSur(sb, new Rectangle(z.X + 352, z.Bottom - 42, 240, 40), "Enlever mon skin", Rouge, "skin")) Skins.Changer(null);
		}
	}

	public class Bienvenue : ModPlayer
	{
		private int _t;
		public override void OnEnterWorld() => _t = 240;
		public override void PostUpdate()
		{
			if (Player.whoAmI == Main.myPlayer && _t > 0 && Jeu.Pret && --_t == 0)
				Jeu.Dire($"Touche {Clavier.Touche("Foueville/MenuJeu")} : menu de Foueville (voyager, joueurs, repères, aide).", Jeu.Or);
		}
	}
}
