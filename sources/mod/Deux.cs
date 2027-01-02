using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;
using TerraVoxel.World;

namespace Foueville
{
	// « Retour en 2D ! » : pendant cette attaque, tout le monde est ramené sur une seule ligne et le jeu se dessine comme le Terraria d'origine.
	// Le combat continue dans le monde 3D : on ne garde que gauche, droite et haut, et l'image est faite avec les vrais dessins de Terraria.
	public class Deux : ModSystem
	{
		private delegate void OrigAvance(PlayerController j, VoxelWorld w, in MoveInput e, float dt);
		private delegate void HookAvance(OrigAvance orig, PlayerController j, VoxelWorld w, in MoveInput e, float dt);
		private static bool _actif;
		private static Vector2 _souris = new(0.25f, 0.45f); // le curseur, en part d'écran
		private static Asset<Texture2D> _patron, _fond;
		private static float _pas;
		public static bool Actif => _actif;

		// Le moment exact où l'on est à plat.
		private static bool AuPlat(int coup, float t, int phase) => coup == CombatDuPatron.EnDeux ? t > 1.15f && t < CombatDuPatron.DureeDeux / (phase == 2 ? 1.25f : 1f) + 0.05f : coup == CombatDuPatron.Final && t is > 12.3f and < 20.9f;

		public override void Load()
		{
			if (Main.dedServ) return;
			_patron = Mod.Assets.Request<Texture2D>("Images/Patron2D");
			_fond = Mod.Assets.Request<Texture2D>("Images/Patron2DFond");
			Protection.Brancher(typeof(PlayerController), "Update", (HookAvance)Avancer, typeof(VoxelWorld), typeof(MoveInput).MakeByRefType(), typeof(float));
			Protection.Brancher(typeof(PlayerController), "Look", (Action<Action<PlayerController, float, float>, PlayerController, float, float>)((orig, j, x, y) =>
			{
				if (Failles.Dedans) return;
				if (!_actif) { orig(j, x, y); return; }
				_souris = new Vector2(Math.Clamp(_souris.X + x * 0.42f, 0.01f, 0.99f), Math.Clamp(_souris.Y - y * 0.42f * Main.screenWidth / Math.Max(1, Main.screenHeight), 0.01f, 0.99f));
				Tourner(j);
			}), typeof(float), typeof(float));
		}

		public override void Unload() => (_patron, _fond) = (null, null);
		public override void OnWorldUnload() => _actif = false;

		// On regarde vers le curseur, dans le plan.
		private static void Tourner(PlayerController j)
		{
			var (ppb, sol) = Echelle(Main.screenWidth, Main.screenHeight);
			Vector3 c = CombatDuPatron.Arene, o = j.EyePosition;
			float dx = c.X - (_souris.X - 0.5f) * Main.screenWidth / ppb - o.X, dy = c.Y + (sol - _souris.Y * Main.screenHeight) / ppb - o.Y;
			(j.Yaw, j.Pitch) = (dx >= 0f ? MathF.PI / 2f : -MathF.PI / 2f, Math.Clamp(MathF.Atan2(dy, MathF.Max(0.2f, MathF.Abs(dx))), -1.5f, 1.5f));
		}

		private static void Avancer(OrigAvance orig, PlayerController j, VoxelWorld w, in MoveInput e, float dt)
		{
			if (Failles.Dedans && Jeu.G?.Player == j) { Failles.Ordres(in e); j.Velocity = Vector3.Zero; return; }
			if (!_actif || Jeu.G?.Player != j) { orig(j, w, in e, dt); return; }
			MoveInput i = e;
			i.Forward = 0f; // plus de devant, plus de derrière
			float cap = j.Yaw;
			j.Yaw = MathF.PI; // à droite de l'écran, c'est à droite pour lui
			orig(j, w, in i, dt);
			j.Yaw = cap;
			float z = CombatDuPatron.Arene.Z;
			j.Velocity.Z = 0f;
			j.Position.Z += (z - j.Position.Z) * MathF.Min(1f, dt * 9f);
			Tourner(j);
		}

