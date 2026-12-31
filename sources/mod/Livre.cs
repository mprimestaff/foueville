using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Map;
using Terraria.UI;

namespace Foueville
{
	// Livre de recettes : recherche, catégories, tout ou seulement le faisable, ce qui manque, et fabrication en série.
	// La liste n'est recalculée que quand quelque chose change, pas à chaque image.
	public static class Livre
	{
		private static readonly Color Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Rouge = new(150, 48, 52), Pale = new(211, 218, 255), Choisi = new(86, 104, 190), Eteint = new(34, 43, 98);
		private static readonly string[] Sortes = { "Tout", "Outils", "Armes", "Armures", "Blocs", "Divers" };
		private static readonly int[] Icones = { ItemID.Book, ItemID.IronPickaxe, ItemID.IronBroadsword, ItemID.IronHelmet, ItemID.Wood, ItemID.LesserHealingPotion };
		private static string _cherche = "";
		private static bool _ecrit, _toutes;
		private static int _sorte, _ligne, _choix = -1;
		private static readonly List<int> _liste = new();
		private static readonly HashSet<int> _faisables = new();
		private static readonly Dictionary<int, int> _sac = new();
		private static string[] _noms;
		private static byte[] _sortes;
		private static long _signature = -1;
		private static uint _vu;
		public static int Taille => _liste.Count;

		public static void Fermer() { _ecrit = false; }

		public static void Regler(string cherche, bool toutes, int sorte) => (_cherche, _toutes, _sorte, _ligne) = (cherche, toutes, sorte, 0);

		private static string Simple(string s)
		{
			var b = new StringBuilder();
			foreach (char c in s.Normalize(NormalizationForm.FormD))
				if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
					b.Append(char.ToLowerInvariant(c));
			return b.ToString();
		}

		private static byte Sorte(Item o)
		{
			if (o.pick > 0 || o.axe > 0 || o.hammer > 0 || o.fishingPole > 0) return 1;
			if (o.damage > 0 || o.ammo > 0) return 2;
			if (o.headSlot >= 0 || o.bodySlot >= 0 || o.legSlot >= 0 || o.accessory || o.vanity) return 3;
			if (o.createTile >= 0 || o.createWall >= 0) return 4;
			return 5;
		}

		private static void Actualiser()
		{
			// Contrôle quatre fois par seconde, ou tout de suite si le nombre de recettes faisables bouge.
			long s = HashCode.Combine(Main.numAvailableRecipes, _cherche, _toutes, _sorte, Main.InGuideCraftMenu, Main.guideItem.type);
			if (s == _signature && Main.GameUpdateCount - _vu < 15)
				return;
			_vu = Main.GameUpdateCount;
			for (int i = 0; i < Main.numAvailableRecipes; i++)
				s = s * 31 + Main.availableRecipe[i];
			_sac.Clear();
			foreach (Item o in Main.LocalPlayer.inventory.Take(58))
				if (!o.IsAir) _sac[o.type] = _sac.GetValueOrDefault(o.type) + o.stack;
			if (Main.LocalPlayer.chest != -1)
			{
				ChestUI.GetContainerUsageInfo(out bool _, out Item[] c);
				foreach (Item o in c ?? Array.Empty<Item>())
					if (o != null && !o.IsAir) _sac[o.type] = _sac.GetValueOrDefault(o.type) + o.stack;
			}
			if (s == _complete)
				return;
			_complete = s;
			_signature = HashCode.Combine(Main.numAvailableRecipes, _cherche, _toutes, _sorte, Main.InGuideCraftMenu, Main.guideItem.type);
			if (_noms == null || _noms.Length != Recipe.numRecipes)
			{
				_noms = new string[Recipe.numRecipes];
				_sortes = new byte[Recipe.numRecipes];
				for (int i = 0; i < Recipe.numRecipes; i++)
					(_noms[i], _sortes[i]) = (Simple(Main.recipe[i].createItem.Name), Sorte(Main.recipe[i].createItem));
			}
			_faisables.Clear();
			for (int i = 0; i < Main.numAvailableRecipes; i++)
				_faisables.Add(Main.availableRecipe[i]);
			string q = Simple(_cherche.Trim());
			_liste.Clear();
			bool guide = Main.InGuideCraftMenu;
			if (_toutes && !guide)
			{
				for (int i = 0; i < Recipe.numRecipes; i++)
					if (!Main.recipe[i].Disabled && Garde(i, q))
						_liste.Add(i);
				_liste.Sort((a, b) => _faisables.Contains(a) != _faisables.Contains(b) ? (_faisables.Contains(a) ? -1 : 1) : a.CompareTo(b));
			}
			else
				for (int i = 0; i < Main.numAvailableRecipes; i++)
					if (Garde(Main.availableRecipe[i], q))
						_liste.Add(Main.availableRecipe[i]);
			// La recette choisie reste choisie même quand il n'y a plus de quoi la faire : sinon le clic suivant en fabriquait une autre.
			if (_choix < 0 || _choix >= Recipe.numRecipes || (_cherche, _sorte, guide) != _vue && !_liste.Contains(_choix))
				_choix = _liste.Count > 0 ? _liste[0] : -1;
			_vue = (_cherche, _sorte, guide);
		}
		private static long _complete = -1;
		private static (string, int, bool) _vue;
		private static int _enSerie = -1; // clic droit tenu : toujours la même recette, même si la liste bouge sous la souris

