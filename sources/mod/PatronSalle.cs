using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Physics;

namespace Foueville
{
	// Le décor du siège : les néons de la tour, ton logo géant au sol, et pendant le combat un ciel de nuit avec sa ville et son soleil.
	public class PatronSalle : ModSystem
	{
		private static object _logoSol, _logoMur, _tour, _ville;
		private static readonly object[] _ciels = new object[3];
		private static byte[] _logo;
		internal static float _ouvert;

		public override void Load() { if (Mod.FileExists("Modeles/logo.bin")) _logo = Mod.GetFileBytes("Modeles/logo.bin"); }
		public override void Unload() { _logoSol = _logoMur = _tour = _ville = null; Array.Clear(_ciels); _logo = null; }

		private static readonly Color Cyan = new(55, 213, 252), Rose = new(226, 84, 251);

		// Le vrai logo : des rectangles, large de « l » blocs. À plat : on le lit en regardant vers le soleil.
		internal static List<Grappins.Quad> Logo(byte[] o, float l, bool mur)
		{
			var f = new List<Grappins.Quad>();
			float e = l / o[0], h = o[1] * e;
			for (int i = 2; i + 4 < o.Length; i += 5)
			{
				float x0 = o[i] * e - l / 2f, y0 = h / 2f - o[i + 1] * e, x1 = x0 + o[i + 2] * e, y1 = y0 - o[i + 3] * e, t = o[i + 4] == 0 ? 0.25f : 0.75f;
				if (!mur) f.Add(new Grappins.Quad { A = new(-x0, 0f, y0), B = new(-x1, 0f, y0), C = new(-x1, 0f, y1), D = new(-x0, 0f, y1), N = Vector3.Up, X = t, Y = 0.5f });
				else Grappins.Cube(f, new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, 0f), new Vector3((x1 - x0) / 2f, (y0 - y1) / 2f, 0.25f), t);
			}
			return f;
		}

		private static void Barre(List<Grappins.Quad> f, Vector3 a, Vector3 b, float e, float teinte)
		{
			Vector3 x = Vector3.Normalize(b - a), y = MathF.Abs(x.Y) > 0.9f ? Vector3.UnitX : Vector3.Up, z = Vector3.Normalize(Vector3.Cross(x, y)), m = (a + b) * 0.5f;
			y = Vector3.Cross(z, x);
			float l = (b - a).Length() * 0.5f;
			void Face(Vector3 o, Vector3 u, Vector3 v) => f.Add(new Grappins.Quad { A = m + o - u - v, B = m + o + u - v, C = m + o + u + v, D = m + o - u + v, N = Vector3.Up, X = teinte, Y = 0.5f });
			Face(z * e, x * l, y * e); Face(-z * e, x * l, -y * e); Face(y * e, x * l, -z * e); Face(-y * e, x * l, z * e);
		}

