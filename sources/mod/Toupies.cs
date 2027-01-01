using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Yoyos : deux coques bombées autour d'un axe, taillées dans l'image du jeu, qui tournent vraiment au bout de la ficelle.
	public class Toupies : ModSystem
	{
		internal struct Face { public Vector3 A, B, C, D, N; public int X, Y; }

		private delegate void OrigTirs(object soi, Shots tirs, VoxelWorld w, Vector3 oeil, Vector3 main, Vector3 diffuse, float fin);
		private delegate float OrigVu(in Shot s, in ShotKind k);
		private delegate float HookVu(OrigVu orig, in Shot s, in ShotKind k);
		private static readonly Dictionary<int, object> _corps = new();
		private static readonly List<IDisposable> _aJeter = new();
		private static bool _cacher;
		internal static MethodInfo _dessiner, _lumiere;
		private static Type _type;
		public static int Dessinees;

		public override void Load()
		{
			if (Main.dedServ)
				return;
			_type = typeof(EntityRenderer).GetNestedType("BodyModel", BindingFlags.NonPublic);
			_dessiner = Jeu.Methode(typeof(EntityRenderer), "DrawBody", _type, typeof(int), typeof(Matrix), typeof(Vector3), typeof(float));
			_lumiere = Jeu.Methode(typeof(EntityRenderer), "ShotLight", typeof(VoxelWorld), typeof(ShotMove), typeof(Vector3), typeof(Vector3), typeof(int));
			Protection.Brancher(typeof(EntityRenderer), "DrawShots", (Action<OrigTirs, object, Shots, VoxelWorld, Vector3, Vector3, Vector3, float>)Tirs, typeof(Shots), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float));
			Protection.Brancher(typeof(Shots), "Shown", (HookVu)((OrigVu orig, in Shot s, in ShotKind k) => _cacher && k.Move == ShotMove.Yoyo ? 0f : orig(in s, in k)), typeof(Shot).MakeByRefType(), typeof(ShotKind).MakeByRefType());
		}

		public override void Unload()
		{
			var l = _aJeter.ToArray();
			_aJeter.Clear(); _corps.Clear();
			Main.QueueMainThreadAction(() => { foreach (IDisposable d in l) d.Dispose(); });
		}

		private static void Tirs(OrigTirs orig, object soi, Shots tirs, VoxelWorld w, Vector3 oeil, Vector3 main, Vector3 diffuse, float fin)
		{
			bool oui = Reglages.Moi.Sculptures;
			_cacher = oui; // la ficelle reste, l'image plate disparaît
			try { orig(soi, tirs, w, oeil, main, diffuse, fin); }
			finally { _cacher = false; }
			if (!oui)
				return;
			for (int i = 0; i < tirs.Count; i++)
			{
				Shot s = tirs[i];
				ShotKind k = tirs.KindAt(s.Kind);
				Vector3 v = s.Position - oeil;
				float loin = v.Length();
				if (k.Move != ShotMove.Yoyo || loin > fin || loin < 0.3f)
					continue;
				object c = Corps(k.Id);
				if (c == null)
					continue;
				// L'axe reste en travers de la ficelle, un peu tourné vers nous : on voit la face et la tranche.
				Vector3 ficelle = main - oeil - v, vers = -v / loin;
				ficelle = ficelle.LengthSquared() > 1e-4f ? Vector3.Normalize(ficelle) : Vector3.Up;
				Vector3 cote = Vector3.Cross(vers, Vector3.Up);
				cote = cote.LengthSquared() > 1e-4f ? Vector3.Normalize(cote) : Vector3.UnitX;
				Vector3 axe = Vector3.Normalize(vers * 0.72f + cote * 0.62f + Vector3.Up * 0.3f);
				Vector3 haut = Vector3.Up - axe * Vector3.Dot(Vector3.Up, axe);
				haut = haut.LengthSquared() > 1e-4f ? Vector3.Normalize(haut) : Vector3.UnitX;
				Vector3 droite = Vector3.Cross(haut, axe);
				Matrix p = Matrix.CreateRotationZ(s.Age * 21f) * Matrix.CreateScale(0.0625f) * new Matrix(droite.X, droite.Y, droite.Z, 0, haut.X, haut.Y, haut.Z, 0, axe.X, axe.Y, axe.Z, 0, v.X, v.Y, v.Z, 1);
				var couleur = (Vector3)_lumiere.Invoke(soi, new object[] { w, k.Move, s.Position, diffuse, k.Id });
				_dessiner.Invoke(soi, new[] { c, 0, p, couleur, (object)1f });
				Dessinees++;
			}
		}

		private static object Corps(int type)
		{
			if (_corps.TryGetValue(type, out object c))
				return c;
			_corps[type] = null;
			try
			{
				Main.instance.LoadProjectile(type);
				Texture2D t = TextureAssets.Projectile[type].Value;
				int l = t.Width, h = t.Height / Math.Max(1, Main.projFrames[type]);
				var px = new Color[l * h];
				t.GetData(0, new Rectangle(0, 0, l, h), px, 0, px.Length);
				List<Face> f = Tailler(px, l, h, true);
				if (f.Count == 0)
					return null;
				var s = new VertexPositionColorTexture[f.Count * 4];
				float rayon = 1f;
				for (int i = 0; i < f.Count; i++)
				{
					Face q = f[i];
					float o = MathF.Abs(q.N.Z) > 0.5f ? 1f : 0.78f + 0.1f * q.N.Y;
					var k = new Color(o, o, o, 1f);
					var u = new Vector2((q.X + 0.5f) / t.Width, (q.Y + 0.5f) / t.Height);
					(s[i * 4], s[i * 4 + 1], s[i * 4 + 2], s[i * 4 + 3]) = (new(q.A, k, u), new(q.B, k, u), new(q.C, k, u), new(q.D, k, u));
					rayon = Math.Max(rayon, q.A.Length());
				}
				var b = new VertexBuffer(Main.instance.GraphicsDevice, VertexPositionColorTexture.VertexDeclaration, s.Length, BufferUsage.WriteOnly);
				b.SetData(s);
				_aJeter.Add(b);
				c = Activator.CreateInstance(_type, true);
				void Mettre(string n, object v) => _type.GetField(n, Jeu.Tout).SetValue(c, v);
				Mettre("Vertices", b); Mettre("Texture", t); Mettre("First", new[] { 0 }); Mettre("Quads", new[] { f.Count }); Mettre("Height", new[] { rayon * 2f });
				Mettre("HalfWidth", rayon); Mettre("Reach", rayon * 1.3f); Mettre("Plan", (byte)5); Mettre("FrameWidth", l); Mettre("FrameHeight", h);
				return _corps[type] = c;
			}
			catch (Exception e)
			{
				Foueville.Moi.Logger.Warn($"Yoyo {type} laissé plat : {e.Message}");
				return null;
			}
		}

		// Taille les deux coques dans une image : plus on est près du centre, plus c'est bombé.
		internal static List<Face> Tailler(Color[] px, int l, int h, bool dedans)
		{
			int x0 = l, x1 = -1, y0 = h, y1 = -1;
			bool Plein(int x, int y) => x >= 0 && y >= 0 && x < l && y < h && px[x + y * l].A >= 96;
			for (int y = 0; y < h; y++)
				for (int x = 0; x < l; x++)
					if (Plein(x, y)) (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
			var f = new List<Face>();
			if (x1 < 0)
				return f;
			float cx = (x0 + x1 + 1) * 0.5f, cy = (y0 + y1 + 1) * 0.5f, r = Math.Max(x1 - x0 + 1, y1 - y0 + 1) * 0.5f, creux = Math.Max(0.6f, r * 0.11f), gros = r * 0.36f;
			float Loin(int x, int y) => MathF.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) / r;
			float Bombe(int x, int y) => Plein(x, y) ? creux + r * 0.14f + MathF.Round(gros * MathF.Sqrt(Math.Max(0f, 1f - Loin(x, y) * Loin(x, y))) * 2f) * 0.5f : 0f;
			bool Axe(int x, int y) => Plein(x, y) && Loin(x, y) < 0.34f;
			for (int y = y0; y <= y1; y++)
				for (int x = x0; x <= x1; x++)
				{
					if (!Plein(x, y))
						continue;
					float a = x - cx, b = a + 1f, haut = cy - y, bas = haut - 1f, e = Bombe(x, y);
					void Mur(int dx, int dy, float z0, float z1)
					{
						Vector3 n = new(dx, -dy, 0f);
						Vector3 p = dx > 0 ? new(b, haut, 0) : dx < 0 ? new(a, bas, 0) : dy < 0 ? new(a, haut, 0) : new(b, bas, 0);
						Vector3 q = dx > 0 ? new(b, bas, 0) : dx < 0 ? new(a, haut, 0) : dy < 0 ? new(b, haut, 0) : new(a, bas, 0);
						Vector3 u = Vector3.UnitZ * z0, v = Vector3.UnitZ * z1;
						f.Add(new Face { A = p + u, B = p + v, C = q + v, D = q + u, N = n, X = x, Y = y });
					}
					foreach (int s in new[] { 1, -1 })
					{
						float z = s * e;
						f.Add(s > 0 ? new Face { A = new(a, haut, z), B = new(b, haut, z), C = new(b, bas, z), D = new(a, bas, z), N = Vector3.UnitZ, X = x, Y = y }
							: new Face { A = new(b, haut, z), B = new(a, haut, z), C = new(a, bas, z), D = new(b, bas, z), N = -Vector3.UnitZ, X = x, Y = y });
						if (dedans && !Axe(x, y))
						{
							z = s * creux;
							f.Add(s < 0 ? new Face { A = new(a, haut, z), B = new(b, haut, z), C = new(b, bas, z), D = new(a, bas, z), N = Vector3.UnitZ, X = x, Y = y }
								: new Face { A = new(b, haut, z), B = new(a, haut, z), C = new(a, bas, z), D = new(b, bas, z), N = -Vector3.UnitZ, X = x, Y = y });
						}
						foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
						{
							float autre = Bombe(x + dx, y + dy), depuis = Math.Max(creux, autre);
							if (e > depuis + 0.01f)
								if (s > 0) Mur(dx, dy, depuis, e); else Mur(dx, dy, -e, -depuis);
						}
					}
					if (Axe(x, y))
						foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
							if (!Axe(x + dx, y + dy)) Mur(dx, dy, -creux, creux);
				}
			return f;
		}

		// Le même yoyo, pour la main du joueur.
		internal static HeldMesh EnMain(Color[] px, int l, int h)
		{
			List<Face> f = Tailler(px, l, h, false);
			var faces = new ModelFace[f.Count];
			Matrix t = Matrix.CreateRotationY(0.55f);
			for (int i = 0; i < faces.Length; i++)
			{
				Face q = f[i];
				ModelFace m = default;
				Vector3 T(Vector3 v) => Vector3.Transform(v, t);
				(m.A, m.B, m.C, m.D, m.Normal) = (T(q.A), T(q.B), T(q.C), T(q.D), T(q.N));
				(m.UvA, m.UvB, m.UvC, m.UvD) = (new(q.X, q.Y), new(q.X, q.Y + 1), new(q.X + 1, q.Y + 1), new(q.X + 1, q.Y));
				faces[i] = m;
			}
			HeldMesh r = ItemSculpt.Placed(new BoxModel { Name = "yoyo", Picture = px, PictureWide = l, PictureTall = h, Faces = faces, Min = new(-l), Max = new(l) }, l, h);
			// Un yoyo tient dans la main : l'image du jeu, elle, est dessinée aussi grande qu'une épée.
			for (int i = 0; i < r.Corners.Length; i++)
				r.Corners[i] *= 0.5f;
			return r;
		}
	}
}