		private static bool Garde(int i, string q) => (_sorte == 0 || _sortes[i] == _sorte) && (q == "" || _noms[i].Contains(q));

		public static void Dessiner(SpriteBatch sb, Rectangle r, int C, int P)
		{
			Dessin.Panneau(sb, r);
			bool guide = Main.InGuideCraftMenu;
			int x = r.X + 18, y = r.Y + 12, l = r.Width - 36;
			Dessin.Texte(sb, guide ? "Guide : que faire avec ?" : "Livre de recettes", x, y, Jeu.Or, 1.1f);
			y += 32;
			if (guide)
			{
				Inventaire.Case(sb, ref Main.guideItem, ItemSlot.Context.GuideItem, x, y);
				Dessin.Texte(sb, Main.guideItem.IsAir ? "Pose un objet ici." : Main.guideItem.Name, x + P + 8, y + C / 2 - 11, Main.guideItem.IsAir ? Pale : Color.White, 0.95f);
				if (Main.mouseLeft && Main.mouseLeftRelease && new Rectangle(x, y, C, C).Contains(Main.mouseX, Main.mouseY))
					Recipe.FindRecipes();
				y += P + 4;
			}
			else
			{
				Recherche(sb, new Rectangle(x, y, l - 116, 32));
				if (Inventaire.Bouton(sb, new Rectangle(x + l - 110, y, 110, 32), _toutes ? "Toutes" : "Faisables", _toutes ? Bleu : Vert, _toutes ? "Toutes les recettes du jeu. Clique pour ne voir que ce que tu peux faire." : "Ce que tu peux faire maintenant. Clique pour tout voir."))
					(_toutes, _ligne) = (!_toutes, 0);
				y += 38;
				int lc = (l + 4) / 6;
				for (int i = 0; i < 6; i++)
				{
					var c = new Rectangle(x + i * lc, y, lc - 4, 34);
					if (Inventaire.Bouton(sb, c, "", _sorte == i ? Choisi : Eteint, Sortes[i]))
						(_sorte, _ligne) = (i, 0);
					Main.instance.LoadItem(Icones[i]);
					Ecran.Objet(sb, ContentSamples.ItemsByType[Icones[i]], new Rectangle(c.Center.X - 20, c.Y - 3, 40, 40));
				}
				y += 40;
			}
			Actualiser();

			int bas = r.Bottom - 148, lignes = Math.Max(1, (bas - y) / P), total = (_liste.Count + 5) / 6;
			var zone = new Rectangle(x, y, l, lignes * P);
			if (r.Contains(Main.mouseX, Main.mouseY) && PlayerInput.ScrollWheelDelta != 0)
			{
				_ligne -= Math.Sign(PlayerInput.ScrollWheelDelta);
				PlayerInput.ScrollWheelDelta = 0;
			}
			_ligne = Math.Clamp(_ligne, 0, Math.Max(0, total - lignes));
			if (_liste.Count == 0)
				Dessin.Texte(sb, guide ? "" : _cherche != "" ? "Rien ne correspond." : "Rien à fabriquer pour l'instant.", x, y + 8, Pale, 0.9f);
			if (!Main.mouseRight) _enSerie = -1;
			for (int i = 0; i < lignes * 6 && _ligne * 6 + i < _liste.Count; i++)
			{
				int k = _liste[_ligne * 6 + i];
				Item o = Main.recipe[k].createItem;
				var c = new Rectangle(x + i % 6 * P, y + i / 6 * P, C, C);
				bool peut = guide || _faisables.Contains(k);
				Dessin.CaseObjet(sb, c, k == _choix, peut ? 1f : 0.5f);
				Ecran.Objet(sb, o, c, peut ? 1f : 0.4f);
				if (!c.Contains(Main.mouseX, Main.mouseY))
					continue;
				Main.LocalPlayer.mouseInterface = true;
				Main.HoverItem = o.Clone();
				Main.hoverItemName = o.Name;
				if (Main.mouseLeft && Main.mouseLeftRelease)
				{
					_choix = k;
					Main.mouseLeftRelease = false;
				}
				else if (Main.mouseRight && peut && !guide && Main.stackSplit <= 1 && (_enSerie < 0 && Main.mouseRightRelease || _enSerie == k)) // clic droit : fabrique directement
				{
					_choix = _enSerie = k;
					ItemSlot.RefreshStackSplitCooldown();
					Fabriquer(Main.recipe[k], 1);
				}
			}
			if (total > lignes) // ascenseur
			{
				var rail = new Rectangle(r.Right - 13, zone.Y, 6, zone.Height - 4);
				Dessin.Plein(sb, rail, Dessin.Sombre);
				int h = Math.Max(20, rail.Height * lignes / total);
				Dessin.Plein(sb, new Rectangle(rail.X, rail.Y + (rail.Height - h) * _ligne / Math.Max(1, total - lignes), 6, h), Dessin.CaseClair);
			}
			if (_choix >= 0)
				Detail(sb, new Rectangle(x, r.Bottom - 144, l, 130), Main.recipe[_choix], guide);
		}

