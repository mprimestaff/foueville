using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI;
using Terraria.GameContent.UI.ResourceSets;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;
using TerraVoxel.Core;

namespace Foueville
{
	public class Reglages : ModConfig
	{
		public override ConfigScope Mode => ConfigScope.ClientSide;

		[DefaultValue(true)] public bool BarreMinecraft { get; set; }
		[DefaultValue(true)] public bool InventaireMinecraft { get; set; }
		[DefaultValue(true)] public bool ObjetsEn3D { get; set; }
		[DefaultValue(false)] public bool TexturesOutils { get; set; }
		[DefaultValue(true)] public bool ObjetsNets { get; set; }
		[DefaultValue(true)] public bool IconesEn3D { get; set; }
		[DefaultValue(20)] [Range(0, 100)] [ReloadRequired] public int Grain { get; set; }
		[DefaultValue(true)] public bool AccueilFoueville { get; set; } = true;
		[DefaultValue(true)] public bool Sculptures { get; set; } = true;
		[DefaultValue(true)] public bool Animations { get; set; }
		[DefaultValue(true)] public bool ObjetEnMain { get; set; }
		[DefaultValue(true)] public bool NomVise { get; set; } = true;
		[DefaultValue(true)] public bool ReperesEcran { get; set; } = true;
		[DefaultValue(true)] public bool Reassort { get; set; } = true;
		[DefaultValue(true)] public bool ClavierAuto { get; set; } = true;
		[DefaultValue(true)] public bool Voix { get; set; } = true;
		[DefaultValue(false)] public bool VoixContinue { get; set; }
		[DefaultValue(100)] [Range(0, 200)] public int VolumeVoix { get; set; } = 100;
		[DefaultValue(40)] [Range(5, 90)] public int SeuilVoix { get; set; } = 40;
		[DefaultValue("")] public string Micro { get; set; } = "";
		public System.Collections.Generic.List<string> JoueursCoupes { get; set; } = new();
		[DefaultValue(3)] [Range(0, 3)] public int Palier { get; set; } = 3;
		[DefaultValue(true)] public bool PalierAuto { get; set; } = true;
		[DefaultValue(true)] public bool PatronBavard { get; set; } = true;
		[DefaultValue(true)] public bool PleinEcran { get; set; } = true;

		public static Reglages Moi => ModContent.GetInstance<Reglages>();
		public static void Garder() { try { Moi.SaveChanges(); } catch (System.Exception e) { Foueville.Moi.Logger.Warn("Réglages : " + e.Message); } }
	}

	// Barre d'objets, cœurs, mana, défense, bandeaux et écran F3.
	public class Ecran : ModSystem
	{
		private static ModKeybind _f3, _oui, _non, _chat;
		public static bool F3;
		private static int _tenu, _tempsNom;

		public static bool Barre => Jeu.Pret && Reglages.Moi.BarreMinecraft;

		public override void Load()
		{
			_f3 = KeybindLoader.RegisterKeybind(Mod, "EcranF3", "F3");
			_chat = KeybindLoader.RegisterKeybind(Mod, "OuvrirChat", "T");
			_oui = KeybindLoader.RegisterKeybind(Mod, "AccepterTpa", "Y");
			_non = KeybindLoader.RegisterKeybind(Mod, "RefuserTpa", "N");
			if (!Main.dedServ)
			{
				Protection.Brancher(typeof(PlayerResourceSetsManager), "Draw", VieEtMana);
				Protection.Brancher(typeof(Main), "DrawPlayerChat", Chat);
				Protection.Brancher(typeof(VoxelGame), "DrawBossBar", BarreDeBoss, typeof(SpriteBatch));
			}
		}

		private delegate void OrigDraw(PlayerResourceSetsManager soi);
		private static void VieEtMana(OrigDraw orig, PlayerResourceSetsManager soi) { if (!Barre) orig(soi); }

		private delegate void OrigChat(Main soi);
		private delegate void OrigBoss(VoxelGame soi, SpriteBatch sb);

