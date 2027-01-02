using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameContent.UI.States;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.ModLoader.UI;
using TerraVoxel.Core;

namespace Foueville
{
	// L'accueil de Foueville. Les joueurs ne passent jamais par les menus de Terraria : le launcher dit quoi faire (rejoindre ou jouer seul, avec quel pseudo),
	// et le jeu y va directement. Seule la première fois demande de choisir son apparence.
	public class Accueil : ModSystem
	{
		private enum Page { Titre, Perso, Adresse, Mondes }
		private static Page _page;
		private static string _pseudo = "", _adresse = "", _erreur = "", _champ = "", _ensuite = "", _enCours = "";
		private static int _port = 7777;
		private static bool _lu, _pret;
		private static Player _modele;
		private static PlayerFileData _fiche;
		private static UICharacter _vue;
		private static Asset<Texture2D> _logo;
		private static readonly Color Vert = new(44, 122, 60), Bleu = new(43, 55, 120), Rouge = new(150, 48, 52), Pale = new(211, 218, 255);

		public override void Load()
		{
			if (Main.dedServ)
				return;
			On_Main.DrawMenu += Dessiner;
			Main.OnPostDraw += Rideau;
			_logo = Mod.Assets.Request<Texture2D>("Images/logo");
		}

		public override void Unload() => Main.OnPostDraw -= Rideau;

		private static DateTime _entree;
		public override void OnWorldUnload() => _entree = default;

		// Entre la fin du chargement et l'arrivée du monde en 3D, le jeu montre un instant Terraria en 2D : on garde l'écran de chargement par-dessus.
		private static void Rideau(GameTime _)
		{
			if (Main.gameMenu || Main.dedServ || !_pret || !Reglages.Moi.AccueilFoueville || Jeu.Pret)
				return;
			if (_entree == default)
				_entree = DateTime.Now;
			if (DateTime.Now - _entree > TimeSpan.FromSeconds(45))
				return;
			SpriteBatch sb = Main.spriteBatch;
			PlayerInput.SetZoom_UI();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			try
			{
				(_enCours, Main.statusText) = ("Arrivée au village", "");
				Chargement(sb, new Rectangle(0, 0, Main.screenWidth + 2, Main.screenHeight + 2), false);
			}
			finally { sb.End(); PlayerInput.SetZoom_Unscaled(); }
		}

		// Nos écrans remplacent le titre, les chargements et les erreurs. Les options et les messages de tModLoader restent les leurs.
		private static bool ANous()
		{
			if (!Main.gameMenu || !Reglages.Moi.AccueilFoueville || WorldGen.gen && Main.menuMode > 10000)
				return false;
			return Main.menuMode is 0 or 1 or 2 or 10 or 12 or 13 or 14 or 15 or 30 or 131 || Main.menuMode == 888 && Main.MenuUI.CurrentState is UICharacterSelect or UIWorldSelect || WorldGen.gen && Main.menuMode is 888 or 889;
		}

		private static void Dessiner(On_Main.orig_DrawMenu orig, Main self, GameTime temps)
		{
			if (!_pret) // un premier passage par le jeu, qui finit de se préparer
			{
				_pret = Main.menuMode == 0 && Main.LocalPlayer != null;
				orig(self, temps);
				return;
			}
			if (!ANous())
			{
				orig(self, temps);
				return;
			}
			SpriteBatch sb = Main.spriteBatch;
			Main.drawingPlayerChat = false;
			Main.HoverItem = new Item();
			Main.hoverItemName = "";
			try
			{
				if (!_lu)
					LireDepart();
				Rectangle e = new(0, 0, Main.screenWidth, Main.screenHeight);
				if (Main.menuMode == 15 || Main.menuMode == 14 && Main.netMode == 0 && !_connexion)
				{
					_erreur = string.IsNullOrWhiteSpace(Main.statusText) ? "La connexion a été coupée." : Main.statusText;
					Arreter();
				}
				if (Main.menuMode is 10 or 14 || WorldGen.gen || Main.netMode == 1)
					Chargement(sb, e);
				else
				{
					if (Main.menuMode != 0)
					{
						Main.menuMode = 0;
						Main.MenuUI.SetState(null);
					}
					Dessin.Plein(sb, e, new Color(10, 13, 34) * 0.35f);
					switch (_page)
					{
						case Page.Perso: Perso(sb, e); break;
						case Page.Adresse: Adresse(sb, e); break;
						case Page.Mondes: Mondes(sb, e); break;
						default: Titre(sb, e); break;
					}
				}
			}
			catch (Exception x)
			{
				Foueville.Moi.Logger.Error("Accueil", x);
				_erreur = "Un problème est arrivé. Réessaie.";
				(_page, _ensuite) = (Page.Titre, "");
			}
			if (Main.hoverItemName != "")
				Main.instance.MouseText(Main.hoverItemName);
			Main.DrawCursor(Main.DrawThickCursor());
			sb.End();
			Main.mouseLeftRelease = !Main.mouseLeft;
		}

