using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ReLogic.Content;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerraVoxel.Core;

namespace Foueville
{
	// La première arrivée d'un personnage : la caméra survole le village, tourne autour de la fontaine et finit dans les yeux du joueur.
	public class Cinema : ModSystem
	{
		private delegate void OrigCamera(VoxelGame g, out Vector3 oeil, out Vector3 regard);
		private delegate void HookCamera(OrigCamera orig, VoxelGame g, out Vector3 oeil, out Vector3 regard);

		private const float Duree = 22f;
		private static float _t = -1f, _sortie;
		private static long _quand;
		private static bool _voulu, _cache;
		private static int _patience, _charge, _apres;
		private static VoxelGame.CameraMode _avant;
		private static Asset<Texture2D> _logo;
		public static bool EnCours => _t >= 0f;

		// Quatre plans séparés par un fondu. Chaque plan glisse d'une place à l'autre, sans détour : angle (en tours), distance, hauteur, hauteur regardée.
		private static readonly (float De, float A, float[] Debut, float[] Fin)[] Plans =
		{
			(0f, 6f, new[] { 0.56f, 38f, 19f, 7f }, new[] { 0.53f, 27f, 15f, 6.5f }),
			(6f, 11.4f, new[] { 0.34f, 47f, 27f, 3f }, new[] { 0.2f, 43f, 25f, 3f }),
			(11.4f, 16.4f, new[] { 0.86f, 13f, 8f, 5.5f }, new[] { 0.74f, 12f, 7f, 5.5f }),
			(16.4f, 22f, new[] { 0.5f, 19f, 9f, 5.5f }, new[] { 0.5f, 13f, 6.6f, 4.6f })
		};

		private static readonly (float De, float A, string Texte)[] Mots =
		{
			(6.7f, 11f, "Le village grandit à chaque boss battu"),
			(12.1f, 16f, "Crée ta faction et protège ton terrain"),
			(17f, 20.6f, "À toi de jouer, {0}")
		};

		public override void Load()
		{
			if (Main.dedServ) return;
			_logo = Mod.Assets.Request<Texture2D>("Images/logo");
			Protection.Brancher(typeof(VoxelGame), "PlaceCamera", (HookCamera)Placer, typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType());
			Main.OnPostDraw += Dessiner;
		}

		public override void Unload() => Main.OnPostDraw -= Dessiner;
		public override void OnWorldUnload() { Finir(false); _voulu = false; }

		public static void Demander() => (_voulu, _patience, _charge) = (true, 0, 0);

		private static Vector3 Centre => new(Etat.X + 0.5f, Etat.Sol + 1f, Etat.Z + 0.5f);
		private static bool Pres => Etat.Fonde && Jeu.Pret && Vector2.Distance(new(Jeu.Pos.X, Jeu.Pos.Z), new(Centre.X, Centre.Z)) < 30f;

		public static void Revoir()
		{
			if (!Pres) { Jeu.Dire("Va d'abord au village.", Jeu.Or); return; }
			Fenetres.Ouverte = Fenetres.Sorte.Rien;
			Demander();
		}

		private static bool Charge()
		{
			for (int dx = -48; dx <= 48; dx += 16)
				for (int dz = -48; dz <= 48; dz += 16)
					if (!Jeu.G.World.IsLoaded(Etat.X + dx, Etat.Z + dz)) return false;
			return true;
		}

		public override void PostUpdateInput()
		{
			if (Main.dedServ || Main.gameMenu) return;
			if (_apres > 0) { _apres--; Main.playerInventory = false; }
			if (EnCours)
			{
				Main.playerInventory = Main.drawingPlayerChat = Main.ingameOptionsWindow = false;
				Fenetres.Ouverte = Fenetres.Sorte.Rien;
				Saisie.Fermer();
				bool Presse(Keys k) => Main.keyState.IsKeyDown(k) && Main.oldKeyState.IsKeyUp(k);
				if (Main.LocalPlayer.dead || !Jeu.Pret || _t > 0.8f && (Presse(Keys.Space) || Presse(Keys.Enter) || Presse(Keys.Escape))) Finir(true);
				return;
			}
			if (!_voulu || !Jeu.Pret) return;
			if (!Pres || Main.LocalPlayer.dead || Jeu.BossPresent) { _charge = 0; return; } // arrivé ailleurs : ce sera en passant au village
			if (_charge == 0 && _patience < 480 && !Charge()) { _patience++; return; }
			if (++_charge < 75) return; // le temps que le décor finisse d'apparaître
			Commencer();
		}

		private static void Commencer()
		{
			VoxelGame g = Jeu.G;
			(_voulu, _t, _sortie, _quand, _cache, _avant) = (false, 0f, 0f, Stopwatch.GetTimestamp(), Main.hideUI, g.Camera);
			Main.hideUI = true;
			Vue(VoxelGame.CameraMode.Behind);
			Vector3 v = Centre - g.Player.Position;
			if (v.X * v.X + v.Z * v.Z > 1f) (g.Player.Yaw, g.Player.Pitch) = (MathF.Atan2(v.X, -v.Z), 0.08f);
		}

		private static void Vue(VoxelGame.CameraMode m) { if (Jeu.G is { } g) typeof(VoxelGame).GetProperty("Camera", Jeu.Tout)?.GetSetMethod(true)?.Invoke(g, new object[] { m }); }

		private static void Finir(bool vu)
		{
			if (vu) Main.LocalPlayer.GetModPlayer<CinemaJoueur>().Vu = true;
			if (!EnCours) return;
			Main.hideUI = _cache;
			Vue(_avant);
			(_t, _sortie, _apres) = (-1f, 1f, 12);
		}