		// Le chat se place au-dessus de la barre d'objets, et la barre de boss en haut de l'écran.
		private static void Chat(OrigChat orig, Main soi)
		{
			if (!Barre || Main.playerInventory && !Main.drawingPlayerChat) { if (!Barre) orig(soi); return; }
			AvecHauteur(Main.screenHeight - 118, () => orig(soi));
		}

		private static void BarreDeBoss(OrigBoss orig, VoxelGame soi, SpriteBatch sb)
		{
			if (!Barre) orig(soi, sb);
			else AvecHauteur(104, () => orig(soi, sb));
		}

		private static void AvecHauteur(int h, Action dessin)
		{
			int avant = Main.screenHeight;
			Main.screenHeight = h;
			try { dessin(); }
			finally { Main.screenHeight = avant; }
		}

		private static int _videChat;
		private static string _annonce;
		private static int _tempsAnnonce;

		public static void Annoncer(string t)
		{
			if (Barre) (_annonce, _tempsAnnonce) = (t, 150);
			else Jeu.Dire(t, Jeu.Or);
			Banc.Noter("annonce: " + t);
		}

		public override void Unload() => _f3 = _chat = _oui = _non = null;

		public override void PostUpdateInput()
		{
			// La touche qui ouvre le chat ne doit pas s'écrire dedans.
			if (_videChat > 0 && Main.drawingPlayerChat)
			{
				_videChat--;
				Main.chatText = "";
			}
			if (Main.dedServ || Main.gameMenu || Main.drawingPlayerChat || Main.editSign || Main.editChest || Saisie.Ouverte || Admin.Ecrit)
				return;
			if (_chat.JustPressed && !Main.playerInventory && Jeu.Pret)
			{
				Main.OpenPlayerChat();
				PlayerInput.WritingText = true;
				Main.clrInput();
				_videChat = 2;
				return;
			}
			if (_f3.JustPressed)
				F3 = !F3;
			if (Jeu.Pret && Voyages.Local.DemandeRecue != null)
			{
				if (_oui.JustPressed) Voyages.Local.Repondre(true);
				else if (_non.JustPressed) Voyages.Local.Repondre(false);
			}
		}

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			if (!Jeu.Pret)
				return;
			if (Barre)
				Cacher(layers, "Vanilla: Hotbar");
			if (Inventaire.Ouvert)
				Cacher(layers, "Vanilla: Inventory");
			if ((F3 || Fenetres.Ouverte != Fenetres.Sorte.Rien) && !Main.playerInventory)
				Cacher(layers, "Vanilla: Map / Minimap");
			int i = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
			layers.Insert(i < 0 ? layers.Count : i, new LegacyGameInterfaceLayer("Foueville: Ecran", () =>
			{
				SpriteBatch sb = Main.spriteBatch;
				if (Fenetres.Ouverte != Fenetres.Sorte.Rien)
				{
					Fenetres.Dessiner(sb);
					return true;
				}
				if (Main.playerInventory || Main.LocalPlayer.dead)
				{
					if (Inventaire.Ouvert)
						Inventaire.Dessiner(sb);
				}
				else if (Barre)
					BarreDuBas(sb);
				if (!Main.playerInventory)
				{
					Bandeaux(sb);
					if (!Main.LocalPlayer.dead) Confort.Dessiner(sb);
					Voix.Dessiner(sb);
					Golf.Dessiner(sb);
				}
				if (F3 && !Main.playerInventory)
					DessinerF3(sb);
				return true;
			}, InterfaceScaleType.UI));
		}

		private static void Cacher(List<GameInterfaceLayer> l, string nom)
		{
			foreach (GameInterfaceLayer x in l)
				if (x.Name == nom)
					x.Active = false;
		}