		private static void Detail(SpriteBatch sb, Rectangle r, Recipe recette, bool guide)
		{
			Dessin.Creux(sb, r);
			bool peut = _faisables.Contains(_choix) && !guide;
			string nom = recette.createItem.Name + (recette.createItem.stack > 1 ? " x" + recette.createItem.stack : "");
			Dessin.Texte(sb, nom, r.X + 12, r.Y + 8, null, Math.Min(1f, (r.Width - 24) / Dessin.Large(nom)));
			int n = recette.requiredItem.Count(b => !b.IsAir), pas = Math.Min(46, (r.Width - 16) / Math.Max(1, n)), ix = r.X + 8;
			foreach (Item b in recette.requiredItem)
			{
				if (b.IsAir)
					continue;
				var c = new Rectangle(ix, r.Y + 32, 40, 40);
				int ai = Possede(recette, b);
				Item vue = b;
				Ecran.Objet(sb, vue, c, 1f, false);
				Dessin.Texte(sb, ai >= b.stack ? b.stack.ToString() : $"{ai}/{b.stack}", c.Right - 2, c.Bottom - 16, guide || ai >= b.stack ? Color.White : Jeu.Rouge, 0.72f, 1f);
				if (c.Contains(Main.mouseX, Main.mouseY))
				{
					Main.LocalPlayer.mouseInterface = true;
					Main.HoverItem = b.Clone();
					Main.hoverItemName = NomDe(recette, b);
					if (Main.hoverItemName != b.Name) Main.HoverItem = new Item();
					if (Main.mouseLeft && Main.mouseLeftRelease && !guide) // voir comment le fabriquer
						for (int i = 0; i < Recipe.numRecipes; i++)
							if (Main.recipe[i].createItem.type == b.type && !Main.recipe[i].Disabled)
							{
								(_cherche, _toutes, _sorte, _ligne, _choix) = (b.Name, true, 0, 0, i);
								Main.mouseLeftRelease = false;
								break;
							}
				}
				ix += pas;
			}
			var besoins = Besoins(recette);
			string t = besoins.Count == 0 ? "À la main" : string.Join(", ", besoins.Select(b => b.nom));
			Dessin.Texte(sb, t, r.X + 12, r.Y + 74, guide || besoins.All(b => b.la) ? Pale : Jeu.Rouge, Math.Min(0.85f, (r.Width - 24) / Dessin.Large(t)));
			if (guide)
				return;
			int by = r.Bottom - 34, lb = (r.Width - 24) / 5;
			if (Inventaire.Bouton(sb, new Rectangle(r.X + 6, by, lb * 3, 30), peut ? "Fabriquer" : "Pas assez", peut ? Vert : Eteint) && peut)
				Fabriquer(recette, 1);
			if (Inventaire.Bouton(sb, new Rectangle(r.X + 10 + lb * 3, by, lb, 30), "x10", peut ? Vert : Eteint, "Dix fois, directement dans le sac") && peut)
				Fabriquer(recette, 10);
			if (Inventaire.Bouton(sb, new Rectangle(r.X + 14 + lb * 4, by, lb, 30), "Max", peut ? Vert : Eteint, "Autant que possible, directement dans le sac") && peut)
				Fabriquer(recette, 999);
		}