		public override void PostUpdateEverything()
		{
			if (Main.dedServ) return;
			Mob b = Jeu.Pret && CombatDuPatron.AreneVue != 0 ? CombatDuPatron.LePatron() : null;
			bool avant = _actif;
			_actif = b != null && !Main.LocalPlayer.dead && !PatronScene.EnFilm && Vector3.Distance(Jeu.Pos, CombatDuPatron.Arene) < 60f && AuPlat(PatronDessin.Coup, PatronDessin.Heure, Math.Clamp(b.Phase, 0, 2));
			if (b != null && !_actif && !avant && AuPlat(PatronDessin.Coup, PatronDessin.Heure + 0.1f, Math.Clamp(b.Phase, 0, 2)) && !Main.LocalPlayer.dead) PatronFarces.Lancer(PatronFarces.Sorte.Ecrase); // il écrase l'image
			if (avant && !_actif)
			{
				if (b != null) PatronFarces.Lancer(PatronFarces.Sorte.Casse); // la 3D revient en brisant l'écran
				if (Jeu.Pret) Jeu.G.Player.Pitch = 0f;
			}
			if (!avant && _actif) _souris = new Vector2(0.5f - (b.Position.X - CombatDuPatron.Arene.X) / 78f, 0.5f);
			if (_actif && Jeu.Pret) _pas += MathF.Abs(Jeu.G.Player.Velocity.X) / 60f;
		}

		// ---- L'image ----

		private static (float Ppb, float Sol) Echelle(int l, int h) => (l / 78f, h * 0.80f);

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> couches)
		{
			if (!_actif && !Failles.Dedans) return;
			couches.Insert(0, new LegacyGameInterfaceLayer("Foueville: Deux", () =>
			{
				try { if (Failles.Dedans) Failles.Dessiner(Main.spriteBatch, Main.screenWidth, Main.screenHeight); else Peindre(Main.spriteBatch, Main.screenWidth, Main.screenHeight); }
				catch (Exception e) { if (!_panne) Foueville.Moi.Logger.Warn("2D : " + e); _panne = true; }
				return true;
			}, InterfaceScaleType.None));
		}
		private static bool _panne;

		private static Texture2D Fond(int n) { Main.instance.LoadBackground(n); return TextureAssets.Background[n].Value; }

		internal static void Couche(SpriteBatch sb, int n, float bas, float k, float glisse, int l, Color c)
		{
			Texture2D t = Fond(n);
			float w = t.Width * k, x = -((glisse % w + w) % w);
			for (; x < l; x += w) sb.Draw(t, new Rectangle((int)x, (int)(bas - t.Height * k), (int)MathF.Ceiling(w), (int)(t.Height * k)), c);
		}

		private static Color Melange(Color a, Color b, float t) => Color.Lerp(a, b, t);