		private static void BarreDuBas(SpriteBatch sb)
		{
			Player j = Main.LocalPlayer;
			const int c = 52, e = 4;
			int large = 10 * c + 9 * e, x0 = (Main.screenWidth - large) / 2, y0 = Main.screenHeight - c - 12;
			for (int i = 0; i < 10; i++)
			{
				var r = new Rectangle(x0 + i * (c + e), y0, c, c);
				Dessin.CaseObjet(sb, r, i == j.selectedItem, 0.94f);
				Objet(sb, j.inventory[i], r);
				Dessin.Texte(sb, ((i + 1) % 10).ToString(), r.X + 7, r.Y + 4, Jeu.Or, 0.72f);
			}
			Item seconde = SecondeMain.Local.Objet;
			if (j.selectedItem > 9 && !j.HeldItem.IsAir)
			{
				var r = new Rectangle(x0 - c - 14 - (seconde.IsAir ? 0 : c + e), y0, c, c);
				Dessin.CaseObjet(sb, r, true, 0.94f);
				Objet(sb, j.HeldItem, r);
			}
			if (!seconde.IsAir)
			{
				var r = new Rectangle(x0 - c - 14, y0, c, c);
				Dessin.CaseObjet(sb, r, false, 0.94f);
				Objet(sb, seconde, r);
			}

			int y = y0 - 30;
			Jauge(sb, TextureAssets.Heart.Value, x0, y, j.statLife, j.statLifeMax2, false);
			Jauge(sb, TextureAssets.Mana.Value, x0 + large, y, j.statMana, j.statManaMax2, true);
			if (j.statDefense > 0)
				Dessin.Texte(sb, "Défense " + (int)j.statDefense, x0, y - 26, null, 0.9f);
			if (j.breath < j.breathMax)
				Dessin.Texte(sb, "Air " + 100 * j.breath / j.breathMax + " %", x0 + large, y - 26, new Color(140, 210, 255), 0.9f, 1f);

			int tenu = j.HeldItem.type + 100000 * j.selectedItem;
			if (tenu != _tenu)
				(_tenu, _tempsNom) = (tenu, 150);
			if (_tempsAnnonce > 0)
			{
				_tempsAnnonce--;
				Dessin.Texte(sb, _annonce, x0 + large / 2, y - 26, Jeu.Or * Math.Min(1f, _tempsAnnonce / 30f), 1f, 0.5f);
			}
			else if (_tempsNom > 0 && !j.HeldItem.IsAir)
			{
				_tempsNom--;
				Dessin.Texte(sb, j.HeldItem.HoverName, x0 + large / 2, y - 26, ItemRarity.GetColor(j.HeldItem.rare) * Math.Min(1f, _tempsNom / 30f), 1f, 0.5f);
			}
		}

		public static void Objet(SpriteBatch sb, Item o, Rectangle r, float a = 1f, bool nombre = true)
		{
			if (o == null || o.IsAir)
				return;
			ItemSlot.DrawItemIcon(o, ItemSlot.Context.InventoryItem, sb, r.Center.ToVector2(), 1f, r.Width - 18, Color.White * a);
			if (o.stack > 1 && nombre)
				Dessin.Texte(sb, o.stack.ToString(), r.Right - 6, r.Bottom - 22, null, 0.8f, 1f);
		}

		// Dix icônes, comme dans Minecraft, quelle que soit la vie maximum.
		private static void Jauge(SpriteBatch sb, Texture2D t, int x, int y, int a, int max, bool droite)
		{
			if (max <= 0)
				return;
			for (int i = 0; i < 10; i++)
			{
				float plein = Math.Clamp(a / (float)max * 10f - i, 0f, 1f);
				float k = 22f / Math.Max(t.Width, t.Height);
				float px = droite ? x - (i + 1) * 24 : x + i * 24;
				var p = new Vector2(px + 1, y);
				sb.Draw(t, p, null, Color.Black * 0.65f, 0f, Vector2.Zero, k, SpriteEffects.None, 0f);
				if (plein > 0f)
				{
					int w = (int)Math.Ceiling(t.Width * plein);
					var src = droite ? new Rectangle(t.Width - w, 0, w, t.Height) : new Rectangle(0, 0, w, t.Height);
					sb.Draw(t, p + new Vector2(droite ? (t.Width - w) * k : 0f, 0f), src, Color.White, 0f, Vector2.Zero, k, SpriteEffects.None, 0f);
				}
			}
			Dessin.Texte(sb, a.ToString(), droite ? x - 246 : x + 246, y + 1, null, 0.8f, droite ? 1f : 0f);
		}

