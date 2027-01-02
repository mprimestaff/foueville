using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Physics;

namespace Foueville
{
	// Un morceau de Terraria est redevenu plat. Pendant quelques minutes, on peut y entrer et courir jusqu'au coffre.
	public class Failles : ModSystem
	{
		private const int Duree = 60 * 60 * 12;

		// ---- Chez l'hôte ----

		private static int _prochaine = 60 * 60 * 25, _reste, _graine, _envoi;
		private static Vector3 _ou;
		private static string _record = "";
		private static float _mieux = float.MaxValue;

		public override void ClearWorld()
		{
			(_prochaine, _reste, _graine, _ou, _record, _mieux) = (60 * 60 * 25, 0, 0, default, "", float.MaxValue);
			(_niveau, _faite, _vue) = (null, 0, 0);
		}

		public static void Ouvrir(int joueur)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || _reste > 0) return;
			Vector3? p = Main.netMode == NetmodeID.Server ? Factions.PosServeur(joueur) : Jeu.Pret ? Jeu.Pos : null;
			var w = Main.netMode == NetmodeID.Server ? Village.Coeur()?.World : Jeu.Pret ? Jeu.G.World : null;
			if (p is not { } ici || w == null) return;
			for (int i = 0; i < 20; i++)
			{
				float a = Main.rand.NextFloat() * MathF.Tau, r = 24f + Main.rand.NextFloat() * 30f;
				int x = (int)(ici.X + MathF.Cos(a) * r), z = (int)(ici.Z + MathF.Sin(a) * r), y = w.Generator.HeightAt(x, z);
				if (Etat.Contient(x, z) || Siege.Contient(x, y, z) || y < 64) continue;
				if (Main.netMode == NetmodeID.SinglePlayer) while (y < 230 && (w.IsSolid(x, y + 1, z) || w.IsSolid(x, y + 2, z))) y++;
				(_ou, _reste, _graine, _record, _mieux) = (new Vector3(x + 0.5f, y + 1f, z + 0.5f), Duree, Main.rand.Next(1, 1000000), "", float.MaxValue);
				Partager();
				Humeur.Dit("faille0", force: true);
				Factions.Dire(-1, $"Une faille 2D vient de s'ouvrir en {x}, {z} ! Elle se referme dans 12 minutes.", new Color(120, 230, 255), true);
				return;
			}
		}

		private static void Partager()
		{
			_envoi = 0;
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(12, p => { PatronScene.Ecrire(p, _ou); p.Write(_graine); p.Write(_reste); p.Write(_record); });
		}

		public static void Lire(BinaryReader r) => (_ou, _graine, _reste, _record) = (PatronScene.Lire(r), r.ReadInt32(), r.ReadInt32(), r.ReadString());

		// Quelqu'un a atteint le coffre.
		public static void Arrive(string nom, float temps)
		{
			if (_reste <= 0) return;
			bool mieux = temps < _mieux;
			if (mieux) (_mieux, _record) = (temps, $"{nom}, {temps:0.0} s");
			Factions.Dire(-1, $"{nom} a fini la faille en {temps:0.0} secondes{(mieux ? " : c'est le record !" : ".")}", new Color(120, 230, 255));
			Partager();
		}

		public override void PostUpdateEverything()
		{
			if (Main.gameMenu) return;
			if (_reste > 0) _reste--;
			if (Main.netMode != NetmodeID.MultiplayerClient)
			{
				if (_reste > 0) { if (++_envoi > 60 * 15) Partager(); }
				else if (--_prochaine <= 0)
				{
					_prochaine = 60 * 60 * Main.rand.Next(40, 75);
					var la = CombatDuPatron.Presents().Where(p => p.Debout && p.Pied.Y > 60f && Siege.EtageDe(p.Pied) < 0).ToList();
					if (la.Count > 0) Ouvrir(la[Main.rand.Next(la.Count)].Id);
				}
			}
			if (Main.dedServ || !Jeu.Pret) return;
			if (_niveau == null)
			{
				if (_reste > 0 && !Main.LocalPlayer.dead && Vector3.Distance(Jeu.Pos + Vector3.Up, _ou + Vector3.Up * 2f) < 1.9f && Main.GameUpdateCount - _vue > 120)
				{
					_vue = Main.GameUpdateCount;
					if (_faite == _graine) { Ecran.Annoncer("Tu as déjà vidé ce coffre."); return; }
					Entrer();
				}
				return;
			}
			Jouer();
		}

		// ---- Dans la faille ----

		private static Niveau _niveau;
		private static int _faite;
		private static uint _vue;
		private static float _cam, _entree;
		private static bool _clic;
		public static bool Dedans => _niveau != null;
		private static MoveInput _ordres;
		private static long _quand;
		public static void Essai(int graine) { (_ou, _reste, _graine) = (Jeu.Pos + new Vector3(0f, 0f, 6f), Duree, graine); _faite = 0; }
		internal static void Placer(Vector3 ou) => (_ou, _reste) = (ou, 600);
		public static int ForceVa; public static bool ForceSaut;
		public static void Forcer(int va, bool saut) => (ForceVa, ForceSaut) = (va, saut);
		public static string EssaiEtat => _niveau is { } n ? $"x={n.Pos.X:0.0} y={n.Pos.Y:0.0} coeurs={n.Coeurs} t={n.Temps:0.0} pieces={n.Prises} gagne={n.Gagne} perdu={n.Perdu} betes={n.Betes.Count}" : $"dehors reste={_reste}";

		internal static void Entrer()
		{
			_niveau = new Niveau(_graine);
			(_cam, _entree, _quand) = (0f, 0f, System.Diagnostics.Stopwatch.GetTimestamp());
			Fenetres.Ouverte = Fenetres.Sorte.Rien; Main.playerInventory = false;
			PatronFarces.Lancer(PatronFarces.Sorte.Ecrase);
			PatronScene.Dire("faille1", null, true);
		}

		// Les touches du jeu, avant qu'elles ne fassent bouger le vrai joueur.
		public static void Ordres(in MoveInput e) => _ordres = e;

		private static void Jouer()
		{
			Niveau n = _niveau;
			Player j = Main.LocalPlayer;
			(j.immune, j.immuneTime, j.immuneNoBlink) = (true, 20, true);
			Jeu.G.Player.Velocity = Vector3.Zero;
			j.mouseInterface = true;
			Main.playerInventory = false;
			long t = System.Diagnostics.Stopwatch.GetTimestamp();
			float dt = Math.Clamp((t - _quand) / (float)System.Diagnostics.Stopwatch.Frequency, 0f, 0.05f);
			_quand = t;
			_entree += dt;
			if (Main.keyState.IsKeyDown(Keys.Escape) && Main.oldKeyState.IsKeyUp(Keys.Escape) || j.dead) { Sortir(false); return; }
			bool clic = Main.instance.IsActive && Mouse.GetState().LeftButton == ButtonState.Pressed;
			int va = _ordres.Strafe > 0.2f ? 1 : _ordres.Strafe < -0.2f ? -1 : 0;
			if (ForceVa != 0) va = ForceVa;
			for (int i = 0; i < 2; i++)
			{
				n.Avancer(dt / 2f, va, _ordres.Jump || ForceSaut && Main.GameUpdateCount % 40 < 16, _ordres.Crouch || _ordres.Forward < -0.5f, clic && !_clic || clic && n.Coup >= 1.2f);
				if (n.Saute) SoundEngine.PlaySound(SoundID.DoubleJump with { Volume = 0.35f });
				if (n.Touche) SoundEngine.PlaySound(SoundID.PlayerHit);
				if (n.Pris) SoundEngine.PlaySound(SoundID.CoinPickup);
				if (n.Tue) SoundEngine.PlaySound(SoundID.NPCDeath1);
			}
			if (clic && !_clic && n.Coup < 0.1f) SoundEngine.PlaySound(SoundID.Item1);
			_clic = clic;
			_ordres = default;
			if (n.Gagne && n.Fin > 0f && n.Fin - dt <= 0f) { SoundEngine.PlaySound(SoundID.Item4); SoundEngine.PlaySound(SoundID.Unlock); PatronScene.Dire("faille2", null, true); }
			if (n.Perdu && n.Fin > 0f && n.Fin - dt <= 0f) PatronScene.Dire("faille3", null, true);
			if (n.Fin > (n.Gagne ? 3.6f : 2.6f)) Sortir(n.Gagne);
		}

		private static void Sortir(bool gagne)
		{
			Niveau n = _niveau;
			_niveau = null;
			_vue = Main.GameUpdateCount;
			PatronFarces.Lancer(PatronFarces.Sorte.Casse);
			if (!gagne) { if (n.Perdu) Jeu.Dire("La faille t'a recraché. Tu peux réessayer tant qu'elle est ouverte.", new Color(120, 230, 255)); return; }
			_faite = _graine;
			Player j = Main.LocalPlayer;
			MiniCoin.Donner(4 + n.Prises / 3, $"Faille finie en {n.Temps:0.0} s, {n.Prises} pièces");
			int t = Missions.Surprise(out int nb);
			j.QuickSpawnItem(j.GetSource_Misc("Foueville"), t, nb);
			Missions.Compter(Missions.Geste.Faille);
			string m = "faille:" + n.Temps.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
			Missions.Commander(m);
		}

		// ---- L'image du niveau ----

		private static readonly Color[] Hauts = { new(66, 120, 232), new(120, 160, 220), new(244, 150, 90), new(24, 22, 44), new(150, 96, 214) };
		private static readonly Color[] Bas = { new(178, 220, 255), new(232, 242, 255), new(255, 224, 160), new(60, 52, 92), new(255, 190, 236) };
		private static readonly Color[] Loins = { Color.White, new(214, 232, 255), new(255, 206, 160), new(96, 90, 140), new(246, 200, 255) };

		public static void Dessiner(SpriteBatch sb, int l, int h)
		{
			Niveau n = _niveau;
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);
			float ppb = MathF.Round(Math.Max(l / 64f, h / 30f)), vus = l / ppb, hauts = h / ppb, temps = Main.GlobalTimeWrappedHourly;
			float but = Math.Clamp(n.Pos.X + n.Sens * 3f - vus / 2f, 0f, Niveau.L - vus);
			_cam = _entree < 0.1f ? but : MathHelper.Lerp(_cam, but, 0.10f);
			float cy = Math.Clamp(n.Pos.Y - hauts * 0.62f, -6f, Math.Max(-6f, Niveau.H - hauts));
			float SX(float x) => MathF.Round((x - _cam) * ppb);
			float SY(float y) => MathF.Round((y - cy) * ppb);
			const int bandes = 48;
			for (int i = 0; i < bandes; i++) Dessin.Plein(sb, new Rectangle(0, h * i / bandes, l, h / bandes + 2), Color.Lerp(Hauts[n.Theme], Bas[n.Theme], i / (float)bandes));
			float k = h / 900f * 1.3f, sol = h * 0.86f;
			Color lo = Loins[n.Theme];
			Deux.Couche(sb, 7, sol + 60 * k, k, _cam * ppb * 0.08f, l, lo);
			Deux.Couche(sb, 9, sol + 130 * k, k, _cam * ppb * 0.16f, l, lo);
			Deux.Couche(sb, 10, sol + 170 * k, k, _cam * ppb * 0.26f, l, lo);
			Deux.Couche(sb, 11, sol + 230 * k, k, _cam * ppb * 0.38f, l, lo);
			int x0 = Math.Max(0, (int)_cam - 1), x1 = Math.Min(Niveau.L - 1, (int)(_cam + vus) + 1), cote = (int)ppb;
			for (int x = x0; x <= x1; x++)
				for (int y = 0; y < Niveau.H; y++)
				{
					int b = n.A(x, y);
					if (b == 0) continue;
					int type = b - 1;
					Main.instance.LoadTiles(type);
					Texture2D tx = TextureAssets.Tile[type].Value;
					Rectangle r = type == TileID.Platforms ? new Rectangle(18 * (x % 3), 0, 16, 16) : Cadre(n, x, y);
					if (r.Right > tx.Width || r.Bottom > tx.Height) r = new Rectangle(18, 18, 16, 16);
					float ombre = type == Niveau.Pique ? 1f : Math.Clamp(1f - 0.11f * (Profond(n, x, y) - 1), 0.25f, 1f);
					sb.Draw(tx, new Rectangle((int)SX(x), (int)SY(y), cote, cote), r, new Color(ombre, ombre, ombre));
				}
			Texture2D or = TextureAssets.Item[ItemID.GoldCoin].Value;
			Main.instance.LoadItem(ItemID.GoldCoin);
			foreach (Vector2 p in n.Pieces)
			{
				int f = (int)(temps * 9f + p.X) % 8;
				Texture2D co = TextureAssets.Coin[2].Value;
				int hc = co.Height / 8;
				sb.Draw(co, new Vector2(SX(p.X), SY(p.Y)), new Rectangle(0, hc * f, co.Width, hc), Color.White, 0f, new Vector2(co.Width / 2f, hc / 2f), ppb / 16f, SpriteEffects.None, 0f);
			}
			// Le coffre, fermé puis ouvert.
			Main.instance.LoadTiles(TileID.Containers);
			Texture2D cf = TextureAssets.Tile[TileID.Containers].Value;
			int ouv = n.Gagne ? Math.Min(2, (int)(n.Fin * 8f)) : 0;
			for (int i = 0; i < 4; i++) sb.Draw(cf, new Rectangle((int)(SX(n.Coffre.X - 1f) + i % 2 * cote), (int)(SY(n.Coffre.Y - 2f) + i / 2 * cote), cote, cote), new Rectangle(36 + 18 * (i % 2), 38 * ouv + 18 * (i / 2), 16, 16), Color.White);
			if (n.Gagne) for (int i = 0; i < 26; i++) { float u = n.Fin * 1.3f - i * 0.05f; if (u is < 0f or > 1.6f) continue; float a = i * 2.4f; sb.Draw(or, new Vector2(SX(n.Coffre.X + MathF.Cos(a) * 5f * u), SY(n.Coffre.Y - 1f - 11f * u + 8f * u * u)), null, Color.White, u * 9f, new Vector2(or.Width / 2f, 8f), ppb / 20f, SpriteEffects.None, 0f); }
			foreach (Niveau.Bete b in n.Betes)
			{
				Main.instance.LoadNPC(b.Type);
				Texture2D x = TextureAssets.Npc[b.Type].Value;
				int cadres = Math.Max(1, Main.npcFrameCount[b.Type]), hc = x.Height / cadres, f = (int)(temps * (b.Vole ? 9f : 5f) + b.Pos.X) % cadres;
				Color c = b.Touche > 0f ? new Color(255, 130, 130) : Main.npcFrameCount[b.Type] == 2 && !b.Vole ? Teinte(b.Type) : Color.White;
				bool oeil = b.Type == NPCID.DemonEye;
				sb.Draw(x, new Vector2(SX(b.Pos.X), SY(b.Pos.Y)), new Rectangle(0, hc * f, x.Width, hc), c, oeil ? MathF.Atan2(b.Vit.Y, MathF.Abs(b.Vit.X) + 0.1f) * (b.Vit.X > 0f ? 1f : -1f) : 0f, new Vector2(x.Width / 2f, hc), ppb / 16f, b.Vit.X > 0f ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
			}
			// Le joueur, et son arme quand il frappe.
			if (n.Invu <= 0f || (int)(temps * 14f) % 2 == 0 || n.Gagne)
			{
				var pied = new Vector2(SX(n.Pos.X), SY(n.Pos.Y));
				Deux.Un(sb, Main.LocalPlayer, pied, ppb, n.Sens, (int)(n.Pas * 1.6f), !n.Sol, MathF.Abs(n.Vit.X) > 0.8f);
				if (n.Coup < 1f)
				{
					Item o = Main.LocalPlayer.HeldItem;
					int type = o.IsAir || o.createTile >= 0 || o.damage <= 0 ? ItemID.CopperBroadsword : o.type;
					Main.instance.LoadItem(type);
					Texture2D a = TextureAssets.Item[type].Value;
					Rectangle r = Main.itemAnimations[type]?.GetFrame(a) ?? a.Frame();
					float ang = MathHelper.Lerp(-1.9f, 1.1f, n.Coup), e = ppb / 16f * Math.Clamp(46f / Math.Max(r.Width, r.Height), 0.6f, 1.4f);
					sb.Draw(a, pied + new Vector2(n.Sens * 4f, -22f) * ppb / 16f, r, Color.White, ang * n.Sens, new Vector2(n.Sens > 0 ? 0f : r.Width, r.Height), e, n.Sens > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0f);
				}
			}
			// La 3D qui rattrape tout : un mur de cubes qui grésille.
			int mx = (int)SX(n.Mur);
			if (mx > 0)
			{
				Dessin.Plein(sb, new Rectangle(0, 0, Math.Max(0, mx - cote * 2), h), new Color(9, 7, 30));
				for (int y = 0; y * cote < h; y++)
					for (int q = -4; q < 3; q++)
					{
						int z = (int)(MathF.Sin(y * 12.9f + q * 78.2f + (int)(temps * 12f) * 3.7f) * 43758f) & 15;
						if (z > 11 - q * 2) continue;
						Color c = z % 3 == 0 ? new Color(55, 213, 252) : z % 3 == 1 ? new Color(236, 68, 255) : new Color(22, 14, 60);
						Dessin.Plein(sb, new Rectangle(mx + (q - 1) * cote, y * cote, cote, cote), c);
						Dessin.Plein(sb, new Rectangle(mx + (q - 1) * cote, y * cote, cote, cote / 5), Color.White * 0.35f);
					}
			}
			// Cœurs, pièces, temps.
			Texture2D coeur = TextureAssets.Heart.Value;
			for (int i = 0; i < 5; i++) sb.Draw(coeur, new Vector2(26 + i * 40, 24), null, i < n.Coeurs ? Color.White : Color.Black * 0.5f, 0f, Vector2.Zero, 1.6f, SpriteEffects.None, 0f);
			Dessin.Texte(sb, $"{n.Temps:0.0} s", l / 2f, 22f, Color.White, 1.6f, 0.5f);
			if (_record != "") Dessin.Texte(sb, "Record : " + _record, l / 2f, 58f, new Color(255, 226, 90), 1f, 0.5f);
			Dessin.Texte(sb, $"{n.Prises} pièces", l - 28f, 24f, new Color(255, 226, 90), 1.3f, 1f);
			var bar = new Rectangle(l / 2 - 200, h - 30, 400, 8);
			Dessin.Plein(sb, bar, Color.Black * 0.5f);
			Dessin.Plein(sb, new Rectangle(bar.X, bar.Y, (int)(400 * Math.Clamp(n.Mur / n.Coffre.X, 0f, 1f)), 8), new Color(236, 68, 255));
			Dessin.Plein(sb, new Rectangle(bar.X + (int)(400 * n.Pos.X / n.Coffre.X) - 3, bar.Y - 4, 6, 16), Color.White);
			if (_entree < 5f) Dessin.Texte(sb, "Cours jusqu'au coffre ! Saut, clic pour frapper, Échap pour sortir.", l / 2f, h * 0.24f, Color.White * Math.Clamp(5f - _entree, 0f, 1f), 1.25f, 0.5f);
			if (n.Temps is > 4.6f and < 7.5f) Dessin.Texte(sb, "LA 3D TE RATTRAPE !", l / 2f, h * 0.32f, new Color(236, 68, 255) * (0.6f + 0.4f * MathF.Sin(temps * 16f)), 2f, 0.5f);
			if (n.Gagne) Dessin.Texte(sb, $"FAILLE TERMINÉE EN {n.Temps:0.0} S !", l / 2f, h * 0.30f, new Color(255, 226, 90) * Math.Min(1f, n.Fin * 3f), 2.4f, 0.5f);
			if (n.Perdu) { Dessin.Plein(sb, new Rectangle(0, 0, l, h), new Color(30, 4, 40) * Math.Min(0.7f, n.Fin)); Dessin.Texte(sb, "RATTRAPÉ PAR LA 3D", l / 2f, h * 0.40f, new Color(236, 68, 255) * Math.Min(1f, n.Fin * 2f), 2.6f, 0.5f); }
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Matrix.Identity);
		}

		private static Color Teinte(int type) => type switch { NPCID.BlueSlime => new Color(90, 130, 255, 210), NPCID.GreenSlime => new Color(80, 230, 90, 210), NPCID.BlackSlime => new Color(70, 70, 80, 220), _ => Color.White };
		private static int Profond(Niveau n, int x, int y) { for (int d = 1; d < 8; d++) if (!n.Plein(x, y - d) || !n.Plein(x - d, y) && x - d >= 0 || !n.Plein(x + d, y) && x + d < Niveau.L) return d; return 8; }

		// Le bon morceau de la tuile, selon ses voisines, comme dans Terraria.
		private static Rectangle Cadre(Niveau n, int x, int y)
		{
			bool P(int a, int b) => b >= Niveau.H || n.Plein(a, b);
			bool h = P(x, y - 1), b = P(x, y + 1), g = P(x - 1, y), d = P(x + 1, y);
			int v = (x * 7 + y * 13) % 3;
			var (fx, fy) = (h, b, g, d) switch
			{
				(true, true, true, true) => (18 + 18 * v, 18),
				(false, true, true, true) => (18 + 18 * v, 0),
				(true, false, true, true) => (18 + 18 * v, 36),
				(true, true, false, true) => (0, 18 * v),
				(true, true, true, false) => (72, 18 * v),
				(false, true, false, true) => (36 * v, 54),
				(false, true, true, false) => (18 + 36 * v, 54),
				(true, false, false, true) => (36 * v, 72),
				(true, false, true, false) => (18 + 36 * v, 72),
				(true, true, false, false) => (90, 18 * v),
				(false, false, true, true) => (108 + 18 * v, 72),
				(false, true, false, false) => (108 + 18 * v, 0),
				(true, false, false, false) => (108 + 18 * v, 54),
				(false, false, false, true) => (162, 18 * v),
				(false, false, true, false) => (216, 18 * v),
				_ => (162 + 18 * v, 54)
			};
			return new Rectangle(fx, fy, 16, 16);
		}

		// ---- Dans le monde : la déchirure ----

		private static object _bord, _plat;
		public static void Vider() => (_bord, _plat) = (null, null);

		private static List<Grappins.Quad> Image()
		{
			// Un petit paysage plat : ciel, soleil, collines et herbe, en gros carrés.
			var f = new List<Grappins.Quad>();
			for (int x = 0; x < 14; x++)
				for (int y = 0; y < 20; y++)
				{
					float cx = (x - 6.5f) / 7f, cy = (y - 9.5f) / 10f;
					if (cx * cx + cy * cy > 1f) continue;
					int colline = (int)(7f + 2.4f * MathF.Sin(x * 0.7f));
					int t = y < 4 ? 0 : y == 4 ? 1 : y < colline ? 2 : (x - 10) * (x - 10) + (y - 15) * (y - 15) < 4 ? 4 : 3;
					Grappins.Cube(f, new Vector3((x - 6.5f) * 0.22f, 0.11f + y * 0.22f, 0f), new Vector3(0.11f, 0.11f, 0.02f), (t + 0.5f) / 5f);
				}
			return f;
		}
		private static List<Grappins.Quad> Bord()
		{
			var f = new List<Grappins.Quad>();
			for (int i = 0; i < 30; i++) { float a = i * MathF.Tau / 30f; Grappins.Cube(f, new Vector3(MathF.Cos(a) * 1.72f, 2.2f + MathF.Sin(a) * 2.35f, 0f), new Vector3(0.10f + 0.06f * (i % 3)), i % 2 == 0 ? 0.25f : 0.75f); }
			return f;
		}

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (_reste <= 0) return;
			Vector3 p = _ou - oeil;
			if (p.LengthSquared() > 260f * 260f) return;
			_plat ??= Vie.Corps(Image(), 2.5f, new(140, 90, 60), new(70, 200, 80), new(60, 130, 90), new(120, 190, 255), new(255, 236, 130));
			_bord ??= Vie.Corps(Bord(), 3f, new(55, 213, 252), new(236, 68, 255));
			float h = Main.GlobalTimeWrappedHourly, cap = MathF.Atan2(-p.X, -p.Z);
			Matrix face = Matrix.CreateRotationY(cap) * Matrix.CreateTranslation(p + Vector3.Up * (0.3f + 0.15f * MathF.Sin(h * 1.6f)));
			dessin(_plat, 0, face, Vector3.One);
			for (int i = 0; i < 2; i++) dessin(_bord, 0, Matrix.CreateTranslation(0f, -2.2f, 0f) * Matrix.CreateRotationZ(h * (i == 0 ? 0.6f : -0.9f)) * Matrix.CreateScale(1f + 0.06f * i + 0.04f * MathF.Sin(h * 7f + i)) * Matrix.CreateTranslation(0f, 2.2f, 0f) * face, Vector3.One);
			dessin(_bord, 0, Matrix.CreateScale(0.14f, 11f, 0.14f) * Matrix.CreateTranslation(p + Vector3.Up * 9f), Vector3.One * 0.8f); // une colonne de lumière, pour la voir de loin
		}

		public static void Ecrire(SpriteBatch sb)
		{
			if (_reste <= 0 || _niveau != null) return;
			float d = Vector3.Distance(Jeu.Pos, _ou);
			if (d > 400f) return;
			Vector3 o = Jeu.G.Player.EyePosition, v = _ou + Vector3.Up * 5.4f - o;
			if (d > 60f) v *= 60f / v.Length();
			if (Confort.VersEcran(o + v) is not { } e) return;
			int s = _reste / 60;
			Dessin.Texte(sb, d < 30f ? "Faille 2D : touche-la pour entrer" : $"Faille 2D ({(int)d} m)", e.X, e.Y, new Color(120, 230, 255), 1f, 0.5f);
			Dessin.Texte(sb, $"{s / 60}:{s % 60:00}" + (_record != "" ? "   Record : " + _record : ""), e.X, e.Y + 24f, Color.White, 0.8f, 0.5f);
		}
	}
}