		public static void Peindre(SpriteBatch sb, int l, int h)
		{
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);
			var (ppb, sol) = Echelle(l, h);
			Vector3 c = CombatDuPatron.Arene, moi = Jeu.Pos;
			Mob b = CombatDuPatron.LePatron();
			int phase = b == null ? 0 : Math.Clamp(b.Phase, 0, 2), coup = PatronDessin.Coup;
			float t = PatronDessin.Heure, temps = Main.GlobalTimeWrappedHourly, k = h / 900f * 1.1f, vue = (moi.X - c.X) * ppb;
			float SX(float x) => l / 2f - (x - c.X) * ppb;
			float SY(float y) => sol - (y - c.Y) * ppb;
			// Le ciel du soir, plus rouge à chaque phase.
			Color haut = phase switch { 0 => new(52, 24, 96), 1 => new(70, 14, 80), _ => new(46, 6, 24) }, bas = phase switch { 0 => new(255, 150, 110), 1 => new(255, 96, 150), _ => new(255, 84, 30) };
			const int bandes = 60;
			for (int i = 0; i < bandes; i++) Dessin.Plein(sb, new Rectangle(0, (int)(sol * i / bandes), l, (int)(sol / bandes) + 2), Melange(haut, bas, MathF.Pow((i + 0.5f) / bandes, 1.3f)));
			// Son ombre géante, derrière les montagnes : elle suit le joueur des yeux.
			if (_fond.Value is { } f)
			{
				float e = h / 300f, parle = PatronScene.Parle ? MathF.Abs(MathF.Sin(temps * 17f)) * 0.012f : 0f;
				sb.Draw(f, new Vector2(l / 2f - vue * 0.10f, sol - h * 0.17f + 6f * MathF.Sin(temps * 1.1f)), null, Color.White, 0.02f * MathF.Sin(temps * 0.8f), new Vector2(f.Width / 2f, f.Height), new Vector2(e, e * (1f + parle)), SpriteEffects.None, 0f);
			}
			Couche(sb, 7, sol + 100 * k, k, 300f - vue * -0.05f, l, new Color(255, 170, 190));
			Couche(sb, 9, sol + 172 * k, k, 120f - vue * -0.10f, l, new Color(210, 150, 190));
			Couche(sb, 10, sol + 209 * k, k, -vue * -0.16f, l, new Color(190, 130, 170));
			Couche(sb, 11, sol + 263 * k, k, 500f - vue * -0.24f, l, new Color(150, 100, 140));
			// Le sol : de l'herbe et de la terre, les vraies.
			Main.instance.LoadTiles(TileID.Grass); Main.instance.LoadTiles(TileID.Dirt);
			Texture2D herbe = TextureAssets.Tile[TileID.Grass].Value, terre = TextureAssets.Tile[TileID.Dirt].Value;
			int cote = (int)MathF.Ceiling(ppb);
			for (int x = 0; x * ppb < l; x++)
				for (int y = 0; sol + y * ppb < h; y++)
					sb.Draw(y == 0 ? herbe : terre, new Rectangle((int)(x * ppb), (int)(sol + y * ppb), cote, cote), new Rectangle(18 * (1 + (x * 7 + y * 3) % 3), y == 0 ? 0 : 18, 16, 16), y == 0 ? new Color(255, 214, 214) : new Color(230, 190, 200));
			// Les bords de la salle.
			foreach (float x in new[] { -CombatDuPatron.Rayon, CombatDuPatron.Rayon }) Dessin.Plein(sb, new Rectangle((int)SX(c.X + x) - 3, 0, 6, (int)sol), new Color(40, 204, 255) * (0.5f + 0.2f * MathF.Sin(temps * 5f)));
			if (phase == 2) // le bord du toit brûle toujours
				foreach (float s in new[] { -1f, 1f })
					for (int q = 0; q < 14; q++) { float x = c.X + s * (28.3f + q * 0.5f), ht = (1.3f + 1.1f * MathF.Sin(temps * (6f + q % 4) + q * 1.7f)) * ppb; Dessin.Plein(sb, new Rectangle((int)SX(x + 0.25f), (int)(sol - ht), (int)(ppb * 0.5f) + 1, (int)ht), q % 3 == 0 ? new Color(255, 214, 120) : new Color(255, 96, 40)); }
			// Les cercles des lettres de licenciement, vus de côté : des colonnes.
			foreach (var (ou, part, rayon, apres) in PatronPieges.Ronds)
			{
				var r = new Rectangle((int)(SX(ou.X) - rayon * ppb), 0, (int)(rayon * 2f * ppb), (int)sol);
				if (apres < 0f) { Dessin.Plein(sb, r, new Color(236, 68, 255) * (0.10f + 0.20f * part)); Dessin.Plein(sb, new Rectangle(r.X, (int)sol - 6, (int)(r.Width * part), 6), new Color(255, 190, 255)); }
				else Dessin.Plein(sb, r, new Color(255, 190, 255) * Math.Clamp(1f - apres * 2.2f, 0f, 1f));
			}
			Betes(sb, b, ppb, SX, SY, phase, coup, t, temps);
			Joueurs(sb, ppb, SX, SY);
			Tirs(sb, ppb, SX, SY, temps);
			// Le curseur de Terraria.
			Texture2D cu = TextureAssets.Cursors[0].Value;
			var p = new Vector2(_souris.X * l, _souris.Y * h);
			sb.Draw(cu, p + new Vector2(2f, 2f), null, Color.Black * 0.6f, 0f, Vector2.Zero, 1.6f, SpriteEffects.None, 0f);
			sb.Draw(cu, p, null, Main.cursorColor.A > 0 ? Main.cursorColor : Color.White, 0f, Vector2.Zero, 1.5f, SpriteEffects.None, 0f);
			float titre = coup == CombatDuPatron.EnDeux ? Math.Clamp((3.2f - t) * 2f, 0f, 1f) : Math.Clamp((14.2f - t) * 2f, 0f, 1f);
			if (titre > 0f) { float e2 = Math.Min(3.4f, l / 520f) * (1f + 0.06f * MathF.Sin(temps * 9f)); Dessin.Texte(sb, "RETOUR EN 2D !", l / 2f, h * 0.30f, new Color(255, 226, 90) * titre, e2, 0.5f); Dessin.Texte(sb, "Gauche, droite, saut. Vise avec la souris.", l / 2f, h * 0.30f + 42f * e2, Color.White * titre, 1.2f, 0.5f); }
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Matrix.Identity);
		}

		// Ses poses : 0 et 1 l'air supérieur, 2 le doigt tendu, 3 les bras au ciel, 4 il fonce, 5 il pousse, 6 il rit, 7 il ordonne.
		private static int Pose(int coup, float a, float temps)
		{
			if (coup == CombatDuPatron.Final) return (int)(temps * 1.5f) % 3 == 0 ? 6 : 3;
			if (a < 1.9f) return 3;
			if (a < 5.6f) { float u = (a - 1.9f) % 1.25f; return u < 0.35f ? 5 : u > 0.95f ? 7 : (int)(temps * 2f) % 2; }
			if (a < 9.6f) return 4;
			if (a < 10.3f) return 6;
			return (a - 10.4f) % 0.95f is < 0.3f and > 0f ? 2 : 7;
		}

		private static void Betes(SpriteBatch sb, Mob patron, float ppb, Func<float, float> sx, Func<float, float> sy, int phase, int coup, float t, float temps)
		{
			Mobs m = Jeu.G.Mobs;
			for (int i = 0; i < m.Count; i++)
			{
				if (m[i].Dead) continue;
				MobKind k = m.KindOf(m[i]);
				if (m[i] == patron)
				{
					if (_patron.Value is not { } s) continue;
					int w = s.Width / 8, n = Pose(coup, t * (phase == 2 ? 1.25f : 1f), temps);
					float e = 15.5f * ppb / s.Height * (phase == 2 ? 1.15f : 1f);
					bool gauche = patron.Position.X < Jeu.Pos.X; // il regarde le joueur ; son dessin est tourné vers la droite
					var ou = new Vector2(sx(patron.Position.X), sy(patron.Position.Y) + 5f * MathF.Sin(temps * 3f));
					float penche = Math.Clamp(-patron.Velocity.X * -0.006f, -0.22f, 0.22f);
					for (int q = 1; q < 4; q++) sb.Draw(s, ou + new Vector2(patron.Velocity.X * ppb * 0.02f * q, 0f), new Rectangle(n * w, 0, w, s.Height), (q % 2 == 0 ? new Color(40, 204, 255, 0) : new Color(236, 68, 255, 0)) * (0.28f / q), penche, new Vector2(w / 2f, s.Height), e, gauche ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
					sb.Draw(s, ou, new Rectangle(n * w, 0, w, s.Height), patron.SinceHurt < 0.08f ? new Color(255, 190, 190) : Color.White, penche, new Vector2(w / 2f, s.Height), e, gauche ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
					continue;
				}
				if (k.Id <= 0 || k.Id >= TextureAssets.Npc.Length) continue;
				Main.instance.LoadNPC(k.Id);
				Texture2D x = TextureAssets.Npc[k.Id].Value;
				int cadres = Math.Max(1, Main.npcFrameCount[k.Id]), hc = x.Height / cadres;
				sb.Draw(x, new Vector2(sx(m[i].Position.X), sy(m[i].Position.Y)), new Rectangle(0, hc * ((int)(temps * 8f) % cadres), x.Width, hc), Color.White, 0f, new Vector2(x.Width / 2f, hc), Math.Max(1f, k.Height) * ppb / hc, m[i].Velocity.X > 0f ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
			}
		}

		private static void Joueurs(SpriteBatch sb, float ppb, Func<float, float> sx, Func<float, float> sy)
		{
			if (NetGlue.Client != null)
				foreach (var (id, s) in NetGlue.Client.Others)
					if (Main.player[id].active && !Main.player[id].dead && Vector3.Distance(new(s.X, s.Y, s.Z), CombatDuPatron.Arene) < 60f) Un(sb, Main.player[id], new Vector2(sx(s.X), sy(s.Y)), ppb, MathF.Sin(s.Yaw) > 0f ? -1 : 1, (int)(Main.GlobalTimeWrappedHourly * 12f), false, false);
			PlayerController p = Jeu.G.Player;
			Un(sb, Main.LocalPlayer, new Vector2(sx(p.Position.X), sy(p.Position.Y)), ppb, MathF.Sin(p.Yaw) > 0f ? -1 : 1, (int)(_pas * 2.2f), !p.OnGround, MathF.Abs(p.Velocity.X) > 0.6f);
		}

		// Le vrai personnage 2D, avec son armure et ses vêtements.
		internal static void Un(SpriteBatch sb, Player j, Vector2 pied, float ppb, int sens, int pas, bool saute, bool marche)
		{
			float e = ppb / 16f;
			Rectangle corps = j.bodyFrame, jambes = j.legFrame, tete = j.headFrame;
			int dir = j.direction, anim = j.itemAnimation, tenu = j.heldProj;
			float rot = j.fullRotation;
			bool menu = Main.gameMenu, coupe = j.itemAnimation > 0;
			Vector2 ou = j.position, va = j.velocity;
			int clignote = j.immuneAlpha; float furtif = j.stealth; bool cache = j.invis, lache = j.JustDroppedAnItem, monte = j.mount._active;
			try
			{
				int y = saute ? 5 : marche ? 6 + pas % 14 : 0;
				j.legFrame = new Rectangle(0, 56 * y, 40, 56);
				j.bodyFrame = new Rectangle(0, 56 * (coupe ? 3 : y), 40, 56);
				j.headFrame = j.bodyFrame;
				(j.direction, j.itemAnimation, j.heldProj, j.fullRotation) = (sens, 0, -1, 0f);
				(j.immuneAlpha, j.stealth, j.invis, j.JustDroppedAnItem, j.mount._active, j.velocity) = (0, 1f, false, true, false, Vector2.Zero);
				Main.gameMenu = true; // le jeu éclaire alors le personnage en plein
				// Le jeu envoie le personnage directement à l'écran : sans ces deux coupures, tout le décor se dessinait par-dessus lui.
				sb.End();
				sb.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);
				Main.PlayerRenderer.DrawPlayer(Main.Camera, j, pied - new Vector2(10f, 42f) + Main.screenPosition, 0f, Vector2.Zero, 0f, e);
			}
			finally
			{
				sb.End();
				sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.Identity);
				(j.immuneAlpha, j.stealth, j.invis, j.JustDroppedAnItem, j.mount._active, j.velocity) = (clignote, furtif, cache, lache, monte, va); (Main.gameMenu, j.bodyFrame, j.legFrame, j.headFrame, j.direction, j.itemAnimation, j.heldProj, j.fullRotation, j.position) = (menu, corps, jambes, tete, dir, anim, tenu, rot, ou);
			}
			Item o = j.HeldItem;
			if (!coupe || o.IsAir) return;
			Main.instance.LoadItem(o.type);
			Texture2D x = TextureAssets.Item[o.type].Value;
			Rectangle r = Main.itemAnimations[o.type]?.GetFrame(x) ?? x.Frame();
			float u = j.itemAnimationMax > 0 ? 1f - j.itemAnimation / (float)j.itemAnimationMax : 0f, angle = o.useStyle == ItemUseStyleID.Swing ? MathHelper.Lerp(-1.9f, 1.2f, u) : j == Main.LocalPlayer ? -Jeu.G.Player.Pitch : 0f;
			sb.Draw(x, pied + new Vector2(sens * 5f * e, -22f * e), r, Color.White, angle * sens, new Vector2(sens > 0 ? 0f : r.Width, o.useStyle == ItemUseStyleID.Swing ? r.Height : r.Height / 2f), e * 0.95f, sens > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0f);
		}

		private static void Tirs(SpriteBatch sb, float ppb, Func<float, float> sx, Func<float, float> sy, float temps)
		{
			Shots t = Jeu.G.Shots;
			if (t == null) return;
			int a = CombatDuPatron.Tir(0), b = CombatDuPatron.Tir(1), d = CombatDuPatron.Tir(2), ch = CombatDuPatron.Tir(3);
			for (int i = 0; i < t.Count; i++)
			{
				Shot s = t[i];
				int id = t.KindAt(s.Kind).Id;
				var ou = new Vector2(sx(s.Position.X), sy(s.Position.Y));
				if (id == a || id == b)
				{
					int q = (int)(ppb * 0.98f);
					var r = new Rectangle((int)ou.X - q / 2, (int)ou.Y - q / 2, q, q);
					Dessin.Plein(sb, r, new Color(14, 10, 28)); r.Inflate(-2, -2);
					Dessin.Plein(sb, r, id == a ? new Color(40, 204, 255) : new Color(236, 68, 255)); r.Inflate(-q / 4, -q / 4);
					Dessin.Plein(sb, r, id == a ? new Color(208, 252, 255) : new Color(255, 220, 255));
				}
				else if (id == d)
				{
					int w = (int)(ppb * 1.1f), h = (int)(ppb * 1.4f);
					var r = new Rectangle((int)ou.X - w / 2, (int)ou.Y - h / 2, w, h);
					Dessin.Plein(sb, r, new Color(14, 10, 28)); r.Inflate(-2, -2); Dessin.Plein(sb, r, new Color(36, 160, 214));
					Dessin.Plein(sb, new Rectangle(r.X + 3, r.Y + 4, r.Width - 6, r.Height - 10), Color.White);
					for (int q = 0; q < 3; q++) Dessin.Plein(sb, new Rectangle(r.X + 6, r.Y + 8 + q * 6, r.Width - 14 - q * 3, 2), new Color(150, 160, 190));
				}
				else
				{
					int type = id == ch ? 0 : id;
					Texture2D x;
					int cadres = 1;
					if (id == ch) { int it = ModContent.ItemType<ChapeauDePaille>(); Main.instance.LoadItem(it); x = TextureAssets.Item[it].Value; }
					else
					{
						if (type <= 0 || type >= TextureAssets.Projectile.Length) continue;
						Main.instance.LoadProjectile(type);
						x = TextureAssets.Projectile[type].Value;
						cadres = Math.Max(1, Main.projFrames[type]);
					}
					int hc = x.Height / cadres;
					float rot = MathF.Atan2(-s.Velocity.Y, -s.Velocity.X);
					if (x.Height > x.Width && cadres == 1) rot += MathF.PI / 2f;
					sb.Draw(x, ou, new Rectangle(0, hc * ((int)(temps * 10f) % cadres), x.Width, hc), Color.White, id == ch ? temps * 14f : rot, new Vector2(x.Width / 2f, hc / 2f), ppb / 16f * (id == ch ? 2.2f : 1f), SpriteEffects.None, 0f);
				}
			}
		}
	}
}