		private static void Bandeaux(SpriteBatch sb)
		{
			string demande = Voyages.Local.DemandeRecue;
			if (demande != null)
			{
				int l = (int)Math.Max(Dessin.Large(demande), 210) + 36;
				var r = new Rectangle(16, 176, l, 78);
				Dessin.Panneau(sb, r);
				Dessin.Texte(sb, demande, r.X + 18, r.Y + 14);
				Dessin.Texte(sb, $"{Clavier.Touche("Foueville/AccepterTpa")} : accepter     {Clavier.Touche("Foueville/RefuserTpa")} : refuser", r.X + 18, r.Y + 42, Jeu.Or, 0.9f);
			}
			if (F3)
				return;
			var (x, _, z) = Jeu.Bloc(Jeu.Pos);
			Faction ici = Factions.Ici(x, z), moi = Factions.Mienne;
			if (ici != null && Siege.EtageDe(Jeu.Pos) < 0)
			{
				bool ennemi = Factions.EnGuerre(ici, moi);
				string t = ici == moi ? "Ton territoire" : ennemi ? $"En guerre : touche {Clavier.Touche("Foueville/MenuFactions")} pour voler" : "Territoire protégé";
				var r = new Rectangle(16, 100, (int)Math.Max(Dessin.Large(t, 0.85f), Dessin.Large(ici.Nom)) + 52, 66);
				Dessin.Panneau(sb, r, 0.92f);
				Dessin.Plein(sb, new Rectangle(r.X + 12, r.Y + 13, 6, 40), ici.Couleur);
				Dessin.Texte(sb, ici.Nom, r.X + 28, r.Y + 11, Jeu.Or);
				Dessin.Texte(sb, t, r.X + 28, r.Y + 36, ennemi ? Jeu.Rouge : new Color(211, 218, 255), 0.85f);
			}
			// Compte à rebours de ma guerre, en haut au centre.
			foreach (Guerre g in Factions.Guerres)
			{
				if (moi == null || !g.Concerne(moi.Nom))
					continue;
				bool enCours = g.Debut <= Factions.Maintenant;
				string t = (enCours ? "Guerre contre " : "Guerre prévue contre ") + g.Contre(moi.Nom) + (enCours ? " : fin dans " + Factions.Duree(g.Fin - Factions.Maintenant) : " dans " + Factions.Duree(g.Debut - Factions.Maintenant));
				int l = (int)Dessin.Large(t, 0.95f) + 36;
				var r = new Rectangle((Main.screenWidth - l) / 2, 12, l, 40);
				Dessin.Panneau(sb, r, 0.92f);
				Dessin.Texte(sb, t, r.X + 18, r.Y + 9, enCours ? Jeu.Rouge : Jeu.Or, 0.95f);
			}
			if (Assaut.Local.Avance > 0f)
			{
				var r = new Rectangle(Main.screenWidth / 2 - 150, Main.screenHeight / 2 + 60, 300, 22);
				Dessin.Creux(sb, r);
				Dessin.Plein(sb, new Rectangle(r.X + 4, r.Y + 4, (int)((r.Width - 8) * Assaut.Local.Avance), r.Height - 8), Jeu.Rouge);
				Dessin.Texte(sb, "Assaut en cours", r.Center.X, r.Y - 26, null, 1f, 0.5f);
			}
			if (!Etat.ZoneExiste)
				return;
			if (Etat.Contient(x, z) && Etat.Protege(x, (int)MathF.Floor(Jeu.Pos.Y), z))
			{
				string t = Etat.Fonde ? $"Village : {Village.Debout} maisons sur {Village.Total}" : "Zone protégée";
				var r = new Rectangle(16, 100, (int)Dessin.Large(t, 0.85f) + 40, 66);
				Dessin.Panneau(sb, r, 0.92f);
				Dessin.Texte(sb, "Spawn de Foueville", r.X + 18, r.Y + 11, Jeu.Or);
				Dessin.Texte(sb, t, r.X + 18, r.Y + 36, new Color(211, 218, 255), 0.85f);
			}
		}

