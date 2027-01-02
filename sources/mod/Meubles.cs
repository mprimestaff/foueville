using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;

namespace Foueville
{
	// Le mobilier de la tour : il est dessiné par-dessus les blocs, et ne gêne jamais le passage.
	public static class Meubles
	{
		private static readonly object[] _etages = new object[5];
		private static object _vapeur;
		public static void Vider() { Array.Clear(_etages); _vapeur = null; }

		// 0 noir bleuté, 1 bleu nuit, 2 cyan, 3 rose, 4 blanc, 5 acier, 6 acier sombre, 7 paille, 8 bois, 9 café, 10 vert, 11 vert clair, 12 rouge, 13 gris clair
		internal static readonly Color[] Teintes = { new(24, 27, 48), new(52, 60, 104), new(55, 213, 252), new(236, 68, 255), new(244, 246, 255), new(170, 182, 210), new(104, 114, 146), new(226, 188, 98), new(140, 88, 52), new(74, 42, 26), new(44, 132, 70), new(96, 196, 104), new(232, 72, 84), new(206, 212, 228) };

		private class Atelier
		{
			public readonly List<Grappins.Quad> F = new();
			public Vector3 O; public float Cap;
			public void Ici(float x, float y, float z, float cap = 0f) => (O, Cap) = (new Vector3(x, y, z), cap);
			// Un pavé posé : son centre au sol (x, z), son bas, et ses tailles.
			public void P(float x, float y, float z, float l, float h, float p, int c)
			{
				int n = F.Count;
				Grappins.Cube(F, new Vector3(x, y + h / 2f, z), new Vector3(l / 2f, h / 2f, p / 2f), (c + 0.5f) / Teintes.Length);
				Matrix m = Matrix.CreateRotationY(Cap) * Matrix.CreateTranslation(O);
				for (int i = n; i < F.Count; i++)
				{
					Grappins.Quad q = F[i];
					(q.A, q.B, q.C, q.D, q.N) = (Vector3.Transform(q.A, m), Vector3.Transform(q.B, m), Vector3.Transform(q.C, m), Vector3.Transform(q.D, m), Vector3.TransformNormal(q.N, m));
					F[i] = q;
				}
			}
			public void Ecran(int c) { P(0f, 0f, 0f, 0.34f, 0.05f, 0.24f, 6); P(0f, 0.05f, 0f, 0.07f, 0.16f, 0.07f, 6); P(0f, 0.2f, 0f, 0.86f, 0.54f, 0.07f, 0); P(0f, 0.25f, 0.04f, 0.76f, 0.44f, 0.01f, 1); for (int i = 0; i < 4; i++) P(-0.14f + i * 0.03f, 0.3f + i * 0.09f, 0.05f, 0.42f - i * 0.07f, 0.04f, 0.01f, i == 0 ? 4 : c); P(0.27f, 0.3f, 0.05f, 0.1f, 0.26f, 0.01f, c); }
			public void Clavier() { P(0f, 0f, 0f, 0.56f, 0.04f, 0.2f, 0); for (int i = 0; i < 3; i++) P(0f, 0.04f, -0.06f + i * 0.06f, 0.5f, 0.015f, 0.04f, 6); P(0.4f, 0f, 0f, 0.1f, 0.05f, 0.15f, 5); }
			public void Papiers(int n) { for (int i = 0; i < n; i++) P(0.02f * (i % 3 - 1), i * 0.045f, 0.02f * (i % 2), 0.3f, 0.04f, 0.4f, i % 4 == 3 ? 2 : i % 2 == 0 ? 4 : 13); }
			public void Tasse(float t = 1f) { P(0f, 0f, 0f, 0.16f * t, 0.2f * t, 0.16f * t, 4); P(0f, 0.19f * t, 0f, 0.12f * t, 0.02f * t, 0.12f * t, 9); P(0.11f * t, 0.05f * t, 0f, 0.05f * t, 0.1f * t, 0.04f * t, 4); P(0f, 0.07f * t, 0f, 0.17f * t, 0.05f * t, 0.17f * t, 3); }
			public void Chaise(int c, float t = 1f)
			{
				for (int i = 0; i < 2; i++) { P(0f, 0.04f * t, 0f, (i == 0 ? 0.66f : 0.1f) * t, 0.06f * t, (i == 0 ? 0.1f : 0.66f) * t, 6); }
				P(0f, 0.08f * t, 0f, 0.1f * t, 0.4f * t, 0.1f * t, 5);
				P(0f, 0.46f * t, 0f, 0.66f * t, 0.13f * t, 0.64f * t, 0); P(0f, 0.58f * t, 0f, 0.56f * t, 0.05f * t, 0.54f * t, c);
				P(0f, 0.62f * t, -0.3f * t, 0.1f * t, 0.16f * t, 0.06f * t, 5); P(0f, 0.74f * t, -0.32f * t, 0.62f * t, 0.72f * t, 0.1f * t, 0); P(0f, 0.8f * t, -0.26f * t, 0.5f * t, 0.56f * t, 0.05f * t, c);
				foreach (int s in new[] { -1, 1 }) { P(s * 0.36f * t, 0.56f * t, 0f, 0.06f * t, 0.24f * t, 0.08f * t, 5); P(s * 0.36f * t, 0.8f * t, 0.04f * t, 0.1f * t, 0.05f * t, 0.42f * t, 0); }
			}
			public void Plante(float t = 1f)
			{
				P(0f, 0f, 0f, 0.56f * t, 0.5f * t, 0.56f * t, 4); P(0f, 0.34f * t, 0f, 0.6f * t, 0.08f * t, 0.6f * t, 3); P(0f, 0.48f * t, 0f, 0.46f * t, 0.05f * t, 0.46f * t, 9);
				P(0f, 0.5f * t, 0f, 0.08f * t, 0.8f * t, 0.08f * t, 8);
				for (int i = 0; i < 11; i++) { float a = i * 2.4f, r = (0.34f - i * 0.018f) * t; P(MathF.Cos(a) * r, (0.72f + i * 0.1f) * t, MathF.Sin(a) * r, 0.34f * t, 0.1f * t, 0.34f * t, i % 2 == 0 ? 10 : 11); }
			}
			public void Canape(int c)
			{
				P(0f, 0.1f, 0f, 2.3f, 0.36f, 0.86f, 0); P(0f, 0.46f, -0.36f, 2.3f, 0.56f, 0.2f, 0);
				foreach (int s in new[] { -1, 1 }) { P(s * 0.5f, 0.46f, 0.06f, 0.94f, 0.13f, 0.66f, c); P(s * 0.5f, 0.6f, -0.22f, 0.9f, 0.36f, 0.12f, c); P(s * 1.12f, 0.1f, 0f, 0.2f, 0.72f, 0.9f, 1); P(s * 0.95f, 0f, 0.3f, 0.1f, 0.1f, 0.1f, 5); }
			}
			public void Lustre(int c) { P(0f, 0.5f, 0f, 0.04f, 1f, 0.04f, 0); P(0f, 0.3f, 0f, 1.3f, 0.12f, 0.3f, 0); P(0f, 0.24f, 0f, 1.2f, 0.07f, 0.2f, c); }
			// Un tableau au mur avec la courbe des ventes. Elle descend.
			public void Courbe(float l, float h)
			{
				P(0f, 0f, 0f, l, h, 0.1f, 0); P(0f, 0.12f, 0.055f, l - 0.24f, h - 0.24f, 0.02f, 1);
				int n = (int)(l / 0.3f) - 2;
				for (int i = 0; i < n; i++) { float u = i / (float)(n - 1), y = (0.78f - 0.58f * u + 0.07f * MathF.Sin(i * 2.1f)) * h; P((u - 0.5f) * (l - 0.9f), 0.25f, 0.075f, 0.16f, y - 0.25f, 0.02f, i % 2 == 0 ? 2 : 6); P((u - 0.5f) * (l - 0.9f), y, 0.09f, 0.3f, 0.09f, 0.03f, 12); }
				P(0f, h - 0.02f, 0f, l * 0.3f, 0.16f, 0.14f, 3);
			}
		}