		// ---- Ce que demande le launcher ----

		private static void LireDepart()
		{
			_lu = true;
			Main.instance.Window.Title = "Foueville";
			Main.LoadPlayers();
			Main.LoadWorlds();
			_pseudo = Main.PlayerList.OrderByDescending(p => File.Exists(p.Path) ? File.GetLastWriteTime(p.Path) : default).FirstOrDefault()?.Name ?? "";
			string dossier = Path.Combine(Main.SavePath, "Foueville"), f = Path.Combine(dossier, "depart.json"), liste = Path.Combine(Main.SavePath, "foueville.json");
			try
			{
				if (File.Exists(liste))
				{
					using JsonDocument d = JsonDocument.Parse(File.ReadAllText(liste));
					if (d.RootElement.TryGetProperty("serveur", out JsonElement s))
						(Officielle, _portOfficiel) = (_adresse, _port) = (s.GetProperty("adresse").GetString() ?? "", s.GetProperty("port").GetInt32());
				}
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Adresse du serveur illisible : " + e.Message); }
			if (!File.Exists(f))
				return;
			try
			{
				bool frais = DateTime.Now - File.GetLastWriteTime(f) < TimeSpan.FromMinutes(15);
				using JsonDocument d = JsonDocument.Parse(File.ReadAllText(f));
				File.Delete(f);
				string p = Nettoyer(d.RootElement.GetProperty("pseudo").GetString());
				if (p != "") _pseudo = p;
				if (d.RootElement.TryGetProperty("adresse", out JsonElement a) && a.GetString() is { Length: > 0 } ad)
					(_adresse, _port) = (ad, d.RootElement.GetProperty("port").GetInt32());
				if (frais)
					Aller(d.RootElement.GetProperty("action").GetString());
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Demande du launcher illisible : " + e.Message); }
		}

		private static string Nettoyer(string s) => Regex.Replace(s ?? "", @"[^\p{L}\p{N} _\-]", "").Trim() is { } t && t.Length > 20 ? t[..20] : Regex.Replace(s ?? "", @"[^\p{L}\p{N} _\-]", "").Trim();

		// L'adresse donnée par le launcher : c'est là, et seulement là, que vivent les persos de Foueville.
		public static string Officielle { get; private set; } = "";
		private static int _portOfficiel;
		public static bool ChezNous => Officielle != "" && Main.getIP == Officielle && Netplay.ListenPort == _portOfficiel;
		public static void Refuser(string raison) => _erreur = raison;

		// Deux persos par pseudo : celui du serveur et celui du solo, qui ne se mélangent jamais.
		private static bool EnSolo(string action) => Officielle != "" && (action == "solo" || action == "rejoindre" && (_adresse != Officielle || _port != _portOfficiel));
		private static PlayerFileData Fiche(bool solo, string nom = null) => Main.PlayerList.FirstOrDefault(p => string.Equals(p.Name, nom ?? _pseudo, StringComparison.OrdinalIgnoreCase) && (Officielle == "" || Verrou.EstSolo(p.Player) == solo));

		// La même tête que l'autre perso, mais les poches vides.
		private static PlayerFileData Jumeau(Player d, bool solo)
		{
			var j = new Player { name = d.name, difficulty = 0, hair = d.hair, hairColor = d.hairColor, skinColor = d.skinColor, eyeColor = d.eyeColor, shirtColor = d.shirtColor, underShirtColor = d.underShirtColor, pantsColor = d.pantsColor, shoeColor = d.shoeColor, skinVariant = d.skinVariant };
			return Creer(j, solo);
		}

		private static PlayerFileData Creer(Player j, bool solo)
		{
			j.GetModPlayer<Verrou>().Solo = solo && Officielle != "";
			Jeu.Methode(typeof(UICharacterCreation), "SetupPlayerStatsAndInventoryBasedOnDifficulty").Invoke(new UICharacterCreation(j), null);
			return PlayerFileData.CreateAndSave(j);
		}

		// « rejoindre » ou « solo ». S'il manque quelque chose (personnage, adresse), on le demande puis on continue tout seul.
		private static void Aller(string action)
		{
			_erreur = "";
			_ensuite = action;
			Main.LoadPlayers();
			Main.LoadWorlds();
			bool solo = EnSolo(action);
			_fiche = Fiche(solo);
			if (_pseudo != "" && _fiche == null && Fiche(!solo) is { } autre)
			{
				Jumeau(autre.Player, solo);
				Main.LoadPlayers();
				_fiche = Fiche(solo);
			}
			if (_pseudo == "" || _fiche == null)
			{
				OuvrirPerso();
				return;
			}
			if (action == "rejoindre")
			{
				if (!Regex.IsMatch(_adresse, @"^[A-Za-z0-9.\-:]{1,253}$"))
				{
					_champ = _adresse;
					_page = Page.Adresse;
					return;
				}
				_ensuite = "";
				Rejoindre();
			}
			else if (action == "solo")
			{
				if (Main.WorldList.Count > 1)
				{
					_page = Page.Mondes;
					return;
				}
				_ensuite = "";
				if (Main.WorldList.Count == 1) Jouer(Main.WorldList[0]);
				else NouveauMonde("Foueville");
			}
		}

		private static bool _connexion;

		private static void Rejoindre()
		{
			_page = Page.Titre;
			_fiche.SetAsActive();
			_enCours = "Connexion à Foueville";
			Main.menuMultiplayer = true;
			Main.menuServer = false;
			Main.autoPass = false;
			Netplay.ServerPassword = "";
			Netplay.ListenPort = _port;
			Main.getIP = _adresse;
			Main.statusText = "Recherche du serveur...";
			Main.menuMode = 14;
			_connexion = true;
			string adresse = _adresse;
			System.Threading.Tasks.Task.Run(() =>
			{
				bool trouve = false;
				try { trouve = Netplay.SetRemoteIP(adresse); } catch (Exception) { }
				Main.QueueMainThreadAction(() =>
				{
					if (!_connexion || Main.menuMode != 14) return;
					if (trouve) Netplay.StartTcpClient();
					else { _erreur = "Le serveur est introuvable. Vérifie ta connexion internet."; Arreter(); }
				});
			});
			_debut = DateTime.Now;
		}
		private static DateTime _debut;
		private static string _statut = "";

		private static void Jouer(WorldFileData w)
		{
			_page = Page.Titre;
			_fiche.SetAsActive();
			w.SetAsActive();
			_enCours = "Ouverture de " + w.Name;
			Main.menuMultiplayer = false;
			Main.statusText = "";
			Main.menuMode = 10;
			WorldGen.playWorld();
		}

		private static bool _nouveau;

		private static void NouveauMonde(string nom)
		{
			_page = Page.Titre;
			_fiche.SetAsActive();
			_enCours = "Création du monde";
			(Main.maxTilesX, Main.maxTilesY) = (4200, 1200);
			WorldGen.setWorldSize();
			Main.GameMode = 1;
			WorldGen.WorldGenParam_Evil = -1;
			typeof(World3DOption).GetField("_pendingForNewWorld", Jeu.Tout)?.SetValue(null, true);
			Main.ActiveWorldFileData = WorldFile.CreateMetadata(Main.worldName = nom, false, Main.GameMode);
			Main.ActiveWorldFileData.SetSeedToRandom();
			Main.menuMode = 10;
			_nouveau = true;
			_nomNouveau = nom;
			WorldGen.CreateNewWorld();
		}
		private static string _nomNouveau;

		// Retour à l'accueil, connexion coupée.
		private static void Arreter()
		{
			if (Main.netMode == 1 || _connexion)
				Netplay.Disconnect = true;
			_connexion = false;
			Main.netMode = 0;
			Main.menuMode = 0;
			Main.statusText = "";
			_enCours = _ensuite = "";
			_page = Page.Titre;
		}

		// Le monde vient d'être créé : on y entre sans repasser par la liste.
		private static void Suite()
		{
			if (!_nouveau || WorldGen.gen || Main.menuMode == 10)
				return;
			_nouveau = false;
			Main.LoadWorlds();
			WorldFileData w = Main.WorldList.FirstOrDefault(q => q.Name == _nomNouveau);
			if (w != null) Jouer(w);
			else _erreur = "Le monde n'a pas pu être créé.";
		}

		public override void OnWorldLoad() => _connexion = false;

		// ---- Dessin ----

		private static bool Gros(SpriteBatch sb, int cx, ref int y, string t, Color c, int l = 380)
		{
			bool clic = Inventaire.Bouton(sb, new Rectangle(cx - l / 2, y, l, 52), t, c);
			y += 62;
			return clic;
		}

		private static int Logo(SpriteBatch sb, Rectangle e, int haut)
		{
			Texture2D t = _logo.Value;
			int k = Math.Clamp(e.Height / 260, 2, 4);
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			sb.Draw(t, new Rectangle(e.Width / 2 - t.Width * k / 2, haut, t.Width * k, t.Height * k), Color.White);
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			return haut + t.Height * k;
		}

		private static void Titre(SpriteBatch sb, Rectangle e)
		{
			Suite();
			if (Main.menuMode == 10)
				return;
			int cx = e.Width / 2, y = Logo(sb, e, e.Height / 14) + 34;
			if (_erreur != "")
			{
				string[] l = _erreur.Split('\n').Where(q => q.Trim() != "").Take(4).ToArray();
				int large = Math.Clamp((int)l.Max(q => Dessin.Large(q)) + 48, 380, e.Width - 40);
				var r = new Rectangle(cx - large / 2, y, large, 26 + l.Length * 26);
				Dessin.Rond(sb, r, new Color(30, 14, 26));
				for (int i = 0; i < l.Length; i++)
					Dessin.Texte(sb, l[i], cx, r.Y + 12 + i * 26, new Color(255, 170, 160), Math.Min(1f, (large - 40) / Dessin.Large(l[i])), 0.5f);
				y = r.Bottom + 16;
			}
			if (Gros(sb, cx, ref y, _adresse != "" ? "Rejoindre Foueville" : "Rejoindre un serveur", Vert)) Aller("rejoindre");
			if (Gros(sb, cx, ref y, "Jouer seul", Bleu)) Aller("solo");
			if (Gros(sb, cx, ref y, _pseudo == "" ? "Créer mon personnage" : "Mon personnage : " + _pseudo, Bleu)) OuvrirPerso();
			bool options = Inventaire.Bouton(sb, new Rectangle(cx - 190, y, 185, 52), "Options", Bleu), sortir = Inventaire.Bouton(sb, new Rectangle(cx + 5, y, 185, 52), "Quitter", Rouge);
			if (options) Main.menuMode = 11;
			if (sortir) Main.instance.Exit();
			Dessin.Texte(sb, "Foueville " + Foueville.Moi.Version, 14, e.Height - 32, Pale, 0.9f);
		}

		private static float _barre;

		private static void Chargement(SpriteBatch sb, Rectangle e, bool annuler = true)
		{
			// Un mur de terre sombre, comme un écran de chargement qu'on connaît déjà.
			Main.instance.LoadTiles(TileID.Dirt);
			Texture2D t = TextureAssets.Tile[TileID.Dirt].Value;
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			for (int x = 0; x < e.Width; x += 64)
				for (int y = 0; y < e.Height; y += 64)
					sb.Draw(t, new Rectangle(x, y, 64, 64), new Rectangle(18 + (x / 64 * 7 + y / 64 * 3) % 3 * 18, 18, 16, 16), new Color(62, 58, 74));
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			int cx = e.Width / 2, h = Logo(sb, e, e.Height / 8) + 50;
			string titre = _enCours != "" ? _enCours : Main.netMode == 1 ? "Connexion à Foueville" : "Chargement";
			Dessin.Texte(sb, titre + new string('.', (int)(Main.GlobalTimeWrappedHourly * 2) % 4), cx - Dessin.Large(titre, 1.3f) / 2, h, Color.White, 1.3f);
			string s = (Main.statusText ?? "").Replace('\n', ' ').Trim();
			Match m = Regex.Match(s, @"(\d{1,3})([.,]\d+)?\s*%");
			var r = new Rectangle(cx - 240, h + 48, 480, 22);
			Dessin.Creux(sb, r);
			if (m.Success)
				_barre = MathHelper.Lerp(_barre, Math.Clamp(int.Parse(m.Groups[1].Value) / 100f, 0f, 1f), 0.15f);
			else
				_barre = 0f;
			if (m.Success)
				Dessin.Plein(sb, new Rectangle(r.X + 4, r.Y + 4, (int)((r.Width - 8) * _barre), r.Height - 8), new Color(95, 194, 74));
			else // on ne connaît pas l'avancement : un bloc qui va et vient
				Dessin.Plein(sb, new Rectangle(r.X + 4 + (int)((r.Width - 98) * (0.5f + 0.5f * MathF.Sin(Main.GlobalTimeWrappedHourly * 2.4f))), r.Y + 4, 90, r.Height - 8), new Color(95, 194, 74));
			if (s != "")
				Dessin.Texte(sb, s, cx, r.Bottom + 12, Pale, Math.Min(0.95f, (e.Width - 60) / Dessin.Large(s)), 0.5f);
			if (!annuler)
				return;
			if ((Main.netMode == 1 || _connexion) && Inventaire.Bouton(sb, new Rectangle(cx - 100, r.Bottom + 56, 200, 46), "Annuler", Rouge))
				Arreter();
			if (s != _statut)
				(_statut, _debut) = (s, DateTime.Now);
			else if ((_connexion || Main.netMode == 1) && !m.Success && DateTime.Now - _debut > TimeSpan.FromSeconds(20))
			{
				_erreur = "Le serveur ne répond pas. Il est peut-être fermé.";
				Arreter();
			}
		}

		private static bool Champ(SpriteBatch sb, Rectangle r, ref string v, int max, string vide, bool actif = true, Action clic = null)
		{
			if (r.Contains(Main.mouseX, Main.mouseY) && Main.mouseLeft && Main.mouseLeftRelease)
				clic?.Invoke();
			if (actif)
			{
				PlayerInput.WritingText = true;
				Main.CurrentInputTextTakerOverride = _logo;
				Main.instance.HandleIME();
				string s = Main.GetInputText(v);
				if (s.Length <= max) v = s;
			}
			Dessin.Creux(sb, r);
			string t = v + (actif && Main.GlobalTimeWrappedHourly % 1f < 0.5f ? "|" : "");
			Dessin.Texte(sb, v == "" ? vide : t, r.X + 14, r.Y + r.Height / 2 - 12, v == "" ? Pale * 0.6f : Color.White, Math.Min(1.1f, (r.Width - 28) / Math.Max(1f, Dessin.Large(t))));
			return actif && Main.inputTextEnter;
		}

		private static void Adresse(SpriteBatch sb, Rectangle e)
		{
			int cx = e.Width / 2, y = Logo(sb, e, e.Height / 14) + 40;
			var p = new Rectangle(cx - 260, y, 520, 220);
			Dessin.Panneau(sb, p);
			Dessin.Texte(sb, "Adresse du serveur", cx, p.Y + 18, Jeu.Or, 1.15f, 0.5f);
			bool ok = Champ(sb, new Rectangle(p.X + 24, p.Y + 58, p.Width - 48, 44), ref _champ, 80, "Celle que t'a donnée l'hôte");
			ok |= Inventaire.Bouton(sb, new Rectangle(p.X + 24, p.Y + 146, 230, 50), "Rejoindre", Vert);
			if (Inventaire.Bouton(sb, new Rectangle(p.Right - 254, p.Y + 146, 230, 50), "Retour", Bleu) || Main.inputTextEscape)
				(_page, _ensuite) = (Page.Titre, "");
			else if (ok)
			{
				Match m = Regex.Match(_champ.Trim(), @"^([A-Za-z0-9.\-]{1,253})(?::(\d{1,5}))?$");
				if (!m.Success || m.Groups[2].Success && int.Parse(m.Groups[2].Value) is 0 or > 65535)
				{
					Dessin.Texte(sb, "Cette adresse n'est pas valide.", cx, p.Y + 112, new Color(255, 170, 160), 0.95f, 0.5f);
					return;
				}
				_adresse = m.Groups[1].Value;
				if (m.Groups[2].Success) _port = int.Parse(m.Groups[2].Value);
				Aller("rejoindre");
			}
		}

		private static void Mondes(SpriteBatch sb, Rectangle e)
		{
			int cx = e.Width / 2, y = Logo(sb, e, e.Height / 14) + 24;
			List<WorldFileData> l = Main.WorldList.OrderByDescending(w => File.Exists(w.Path) ? File.GetLastWriteTime(w.Path) : default).Take(6).ToList();
			var p = new Rectangle(cx - 260, y, 520, 116 + l.Count * 54);
			Dessin.Panneau(sb, p);
			Dessin.Texte(sb, "Choisis ton monde", cx, p.Y + 14, Jeu.Or, 1.15f, 0.5f);
			y = p.Y + 50;
			foreach (WorldFileData w in l)
			{
				if (Inventaire.Bouton(sb, new Rectangle(p.X + 24, y, p.Width - 48, 46), w.Name, Bleu))
				{
					_ensuite = "";
					Jouer(w);
					return;
				}
				y += 54;
			}
			if (Inventaire.Bouton(sb, new Rectangle(p.X + 24, y + 4, 230, 46), "Nouveau monde", Vert))
			{
				int n = 2;
				while (Main.WorldList.Any(w => w.Name == "Foueville " + n)) n++;
				NouveauMonde(Main.WorldList.Any(w => w.Name == "Foueville") ? "Foueville " + n : "Foueville");
			}
			if (Inventaire.Bouton(sb, new Rectangle(p.Right - 254, y + 4, 230, 46), "Retour", Bleu))
				(_page, _ensuite) = (Page.Titre, "");
		}

		// ---- Apparence ----

		private static readonly Color[] Cheveux = C("2b1d16 5a3620 8c5a30 c98f45 f0d27a e8e4dc 9a9a9f 8f2f24 d8562f e58fb0 5b6fd8 4fae6a"), Peaux = C("ffe0c8 ffd0a8 f0b98a e0a06a c68450 a0663a 7d4b2a 593520 40261a 9fc58a 8fb4e0 c9a4dc"),
			Yeux = C("2f2018 6a4322 3f6fb0 4f9fd8 3f8f4f 7fbf4f 8a8f98 8f4fc0 c04040 e0b040 1c1c22 e87fa8"), Habits = C("b8302f d86a2f e8b93f 5fae3f 2f7f5f 3f9fb8 3f5fc0 6f3fb0 c0509f e8e4dc 7f8494 2a2c38"), Bas = C("2a2c38 43557f 5a3f2a 7f5f3f 3f5f3f 5f2f2f 4f3f6f 7f8494 b0a890 1f3f5f e8e4dc 8f6f2f");
		private static Color[] C(string s) => s.Split(' ').Select(h => new Color(Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..], 16))).ToArray();
		private static readonly int[] Tenues = { 0, 2, 1, 3, 8, 4, 6, 5, 7, 9 };