		private static void DessinerF3(SpriteBatch sb)
		{
			Vector3 p = Jeu.Pos, v = Jeu.G.Player.LookDirection;
			var (x, y, z) = Jeu.Bloc(p);
			string vers = MathF.Abs(v.X) > MathF.Abs(v.Z) ? (v.X > 0 ? "X positif" : "X négatif") : (v.Z > 0 ? "Z positif" : "Z négatif");
			double h = (Main.time / 3600.0 + (Main.dayTime ? 4.5 : 19.5)) % 24;
			Player j = Main.LocalPlayer;
			Lignes(sb, false, "*Foueville (3D Terraria)", $"{Main.frameRate} fps", "", $"XYZ : {p.X:0.000} / {p.Y:0.000} / {p.Z:0.000}", $"Bloc : {x} {y} {z}",
				$"Section : {x >> 4} {y >> 4} {z >> 4}", $"Direction : vers {vers}", "", $"Biome : {Biome(j)}", $"Heure : {(int)h} h {(int)(h % 1 * 60):00}",
				$"Lune : phase {Main.moonPhase + 1} sur 8", "", "*Territoire : " + (Etat.Contient(x, z) ? "spawn, protégé" : Factions.Ici(x, z)?.Nom ?? "libre"), "*Progression : " + (Main.hardMode ? "hardmode" : "avant le hardmode"),
				"*Boss : " + (!Etat.BossVerrouilles ? "libres" : Etat.EventOuvert ? "event ouvert" : "bloqués hors event"));
			Lignes(sb, true, $"Mémoire : {GC.GetTotalMemory(false) >> 20} Mo", $"Affichage : {Main.graphics.PreferredBackBufferWidth} x {Main.graphics.PreferredBackBufferHeight}", $"Vie : {j.statLife} / {j.statLifeMax2}", $"Mana : {j.statMana} / {j.statManaMax2}",
				Main.netMode == NetmodeID.SinglePlayer ? "Partie solo" : $"Joueurs : {CompterJoueurs()}");
		}

		private static int CompterJoueurs()
		{
			int n = 0;
			foreach (Player p in Main.ActivePlayers)
				n++;
			return n;
		}

		private static void Lignes(SpriteBatch sb, bool droite, params string[] lignes)
		{
			int y = 12;
			foreach (string brut in lignes)
			{
				if (brut == "") { y += 10; continue; }
				bool or = brut[0] == '*';
				string t = or ? brut[1..] : brut;
				int l = (int)Dessin.Large(t, 0.9f) + 12, x = droite ? Main.screenWidth - 12 - l : 12;
				Dessin.Plein(sb, new Rectangle(x, y, l, 23), new Color(20, 24, 50) * 0.78f);
				Dessin.Texte(sb, t, x + 6, y + 1, or ? Jeu.Or : Color.White, 0.9f);
				y += 24;
			}
		}

		private static string Biome(Player j) =>
			j.ZoneDungeon ? "donjon" : j.ZoneUnderworldHeight ? "enfer" : j.ZoneCorrupt ? "corruption" : j.ZoneCrimson ? "carmin" : j.ZoneHallow ? "sacré" :
			j.ZoneJungle ? "jungle" : j.ZoneSnow ? "neige" : j.ZoneBeach ? "océan" : j.ZoneDesert ? "désert" : j.ZoneGlowshroom ? "champignons" : "forêt";
	}
}
