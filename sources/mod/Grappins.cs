using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Grappins : le jeu collait une bande d'images plates, large d'un bloc, en travers de l'écran.
	// Ici une vraie chaîne à maillons fins et la griffe en volume, aux couleurs du grappin, pour soi et pour les autres joueurs.
	public class Grappins : ModSystem
	{
		private delegate int OrigChaine(LineScene s, Vector3 de, Vector3 a, int image, float large, float haut, float pas, float debut, Vector4 source, Color teinte, int maillons);
		private delegate bool OrigImage(LineRenderer l, int type, out Vector4 source, out float large, out float haut);
		private delegate bool HookImage(OrigImage orig, LineRenderer l, int type, out Vector4 source, out float large, out float haut);

		private static readonly List<(int Type, Vector3 Griffe, Vector3 Main)> _tendus = new();
		private static readonly Dictionary<int, (object Griffe, object[] Chaine)> _corps = new();
		private static readonly List<IDisposable> _aJeter = new();
		private const float Maillon = 0.17f;
		public static int Dessines;
		private static bool _panneJeux;

		public override void Load()
		{
			if (Main.dedServ) return;
			MethodInfo chaine = typeof(LineScene).GetMethod("AddChain", Jeu.Tout);
			MonoModHooks.Add(chaine, (Func<OrigChaine, LineScene, Vector3, Vector3, int, float, float, float, float, Vector4, Color, int, int>)((orig, s, de, a, image, l, h, pas, d, src, c, plus) =>
			{
				int t = image - 1048576;
				if (t <= 0 || t >= Main.projHook.Length || !Main.projHook[t]) return orig(s, de, a, image, l, h, pas, d, src, c, plus);
				_tendus.Add((t, de, a));
				return 0;
			}));
			Protection.Brancher(typeof(EntityRenderer), "DrawCart", (Action<Action<object, VoxelWorld, Vector3, Vector3>, object, VoxelWorld, Vector3, Vector3>)((orig, soi, w, oeil, diffuse) =>
			{
				orig(soi, w, oeil, diffuse);
				if (Toupies._dessiner != null)
					try { Golf.Peindre(w, oeil, (c, p, ou) => Toupies._dessiner.Invoke(soi, new[] { c, 0, p, Toupies._lumiere.Invoke(soi, new object[] { w, ShotMove.Yoyo, ou, diffuse, 0 }), (object)1f }));
						Fontaine.Peindre(w, oeil, (c, p, ou) => Toupies._dessiner.Invoke(soi, new[] { c, 0, p, Toupies._lumiere.Invoke(soi, new object[] { w, ShotMove.Yoyo, ou, diffuse, 0 }), (object)1f }));
						Vie.Peindre(w, oeil, (c, p, ou) => Toupies._dessiner.Invoke(soi, new[] { c, 0, p, Toupies._lumiere.Invoke(soi, new object[] { w, ShotMove.Yoyo, ou, diffuse, 0 }), (object)1f }), (c, p) => Toupies._dessiner.Invoke(soi, new[] { c, 0, p, (object)Vector3.One, (object)1f }));
						PatronDessin.Peindre(oeil, (c, i, p, l) => Toupies._dessiner.Invoke(soi, new[] { c, i, p, l, (object)1f }));
						CerfsVolants.Peindre(w, oeil, (c, p, ou) => Toupies._dessiner.Invoke(soi, new[] { c, 0, p, Toupies._lumiere.Invoke(soi, new object[] { w, ShotMove.Yoyo, ou, diffuse, 0 }), (object)1f })); }
					catch (Exception e) { if (!_panneJeux) Foueville.Moi.Logger.Warn("Golf ou cerf-volant : " + e); _panneJeux = true; }
				if (_tendus.Count > 0 && Toupies._dessiner != null)
					Dessiner(soi, w, oeil, diffuse, 400f, (c, i, p, l) => Toupies._dessiner.Invoke(soi, new[] { c, i, p, l, (object)1f }), (p, t) => (Vector3)Toupies._lumiere.Invoke(soi, new object[] { w, ShotMove.Yoyo, p, diffuse, t }));
			}), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3));
			Protection.Brancher(typeof(VoxelGame), "ProjectilePicture", (HookImage)((OrigImage orig, LineRenderer l, int type, out Vector4 source, out float large, out float haut) =>
			{
				bool ok = orig(l, type, out source, out large, out haut);
				if (type <= 0 || type >= Main.projHook.Length || !Main.projHook[type]) return ok;
				(large, haut) = (0f, 0f);
				return false;
			}), typeof(LineRenderer), typeof(int), typeof(Vector4).MakeByRefType(), typeof(float).MakeByRefType(), typeof(float).MakeByRefType());
		}

		public override void Unload()
		{
			var l = _aJeter.ToArray();
			_aJeter.Clear(); _corps.Clear(); Fontaine.Vider(); Vie.Vider(); Poigne.Vider(); _tendus.Clear();
			Main.QueueMainThreadAction(() => { foreach (IDisposable d in l) d.Dispose(); });
		}

		// Appelé une fois par image, au milieu des tirs (voir Toupies).
		internal static void Dessiner(object soi, VoxelWorld w, Vector3 oeil, Vector3 diffuse, float fin, Action<object, int, Matrix, Vector3> dessin, Func<Vector3, int, Vector3> lumiere)
		{
			if (_tendus.Count == 0) return;
			foreach (var (type, griffe, main) in _tendus)
			{
				Vector3 v = griffe - oeil, bout = main - griffe;
				float long_ = bout.Length();
				if (v.Length() > fin + 40f || long_ < 0.05f) continue;
				if (!_corps.TryGetValue(type, out var c)) c = _corps[type] = Fabriquer(type);
				if (c.Chaine == null) continue;
				Vector3 axe = bout / long_, cote = Vector3.Cross(axe, Math.Abs(axe.Y) > 0.95f ? Vector3.UnitX : Vector3.Up);
				cote.Normalize();
				Vector3 face = Vector3.Cross(cote, axe);
				Matrix M(Vector3 p) => new(cote.X, cote.Y, cote.Z, 0, axe.X, axe.Y, axe.Z, 0, face.X, face.Y, face.Z, 0, p.X, p.Y, p.Z, 1);
				Vector3 jour = lumiere(griffe, type);
				if (c.Griffe != null) dessin(c.Griffe, 0, M(v), jour);
				// La chaîne : des tronçons de 1, 2, 4... 64 maillons.
				int n = Math.Min(255 * 4, (int)((long_ - 0.35f) / Maillon));
				float fait = 0.35f;
				for (int k = 7; k >= 0 && n > 0; k--)
					while (n >= 1 << k)
					{
						dessin(c.Chaine[k], 0, M(v + axe * fait), jour);
						fait += Maillon * (1 << k);
						n -= 1 << k;
					}
				Dessines++;
			}
			_tendus.Clear();
		}

		private static (object, object[]) Fabriquer(int type)
		{
			try
			{
				Main.instance.LoadProjectile(type);
				Texture2D t = TextureAssets.Projectile[type].Value;
				int l = t.Width, h = t.Height / Math.Max(1, Main.projFrames[type]);
				var px = new Color[l * h];
				t.GetData(0, new Rectangle(0, 0, l, h), px, 0, px.Length);
				// Quatre teintes tirées de la griffe, de la plus claire à la plus sombre.
				Color[] tri = px.Where(p => p.A > 200).OrderByDescending(p => p.R * 3 + p.G * 6 + p.B).ToArray();
				if (tri.Length == 0) return default;
				Color T(float f) { Color q = tri[Math.Min(tri.Length - 1, (int)(tri.Length * f))]; return new Color(q.R, q.G, q.B, (byte)255); }
				var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
				pal.SetData(new[] { T(0.06f), T(0.3f), T(0.55f), T(0.8f) });
				_aJeter.Add(pal);
				var ch = new object[8];
				for (int k = 0; k < 8; k++) ch[k] = Corps(Chaine(1 << k), pal, 4, 1, Maillon * (1 << k));
				return (Corps(Griffe(px, l, h), t, t.Width, t.Height, 1.2f), ch);
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn($"Grappin {type} : {e.Message}"); return default; }
		}

		internal struct Quad { public Vector3 A, B, C, D, N; public float X, Y; }

		internal static void Boite(List<Quad> f, Vector3 c, Vector3 r, bool tourne, float tx)
		{
			Vector3 P(float x, float y, float z) { var v = c + new Vector3(x * r.X, y * r.Y, z * r.Z); return tourne ? new Vector3(v.Z, v.Y, -v.X) : v; }
			Vector3 N(Vector3 n) => tourne ? new Vector3(n.Z, n.Y, -n.X) : n;
			f.Add(new Quad { A = P(-1, 1, 1), B = P(1, 1, 1), C = P(1, -1, 1), D = P(-1, -1, 1), N = N(Vector3.UnitZ), X = tx, Y = 0.5f });
			f.Add(new Quad { A = P(1, 1, -1), B = P(-1, 1, -1), C = P(-1, -1, -1), D = P(1, -1, -1), N = N(-Vector3.UnitZ), X = tx + 1, Y = 0.5f });
			f.Add(new Quad { A = P(1, 1, 1), B = P(1, 1, -1), C = P(1, -1, -1), D = P(1, -1, 1), N = N(Vector3.UnitX), X = tx, Y = 0.5f });
			f.Add(new Quad { A = P(-1, 1, -1), B = P(-1, 1, 1), C = P(-1, -1, 1), D = P(-1, -1, -1), N = N(-Vector3.UnitX), X = tx + 1, Y = 0.5f });
		}

		// Un pavé plein d'une seule teinte, centré en c.
		internal static void Cube(List<Quad> f, Vector3 c, Vector3 r, float tx)
		{
			Vector3 P(float x, float y, float z) => c + new Vector3(x * r.X, y * r.Y, z * r.Z);
			void F(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 n) => f.Add(new Quad { A = a, B = b, C = d, D = e, N = n, X = tx, Y = 0.5f });
			F(P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1), P(-1, -1, 1), Vector3.UnitZ);
			F(P(1, 1, -1), P(-1, 1, -1), P(-1, -1, -1), P(1, -1, -1), -Vector3.UnitZ);
			F(P(1, 1, 1), P(1, 1, -1), P(1, -1, -1), P(1, -1, 1), Vector3.UnitX);
			F(P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), P(-1, -1, -1), -Vector3.UnitX);
			F(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.UnitY);
			F(P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1), -Vector3.UnitY);
		}

		private static List<Quad> Chaine(int n)
		{
			var f = new List<Quad>(n * 16);
			for (int i = 0; i < n; i++)
			{
				float y = (i + 0.5f) * Maillon; bool t = (i & 1) == 1; const float e = 0.018f, l = 0.05f, h = Maillon * 0.62f;
				Boite(f, new Vector3(l, y, 0), new Vector3(e, h, e), t, 0.5f);
				Boite(f, new Vector3(-l, y, 0), new Vector3(e, h, e), t, 0.5f);
				Boite(f, new Vector3(0, y + h, 0), new Vector3(l, e, e), t, 1.5f);
			}
			return f;
		}

		// La griffe : l'image du jeu taillée en volume, le crochet au bout, la chaîne derrière.
		internal static List<Quad> Griffe(Color[] px, int l, int h)
		{
			const float u = 0.052f; float ep = 2.2f * u;
			var f = new List<Quad>();
			bool Q(int x, int y) => x >= 0 && y >= 0 && x < l && y < h && px[x + y * l].A >= 96;
			for (int y = 0; y < h; y += 2)
				for (int x = 0; x < l; x += 2)
				{
					if (!Q(x, y)) continue;
					float a = (x - l * 0.5f) * u, b = a + 2 * u, bas = (y - 4) * u - 0.12f, haut = bas + 2 * u, cx = x + 0.5f, cy = y + 0.5f;
					void F(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 n) => f.Add(new Quad { A = p, B = q, C = r, D = s, N = n, X = cx, Y = cy });
					F(new(a, haut, ep), new(b, haut, ep), new(b, bas, ep), new(a, bas, ep), Vector3.UnitZ);
					F(new(b, haut, -ep), new(a, haut, -ep), new(a, bas, -ep), new(b, bas, -ep), -Vector3.UnitZ);
					if (!Q(x + 2, y)) F(new(b, haut, ep), new(b, haut, -ep), new(b, bas, -ep), new(b, bas, ep), Vector3.UnitX);
					if (!Q(x - 2, y)) F(new(a, haut, -ep), new(a, haut, ep), new(a, bas, ep), new(a, bas, -ep), -Vector3.UnitX);
					if (!Q(x, y + 2)) F(new(a, haut, -ep), new(b, haut, -ep), new(b, haut, ep), new(a, haut, ep), Vector3.UnitY);
					if (!Q(x, y - 2)) F(new(a, bas, ep), new(b, bas, ep), new(b, bas, -ep), new(a, bas, -ep), -Vector3.UnitY);
				}
			return f;
		}

		internal static object Corps(List<Quad> f, Texture2D t, int l, int h, float rayon)
		{
			var s = new VertexPositionColorTexture[f.Count * 4];
			for (int i = 0; i < f.Count; i++)
			{
				Quad q = f[i];
				float o = 0.8f + 0.2f * MathF.Max(q.N.Y, MathF.Abs(q.N.Z) * 0.8f);
				var k = new Color(o, o, o, 1f);
				var u = new Vector2(q.X / l, q.Y / h);
				(s[i * 4], s[i * 4 + 1], s[i * 4 + 2], s[i * 4 + 3]) = (new(q.A, k, u), new(q.B, k, u), new(q.C, k, u), new(q.D, k, u));
			}
			var b = new VertexBuffer(Main.instance.GraphicsDevice, VertexPositionColorTexture.VertexDeclaration, s.Length, BufferUsage.WriteOnly);
			b.SetData(s);
			_aJeter.Add(b);
			Type type = typeof(EntityRenderer).GetNestedType("BodyModel", BindingFlags.NonPublic);
			object c = Activator.CreateInstance(type, true);
			void Mettre(string n, object v) => type.GetField(n, Jeu.Tout).SetValue(c, v);
			Mettre("Vertices", b); Mettre("Texture", t); Mettre("First", new[] { 0 }); Mettre("Quads", new[] { f.Count }); Mettre("Height", new[] { rayon });
			Mettre("HalfWidth", rayon); Mettre("Reach", rayon * 1.3f); Mettre("Plan", (byte)5); Mettre("FrameWidth", l); Mettre("FrameHeight", h);
			return c;
		}
	}
}