		private static void OuvrirPerso()
		{
			Main.LoadPlayers();
			_soloPerso = EnSolo(_ensuite);
			_fiche = Fiche(_soloPerso) ?? (_ensuite == "" ? Fiche(true) : null);
			_champ = _pseudo;
			if (_fiche != null)
				_modele = _fiche.Player;
			else
			{
				_modele = new Player { name = _pseudo, difficulty = 0 };
				Hasard();
			}
			_vue = new UICharacter(_modele, true, false, 3.4f);
			_vue.Activate();
			_skin = _fiche == null ? null : Skins.Charger(_fiche.Name);
			(_ongletSkin, _dit, _mc) = (_skin != null, "", "");
			_page = Page.Perso;
		}

		private static void Hasard()
		{
			Random r = new();
			Color U(Color[] c) => c[r.Next(c.Length)];
			_modele.hair = r.Next(51);
			(_modele.hairColor, _modele.skinColor, _modele.eyeColor) = (Cheveux[r.Next(9)], Peaux[r.Next(9)], U(Yeux));
			(_modele.shirtColor, _modele.underShirtColor, _modele.pantsColor, _modele.shoeColor) = (U(Habits), U(Habits), U(Bas), U(Bas));
			_modele.skinVariant = Tenues[r.Next(Tenues.Length)];
		}

