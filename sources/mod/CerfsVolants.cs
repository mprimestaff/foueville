using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using TerraVoxel.World;

namespace Foueville
{
	// Les cerfs-volants : un clic pour lancer, un clic pour ramener. Ils suivent le vent et les autres joueurs les voient.
	// Seul « qui vole, et avec quoi » passe par le réseau : chaque PC calcule le vol lui-même.
	public static class CerfsVolants
	{
		public static readonly int[] Rares = { ItemID.KiteWyvern, ItemID.KiteBoneSerpent, ItemID.KiteWorldFeeder, ItemID.KiteBunny, ItemID.KitePigron, ItemID.KiteManEater, ItemID.KiteJellyfishBlue, ItemID.KiteJellyfishPink, ItemID.KiteShark, ItemID.KiteSandShark,
			ItemID.KiteBunnyCorrupt, ItemID.KiteBunnyCrimson, ItemID.KiteGoldfish, ItemID.KiteAngryTrapper, ItemID.KiteKoi, ItemID.KiteCrawltipede, ItemID.KiteSpectrum, ItemID.KiteWanderingEye, ItemID.KiteUnicorn };
		public static bool Est(int t) => t > 0 && t < ItemID.Sets.IsAKite.Length && ItemID.Sets.IsAKite[t];

		private class Vol { public int Type, Vieux; public Vector3 P, V; public bool Place; public readonly Vector3[] Queue = new Vector3[9]; }
		private static readonly Dictionary<int, Vol> _vols = new();
		private static int _tic;

		public static void Vider() => _vols.Clear();

		public static void Avancer(int enMain, bool clic)
		{
			_tic++;
			int moi = Main.myPlayer;
			bool vole = _vols.TryGetValue(moi, out Vol mien);
			if (vole && mien.Type != enMain) { Ramener(); vole = false; }
			if (clic && Est(enMain))
			{
				if (vole) { Ramener(); SoundEngine.PlaySound(SoundID.Item1); }
				else
				{
					_vols[moi] = new Vol { Type = enMain };
					SoundEngine.PlaySound(SoundID.Item1);
					Ecran.Annoncer("Clique encore pour ramener le cerf-volant");
					Envoyer(enMain);
				}
			}
			else if (vole && _tic % 120 == 0) Envoyer(enMain);
			foreach (var (j, v) in _vols.ToList())
			{
				if (j != moi && (++v.Vieux > 300 || !Main.player[j].active)) { _vols.Remove(j); continue; }
				if (Main_(j) is { } m) Voler(Jeu.G.World, v, m, _tic / 60f + j * 1.7f);
			}
		}

		private static Vector3? Main_(int j)
		{
			if (j == Main.myPlayer)
			{
				Vector3 d = Jeu.G.Player.LookDirection, cote = Vector3.Cross(d, Vector3.Up);
				if (cote.LengthSquared() > 1e-4f) cote.Normalize();
				return Jeu.G.Player.EyePosition + d * 0.9f + cote * 0.55f - Vector3.Up * 0.45f;
			}
			return Jeu.PosDe(j) is { } p ? p + Vector3.Up * 1.7f : null;
		}

		private static void Voler(VoxelWorld w, Vol v, Vector3 main, float t)
		{
			float vent = Math.Clamp(Math.Abs(Main.windSpeedCurrent), 0.15f, 1f), sens = Main.windSpeedCurrent < 0f ? MathF.PI : 0f, a = sens + 0.5f + MathF.Sin(t * 0.13f) * 0.35f;
			var d = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
			float loin = 6f + vent * 9f, haut = 8f + vent * 7f;
			Vector3 but = main + d * loin + Vector3.Up * haut;
			but += Vector3.Cross(d, Vector3.Up) * MathF.Sin(t * 0.9f) * (1f + vent * 1.6f) + Vector3.Up * MathF.Sin(t * 1.35f + 1f) * (0.5f + vent);
			if (!v.Place) { (v.P, v.Place) = (main + Vector3.Up * 0.5f, true); for (int i = 0; i < v.Queue.Length; i++) v.Queue[i] = v.P; }
			// Un plafond ou un mur : le fil s'arrête avant.
			Vector3 f = but - main;
			float l = f.Length();
			for (float s = 1f; s < l; s += 0.5f)
			{
				Vector3 q = main + f * (s / l);
				if (w.IsSolid((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z))) { but = main + f * (Math.Max(0.6f, s - 1f) / l); break; }
			}
			v.V = Vector3.Lerp(v.V, (but - v.P) * 1.6f, 0.06f);
			if (v.V.Length() > 22f) v.V *= 22f / v.V.Length();
			v.P += v.V / 60f;
			if (Vector3.DistanceSquared(v.P, main) > 60f * 60f) v.Place = false; // téléporté
			Vector3 avant = v.P;
			for (int i = 0; i < v.Queue.Length; i++) // la queue traîne derrière, poussée par le vent
			{
				v.Queue[i] += d * (0.03f + vent * 0.05f) - Vector3.Up * 0.035f + Vector3.Cross(d, Vector3.Up) * MathF.Sin(t * 4f - i * 0.8f) * 0.014f;
				Vector3 e = v.Queue[i] - avant;
				float n = e.Length();
				v.Queue[i] = avant + (n > 1e-3f ? e / n : d) * (i == 0 ? 0.75f : 0.34f);
				avant = v.Queue[i];
			}
		}

