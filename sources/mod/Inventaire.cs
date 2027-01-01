using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Creative;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace Foueville
{
	// L'inventaire façon Minecraft pour tout : sac, tenue, coffres, boutiques, guide et gobelin. L'écran d'origine ne revient jamais,
	// sauf pour le mode Voyage et les mannequins, que le jeu gère lui-même.
	public static class Inventaire
	{
		private static int C = 48;
		private const int E = 4;
		private static int P => C + E;
		private static readonly Color Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Rouge = new(150, 48, 52), Pale = new(211, 218, 255);
		private static UICharacter _perso;
		private static Player _persoDe;
		public static int Onglet;

		public static bool Ouvert => Main.playerInventory && Jeu.Pret && Reglages.Moi.InventaireMinecraft && !Main.CreativeMenu.Enabled && !Main.LocalPlayer.tileEntityAnchor.InUse;

		public static void Dessiner(SpriteBatch sb)
		{
			Player j = Main.LocalPlayer;
			bool boite = j.chest != -1, boutique = Main.npcShop > 0;
			C = boite || boutique ? Math.Clamp((Main.screenHeight - 190) / 9 - E, 32, 48) : Math.Clamp((Main.screenHeight - 240) / 8 - E, 32, 48);
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(14, 18, 46) * 0.55f);
			float avant = Main.inventoryScale;
			Main.inventoryScale = C / 52f;
			try
			{
				int li = 12 * P + 14 + 36;
				if (boite || boutique)
				{
					int h1 = 4 * P + 100, h2 = 5 * P + 70, x = (Main.screenWidth - li) / 2, y = Math.Max(6, (Main.screenHeight - h1 - h2 - 8) / 2);
					var haut = new Rectangle(x, y, li, h1);
					Bloquer(haut);
					if (boite) Coffre(sb, haut, j); else Boutique(sb, haut, j);
					var bas = new Rectangle(x, y + h1 + 8, li, h2);
					Bloquer(bas);
					Dessin.Panneau(sb, bas);
					Dessin.Texte(sb, "Inventaire", bas.X + 18, bas.Y + 12, Jeu.Or, 1.1f);
					if (boutique)
						Dessin.Texte(sb, (ItemSlot.Options.DisableLeftShiftTrashCan ? "Ctrl" : "Maj") + " + clic : vendre", bas.Right - 18, bas.Y + 14, Pale, 0.9f, 1f);
					Sac(sb, bas.X + 18, bas.Y + 42, j);
				}
				else
				{
					int lr = 6 * P + 36, h = 8 * P + 104, x = (Main.screenWidth - lr - li - 12) / 2, y = Math.Max(6, (Main.screenHeight - h) / 2);
					var gauche = new Rectangle(x, y, lr, h);
					var droite = new Rectangle(x + lr + 12, y, li, h);
					Bloquer(gauche);
					Bloquer(droite);
					if (Main.InReforgeMenu) Forge(sb, gauche, j); else Livre.Dessiner(sb, gauche, C, P);
					Tenue(sb, droite, j);
				}
				Effets(sb);
			}
			finally
			{
				Main.inventoryScale = avant;
			}
		}

		private static void Bloquer(Rectangle r)
		{
			if (r.Contains(Main.mouseX, Main.mouseY))
				Main.LocalPlayer.mouseInterface = true;
		}

		private static bool Survol(int x, int y) => new Rectangle(x, y, C, C).Contains(Main.mouseX, Main.mouseY) && !PlayerInput.IgnoreMouseInterface;

		private static void Case(SpriteBatch sb, Item[] inv, int contexte, int i, int x, int y)
		{
			if (Survol(x, y))
			{
				Main.LocalPlayer.mouseInterface = true;
				ItemSlot.Handle(inv, contexte, i);
			}
			ItemSlot.Draw(sb, inv, contexte, i, new Vector2(x, y));
		}

		public static void Case(SpriteBatch sb, ref Item o, int contexte, int x, int y)
		{
			if (Survol(x, y))
			{
				Main.LocalPlayer.mouseInterface = true;
				ItemSlot.Handle(ref o, contexte);
			}
			ItemSlot.Draw(sb, ref o, contexte, new Vector2(x, y));
		}

		public static bool Bouton(SpriteBatch sb, Rectangle r, string t, Color c, string aide = null)
		{
			bool clic = Dessin.Bouton(sb, r, t, c);
			if (aide != null && r.Contains(Main.mouseX, Main.mouseY))
				Bulle(aide);
			if (clic)
			{
				Main.mouseLeftRelease = false;
				SoundEngine.PlaySound(SoundID.MenuTick);
			}
			return clic;
		}

		public static void Bulle(string t)
		{
			Main.HoverItem = new Item();
			Main.hoverItemName = t;
		}

		// ---- Le sac : 40 cases, la barre, les pièces, les munitions et la poubelle ----

		private static void Sac(SpriteBatch sb, int x, int y, Player j)
		{
			for (int i = 10; i < 50; i++)
				Case(sb, j.inventory, ItemSlot.Context.InventoryItem, i, x + i % 10 * P, y + (i / 10 - 1) * P);
			for (int i = 0; i < 10; i++)
				Case(sb, j.inventory, ItemSlot.Context.InventoryItem, i, x + i * P, y + 4 * P + 8);
			int dx = x + 10 * P + 14;
			for (int i = 0; i < 4; i++)
			{
				Case(sb, j.inventory, ItemSlot.Context.InventoryCoin, 50 + i, dx, y + i * P);
				Case(sb, j.inventory, ItemSlot.Context.InventoryAmmo, 54 + i, dx + P, y + i * P);
				if (Survol(dx, y + i * P) && j.inventory[50 + i].IsAir) Bulle("Pièces");
				if (Survol(dx + P, y + i * P) && j.inventory[54 + i].IsAir) Bulle("Munitions");
			}
			Case(sb, ref j.trashItem, ItemSlot.Context.TrashItem, dx + P, y + 4 * P + 8);
			if (Survol(dx + P, y + 4 * P + 8) && j.trashItem.IsAir) Bulle("Poubelle");
		}

		// ---- Tenue, apparence, compagnons ----

		private static void Tenue(SpriteBatch sb, Rectangle r, Player j)
		{
			Dessin.Panneau(sb, r);
			int x = r.X + 18, y = r.Y + 12;
			string[] noms = { "Tenue", "Apparence", "Compagnons" };
			int bx = x;
			for (int i = 0; i < 3; i++)
			{
				int l = (int)Dessin.Large(noms[i]) + 28;
				if (Bouton(sb, new Rectangle(bx, y, l, 32), noms[i], Onglet == i ? new Color(86, 104, 190) : new Color(34, 43, 98)))
					Onglet = i;
				bx += l + 6;
			}
			// Trois tenues complètes, qu'on change d'un clic.
			for (int i = 0; i < j.Loadouts.Length; i++)
			{
				var b = new Rectangle(r.Right - 18 - (j.Loadouts.Length - i) * 38 + 4, y, 34, 32);
				if (Bouton(sb, b, (i + 1).ToString(), i == j.CurrentLoadoutIndex ? Vert : new Color(34, 43, 98), "Tenue " + (i + 1)))
					j.TrySwitchingLoadout(i);
			}
			y += 42;
			int haut = 3 * P - E;
			if (Onglet == 2)
				Compagnons(sb, x, y, j);
			else
			{
				bool app = Onglet == 1;
				var cadre = new Rectangle(x + (app ? 2 : 1) * P + 6, y, 124, haut);
				for (int i = 0; i < 3; i++)
				{
					Case(sb, j.armor, app ? ItemSlot.Context.EquipArmorVanity : ItemSlot.Context.EquipArmor, app ? 10 + i : i, x, y + i * P);
					if (app)
						Case(sb, j.dye, ItemSlot.Context.EquipDye, i, x + P, y + i * P);
				}
				Dessin.Creux(sb, cadre);
				Perso(sb, cadre, j);
				int ax = cadre.Right + 14, n = 0;
				for (int i = 3; i < 10; i++)
				{
					if (!j.IsItemSlotUnlockedAndUsable(i))
						continue;
					int cx = ax + n % 7 * P, cy = y + (app ? 0 : n / 7 * P);
					if (app)
					{
						Case(sb, j.armor, ItemSlot.Context.EquipAccessoryVanity, 10 + i, cx, cy);
						Case(sb, j.dye, ItemSlot.Context.EquipDye, i, cx, cy + P);
					}
					else
					{
						var oeil = new Rectangle(cx + C - 14, cy - 4, 18, 18);
						if (oeil.Contains(Main.mouseX, Main.mouseY))
						{
							Main.LocalPlayer.mouseInterface = true;
							ItemSlot.Draw(sb, j.armor, ItemSlot.Context.EquipAccessory, i, new Vector2(cx, cy));
							Bulle(j.hideVisibleAccessory[i] ? "Accessoire caché" : "Accessoire visible");
							if (Main.mouseLeft && Main.mouseLeftRelease)
							{
								j.hideVisibleAccessory[i] = !j.hideVisibleAccessory[i];
								Main.mouseLeftRelease = false;
								SoundEngine.PlaySound(SoundID.MenuTick);
								if (Main.netMode == NetmodeID.MultiplayerClient)
									NetMessage.SendData(MessageID.SyncPlayer, -1, -1, null, Main.myPlayer);
							}
						}
						else
							Case(sb, j.armor, ItemSlot.Context.EquipAccessory, i, cx, cy);
						sb.Draw((j.hideVisibleAccessory[i] ? TextureAssets.InventoryTickOff : TextureAssets.InventoryTickOn).Value, new Vector2(oeil.X + 2, oeil.Y + 2), Color.White * 0.8f);
					}
					n++;
				}
				if (app)
					Dessin.Texte(sb, "Se porte par-dessus la tenue. En bas, les teintures.", ax, y + 2 * P + 10, Pale, 0.85f);
				else
				{
					Dessin.Texte(sb, "Défense " + (int)j.statDefense, ax + P + 8, y + P + 10);
					SecondeMain.Case(sb, ax, y + P, C);
					int by = y + 2 * P + 6;
					if (Bouton(sb, new Rectangle(ax, by, 110, 34), "Trier", Bleu, "Range le sac"))
					{
						ItemSorting.SortInventory();
						Recipe.FindRecipes();
					}
					if (Bouton(sb, new Rectangle(ax + 118, by, 190, 34), "Vers les coffres", Bleu, "Envoie dans les coffres proches ce qu'ils contiennent déjà"))
					{
						j.QuickStackAllChests();
						Recipe.FindRecipes();
					}
				}
			}
			Sac(sb, x, y + haut + 12, j);
		}

		private static readonly (int contexte, string nom)[] Divers = { (ItemSlot.Context.EquipPet, "Familier"), (ItemSlot.Context.EquipLight, "Lumière"), (ItemSlot.Context.EquipMinecart, "Wagonnet"), (ItemSlot.Context.EquipMount, "Monture"), (ItemSlot.Context.EquipGrapple, "Grappin") };

		private static void Compagnons(SpriteBatch sb, int x, int y, Player j)
		{
			for (int i = 0; i < 5; i++)
			{
				int cx = x + i * (P + 54);
				Dessin.Texte(sb, Divers[i].nom, cx, y - 2, Jeu.Or, 0.9f);
				Case(sb, j.miscEquips, Divers[i].contexte, i, cx, y + 22);
				Case(sb, j.miscDyes, ItemSlot.Context.EquipMiscDye, i, cx, y + 22 + P);
				if (i < 2)
				{
					bool cache = j.hideMisc[i];
					if (Bouton(sb, new Rectangle(cx + P, y + 22, 46, 28), cache ? "Non" : "Oui", cache ? Rouge : Vert, cache ? "Caché : clique pour le montrer" : "Visible : clique pour le cacher"))
					{
						if (i == 0) j.TogglePet(); else j.ToggleLight();
						if (Main.netMode == NetmodeID.MultiplayerClient)
							NetMessage.SendData(MessageID.SyncPlayer, -1, -1, null, Main.myPlayer);
					}
				}
				else if (i == 2 && j.unlockedSuperCart && Bouton(sb, new Rectangle(cx + P, y + 22, 46, 28), "+", j.enabledSuperCart ? Vert : Rouge, "Wagonnet amélioré"))
				{
					j.enabledSuperCart = !j.enabledSuperCart;
					if (Main.netMode == NetmodeID.MultiplayerClient)
						NetMessage.SendData(MessageID.SyncPlayer, -1, -1, null, Main.myPlayer);
				}
			}
		}

		private static void Perso(SpriteBatch sb, Rectangle r, Player j)
		{
			if (Portrait.Dessiner(sb, r)) return;
			if (_perso == null || _persoDe != j)
			{
				_perso = new UICharacter(j, false, false, 1.9f);
				_persoDe = j;
			}
			_perso.Left.Set(r.Center.X - 29, 0f);
			_perso.Top.Set(r.Center.Y + 12, 0f);
			_perso.Recalculate();
			// Hors menu, le jeu éclaire le personnage selon l'ancienne carte 2D, toute noire ici. Comme à l'écran titre, on le montre en pleine lumière.
			bool menu = Main.gameMenu;
			Main.gameMenu = true;
			try { _perso.Draw(sb); }
			finally { Main.gameMenu = menu; }
		}

		// Potions et effets en cours, en haut à gauche. Clic droit pour en arrêter un.
		private static void Effets(SpriteBatch sb)
		{
			int n = 0, survol = -1;
			for (int i = 0; i < Player.MaxBuffs; i++)
				if (Main.LocalPlayer.buffType[i] > 0)
				{
					Main.buffAlpha[i] = Math.Max(Main.buffAlpha[i], 0.75f);
					survol = Main.DrawBuffIcon(survol, i, 16 + n % 11 * 38, 16 + n / 11 * 50);
					n++;
				}
			if (survol >= 0 && Main.LocalPlayer.buffType[survol] > 0)
			{
				int b = Main.LocalPlayer.buffType[survol];
				Bulle(Lang.GetBuffName(b) + "\n" + Main.GetBuffTooltip(Main.LocalPlayer, b));
			}
		}

		// ---- Coffres et banques ----

		private static string NomCoffre(Player j)
		{
			if (Main.editChest) return Main.npcChatText + (Main.GameUpdateCount / 20 % 2 == 0 ? "|" : "");
			if (j.chest >= 0 && !string.IsNullOrEmpty(Main.chest[j.chest]?.name)) return Main.chest[j.chest].name;
			return j.chest switch { -2 => Lang.inter[32].Value, -3 => Lang.inter[33].Value, -4 => Lang.GetItemNameValue(ItemID.DefendersForge), -5 => Lang.GetItemNameValue(ItemID.VoidVault), _ => "Coffre" };
		}

		private static void Coffre(SpriteBatch sb, Rectangle r, Player j)
		{
			Dessin.Panneau(sb, r);
			ChestUI.GetContainerUsageInfo(out bool _, out Item[] inv);
			if (inv == null)
				return;
			int x = r.X + 18, y = r.Y + 12;
			Dessin.Texte(sb, NomCoffre(j), x, y, Jeu.Or, 1.1f);
			if (j.chest >= 0)
			{
				if (Bouton(sb, new Rectangle(r.Right - 18 - 130, y - 2, 130, 30), Main.editChest ? "Valider" : "Renommer", Main.editChest ? Vert : Bleu))
					ChestUI.RenameChest();
				if (Main.editChest && Bouton(sb, new Rectangle(r.Right - 18 - 236, y - 2, 100, 30), "Annuler", Rouge))
					ChestUI.RenameChestCancel();
			}
			y += 32;
			int contexte = j.chest >= 0 ? ItemSlot.Context.ChestItem : j.chest == -5 ? ItemSlot.Context.VoidItem : ItemSlot.Context.BankItem;
			for (int i = 0; i < Math.Min(40, inv.Length); i++)
				Case(sb, inv, contexte, i, x + i % 10 * P, y + i / 10 * P);
			y += 4 * P + 6;
			var gestes = new (string t, string aide, Action a)[]
			{
				("Tout prendre", "Vide le coffre dans ton sac", ChestUI.LootAll),
				("Tout déposer", "Vide ton sac dans le coffre", () => ChestUI.DepositAll(ContainerTransferContext.FromUnknown(j))),
				("Compléter", "Dépose seulement ce que le coffre contient déjà", () => ChestUI.QuickStack(ContainerTransferContext.FromUnknown(j))),
				("Refaire le plein", "Complète les piles de ton sac", ChestUI.Restock),
				("Trier", "Range le coffre", ItemSorting.SortChest)
			};
			int libre = r.Width - 36 - 4 * 6, bx = x;
			float total = gestes.Sum(g => Dessin.Large(g.t) + 24f);
			foreach (var (t, aide, a) in gestes)
			{
				int l = (int)((Dessin.Large(t) + 24f) * Math.Min(1.15f, libre / total));
				if (Bouton(sb, new Rectangle(bx, y, l, 34), t, Bleu, aide))
				{
					a();
					Recipe.FindRecipes();
				}
				bx += l + 6;
			}
		}

		// ---- Boutiques ----

		private static void Boutique(SpriteBatch sb, Rectangle r, Player j)
		{
			Dessin.Panneau(sb, r);
			int x = r.X + 18, y = r.Y + 12;
			string qui = j.talkNPC >= 0 ? Main.npc[j.talkNPC].GivenOrTypeName : "Boutique";
			Dessin.Texte(sb, "Boutique : " + qui, x, y, Jeu.Or, 1.1f);
			y += 32;
			Item[] inv = Main.instance.shop[Main.npcShop].item;
			for (int i = 0; i < Math.Min(40, inv.Length); i++)
				Case(sb, inv, ItemSlot.Context.ShopItem, i, x + i % 10 * P, y + i / 10 * P);
			y += 4 * P + 8;
			Dessin.Texte(sb, "Ton argent", x, y + 6, Pale);
			Monnaie(sb, x + 110, y + 4, Argent(j));
			Dessin.Texte(sb, "Clic : acheter     Clic droit maintenu : plusieurs", r.Right - 18, y + 6, Pale, 0.85f, 1f);
		}

		private static long Argent(Player j)
		{
			long t = Utils.CoinsCount(out bool _, j.inventory, 58, 57, 56, 55, 54);
			foreach (Item[] b in new[] { j.bank.item, j.bank2.item, j.bank3.item, j.bank4.item })
				t += Utils.CoinsCount(out bool _, b);
			return t;
		}

		private static void Monnaie(SpriteBatch sb, int x, int y, long v)
		{
			int[] p = Utils.CoinsSplit(v);
			bool vide = true;
			for (int i = 3; i >= 0; i--)
			{
				if (p[i] == 0 && !(vide && i == 0))
					continue;
				vide = false;
				Main.instance.LoadItem(ItemID.CopperCoin + i);
				Texture2D t = TextureAssets.Item[ItemID.CopperCoin + i].Value;
				var f = new Rectangle(0, 0, t.Width, Math.Min(t.Height, t.Width + 4));
				sb.Draw(t, new Vector2(x, y + 2), f, Color.White);
				string s = p[i].ToString();
				Dessin.Texte(sb, s, x + t.Width + 4, y + 2);
				x += t.Width + 14 + (int)Dessin.Large(s);
			}
		}

		// ---- Gobelin : refaire le modificateur d'un objet ----

		private static void Forge(SpriteBatch sb, Rectangle r, Player j)
		{
			Dessin.Panneau(sb, r);
			int x = r.X + 18, y = r.Y + 14;
			Dessin.Texte(sb, "Reforger", x, y, Jeu.Or, 1.15f);
			Dessin.Texte(sb, "Pose un objet : le gobelin change", x, y + 40, Pale, 0.9f);
			Dessin.Texte(sb, "son bonus au hasard, contre des pièces.", x, y + 62, Pale, 0.9f);
			Case(sb, ref Main.reforgeItem, ItemSlot.Context.PrefixItem, r.Center.X - C / 2, y + 104);
			y += 104 + P + 10;
			if (Main.reforgeItem.IsAir)
				return;
			Dessin.Texte(sb, Main.reforgeItem.HoverName, r.Center.X, y, Terraria.GameContent.UI.ItemRarity.GetColor(Main.reforgeItem.rare), Math.Min(1f, (r.Width - 40) / Dessin.Large(Main.reforgeItem.HoverName)), 0.5f);
			int prix = Main.reforgeItem.value * Main.reforgeItem.stack;
			bool remise = true;
			if (ItemLoader.ReforgePrice(Main.reforgeItem, ref prix, ref remise))
			{
				if (remise && j.discountAvailable)
					prix = (int)(prix * 0.8);
				prix = (int)(prix * j.currentShoppingSettings.PriceAdjustment) / 3;
			}
			prix = Math.Max(1, prix);
			bool peut = j.CanAfford(prix);
			Dessin.Texte(sb, "Prix", x, y + 36, peut ? Color.White : Jeu.Rouge);
			Monnaie(sb, x + 60, y + 34, prix);
			Dessin.Texte(sb, "Tu as", x, y + 64, Pale);
			Monnaie(sb, x + 60, y + 62, Argent(j));
			if (Bouton(sb, new Rectangle(x, y + 98, r.Width - 36, 40), peut ? "Reforger" : "Pas assez d'argent", peut ? Vert : Rouge) && peut && ItemLoader.CanReforge(Main.reforgeItem))
			{
				j.BuyItem(prix);
				ItemLoader.PreReforge(Main.reforgeItem);
				Main.reforgeItem.ResetPrefix();
				Main.reforgeItem.Prefix(-2);
				Main.reforgeItem.position = j.Center - Main.reforgeItem.Size / 2f;
				ItemLoader.PostReforge(Main.reforgeItem);
				PopupText.NewText(PopupTextContext.ItemReforge, Main.reforgeItem, Main.reforgeItem.stack, noStack: true);
				SoundEngine.PlaySound(SoundID.Item37);
			}
		}

		public static void Fabriquer(Recipe r) => Livre.Fabriquer(r, 1);
	}

	// Ces écrans étaient fermés par le dessin d'origine, qu'on ne montre plus : on le fait ici.
	public class FermerInventaire : ModSystem
	{
		public override void PostUpdateEverything()
		{
			if (Main.dedServ || !Jeu.Pret || !Reglages.Moi.InventaireMinecraft)
				return;
			Player j = Main.LocalPlayer;
			bool parle = j.talkNPC != -1;
			if (Main.npcShop > 0 && (!Main.playerInventory || !parle))
				Main.SetNPCShopIndex(0);
			if (Main.InReforgeMenu && (!Main.playerInventory || j.chest != -1 || Main.npcShop != 0 || !parle || Main.InGuideCraftMenu))
			{
				Main.InReforgeMenu = false;
				j.dropItemCheck();
				Recipe.FindRecipes();
			}
			if (Main.InGuideCraftMenu && (!Main.playerInventory || j.chest != -1 || Main.npcShop != 0 || !parle || Main.InReforgeMenu))
			{
				Main.InGuideCraftMenu = false;
				j.dropItemCheck();
				Recipe.FindRecipes();
			}
			if (!Main.playerInventory)
				Livre.Fermer();
		}
	}
}
