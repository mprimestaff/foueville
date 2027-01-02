using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Foueville
{
	// La monnaie du Grand Patron. Elle se gagne en travaillant pour lui, et se dépense chez lui.
	public class MiniCoin : ObjetDuPatron
	{
		protected override string Nom => "MiniCoin";
		protected override string Aide => "Se dépense chez le Grand Patron (menu P)\n« Ne mordez pas dedans. »";
		public override void SetDefaults() => (Item.width, Item.height, Item.maxStack, Item.rare, Item.value) = (26, 26, 9999, ItemRarityID.Pink, 0);

		public static int Combien(Player j) => j.inventory.Where(i => i.type == ModContent.ItemType<MiniCoin>()).Sum(i => i.stack);

		public static void Donner(int n, string pourquoi = null)
		{
			if (n <= 0 || Main.dedServ) return;
			Player j = Main.LocalPlayer;
			j.QuickSpawnItem(j.GetSource_Misc("Foueville"), ModContent.ItemType<MiniCoin>(), n);
			if (pourquoi != null) Jeu.Dire($"{pourquoi} : +{n} MiniCoin{(n > 1 ? "s" : "")}.", new Color(236, 110, 255));
		}

		public static bool Payer(int n)
		{
			Player j = Main.LocalPlayer;
			if (Combien(j) < n) return false;
			foreach (Item i in j.inventory)
			{
				if (n <= 0) break;
				if (i.type != ModContent.ItemType<MiniCoin>()) continue;
				int p = Math.Min(n, i.stack);
				n -= p;
				if ((i.stack -= p) <= 0) i.TurnToAir();
			}
			return true;
		}
	}

	// Chaque jour, trois ordres absurdes, les mêmes pour tout le monde.
	public class Missions : ModPlayer
	{
		public enum Geste { Apporter, Sauter, Marcher, Creuser, Mourir, Dormir, Faille }
		public record Ordre(Geste Quoi, int Nb, int Prix, string Cri, string Aide, params int[] Objets);

		private static readonly Ordre[] Tous =
		{
			new(Geste.Apporter, 50, 6, "RAPPORTEZ-MOI 50 GELÉES ! NE DEMANDEZ PAS POURQUOI !", "50 gels", ItemID.Gel),
			new(Geste.Apporter, 40, 4, "IL FAIT NOIR DANS MON BUREAU !", "40 torches", ItemID.Torch),
			new(Geste.Apporter, 99, 5, "MON BUREAU EST TROP PETIT ! IL ME FAUT DU BOIS !", "99 bois, n'importe lequel", ItemID.Wood, ItemID.BorealWood, ItemID.PalmWood, ItemID.RichMahogany, ItemID.Ebonwood, ItemID.Shadewood, ItemID.Pearlwood),
			new(Geste.Apporter, 20, 6, "QUELQU'UN A CASSÉ MON ÉCRAN ! DU VERRE ! VITE !", "20 verres", ItemID.Glass),
			new(Geste.Apporter, 12, 7, "L'ASCENSEUR GRINCE ! RÉPAREZ-MOI ÇA !", "12 barres de fer ou de plomb", ItemID.IronBar, ItemID.LeadBar),
			new(Geste.Apporter, 4, 7, "DES YEUX ! POUR VOIR QUI TRAVAILLE !", "4 lentilles", ItemID.Lens),
			new(Geste.Apporter, 25, 6, "LE RÉSEAU EST EN PANNE ! IL ME FAUT DES TOILES !", "25 toiles d'araignée", ItemID.Cobweb),
			new(Geste.Apporter, 8, 6, "JE VEUX LA LUNE ! BON, DES ÉTOILES, ALORS !", "8 étoiles filantes", ItemID.FallenStar),
			new(Geste.Apporter, 15, 6, "OÙ SONT PASSÉS MES ANCIENS EMPLOYÉS ?", "15 os", ItemID.Bone),
			new(Geste.Apporter, 3, 8, "C'EST VENDREDI ! JE VEUX DU POISSON !", "3 perches, truites ou bars", ItemID.Bass, ItemID.Trout, ItemID.AtlanticCod, ItemID.RedSnapper, ItemID.Salmon, ItemID.Tuna),
			new(Geste.Apporter, 10, 5, "ÇA SENT MAUVAIS, ICI ! DES FLEURS !", "10 champignons ou fleurs de jour", ItemID.Mushroom, ItemID.Daybloom, ItemID.GlowingMushroom),
			new(Geste.Apporter, 150, 5, "JE VEUX UN MUR ! UN VRAI ! QU'ON NE CONTOURNE PAS !", "150 blocs de pierre", ItemID.StoneBlock, ItemID.EbonstoneBlock, ItemID.CrimstoneBlock),
			new(Geste.Sauter, 200, 5, "SAUTEZ ! EN DEUX D, ON SAUTAIT TOUT LE TEMPS !", "Saute 200 fois"),
			new(Geste.Marcher, 1500, 5, "MARCHEZ ! J'AI PAYÉ LES TROIS DIMENSIONS, UTILISEZ-LES !", "Marche 1 500 blocs"),
			new(Geste.Creuser, 200, 5, "IL ME FAUT UNE CAVE ! CREUSEZ !", "Casse 200 blocs"),
			new(Geste.Mourir, 1, 4, "MOUREZ ! UNE FOIS ! C'EST POUR UN TEST !", "Meurs une fois"),
			new(Geste.Dormir, 1, 5, "FAITES UNE SIESTE ! MAIS DISCRÈTE !", "Dors dans un lit"),
			new(Geste.Faille, 1, 9, "UN MORCEAU DE MON JEU S'EST ÉCHAPPÉ ! ALLEZ VOIR !", "Termine une faille 2D")
		};

		private int _jour = -1;
		private int[] _suivi = new int[3];
		private bool[] _faits = new bool[3];
		private Vector3 _ou;
		private bool _sol;
		public static Missions Moi => Main.LocalPlayer.GetModPlayer<Missions>();

		private static int Aujourdhui => (int)(DateTime.Now - new DateTime(2026, 1, 1)).TotalDays;
		private static Ordre[] _duJour; private static int _pour = -1;
		public static Ordre[] DuJour
		{
			get
			{
				if (_pour == Aujourdhui) return _duJour;
				_pour = Aujourdhui;
				var h = new Random(_pour * 7919 + 13);
				var a = Tous.Where(o => o.Quoi == Geste.Apporter).OrderBy(_ => h.Next()).Take(2);
				var b = Tous.Where(o => o.Quoi != Geste.Apporter).OrderBy(_ => h.Next()).Take(1);
				return _duJour = a.Concat(b).ToArray();
			}
		}

		public override void SaveData(TagCompound t) { if (_jour >= 0) { t["jour"] = _jour; t["suivi"] = _suivi; t["faits"] = _faits.Select(f => f ? 1 : 0).ToArray(); } }
		public override void LoadData(TagCompound t)
		{
			if (!t.TryGet("jour", out int j)) return;
			int[] s = t.GetIntArray("suivi"), f = t.GetIntArray("faits");
			if (s.Length == 3 && f.Length == 3) (_jour, _suivi, _faits) = (j, s, f.Select(x => x != 0).ToArray());
		}

		private void Changer() { if (_jour != Aujourdhui) (_jour, _suivi, _faits) = (Aujourdhui, new int[3], new bool[3]); }

		public static void Compter(Geste g, int n = 1)
		{
			if (Main.dedServ || Main.gameMenu) return;
			Missions m = Moi;
			m.Changer();
			for (int i = 0; i < 3; i++)
			{
				Ordre o = DuJour[i];
				if (o.Quoi != g || m._faits[i] || m._suivi[i] >= o.Nb) continue;
				m._suivi[i] = Math.Min(o.Nb, m._suivi[i] + n);
				if (m._suivi[i] >= o.Nb) Jeu.Dire($"Ordre du Patron terminé : « {o.Aide} ». Va chercher ta paie dans le menu {Clavier.Touche("Foueville/MenuJeu")}, onglet Patron.", new Color(236, 110, 255));
			}
		}

		// À chaque instant, chez le joueur.
		public static void Suivre(Player j)
		{
			Missions m = j.GetModPlayer<Missions>();
			Vector3 v = Jeu.Pos - m._ou; m._ou = Jeu.Pos;
			float y = v.Y; v.Y = 0f;
			bool sol = Jeu.G.Player.OnGround;
			if (m._sol && !sol && y > 0.02f) Compter(Geste.Sauter);
			m._sol = sol;
			m._reste += sol && v.Length() < 2f ? v.Length() : 0f;
			if (m._reste >= 1f) { Compter(Geste.Marcher, (int)m._reste); m._reste %= 1f; }
			if (j.sleeping.isSleeping && !m._lit) Compter(Geste.Dormir);
			m._lit = j.sleeping.isSleeping;
		}
		private float _reste; private bool _lit;

		public override void Kill(double degats, int sens, bool pvp, Terraria.DataStructures.PlayerDeathReason d) { if (Player.whoAmI == Main.myPlayer) Compter(Geste.Mourir); }

		private int A(Ordre o) => o.Quoi == Geste.Apporter ? Math.Min(o.Nb, Player.inventory.Where(i => o.Objets.Contains(i.type)).Sum(i => i.stack)) : 0;

		// ---- L'onglet « Patron » du menu ----

		private static bool _boutique;
		private static uint _parle;
		private static void Crier(string cle) { if (Main.GameUpdateCount - _parle > 90 || _parle == 0) { _parle = Main.GameUpdateCount; PatronScene.Dire(cle, null, true); } }
		internal static void Montrer(bool b) => _boutique = b;
		public static void Ouvrir() { _boutique = false; if (Main.rand.NextBool(3) && !PatronScene.Parle) Crier("mission0"); }

		private static readonly Color Rose = new(236, 110, 255), Pale = new(211, 218, 255), Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Actif = new(86, 104, 190);

		public static void Page(SpriteBatch sb, Rectangle z)
		{
			Missions m = Moi;
			m.Changer();
			if (Dessin.Bouton(sb, new Rectangle(z.X, z.Y, 180, 36), "Ses ordres", !_boutique ? Actif : Bleu)) _boutique = false;
			if (Dessin.Bouton(sb, new Rectangle(z.X + 186, z.Y, 180, 36), "Sa boutique", _boutique ? Actif : Bleu)) _boutique = true;
			int type = ModContent.ItemType<MiniCoin>();
			Main.instance.LoadItem(type);
			string a = MiniCoin.Combien(m.Player).ToString();
			Dessin.Texte(sb, a, z.Right, z.Y + 8, Jeu.Or, 1.1f, 1f);
			Texture2D piece = TextureAssets.Item[type].Value;
			sb.Draw(piece, new Vector2(z.Right - Dessin.Large(a, 1.1f) - piece.Width - 8, z.Y + 5), Color.White);
			var c = new Rectangle(z.X, z.Y + 46, z.Width, z.Height - 46);
			if (_boutique) Boutique(sb, c); else m.Ordres(sb, c);
		}

		private void Ordres(SpriteBatch sb, Rectangle z)
		{
			int y = z.Y;
			for (int i = 0; i < 3; i++, y += 84)
			{
				Ordre o = DuJour[i];
				var r = new Rectangle(z.X, y, z.Width, 78);
				Dessin.Creux(sb, r);
				Dessin.Texte(sb, o.Cri, r.X + 14, r.Y + 8, _faits[i] ? new Color(140, 146, 170) : Rose, Math.Min(0.95f, (r.Width - 190) / Math.Max(1f, Dessin.Large(o.Cri))));
				int fait = o.Quoi == Geste.Apporter ? A(o) : _suivi[i];
				Dessin.Texte(sb, o.Aide, r.X + 14, r.Y + 32, Color.White, 0.9f);
				var b = new Rectangle(r.X + 14, r.Y + 58, r.Width - 200, 10);
				Dessin.Plein(sb, b, Dessin.Bord);
				Dessin.Plein(sb, new Rectangle(b.X + 1, b.Y + 1, (int)((b.Width - 2) * (_faits[i] ? 1f : fait / (float)o.Nb)), 8), _faits[i] ? new Color(90, 96, 130) : fait >= o.Nb ? Jeu.Vert : Rose);
				if (_faits[i]) { Dessin.Texte(sb, "Payé", r.Right - 88, r.Y + 28, new Color(140, 146, 170), 1f, 0.5f); continue; }
				Dessin.Texte(sb, $"{fait}/{o.Nb}", r.Right - 176, r.Y + 52, Pale, 0.75f, 0f);
				if (!Dessin.Bouton(sb, new Rectangle(r.Right - 166, r.Y + 8, 156, 38), $"{(o.Quoi == Geste.Apporter ? "Donner" : "Être payé")} (+{o.Prix})", fait >= o.Nb ? Vert : Bleu)) continue;
				if (fait < o.Nb) { Crier("mission3"); continue; }
				if (o.Quoi == Geste.Apporter)
				{
					int reste = o.Nb;
					foreach (Item it in Player.inventory)
					{
						if (reste <= 0) break;
						if (!o.Objets.Contains(it.type)) continue;
						int p = Math.Min(reste, it.stack); reste -= p;
						if ((it.stack -= p) <= 0) it.TurnToAir();
					}
				}
				_faits[i] = true;
				MiniCoin.Donner(o.Prix, "Paie du Patron");
				if (_faits.All(f => f)) MiniCoin.Donner(5, "Les trois ordres du jour, prime");
				SoundEngine.PlaySound(SoundID.Coins);
				Crier(Main.rand.NextBool() ? "mission1" : "mission2");
			}
			TimeSpan d = DateTime.Today.AddDays(1) - DateTime.Now;
			Dessin.Texte(sb, $"Nouveaux ordres dans {d.Hours} h {d.Minutes:00}. Les trois le même jour : 5 MiniCoins de prime.", z.X, y + 2, Pale, 0.85f);
			if (Dessin.Bouton(sb, new Rectangle(z.X, z.Bottom - 40, 330, 36), Reglages.Moi.PatronBavard ? "Il commente tout : oui" : "Il commente tout : non", Reglages.Moi.PatronBavard ? Vert : Bleu)) { Reglages.Moi.PatronBavard = !Reglages.Moi.PatronBavard; Reglages.Garder(); }
			if (Humeur.Pire != "") Dessin.Texte(sb, $"Pire employé : {Humeur.Pire}", z.Right, z.Bottom - 32, Rose, 0.9f, 1f);
		}

		private static readonly (string Nom, string Quoi, int Prix, int Objet, int Nb, string Ordre)[] Rayon =
		{
			("Son café", "Trois tasses. Il ne sait pas que vous les vendez.", 3, ItemID.CoffeeCup, 3, null),
			("Trousse de secours", "Dix potions de soin, selon votre avancée.", 5, -1, 10, null),
			("Feux d'artifice", "Dix fusées pour fêter votre paie.", 2, ItemID.RedRocket, 10, null),
			("Jour de congé", "Il ne dit plus rien sur vous pendant 24 heures.", 6, 0, 0, "conge"),
			("Faille sur commande", "Une faille 2D s'ouvre près de vous.", 12, 0, 0, "faille"),
			("Dénoncer un collègue", "Il devient le pire employé. Choisissez bien.", 25, 0, 0, "pire"),
			("Colis surprise", "Selon l'avancée du monde. Lui-même ne sait pas ce qu'il y a dedans.", 10, -2, 1, null)
		};

		private static void Boutique(SpriteBatch sb, Rectangle z)
		{
			for (int i = 0; i < Rayon.Length; i++)
			{
				var (nom, quoi, prix, objet, nb, ordre) = Rayon[i];
				var r = new Rectangle(z.X, z.Y + i * 46, z.Width, 42);
				Dessin.Creux(sb, r);
				Dessin.Texte(sb, nom, r.X + 14, r.Y + 3, Jeu.Or, 0.9f);
				Dessin.Texte(sb, quoi, r.X + 14, r.Y + 22, Pale, 0.74f);
				if (!Dessin.Bouton(sb, new Rectangle(r.Right - 146, r.Y + 4, 138, 34), $"{prix} MiniCoins", MiniCoin.Combien(Main.LocalPlayer) >= prix ? Vert : Bleu)) continue;
				if (MiniCoin.Combien(Main.LocalPlayer) < prix) { Crier("pauvre"); continue; }
				if (ordre == "pire")
				{
					Saisie.Demander("Dénoncer un collègue", "Son pseudo exact. Il portera le cône jusqu'à lundi.", 20, t =>
					{
						Player p = Main.player.FirstOrDefault(x => x.active && x.name.Equals(t, StringComparison.OrdinalIgnoreCase));
						if (p == null) { Jeu.Dire($"{t} n'est pas connecté.", Jeu.Rouge); return; }
						if (MiniCoin.Payer(prix)) { Commander("pire:" + p.name); Crier("achat"); }
					});
					continue;
				}
				if (!MiniCoin.Payer(prix)) continue;
				SoundEngine.PlaySound(SoundID.Coins);
				Crier("achat");
				if (ordre != null) { Commander(ordre); if (ordre == "conge") Jeu.Dire("Congé accepté : il ne dira rien sur toi pendant 24 heures.", Jeu.Vert); continue; }
				Player j = Main.LocalPlayer;
				int type = objet == -1 ? Avancee == 8 ? ItemID.SuperHealingPotion : Main.hardMode ? ItemID.GreaterHealingPotion : ItemID.HealingPotion : objet == -2 ? Surprise(out nb) : objet;
				j.QuickSpawnItem(j.GetSource_Misc("Foueville"), type, nb);
				if (objet == -2) Jeu.Dire($"Dans le colis : {Lang.GetItemNameValue(type)}{(nb > 1 ? " x" + nb : "")}.", Jeu.Or);
			}
		}

		// Où en est le monde, de 0 (rien de battu) à 8 (Seigneur de la Lune). Une marche ne compte que si celle d'avant est passée.
		public static int Avancee
		{
			get
			{
				if (!Main.hardMode) return NPC.downedBoss3 ? 3 : NPC.downedBoss2 ? 2 : NPC.downedBoss1 || NPC.downedSlimeKing ? 1 : 0;
				if (!NPC.downedMechBossAny) return 4;
				if (!(NPC.downedMechBoss1 && NPC.downedMechBoss2 && NPC.downedMechBoss3)) return 5;
				if (!NPC.downedPlantBoss) return 6;
				return NPC.downedGolemBoss && NPC.downedMoonlord ? 8 : 7;
			}
		}

		// Ce qu'on trouve dans un colis, à chaque marche : toujours utile là où on en est, jamais en avance sur les boss.
		private static readonly (int Quoi, int Nb)[][] Colis =
		{
			new (int, int)[] { (ItemID.LifeCrystal, 1), (ItemID.IronBar, 20), (ItemID.GoldBar, 8), (ItemID.HermesBoots, 1), (ItemID.CloudinaBottle, 1), (ItemID.BandofRegeneration, 1), (ItemID.Aglet, 1), (ItemID.RecallPotion, 8), (ItemID.WoodenCrate, 4), (ItemID.ManaCrystal, 2) },
			new (int, int)[] { (ItemID.LifeCrystal, 2), (ItemID.GoldBar, 20), (ItemID.LuckyHorseshoe, 1), (ItemID.ShinyRedBalloon, 1), (ItemID.IronCrate, 3), (ItemID.Bomb, 20), (ItemID.DemoniteBar, 12), (ItemID.FlurryBoots, 1), (ItemID.AnkletoftheWind, 1) },
			new (int, int)[] { (ItemID.LifeCrystal, 3), (ItemID.MeteoriteBar, 20), (ItemID.Obsidian, 30), (ItemID.GoldenCrate, 2), (ItemID.ObsidianSkull, 1), (ItemID.BeeWax, 12), (ItemID.FeralClaws, 1), (ItemID.Dynamite, 10) },
			new (int, int)[] { (ItemID.HellstoneBar, 20), (ItemID.Bone, 60), (ItemID.CobaltShield, 1), (ItemID.Muramasa, 1), (ItemID.GoldenCrate, 3), (ItemID.ShadowKey, 1), (ItemID.LavaCharm, 1), (ItemID.InfernoPotion, 5) },
			new (int, int)[] { (ItemID.CobaltBar, 20), (ItemID.MythrilBar, 15), (ItemID.SoulofLight, 12), (ItemID.SoulofNight, 12), (ItemID.SoulofFlight, 20), (ItemID.CrystalShard, 30), (ItemID.GoldenCrateHard, 2), (ItemID.GreaterHealingPotion, 15) },
			new (int, int)[] { (ItemID.HallowedBar, 14), (ItemID.AdamantiteBar, 15), (ItemID.LifeFruit, 2), (ItemID.GoldenCrateHard, 3), (ItemID.SoulofFlight, 20), (ItemID.AvengerEmblem, 1), (ItemID.PlatinumCoin, 1) },
			new (int, int)[] { (ItemID.HallowedBar, 24), (ItemID.ChlorophyteBar, 18), (ItemID.LifeFruit, 3), (ItemID.GoldenCrateHard, 4), (ItemID.SoulofMight, 15), (ItemID.SoulofSight, 15), (ItemID.SoulofFright, 15), (ItemID.PlatinumCoin, 1) },
			new (int, int)[] { (ItemID.Ectoplasm, 15), (ItemID.ShroomiteBar, 14), (ItemID.SpectreBar, 14), (ItemID.BeetleHusk, 8), (ItemID.LifeFruit, 4), (ItemID.MasterNinjaGear, 1), (ItemID.PlatinumCoin, 2) },
			new (int, int)[] { (ItemID.LunarBar, 14), (ItemID.FragmentStardust, 20), (ItemID.FragmentSolar, 20), (ItemID.FragmentVortex, 20), (ItemID.FragmentNebula, 20), (ItemID.PortalGun, 1), (ItemID.PlatinumCoin, 5), (ItemID.SuperHealingPotion, 20) }
		};
		private static readonly (int Quoi, int Nb)[] Farces = { (ItemID.WhoopieCushion, 1), (ItemID.Coal, 1), (ItemID.DirtBlock, 1) };

		internal static int Surprise(out int nb)
		{
			int a = Avancee;
			// Le plus souvent ce qui sert maintenant, parfois un reste de la marche d'avant, et une fois sur douze il se moque de nous.
			var l = Main.rand.NextBool(12) ? Farces : Colis[a > 0 && Main.rand.NextBool(5) ? a - 1 : a];
			var (t, n) = l[Main.rand.Next(l.Length)];
			if (t == ItemID.DemoniteBar && WorldGen.crimson) t = ItemID.CrimtaneBar;
			nb = n;
			return t;
		}

		// Ce que seul l'hôte peut faire : congé, dénonciation, faille.
		public static void Commander(string quoi)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) { ModPacket p = Foueville.Moi.GetPacket(); p.Write((byte)24); p.Write("!" + quoi); p.Send(); }
			else Executer(quoi, Main.myPlayer);
		}

		public static void Executer(string quoi, int de)
		{
			if (quoi == "conge") Humeur.Conge(Main.player[de].name);
			else if (quoi.StartsWith("pire:")) { string n = quoi[5..]; if (Main.player.Any(p => p.active && p.name == n)) Humeur.Nommer(n, 0); }
			else if (quoi == "faille") Failles.Ouvrir(de);
			else if (quoi.StartsWith("faille:") && float.TryParse(quoi[7..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t) && t is > 8f and < 900f) Failles.Arrive(Main.player[de].name, t);
		}
	}
}