		private static void Anneau(List<Grappins.Quad> f, float r, float y, float e, float teinte, int n = 48)
		{
			for (int i = 0; i < n; i++)
			{
				float a = i * MathF.Tau / n, b = (i + 1) * MathF.Tau / n;
				Barre(f, new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r), new Vector3(MathF.Cos(b) * r, y, MathF.Sin(b) * r), e, teinte);
			}
		}

		// Les lignes de néon de la tour, allumées quand le Seigneur de la Lune est tombé.
		internal static List<Grappins.Quad> Tour()
		{
			var f = new List<Grappins.Quad>();
			Anneau(f, 37.9f, 0.1f, 0.16f, 0.25f, 64); Anneau(f, 37.9f, -1.4f, 0.1f, 0.75f, 64);
			Anneau(f, 20.9f, -11f, 0.14f, 0.75f, 40); Anneau(f, 20.9f, -34f, 0.14f, 0.25f, 40); Anneau(f, 20.9f, -22.5f, 0.08f, 0.25f, 40);
			for (int i = 0; i < 12; i++)
			{
				float a = (i + 0.5f) * MathF.Tau / 12f;
				Vector3 P(float r, float y) => new(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
				Barre(f, P(36f, -2.2f), P(21f, -10.8f), 0.09f, 0.25f); Barre(f, P(20.9f, -11f), P(20.9f, -34f), 0.07f, i % 2 == 0 ? 0.25f : 0.75f); Barre(f, P(20.8f, -34f), P(2.4f, -47f), 0.08f, 0.75f);
				Grappins.Cube(f, P(36.9f, 2.1f), new Vector3(0.22f, 0.9f, 0.22f), i % 2 == 0 ? 0.25f : 0.75f);
			}
			return f;
		}

		private const float R = 92f;
		private static float T(int i) => (i + 0.5f) / 8f;

		// Le ciel : une grande coupole dégradée, des étoiles, et un soleil rayé derrière la ville.
		internal static List<Grappins.Quad> Ciel()
		{
			var f = new List<Grappins.Quad>();
			const int n = 40, m = 18;
			Vector3 P(float a, float e, float r) => new(MathF.Cos(a) * MathF.Cos(e) * r, MathF.Sin(e) * r, MathF.Sin(a) * MathF.Cos(e) * r);
			void Dedans(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) // face tournée vers le centre, quel que soit l'ordre donné
			{
				Vector3 no = Vector3.Cross(c - a, b - a);
				if (no.LengthSquared() < 1e-6f) no = Vector3.Cross(d - a, b - a);
				if (Vector3.Dot(no, a + c) > 0f) (a, b, c, d) = (b, a, d, c);
				f.Add(new Grappins.Quad { A = a, B = b, C = c, D = d, N = Vector3.Up, X = t, Y = 0.5f });
			}
			for (int i = 0; i < n; i++)
				for (int j = 0; j < m; j++)
				{
					float a = i * MathF.Tau / n, b = (i + 1) * MathF.Tau / n, e0 = MathHelper.Lerp(-MathF.PI / 2f, MathF.PI / 2f, j / (float)m), e1 = MathHelper.Lerp(-MathF.PI / 2f, MathF.PI / 2f, (j + 1f) / m), h = (e0 + e1) / 2f;
					int t = h < -0.16f ? 5 : h < 0.02f ? 0 : h < 0.2f ? 1 : h < 0.42f ? 2 : h < 0.72f ? 3 : 4;
					Dedans(P(a, e0, R), P(b, e0, R), P(b, e1, R), P(a, e1, R), T(t));
				}
			var g = new Random(11);
			for (int i = 0; i < 260; i++)
			{
				float a = (float)g.NextDouble() * MathF.Tau, e = MathF.Asin(0.16f + 0.82f * (float)g.NextDouble()), s = 0.0016f + 0.0022f * (float)g.NextDouble();
				Dedans(P(a - s / MathF.Cos(e), e - s, R - 1f), P(a + s / MathF.Cos(e), e - s, R - 1f), P(a + s / MathF.Cos(e), e + s, R - 1f), P(a - s / MathF.Cos(e), e + s, R - 1f), T(6));
			}
			// Le soleil, du côté +Z, coupé de bandes de plus en plus larges vers le bas.
			const float rs = 27f, ys = 15f;
			for (float y = -rs; y < rs; y += 1f)
			{
				float bas = (rs - y) / (2f * rs);
				if (y < rs * 0.35f && ((y + rs) % 6f) < 3.6f * bas) continue;
				float w = MathF.Sqrt(MathF.Max(0f, rs * rs - (y + 0.5f) * (y + 0.5f)));
				Dedans(new(-w, ys + y, R - 7f), new(w, ys + y, R - 7f), new(w, ys + y + 1.02f, R - 7f), new(-w, ys + y + 1.02f, R - 7f), T(y > 4f ? 6 : 7));
			}
			return f;
		}

		// La ville en contrebas : des immeubles aux fenêtres allumées, et la grille de néon de la plaine.
		internal static List<Grappins.Quad> Ville()
		{
			var f = new List<Grappins.Quad>();
			var g = new Random(5);
			const float bas = -34f;
			for (int k = -84; k <= 84; k += 7) { float w = MathF.Sqrt(MathF.Max(0f, 86f * 86f - k * k)); Barre(f, new(-w, bas, k), new(w, bas, k), 0.09f, 0.375f); Barre(f, new(k, bas, -w), new(k, bas, w), 0.09f, 0.375f); }
			for (int i = 0; i < 74; i++)
			{
				float a = i * MathF.Tau / 74f + (float)g.NextDouble() * 0.05f, r = 62f + 18f * (float)g.NextDouble(), l = 2.2f + 2.6f * (float)g.NextDouble(), p = 2.2f + 2.2f * (float)g.NextDouble();
				float face = MathF.Abs(MathHelper.WrapAngle(a - MathF.PI / 2f)), h = (face < 0.42f ? 22f : 30f) + 30f * (float)g.NextDouble() * (face < 0.42f ? 0.5f : 1f);
				var c = new Vector3(MathF.Cos(a) * r, bas + h / 2f, MathF.Sin(a) * r);
				Grappins.Cube(f, c, new Vector3(l, h / 2f, p), 0.125f);
				// Les fenêtres, sur les deux faces tournées vers la salle.
				for (float y = bas + h * 0.35f; y < bas + h - 1f; y += 1.7f)
					for (float q = -0.72f; q < 0.8f; q += 0.36f)
					{
						if (g.NextDouble() < 0.42) continue;
						float t = g.NextDouble() < 0.72 ? 0.625f : 0.875f;
						if (MathF.Abs(c.X) > MathF.Abs(c.Z)) { float x = c.X - MathF.Sign(c.X) * (l + 0.06f); Plaque(f, new(x, y, c.Z + q * p), new(0f, 0f, p * 0.12f), 0.45f, new(-MathF.Sign(c.X), 0f, 0f), t); }
						else { float z = c.Z - MathF.Sign(c.Z) * (p + 0.06f); Plaque(f, new(c.X + q * l, y, z), new(l * 0.12f, 0f, 0f), 0.45f, new(0f, 0f, -MathF.Sign(c.Z)), t); }
					}
				if (i % 5 == 0) Barre(f, c + Vector3.Up * h / 2f, c + Vector3.Up * (h / 2f + 6f), 0.12f, 0.875f);
			}
			return f;
		}

		private static void Plaque(List<Grappins.Quad> f, Vector3 c, Vector3 u, float h, Vector3 n, float t)
		{
			Vector3 v = Vector3.Up * h, a = c - u - v, b = c - u + v, d = c + u + v, e = c + u - v;
			if (Vector3.Dot(Vector3.Cross(d - a, b - a), n) < 0f) (b, e) = (e, b);
			f.Add(new Grappins.Quad { A = a, B = b, C = d, D = e, N = Vector3.Up, X = t, Y = 0.5f });
		}

		internal static object LeCiel(int k) => _ciels[k] ??= Vie.Corps(Ciel(), 96f, k switch
		{
			0 => new Color[] { new(96, 36, 150), new(58, 26, 116), new(34, 18, 82), new(18, 12, 52), new(9, 7, 30), new(10, 8, 30), new(255, 214, 255), new(236, 68, 255) },
			1 => new Color[] { new(214, 40, 150), new(134, 24, 124), new(72, 16, 92), new(34, 10, 58), new(14, 6, 32), new(22, 6, 34), new(210, 250, 255), new(40, 204, 255) },
			_ => new Color[] { new(255, 104, 40), new(196, 44, 52), new(112, 20, 56), new(50, 10, 40), new(20, 5, 22), new(34, 6, 18), new(255, 240, 180), new(255, 130, 40) }
		});

		public static void Peindre(Mob b, Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (!Siege.Debout || _logo == null) return;
			Vector3 c = Siege.Centre - oeil;
			float d = c.Length(), h = Main.GlobalTimeWrappedHourly;
			if (d > 420f) return;
			bool combat = b != null || PatronDessin.Meurt, la = combat && d < 80f;
			_ouvert = Math.Clamp(_ouvert + (la ? 0.02f : -0.03f), 0f, 1f);
			_logoSol ??= Vie.Corps(Logo(_logo, 54f, false), 32f, Cyan, Rose);
			_logoMur ??= Vie.Corps(Logo(_logo, 30f, true), 20f, Cyan, Rose);
			_tour ??= Vie.Corps(Tour(), 60f, Cyan, Rose);
			float vif = Siege.Allume || combat ? 0.88f + 0.12f * MathF.Sin(h * 2f) : 0.16f; // éteint tant que la lune n'est pas tombée
			dessin(_tour, 0, Matrix.CreateTranslation(c - Vector3.Up), Vector3.One * vif);
			dessin(_logoSol, 0, Matrix.CreateTranslation(c + Vector3.Up * 0.05f), Vector3.One * (combat ? 0.5f + 0.08f * MathF.Sin(h * 3f) : vif));
			// Le grand logo sur le flanc de la tour, tourné vers le village, et son jumeau de l'autre côté.
			foreach (float s in new[] { -1f, 1f })
				dessin(_logoMur, 0, Matrix.CreateRotationY(s * MathF.PI / 2f) * Matrix.CreateTranslation(c + new Vector3(s * 22.2f, -23f, 0f)), Vector3.One * vif);
			if (_ouvert <= 0f || !la) return;
			int k = b == null ? 2 : Math.Clamp(b.Phase, 0, 2);
			_ville ??= Vie.Corps(Ville(), 96f, new Color(9, 10, 26), new Color(110, 40, 220), new Color(40, 204, 255), new Color(236, 68, 255));
			dessin(LeCiel(k), 0, Matrix.CreateTranslation(c), Vector3.One * (0.25f + 0.75f * _ouvert) * PatronScene.Clarte);
			dessin(_ville, 0, Matrix.CreateTranslation(c), Vector3.One * _ouvert);
		}
	}
}