		// « N'importe quel bois » plutôt que « Bois » quand la recette en accepte plusieurs.
		private static string NomDe(Recipe r, Item b)
		{
			foreach (int g in r.acceptedGroups)
				if (RecipeGroup.recipeGroups.TryGetValue(g, out RecipeGroup gr) && gr.ContainsItem(b.type)) return gr.GetText();
			return b.Name;
		}

		private static int Possede(Recipe r, Item b)
		{
			int n = 0;
			foreach (var (type, nb) in _sac)
				if (type == b.type || r.AcceptedByItemGroups(type, b.type))
					n += nb;
			return n;
		}

		private static List<(string nom, bool la)> Besoins(Recipe r)
		{
			var l = new List<(string, bool)>();
			Player j = Main.LocalPlayer;
			foreach (int t in r.requiredTile)
				if (t >= 0)
					l.Add((Lang.GetMapObjectName(MapHelper.TileToLookup(t, Recipe.GetRequiredTileStyle(t))), j.adjTile[t]));
			foreach (Condition c in r.Conditions)
				l.Add((c.Description.Value, c.IsMet()));
			return l;
		}

		private static void Recherche(SpriteBatch sb, Rectangle r)
		{
			bool dessus = r.Contains(Main.mouseX, Main.mouseY);
			if (Main.mouseLeft && Main.mouseLeftRelease)
			{
				if (dessus) Main.clrInput();
				_ecrit = dessus;
			}
			if (dessus && Main.mouseRight)
				_cherche = "";
			if (_ecrit)
			{
				PlayerInput.WritingText = true;
				Main.CurrentInputTextTakerOverride = _liste;
				Main.instance.HandleIME();
				string s = Main.GetInputText(_cherche);
				if (s != _cherche && s.Length <= 40)
					(_cherche, _ligne) = (s, 0);
				if (Main.inputTextEnter || Main.inputTextEscape)
					_ecrit = false;
			}
			Dessin.Creux(sb, r);
			if (_ecrit)
				Dessin.Plein(sb, new Rectangle(r.X + 4, r.Bottom - 5, r.Width - 8, 2), Jeu.Or);
			string t = _cherche == "" && !_ecrit ? "Chercher..." : _cherche + (_ecrit && Main.GameUpdateCount / 20 % 2 == 0 ? "|" : "");
			Dessin.Texte(sb, t, r.X + 12, r.Y + 6, _cherche == "" && !_ecrit ? Pale * 0.7f : Color.White, Math.Min(0.95f, (r.Width - 24) / Math.Max(1f, Dessin.Large(t))));
		}

		// L'objet va dans le sac, quel que soit ce qu'on tient avec la souris. On s'arrête quand il est plein ou qu'il manque quelque chose.
		public static int Fabriquer(Recipe recette, int fois)
		{
			Player j = Main.LocalPlayer;
			Item tenu = Main.mouseItem;
			int faits = 0;
			for (; faits < fois; faits++)
			{
				bool la = false;
				for (int i = 0; i < Main.numAvailableRecipes && !la; i++)
					la = Main.recipe[Main.availableRecipe[i]] == recette;
				if (!la) break;
				if (!j.ItemSpace(recette.createItem).CanTakeItemToPersonalInventory)
				{
					Ecran.Annoncer("Ton sac est plein.");
					break;
				}
				Main.mouseItem = new Item();
				try
				{
					Main.CraftItem(recette);
					Item reste = j.GetItem(j.whoAmI, Main.mouseItem, GetItemSettings.InventoryUIToInventorySettings);
					if (!reste.IsAir) j.QuickSpawnItem(j.GetSource_Misc("Craft"), reste, reste.stack);
				}
				finally { Main.mouseItem = tenu; }
				Recipe.FindRecipes();
			}
			_signature = -1;
			return faits;
		}
	}
}