		// Tout se place par rapport au centre de l'étage, au ras du sol.
		internal static List<Grappins.Quad> Etage(int n)
		{
			var a = new Atelier();
			void Mur(float angle, float y, float r, Action dessin) { a.Ici(MathF.Cos(angle) * r, y, MathF.Sin(angle) * r, MathF.Atan2(-MathF.Cos(angle), -MathF.Sin(angle))); dessin(); }
			switch (n)
			{
				case 0:
					for (int i = 0; i < 40; i++) { float t = i * MathF.Tau / 40f; a.Ici(MathF.Cos(t) * 8.2f, 0f, MathF.Sin(t) * 8.2f, -t); a.P(0f, 0f, 0f, 0.3f, 0.03f, 1.1f, i % 2 == 0 ? 2 : 3); }
					foreach (float t in new[] { 0.35f, 1.57f, 2.79f }) { a.Ici(MathF.Cos(t) * 4.9f, 1f, MathF.Sin(t) * 4.9f, MathF.Atan2(-MathF.Cos(t), -MathF.Sin(t))); a.Ecran(2); a.Ici(MathF.Cos(t) * 3.4f, 0f, MathF.Sin(t) * 3.4f, MathF.Atan2(MathF.Cos(t), MathF.Sin(t))); a.Chaise(3); }
					foreach (float t in new[] { 0.95f, 2.2f }) { a.Ici(MathF.Cos(t) * 4.9f, 1f, MathF.Sin(t) * 4.9f, t); a.Papiers(6); }
					a.Ici(-4.6f, 1f, -1.6f); a.P(0f, 0f, 0f, 0.26f, 0.05f, 0.26f, 0); a.P(0f, 0.05f, 0f, 0.2f, 0.1f, 0.2f, 7); a.P(0f, 0.15f, 0f, 0.05f, 0.05f, 0.05f, 7); // la sonnette
					foreach (int s in new[] { -1, 1 })
					{
						a.Ici(s * 15.4f, 0f, 0f, -s * MathF.PI / 2f); a.Canape(2);
						a.Ici(s * 15.2f, 0f, 3f); a.Plante(1.5f); a.Ici(s * 15.2f, 0f, -3f); a.Plante(1.5f);
						a.Ici(s * 13f, 0f, 0f); a.P(0f, 0f, 0f, 0.14f, 0.42f, 0.14f, 5); a.P(0f, 0.42f, 0f, 1.1f, 0.08f, 1.5f, 1); a.P(0.1f, 0.5f, 0.2f, 0.4f, 0.03f, 0.56f, 4); a.P(0.1f, 0.53f, 0.2f, 0.3f, 0.01f, 0.1f, 3); a.Ici(s * 13f, 0.5f, -0.4f); a.Tasse();
						foreach (int z in new[] { -1, 1 }) { a.Ici(s * 8.9f, 0f, z * 6.5f); a.Plante(1.1f); }
					}
					break;
				case 1:
					for (int dx = -17; dx <= 17; dx++)
						for (int dz = -17; dz <= 17; dz++)
						{
							int ax = Math.Abs(dx), az = Math.Abs(dz), k = ax * 7 + az * 3 + (dx < 0 ? 1 : 0) + (dz < 0 ? 2 : 0);
							if (ax % 6 != 2 || az % 5 != 2 || MathF.Sqrt((ax + 1) * (ax + 1) + az * az) > 16.4f || dx * dx + (az - 14) * (az - 14) < 18) continue;
							float x = dx + Math.Sign(dx) * 0.5f;
							a.Ici(x - 0.25f, 1f, dz - 0.12f); a.Ecran(k % 2 == 0 ? 2 : 3);
							a.Ici(x - 0.25f, 1f, dz + 0.26f); a.Clavier();
							a.Ici(x + 0.62f, 1f, dz + 0.05f, 0.2f * (k % 3)); if (k % 3 == 0) a.Tasse(1.2f); else a.Papiers(2 + k % 7);
							a.Ici(x - 0.1f, 0f, dz + 1.15f, MathF.PI + 0.5f * MathF.Sin(k * 1.7f)); a.Chaise(k % 2 == 0 ? 3 : 2);
						}
					Mur(0f, 1.2f, 17.2f, () => a.Courbe(5f, 2.4f)); Mur(MathF.PI, 1.2f, 17.2f, () => a.Courbe(5f, 2.4f));
					break;
				case 2:
					foreach (int c in new[] { 0, 1, 2, 3 })
					{
						// Sur chaque côté de la machine : le bec, la grille, une tasse géante et les boutons.
						float cap = c * MathF.PI / 2f;
						a.Ici(MathF.Sin(cap) * 2.5f, 0f, MathF.Cos(cap) * 2.5f, cap);
						a.P(0f, 0f, 0.55f, 2.2f, 0.22f, 1.1f, 6); for (int i = 0; i < 6; i++) a.P(-0.85f + i * 0.34f, 0.22f, 0.55f, 0.12f, 0.03f, 0.9f, 0);
						a.P(0f, 2f, 0.4f, 1.1f, 0.5f, 0.8f, 5); foreach (int s in new[] { -1, 1 }) { a.P(s * 0.26f, 1.66f, 0.5f, 0.2f, 0.36f, 0.2f, 6); a.P(s * 0.26f, 1f, 0.5f, 0.07f, 0.68f, 0.07f, 9); }
						for (int i = 0; i < 5; i++) { a.P(-1.7f + i * 0.34f, 2.72f, 0.05f, 0.22f, 0.22f, 0.12f, new[] { 3, 2, 12, 11, 7 }[i]); }
						a.P(1.3f, 2.5f, 0.03f, 1.5f, 0.66f, 0.1f, 0); a.P(1.3f, 2.66f, 0.09f, 1.2f, 0.1f, 0.02f, 2); a.P(1.1f, 2.9f, 0.09f, 0.8f, 0.1f, 0.02f, 3);
						foreach (int s in new[] { -1, 1 }) a.P(s * 2.1f, 0f, 0.16f, 0.24f, 3.9f, 0.24f, 5);
						a.Ici(MathF.Sin(cap) * 3.05f, 0.25f, MathF.Cos(cap) * 3.05f, cap); a.Tasse(3.6f);
					}
					foreach (int sx in new[] { -1, 1 })
						foreach (int sz in new[] { -1, 1 })
						{
							for (int i = 0; i < 3; i++) { a.Ici(sx * 9.5f + 0.5f * (i - 1), 1f, sz * 3.5f + 0.3f * (i % 2)); a.Tasse(1.1f); }
							foreach (int s in new[] { -1, 1 }) { a.Ici(sx * 9.5f + s * 1.6f, 0f, sz * 3.5f); a.P(0f, 0f, 0f, 0.5f, 0.05f, 0.5f, 6); a.P(0f, 0.05f, 0f, 0.1f, 0.6f, 0.1f, 5); a.P(0f, 0.62f, 0f, 0.56f, 0.14f, 0.56f, s > 0 ? 3 : 2); }
							a.Ici(sx * 13.2f, 0f, sz * 9f); a.Plante(1.4f);
							a.Ici(sx * 12.5f, 0f, sz * 6f, sx * 0.6f); for (int i = 0; i < 5; i++) a.P(0.1f * (i % 2), i * 0.42f, 0f, 1.3f - i * 0.12f, 0.4f, 0.9f - i * 0.06f, i % 2 == 0 ? 8 : 7); // les sacs de grains
						}
					break;
				case 3:
					for (int dx = -16; dx <= 16; dx++)
						for (int dz = -16; dz <= 16; dz++)
						{
							int az = Math.Abs(dz); float r = MathF.Sqrt(dx * dx + dz * dz);
							if (az % 5 != 2 || r >= 16f || (dx + 40 + az / 5 * 4) % 9 <= 2 || dx * dx + (az - 14) * (az - 14) < 12) continue;
							int k = dx * 5 + dz * 11 & 15;
							foreach (int s in new[] { -1, 1 })
							{
								a.Ici(dx, 0f, dz + s * 0.5f, s > 0 ? 0f : MathF.PI);
								for (int h = 0; h < 3; h++) { a.P(0f, h + 0.06f, 0.02f, 0.9f, 0.88f, 0.05f, h == 1 ? 6 : 5); a.P(0f, h + 0.62f, 0.07f, 0.3f, 0.07f, 0.07f, 0); a.P(0f, h + 0.3f, 0.055f, 0.4f, 0.16f, 0.02f, 4); }
							}
							if (k % 3 != 0) { a.Ici(dx, 3f, dz, k * 0.3f); a.Papiers(3 + k); }
						}
					for (int i = 0; i < 26; i++) { float t = i * 2.4f, r = 4f + i * 0.47f; a.Ici(MathF.Cos(t) * r, 0.01f, MathF.Sin(t) * r, t * 3f); a.P(0f, 0f, 0f, 0.3f, 0.015f, 0.42f, i % 5 == 0 ? 2 : 4); a.P(0f, 0.015f, 0f, 0.2f, 0.005f, 0.05f, 6); }
					break;
				default:
					for (int z = -7; z <= 7; z += 2)
						foreach (int s in new[] { -1, 1 })
						{
							a.Ici(s * 2.5f, 0f, z, -s * MathF.PI / 2f + 0.15f * MathF.Sin(z * 3f + s)); a.Chaise(s > 0 ? 3 : 2, 1.25f);
							a.Ici(s * 1.05f, 1f, z, MathF.PI / 2f); if (z % 4 == 1 || z % 4 == -3) a.Tasse(1.2f); a.P(0.4f, 0f, 0f, 0.3f, 0.03f, 0.42f, 4); a.P(0.4f, 0.03f, 0f, 0.2f, 0.01f, 0.06f, 3);
						}
					a.Ici(0f, 0f, 10.4f, MathF.PI); a.Chaise(7, 2.4f); // le fauteuil du Patron
					for (int z = -6; z <= 6; z += 4) { a.Ici(0f, 5.4f, z, MathF.PI / 2f); a.Lustre(z % 8 == 2 || z % 8 == -6 ? 2 : 3); }
					foreach (float t in new[] { 0f, MathF.PI }) Mur(t, 1.5f, 22f, () => a.Courbe(9f, 4f));
					foreach (int s in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) { a.Ici(s * 11f, 0f, z * 12f); a.Plante(2f); }
					break;
			}
			return a.F;
		}

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			int n = Siege.EtageDe(Main.dedServ ? oeil : Jeu.Pos);
			if (n < 0) return;
			_etages[n] ??= Vie.Corps(Etage(n), 40f, Teintes);
			Vector3 c = Siege.Etage(n) - oeil;
			dessin(_etages[n], 0, Matrix.CreateTranslation(c), Vector3.One * 0.92f);
			float h = Main.GlobalTimeWrappedHourly;
			if (n == 0) PatronDessin.ChapeauEnVol(c + Vector3.Up * (2.6f + 0.15f * MathF.Sin(h * 1.4f)), h * 0.7f, 0.15f, dessin, 0.55f);
			if (n != 2) return;
			_vapeur ??= Vie.Corps(PatronDessin.Cube1(), 1f, new Color(226, 232, 246), new Color(226, 232, 246));
			for (int k = 0; k < 4; k++)
				for (int i = 0; i < 3; i++)
				{
					float a = k * MathF.PI / 2f, z = (h * 0.4f + i / 3f + k * 0.17f) % 1f;
					dessin(_vapeur, 0, Matrix.CreateScale(0.22f * (1f - z)) * Matrix.CreateRotationY(h + i) * Matrix.CreateTranslation(c + new Vector3(MathF.Sin(a) * 3.2f + 0.15f * MathF.Sin(h * 2f + i), 1.1f + z * 1.1f, MathF.Cos(a) * 3.2f)), Vector3.One * 0.9f);
				}
		}
	}
}