		private static void Perso(SpriteBatch sb, Rectangle e)
		{
			int l = 900, h = 560, x = (e.Width - l) / 2, y = Math.Max(8, (e.Height - h) / 2);
			var p = new Rectangle(x, y, l, h);
			Dessin.Panneau(sb, p);
			bool existe = _fiche != null;
			Dessin.Texte(sb, existe ? "Mon personnage" : "Crée ton personnage", x + 26, y + 18, Jeu.Or, 1.3f);
			// Aperçu
			var cadre = new Rectangle(x + 26, y + 62, 250, 330);
			Dessin.Creux(sb, cadre);
			if (_skin != null)
				Skins.Dessiner(sb, cadre, _skin);
			else
			{
				_vue.Left.Set(cadre.Center.X - 29, 0f);
				_vue.Top.Set(cadre.Center.Y + 20, 0f);
				_vue.Recalculate();
				_vue.Draw(sb);
			}
			if (_skin == null && Inventaire.Bouton(sb, new Rectangle(x + 26, cadre.Bottom + 12, 250, 44), "Au hasard", Bleu))
				Hasard();
			if (_skin != null && Inventaire.Bouton(sb, new Rectangle(x + 26, cadre.Bottom + 12, 250, 44), "Enlever le skin", Rouge))
				_skin = null;
			for (int i = 0; i < 2; i++)
				if (Inventaire.Bouton(sb, new Rectangle(p.Right - 26 - (2 - i) * 176 + 6, y + 14, 170, 36), i == 0 ? "Style Terraria" : "Skin Minecraft", _ongletSkin == (i == 1) ? new Color(86, 104, 190) : new Color(34, 43, 98)))
					_ongletSkin = i == 1;
			// Pseudo
			int dx = x + 304, dl = l - 304 - 26, dy = y + 62;
			Dessin.Texte(sb, "Pseudo", dx, dy + 10);
			bool entree = false;
			var champ = new Rectangle(dx + 110, dy, dl - 110, 42);
			if (existe)
			{
				Dessin.Creux(sb, champ);
				Dessin.Texte(sb, _fiche.Name, champ.X + 14, champ.Y + 9, Color.White, 1.1f);
			}
			else
				entree = Champ(sb, champ, ref _champ, 20, "Ton pseudo", !_ongletSkin || _actif == 0, () => _actif = 0);
			dy += 56;
			if (_ongletSkin)
				entree &= !OngletSkin(sb, dx, dl, dy, existe);
			else
			{
			Fleches(sb, dx, ref dy, "Coiffure", _modele.hair + 1 + " / " + 51, d => _modele.hair = (_modele.hair + d + 51) % 51);
			int t = Math.Max(0, Array.IndexOf(Tenues, _modele.skinVariant));
			Fleches(sb, dx, ref dy, "Tenue", t + 1 + " / " + Tenues.Length, d => _modele.skinVariant = Tenues[(t + d + Tenues.Length) % Tenues.Length]);
			Palette(sb, dx, ref dy, "Cheveux", Cheveux, ref _modele.hairColor);
			Palette(sb, dx, ref dy, "Peau", Peaux, ref _modele.skinColor);
			Palette(sb, dx, ref dy, "Yeux", Yeux, ref _modele.eyeColor);
			Palette(sb, dx, ref dy, "Haut", Habits, ref _modele.shirtColor);
			Palette(sb, dx, ref dy, "Chemise", Habits, ref _modele.underShirtColor);
			Palette(sb, dx, ref dy, "Pantalon", Bas, ref _modele.pantsColor);
			Palette(sb, dx, ref dy, "Chaussures", Bas, ref _modele.shoeColor);
			}
			// Valider
			if (Inventaire.Bouton(sb, new Rectangle(x + 26, p.Bottom - 70, 180, 48), "Retour", Bleu))
			{
				(_page, _ensuite) = (Page.Titre, "");
				Main.LoadPlayers();
				return;
			}
			if (_mauvais != "")
				Dessin.Texte(sb, _mauvais, p.Right - 330, p.Bottom - 56, new Color(255, 170, 160), 0.95f, 1f);
			string suite = _ensuite == "" ? "Enregistrer" : "C'est parti";
			if (!Inventaire.Bouton(sb, new Rectangle(p.Right - 306, p.Bottom - 70, 280, 48), suite, Vert) && !entree)
				return;
			if (!existe)
			{
				string nom = Nettoyer(_champ);
				_mauvais = nom.Length < 2 ? "Il faut au moins 2 lettres." : Fiche(_soloPerso, nom) != null ? "Ce pseudo existe déjà ici." : "";
				if (_mauvais != "")
					return;
				_modele.name = _pseudo = nom;
				_fiche = Creer(_modele, _soloPerso);
			}
			else
				Player.SavePlayer(_fiche, true);
			Skins.Garder(_fiche.Name, _skin);
			_mauvais = "";
			_page = Page.Titre;
			Main.LoadPlayers();
			if (_ensuite != "")
				Aller(_ensuite);
		}
		private static string _mauvais = "", _mc = "", _dit = "";
		private static bool _ongletSkin, _attend;
		private static Skins.Skin _skin;