		// ---- Réseau ----

		private static void Ramener() { _vols.Remove(Main.myPlayer); Envoyer(0); }

		private static void Envoyer(int type)
		{
			if (Main.netMode != NetmodeID.MultiplayerClient) return;
			var p = Foueville.Moi.GetPacket();
			p.Write((byte)20); p.Write((short)type); p.Send();
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			if (Main.netMode == NetmodeID.Server)
			{
				short t = r.ReadInt16();
				if (t != 0 && !Est(t)) return;
				var p = Foueville.Moi.GetPacket();
				p.Write((byte)20); p.Write((byte)de); p.Write(t); p.Send(-1, de);
				return;
			}
			int qui = r.ReadByte(), type = r.ReadInt16();
			if (qui == Main.myPlayer) return;
			if (type == 0) _vols.Remove(qui);
			else if (_vols.TryGetValue(qui, out Vol v) && v.Type == type) v.Vieux = 0;
			else if (Est(type)) _vols[qui] = new Vol { Type = type };
		}

		// ---- Dessin ----

		private static readonly Dictionary<int, (object Corps, object Noeud)> _corps = new();
		private static object _fil;

		private static (object, object) Corps(int type)
		{
			if (_corps.TryGetValue(type, out var c)) return c;
			Main.instance.LoadItem(type);
			Texture2D t = TextureAssets.Item[type].Value;
			var px = new Color[t.Width * t.Height];
			t.GetData(px);
			var f = Tailler(px, t.Width, t.Height);
			Color vif = px.Where(p => p.A > 200).OrderByDescending(p => Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) + p.G * 0.3f).DefaultIfEmpty(Color.White).First();
			var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
			pal.SetData(new[] { vif, Color.Lerp(vif, Color.White, 0.45f), Color.White, new Color(200, 200, 205) });
			var n = new List<Grappins.Quad>();
			Grappins.Cube(n, new Vector3(-0.13f, 0, 0), new Vector3(0.1f, 0.06f, 0.03f), 0.5f);
			Grappins.Cube(n, new Vector3(0.13f, 0, 0), new Vector3(0.1f, 0.06f, 0.03f), 0.5f);
			Grappins.Cube(n, Vector3.Zero, new Vector3(0.05f, 0.05f, 0.05f), 1.5f);
			return _corps[type] = (Grappins.Corps(f, t, t.Width, t.Height, 3f), Grappins.Corps(n, pal, 4, 1, 1f));
		}