		private static float Doux(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

		public static (Vector3 Oeil, Vector3 Regard) Chemin(float t)
		{
			int i = 0;
			while (i < Plans.Length - 1 && t >= Plans[i].A) i++;
			var p = Plans[i];
			float u = Math.Clamp((t - p.De) / (p.A - p.De), 0f, 1f);
			u = i == Plans.Length - 1 ? u * u * (3f - 2f * u) : u * 0.6f + 0.4f * MathF.Sin(u * MathF.PI / 2f); // la caméra ralentit en fin de plan, sans s'arrêter
			float V(int q) => MathHelper.Lerp(p.Debut[q], p.Fin[q], u);
			float a = V(0) * MathF.Tau, r = V(1);
			var o = new Vector3(MathF.Sin(a) * r, V(2), MathF.Cos(a) * r);
			return (o, Vector3.Normalize(new Vector3(0f, V(3), 0f) - o));
		}

		// Noir au début, et un court fondu à chaque changement de plan.
		private static float Noir(float t)
		{
			float n = 1f - Doux(0.2f, 1.6f, t);
			for (int i = 1; i < Plans.Length; i++) n = Math.Max(n, 1f - Doux(0f, 0.4f, Math.Abs(t - Plans[i].De)));
			return n;
		}

		private static void Placer(OrigCamera orig, VoxelGame g, out Vector3 oeil, out Vector3 regard)
		{
			orig(g, out oeil, out regard);
			if (!EnCours) return;
			long n = Stopwatch.GetTimestamp();
			_t += Math.Clamp((n - _quand) / (float)Stopwatch.Frequency, 0f, 0.1f);
			_quand = n;
			if (_t >= Duree) { Finir(true); orig(g, out oeil, out regard); return; }
			var (o, l) = Chemin(_t);
			o += Centre;
			float fin = Doux(19.2f, 21.8f, _t);
			oeil = Vector3.Lerp(o, g.Player.EyePosition, fin);
			regard = Vector3.Normalize(Vector3.Lerp(l, g.Player.LookDirection, fin));
			for (int i = 0; i < 12 && g.World.IsSolid((int)MathF.Floor(oeil.X), (int)MathF.Floor(oeil.Y), (int)MathF.Floor(oeil.Z)); i++) oeil.Y += 1f; // un arbre ou un toit sur le chemin
			if (fin > 0.9f && g.Camera != VoxelGame.CameraMode.FirstPerson) Vue(VoxelGame.CameraMode.FirstPerson);
		}

		private static void Dessiner(GameTime _)
		{
			if (Main.dedServ || Main.gameMenu || !Jeu.Pret) return;
			bool attend = _voulu && !EnCours && Pres && !Main.LocalPlayer.dead && !Jeu.BossPresent && !Main.LocalPlayer.GetModPlayer<CinemaJoueur>().Vu && _patience < 600;
			if (_sortie > 0f && !EnCours) _sortie = Math.Max(0f, _sortie - 0.045f);
			if (!EnCours && !attend && _sortie <= 0f) return;
			SpriteBatch sb = Main.spriteBatch;
			PlayerInput.SetZoom_UI();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			try
			{
				int l = Main.screenWidth + 2, h = Main.screenHeight + 2;
				if (attend) { Dessin.Plein(sb, new Rectangle(0, 0, l, h), Color.Black); return; }
				if (!EnCours) return;
				float noir = Noir(_t);
				if (noir > 0f) Dessin.Plein(sb, new Rectangle(0, 0, l, h), Color.Black * noir);
				// Les bandes noires du cinéma : le texte vit dans celle du bas, jamais sur l'image.
				int b = (int)(h * 0.125f * (1f - Doux(20.6f, Duree, _t)));
				Dessin.Plein(sb, new Rectangle(0, 0, l, b), Color.Black);
				Dessin.Plein(sb, new Rectangle(0, h - b, l, b + 2), Color.Black);
				float titre = Doux(1.8f, 2.8f, _t) * (1f - Doux(4.9f, 5.6f, _t));
				if (titre > 0f && _logo.Value is { } t)
				{
					int k = Math.Clamp(h / 420, 1, 4);
					sb.Draw(t, new Rectangle(l / 2 - t.Width * k / 2, b + (h - 2 * b) / 3 - t.Height * k / 2, t.Width * k, t.Height * k), Color.White * titre);
				}
				foreach (var (de, a, mot) in Mots)
				{
					float v = Doux(de, de + 0.6f, _t) * (1f - Doux(a - 0.6f, a, _t));
					if (v <= 0f) continue;
					string m = string.Format(mot, Main.LocalPlayer.name);
					float e = Math.Min(Math.Min(1.5f, b / 44f), (l - 60) / Math.Max(1f, Dessin.Large(m)));
					Dessin.Texte(sb, m, l / 2f, h - b / 2f - 14f * e, Color.White * v, e, 0.5f);
				}
				float aide = Doux(1.8f, 2.4f, _t) * (1f - Doux(5f, 5.6f, _t));
				if (aide > 0f) Dessin.Texte(sb, "Espace pour passer", l / 2f, h - b / 2f - 12f, new Color(150, 156, 180) * aide, 0.85f, 0.5f);
			}
			finally { sb.End(); PlayerInput.SetZoom_Unscaled(); }
		}
	}

	public class CinemaJoueur : ModPlayer
	{
		public bool Vu;
		public override void SaveData(TagCompound t) { if (Vu) t["cinema"] = true; }
		public override void LoadData(TagCompound t) => Vu = t.GetBool("cinema");
		public override void OnEnterWorld() { if (!Vu) Cinema.Demander(); }
	}
}