		// Une image vient d'être glissée sur la fenêtre.
		public static void SkinPose(Skins.Skin s, string t)
		{
			if (!_lu || Main.menuMode != 0)
				return;
			if (_page != Page.Perso)
				OuvrirPerso();
			_ongletSkin = true;
			if (s != null) _skin = s;
			_dit = s != null ? "C'est bon ! Clique en bas à droite pour le garder." : t;
		}

		private static int _actif;
		private static bool _soloPerso;

		// Importer un skin : depuis un pseudo Minecraft, ou une image du PC.
		private static bool OngletSkin(SpriteBatch sb, int x, int l, int y, bool existe)
		{
			Dessin.Texte(sb, "Prendre le skin d'un compte Minecraft", x, y + 6, Jeu.Or, 1.05f);
			bool va = Champ(sb, new Rectangle(x, y + 38, l - 176, 44), ref _mc, 16, "Pseudo Minecraft", existe || _actif == 1, () => _actif = 1);
			va |= Inventaire.Bouton(sb, new Rectangle(x + l - 166, y + 38, 166, 44), _attend ? "Un instant..." : "Prendre", Vert);
			if (va && !_attend)
			{
				(_attend, _dit) = (true, "");
				Skins.Demander(_mc, (s, e) =>
				{
					_attend = false;
					if (s != null) _skin = s;
					_dit = s != null ? "C'est bon ! Clique en bas à droite pour le garder." : e;
				});
			}
			Dessin.Texte(sb, "Ou glisse ton skin (.png) ici, dans la fenêtre", x, y + 112, Jeu.Or, 1.05f);
			if (Inventaire.Bouton(sb, new Rectangle(x, y + 144, 260, 44), "Choisir une image...", Bleu))
			{
				string f = Terraria.Utilities.FileBrowser.FileBrowser.OpenFilePanel("Choisir un skin Minecraft", "png");
				Main.mouseLeft = false;
				if (!string.IsNullOrEmpty(f))
				{
					Skins.Skin s = null;
					try { if (new FileInfo(f).Length < 400_000) s = Skins.LirePng(File.ReadAllBytes(f)); } catch (Exception) { }
					if (s != null) _skin = s;
					_dit = s != null ? "C'est bon ! Clique en bas à droite pour le garder." : "Ce n'est pas un skin : il faut une image de 64 sur 64.";
				}
			}
			if (_dit != "")
				Dessin.Texte(sb, _dit, x, y + 206, _dit.StartsWith("C'est bon") ? new Color(150, 230, 140) : new Color(255, 170, 160), Math.Min(1f, l / Dessin.Large(_dit)));
			Dessin.Texte(sb, "Les autres joueurs te verront avec. Il se change aussi en jeu, dans le menu.", x, y + 246, Pale, 0.9f);
			return va;
		}