		// L'image de l'objet en volume, bombée au milieu comme une toile gonflée par le vent.
		internal static List<Grappins.Quad> Tailler(Color[] px, int l, int h)
		{
			float u = 2.3f / Math.Max(l, h);
			var f = new List<Grappins.Quad>();
			bool Q(int x, int y) => x >= 0 && y >= 0 && x < l && y < h && px[x + y * l].A >= 96;
			float Z(int x, int y) { float a = (x + 1) / (l * 0.5f) - 1f, b = (y + 1) / (h * 0.5f) - 1f; return 0.24f * MathF.Max(0f, 1f - a * a * 0.8f - b * b * 0.8f); }
			for (int y = 0; y < h; y += 2)
				for (int x = 0; x < l; x += 2)
				{
					if (!Q(x, y)) continue;
					float a = (x - l * 0.5f) * u, b = a + 2 * u, haut = (h * 0.5f - y) * u, bas = haut - 2 * u, cx = x + 0.5f, cy = y + 0.5f, av = 0.06f + Z(x, y), ar = av - 0.12f;
					void F(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 n) => f.Add(new Grappins.Quad { A = p, B = q, C = r, D = s, N = n, X = cx, Y = cy });
					F(new(a, haut, av), new(b, haut, av), new(b, bas, av), new(a, bas, av), Vector3.UnitZ);
					F(new(b, haut, ar), new(a, haut, ar), new(a, bas, ar), new(b, bas, ar), -Vector3.UnitZ);
					void Cote(int dx, int dy)
					{
						bool la = Q(x + dx, y + dy);
						float z1 = la ? 0.06f + Z(x + dx, y + dy) : ar, z2 = la ? z1 - 0.12f : av;
						// Le bord, ou la marche entre deux bombés : devant et derrière.
						foreach (var (p, q) in la ? new[] { (z1, av), (ar, z2) } : new[] { (ar, av) })
						{
							if (q - p < 0.004f) continue;
							if (dx > 0) F(new(b, haut, q), new(b, haut, p), new(b, bas, p), new(b, bas, q), Vector3.UnitX);
							if (dx < 0) F(new(a, haut, p), new(a, haut, q), new(a, bas, q), new(a, bas, p), -Vector3.UnitX);
							if (dy < 0) F(new(a, haut, p), new(b, haut, p), new(b, haut, q), new(a, haut, q), Vector3.UnitY);
							if (dy > 0) F(new(a, bas, q), new(b, bas, q), new(b, bas, p), new(a, bas, p), -Vector3.UnitY);
						}
					}
					Cote(1, 0); Cote(-1, 0); Cote(0, -1); Cote(0, 1);
				}
			return f;
		}

		private static Matrix Repere(Vector3 x, Vector3 y, Vector3 z, Vector3 p) => new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, p.X, p.Y, p.Z, 1);

		private static Matrix Segment(Vector3 a, Vector3 b)
		{
			Vector3 v = b - a;
			float l = Math.Max(0.001f, v.Length());
			v /= l;
			Vector3 c = Vector3.Normalize(Vector3.Cross(v, Math.Abs(v.Y) > 0.95f ? Vector3.UnitX : Vector3.Up));
			return Matrix.CreateScale(1f, l, 1f) * Repere(c, v, Vector3.Cross(c, v), a);
		}

		public static void Peindre(VoxelWorld w, Vector3 oeil, Action<object, Matrix, Vector3> dessin)
		{
			if (_vols.Count == 0) return;
			if (_fil == null)
			{
				var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
				pal.SetData(new[] { new Color(236, 232, 220), new Color(236, 232, 220), new Color(210, 204, 190), new Color(210, 204, 190) });
				var q = new List<Grappins.Quad>();
				Grappins.Cube(q, new Vector3(0, 0.5f, 0), new Vector3(0.014f, 0.5f, 0.014f), 0.5f);
				_fil = Grappins.Corps(q, pal, 4, 1, 1f);
			}
			foreach (var (j, v) in _vols)
			{
				if (!v.Place || Main_(j) is not { } main || Vector3.DistanceSquared(v.P, oeil) > 160f * 160f) continue;
				var (corps, noeud) = Corps(v.Type);
				// La toile fait face à celui qui la tient, un peu penchée, et s'incline quand elle glisse de côté.
				Vector3 z = Vector3.Normalize(main - v.P + Vector3.Up * 4f), x = Vector3.Cross(Vector3.Up, z);
				x = x.LengthSquared() > 1e-4f ? Vector3.Normalize(x) : Vector3.UnitX;
				Vector3 y = Vector3.Cross(z, x);
				float penche = Math.Clamp(-Vector3.Dot(v.V, x) * 0.12f, -0.6f, 0.6f);
				dessin(corps, Matrix.CreateRotationZ(penche) * Repere(x, y, z, v.P - oeil), v.P);
				const int n = 10;
				Vector3 avant = main;
				for (int i = 1; i <= n; i++) // le fil pend un peu
				{
					float s = i / (float)n;
					Vector3 p = Vector3.Lerp(main, v.P, s) - Vector3.Up * MathF.Sin(s * MathF.PI) * 1.3f;
					dessin(_fil, Segment(avant - oeil, p - oeil), v.P);
					avant = p;
				}
				avant = v.P - y * 0.7f;
				for (int i = 0; i < v.Queue.Length; i++)
				{
					dessin(_fil, Segment(avant - oeil, v.Queue[i] - oeil), v.P);
					if (i % 2 == 1) dessin(noeud, Repere(x, y, z, v.Queue[i] - oeil), v.P);
					avant = v.Queue[i];
				}
			}
		}
	}
}