		private static void Fleches(SpriteBatch sb, int x, ref int y, string nom, string v, Action<int> change)
		{
			Dessin.Texte(sb, nom, x, y + 7);
			if (Inventaire.Bouton(sb, new Rectangle(x + 110, y, 44, 36), "<", Bleu)) change(-1);
			Dessin.Texte(sb, v, x + 214, y + 7, Color.White, 1f, 0.5f);
			if (Inventaire.Bouton(sb, new Rectangle(x + 274, y, 44, 36), ">", Bleu)) change(1);
			y += 44;
		}

		private static void Palette(SpriteBatch sb, int x, ref int y, string nom, Color[] c, ref Color v)
		{
			Dessin.Texte(sb, nom, x, y + 4);
			for (int i = 0; i < c.Length; i++)
			{
				var r = new Rectangle(x + 110 + i * 37, y, 32, 32);
				bool choisi = c[i] == v;
				Dessin.Plein(sb, new Rectangle(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4), choisi ? Jeu.Or : Dessin.Bord);
				Dessin.Plein(sb, r, c[i]);
				if (r.Contains(Main.mouseX, Main.mouseY) && Main.mouseLeft && Main.mouseLeftRelease)
				{
					v = c[i];
					Main.mouseLeftRelease = false;
					SoundEngine.PlaySound(SoundID.MenuTick);
				}
			}
			y += 40;
		}

		public static void Banc(string[] a)
		{
			switch (a[1])
			{
				case "perso": (_pseudo, _ensuite) = (a.Length > 2 ? a[2] : _pseudo, ""); OuvrirPerso(); break;
				case "valider": _champ = a[2]; Main.inputTextEnter = true; break;
				case "depose": Depot.Poser(string.Join(" ", a, 2, a.Length - 2)); break;
				case "skin": _ongletSkin = true; _mc = a[2]; Skins.Demander(a[2], (s, e) => { if (s != null) _skin = s; _dit = e ?? "C'est bon !"; global::Foueville.Banc.Noter("skin " + (s != null) + " fin=" + s?.Fin + " " + e); }); break;
				case "titre": _page = Page.Titre; break;
				case "adresse": (_adresse, _port) = (a[2], int.Parse(a[3])); break;
				case "aller": Aller(a[2]); break;
				case "annuler": Arreter(); break;
				case "relire": _lu = false; break;
			}
			global::Foueville.Banc.Noter($"accueil page={_page} pseudo={_pseudo} adresse={_adresse}:{_port} menu={Main.menuMode} net={Main.netMode} erreur={_erreur} statut={Main.statusText}");
		}
	}
}
