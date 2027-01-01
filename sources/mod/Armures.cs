using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerraVoxel.Rendering.PlayerModel;

namespace Foueville
{
	// Donne du volume aux armures : épaulières, plastron, col, ceinture, genouillères, bottes et casque.
	// Les couleurs sont prises sur l'armure elle-même ; la forme des épaules dépend de l'armure.
	public static class Armures
	{
		private enum E { Plaque, Pointes, Flammes, Cristal, Ecailles, Os, Feuilles, Fourrure, Aileron, Orbe, Etoile, Dome, Ailes }

		private static readonly Dictionary<int, (E F, int T)> Corps = new();
		private static readonly Dictionary<int, int> Jambes = new(), Tetes = new();
		private static readonly HashSet<int> Cornes = new() { 41, 256, 90, 36, 210, 204, 157, 180 };

		public static int Ornement(int tete) => Cornes.Contains(tete) ? 1 : Cimiers.Contains(tete) ? 2 : 0;
		private static readonly HashSet<int> Cimiers = new() { 1, 2, 3, 4, 5, 6, 7, 9, 43, 47, 48, 49, 50, 71, 72, 73, 78, 79 };

		static Armures()
		{
			void C(E f, int t, params int[] l) { foreach (int i in l) Corps[i] = (f, t); }
			C(E.Plaque, 1, 1, 28, 2, 29, 32, 33, 34, 35, 47, 173, 174, 246, 202, 179);
			C(E.Plaque, 2, 3, 30, 4, 31, 6, 17, 18, 54, 26, 68, 69, 70, 71, 72, 73, 182, 197, 198, 206, 235, 238);
			C(E.Plaque, 3, 19, 56, 201, 204, 227);
			C(E.Ailes, 3, 24, 229);
			C(E.Ecailles, 2, 5, 48, 239); C(E.Ecailles, 3, 65, 105, 106);
			C(E.Os, 2, 7, 189); C(E.Feuilles, 2, 8, 238); C(E.Feuilles, 3, 51);
			C(E.Flammes, 2, 9); C(E.Flammes, 3, 177);
			C(E.Cristal, 2, 27, 49, 230); C(E.Cristal, 2, 55);
			C(E.Pointes, 2, 37, 170, 46); C(E.Pointes, 3, 95, 207, 226);
			C(E.Dome, 2, 67, 75); C(E.Fourrure, 2, 168, 241, 38, 50, 102);
			C(E.Aileron, 3, 175); C(E.Orbe, 3, 176); C(E.Etoile, 3, 190); C(E.Orbe, 1, 66, 200, 205);
			// Oubliées au premier passage : robes à gemme, ninja, mineur, tiki, pêcheur, obsidienne, moine.
			C(E.Orbe, 1, 59, 60, 61, 62, 63, 165, 167, 213); C(E.Dome, 1, 14, 52); C(E.Plaque, 1, 20); C(E.Plaque, 2, 203);
			C(E.Feuilles, 3, 53); C(E.Aileron, 1, 169); C(E.Pointes, 2, 187);
			foreach (int i in new[] { 14, 19, 36, 46, 104 }) Jambes[i] = 1;
			foreach (int i in new[] { 48, 55, 127, 144, 148, 153, 154 }) Jambes[i] = 2;
			Jambes[217] = 3;
			foreach (int i in new[] { 35, 42, 80, 85, 88, 91, 257 }) Tetes[i] = 1;
			foreach (int i in new[] { 5, 6, 7, 74, 75, 105, 169, 185, 188, 189 }) Tetes[i] = 2;
			Tetes[171] = 3;
			foreach (int i in new[] { 1, 2, 27, 28, 31, 32, 33, 34, 43, 108, 109, 234, 146, 147, 42 }) Jambes[i] = 1;
			foreach (int i in new[] { 3, 4, 5, 6, 7, 8, 9, 16, 17, 25, 26, 29, 30, 35, 44, 45, 47, 49, 50, 56, 57, 58, 59, 60, 61, 62, 64, 79, 103, 105, 114, 122, 129, 141, 142, 213, 218, 224 }) Jambes[i] = 2;
			foreach (int i in new[] { 18, 23, 51, 54, 98, 110, 111, 112, 130, 145, 152, 156, 209, 210, 212 }) Jambes[i] = 3;
			foreach (int i in new[] { 1, 2, 47, 48, 52, 53, 54, 55, 71, 72, 166, 167, 278 }) Tetes[i] = 1;
			foreach (int i in new[] { 3, 4, 49, 50, 73, 30, 33, 84, 87, 46, 57, 76, 86, 83, 31, 180, 9 }) Tetes[i] = 2;
			foreach (int i in new[] { 36, 37, 41, 43, 90, 89, 79, 78, 256, 255, 210, 204, 157, 99 }) Tetes[i] = 3;
		}

		private class Atelier
		{
			public PlayerSculpt.Model M;
			public List<VertexPositionColorTexture> V = new();
			public float Sens = 1f; // miroir gauche / droite

			public Vector2 Uv(int c) => new((c % M.ColoursWide + 0.5f) / M.ColoursWide, (c / M.ColoursWide + 0.5f) / M.ColoursTall);

			public void Boite(float x0, float x1, float y0, float y1, float z0, float z1, int cote, int dessus = -1, int dessous = -1)
			{
				if (Sens < 0) (x0, x1) = (-x1, -x0);
				if (dessus < 0) dessus = cote;
				if (dessous < 0) dessous = cote;
				void F(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, int t)
				{
					float o = n.Y > 0.5f ? 1f : n.Y < -0.5f ? 0.62f : MathF.Abs(n.X) > 0.5f ? 0.84f : 0.93f;
					var k = new Color(o, o, o, 1f);
					Vector2 u = Uv(t);
					if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f) (b, d) = (d, b);
					V.Add(new(a, k, u)); V.Add(new(b, k, u)); V.Add(new(c, k, u)); V.Add(new(d, k, u));
				}
				F(new(x0, y1, z1), new(x1, y1, z1), new(x1, y0, z1), new(x0, y0, z1), Vector3.UnitZ, cote);
				F(new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z0), new(x1, y0, z0), -Vector3.UnitZ, cote);
				F(new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z0), new(x1, y0, z1), Vector3.UnitX, cote);
				F(new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), new(x0, y0, z0), -Vector3.UnitX, cote);
				F(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), Vector3.UnitY, dessus);
				F(new(x0, y0, z1), new(x1, y0, z1), new(x1, y0, z0), new(x0, y0, z0), -Vector3.UnitY, dessous);
			}
		}

		// Du plus clair au plus sombre, puis la couleur qui tranche.
		private struct Teintes { public int Clair, Vif, Moyen, Sombre, Noir, Accent, AccentSombre; }

		private static int Lum(Color c) => c.R * 3 + c.G * 6 + c.B;

		private static bool Lire(PlayerSculpt.Model m, PlayerSculpt.Piece p, Color[] bannies, float yMin, float yMax, out Teintes t)
		{
			t = default;
			if (p == null) return false;
			var n = new Dictionary<int, int>();
			for (int q = p.First; q < p.First + p.Quads; q++)
			{
				VertexPositionColorTexture v = m.Body.Vertices[q * 4];
				if (v.Position.Y < yMin || v.Position.Y > yMax) continue;
				int c = (int)(v.TextureCoordinate.X * m.ColoursWide) + (int)(v.TextureCoordinate.Y * m.ColoursTall) * m.ColoursWide;
				if (c < 0 || c >= m.Colours.Length) continue;
				Color k = m.Colours[c];
				if (k.G == 0 && k.R > 0 && k.B > 0 && Math.Abs(k.R - k.B) <= 48) continue; // le corps nu
				if (bannies.Any(b => Pareil(b, k))) continue;
				n[c] = n.GetValueOrDefault(c) + 1;
			}
			if (n.Count < 2 || n.Values.Sum() < 14) return false;
			int[] tri = n.SelectMany(q => Enumerable.Repeat(q.Key, q.Value)).OrderByDescending(c => Lum(m.Colours[c])).ToArray();
			int A(float f) => tri[Math.Clamp((int)(tri.Length * f), 0, tri.Length - 1)];
			(t.Clair, t.Vif, t.Moyen, t.Sombre, t.Noir) = (A(0.04f), A(0.2f), A(0.42f), A(0.68f), A(0.95f));
			Color base_ = m.Colours[t.Moyen];
			float Ecart(Color a, Color b)
			{
				Vector3 x = a.ToVector3(), y = b.ToVector3(); x -= new Vector3((x.X + x.Y + x.Z) / 3f); y -= new Vector3((y.X + y.Y + y.Z) / 3f);
				return Vector3.Distance(x, y);
			}
			var autre = n.Where(q => q.Value >= Math.Max(2, tri.Length / 40) && Lum(m.Colours[q.Key]) > 500).OrderByDescending(q => Ecart(m.Colours[q.Key], base_)).First();
			t.Accent = Ecart(m.Colours[autre.Key], base_) > 0.16f ? autre.Key : t.Clair;
			int acc = t.Accent;
			t.AccentSombre = n.Keys.Where(k => Lum(m.Colours[k]) < Lum(m.Colours[acc]) * 0.8f).OrderBy(k => Ecart(m.Colours[k], m.Colours[acc])).DefaultIfEmpty(t.Sombre).First();
			return true;
		}

		// Même teinte à la lumière près : la peau nue ne sert pas de couleur d'armure.
		private static bool Pareil(Color b, Color k)
		{
			if (b.A == 0) return false;
			float f = Math.Max(1, Lum(b)) / (float)Math.Max(1, Lum(k));
			return f is > 0.7f and < 1.9f && Math.Abs(k.R * f - b.R) < 16 && Math.Abs(k.G * f - b.G) < 16 && Math.Abs(k.B * f - b.B) < 16;
		}

		public static void Embellir(PlayerSculpt.Model m, int tete, int corps, int jambes, Color peau, Color cheveux)
		{
			if (m == null || m.Body.Vertices.Length == 0 || m.Pieces.Any(p => p.Name == "statue")) return;
			PlayerSculpt.Piece P(string n) => m.Pieces.FirstOrDefault(p => p.Name == n);
			PlayerSculpt.Piece torse = P("chest"), bras = P("near arm"), jambe = P("near leg"), crane = P("head");
			if (torse == null || bras == null) return;
			var plus = new Dictionary<PlayerSculpt.Piece, List<VertexPositionColorTexture>>();
			Color[] nus = { peau };
			void Donner(string piece, Atelier a, float yMin = -99f, float yMax = 99f)
			{
				foreach (PlayerSculpt.Piece q in m.Pieces.Concat(m.Halves).Concat(m.Thighs))
					if (q.Name == piece)
					{
						if (!plus.TryGetValue(q, out var l)) plus[q] = l = new();
						l.AddRange(a.V);
					}
			}

			float demi = Math.Abs(bras.Joint.X), dehors = Math.Max(Math.Abs(bras.Min.X), Math.Abs(bras.Max.X)), dedans = Math.Min(Math.Abs(bras.Min.X), Math.Abs(bras.Max.X));
			dehors = Math.Min(dehors, demi + 4f); dedans = Math.Max(dedans, demi - 3f);
			float haut = 27f, z0 = -4.6f, z1 = 4.6f;
			if (Corps.TryGetValue(corps, out var f) && Lire(m, torse, nus, 11f, 27f, out Teintes t))
			{
				foreach (int cote in new[] { 1, -1 })
				{
					var a = new Atelier { M = m, Sens = cote };
					Epaule(a, f.F, f.T, t, dedans, dehors, haut, z0, z1);
					// L'avant-bras : un brassard en deux anneaux.
					var b = new Atelier { M = m, Sens = cote };
					if (f.F is not (E.Orbe or E.Fourrure))
					{
						b.Boite(dedans - 0.2f, dehors + 0.3f, 12.6f, 17f, z0 - 0.2f, z1 + 0.2f, t.Moyen, t.Vif, t.Sombre);
						a.Boite(dedans, dehors + 0.1f, 17f, haut - 5f, z0, z1, t.Sombre);
						b.Boite(dedans - 0.4f, dehors + 0.55f, 16.6f, 17.7f, z0 - 0.45f, z1 + 0.45f, t.Accent, t.Clair, t.AccentSombre);
						if (f.T > 1) b.Boite(dehors + 0.2f, dehors + 0.8f, 13.2f, 16.2f, -1.5f, 1.5f, t.Clair, t.Clair, t.Moyen);
					}
					string nom = cote > 0 == bras.Joint.X > 0 ? "near arm" : "far arm";
					Donner(nom + " upper", a); Donner(nom + " lower", b);
					a.V.AddRange(b.V); Donner(nom, a);
				}
				Torse(m, torse, f.F, f.T, t, plus);
			}
			if (jambe != null && Jambes.TryGetValue(jambes, out int tj) && Lire(m, jambe, nus, 0f, 12f, out Teintes u))
				foreach (int cote in new[] { 1, -1 })
				{
					float x0 = 1f, x1 = 7.2f;
					var a = new Atelier { M = m, Sens = cote };
					var g = new Atelier { M = m, Sens = cote };
					g.Boite(x0 + 0.6f, x1 - 0.6f, 6.4f, 9.8f, 4.2f, 5.9f, u.Vif, u.Clair, u.Sombre); // genouillère
					g.Boite(x0 + 1.8f, x1 - 1.8f, 7.2f, 9f, 5.7f, 6.8f, u.Accent, u.Clair, u.AccentSombre);
					if (tj > 1) g.Boite(x1 - 0.6f, x1 + 0.45f, 7f, 11.4f, -3f, 3f, u.Moyen, u.Vif, u.Sombre); // tassette
					a.Boite(x0, x1 + 0.2f, 4.2f, 5.3f, -4.6f, 4.8f, u.Accent, u.Clair, u.AccentSombre); // revers de botte
					a.Boite(x0 + 0.4f, x1 - 0.2f, 0f, 2f, 4.4f, 6.6f, u.Moyen, u.Vif, u.Noir); // bout de botte
					if (tj > 2) { a.Boite(x0 + 1.6f, x1 - 1.6f, 0.4f, 4.2f, 4.6f, 5.6f, u.Clair, u.Clair, u.Moyen); g.Boite(x0 + 2.2f, x1 - 2.2f, 9.6f, 11.6f, 4.4f, 5.6f, u.Clair); }
					string nom = cote > 0 == jambe.Joint.X > 0 ? "near leg" : "far leg";
					foreach (PlayerSculpt.Piece q in m.Thighs.Where(q => q.Name == nom)) plus[q] = new(g.V);
					a.V.AddRange(g.V);
					foreach (PlayerSculpt.Piece q in m.Pieces.Where(q => q.Name == nom)) plus[q] = new(a.V);
				}
			if (crane != null && Tetes.TryGetValue(tete, out int tt) && Lire(m, crane, new[] { peau, cheveux }, 34f, 60f, out Teintes c))
			{
				var a = new Atelier { M = m };
				Vector3 lo = new(9999f), hi = new(-9999f); // le casque seul, à hauteur du front
				for (int i = crane.First * 4; i < (crane.First + crane.Quads) * 4; i++)
				{
					Vector3 p = m.Body.Vertices[i].Position;
					if (p.Y is > 35f and < 41f) (lo, hi) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
				}
				float l = Math.Clamp(hi.X, 7f, 10f), av = Math.Clamp(hi.Z, 7f, 11f), ar = Math.Clamp(lo.Z, -11f, -6f);
				// Le bandeau suit la forme du casque : chaque face du tour ressort un peu.
				for (int q = crane.First; q < crane.First + crane.Quads; q++)
				{
					Vector3 b0 = new(9999f), b1 = new(-9999f);
					for (int k = 0; k < 4; k++) { Vector3 v = m.Body.Vertices[q * 4 + k].Position; (b0, b1) = (Vector3.Min(b0, v), Vector3.Max(b1, v)); }
					if (b1.Y - b0.Y < 0.5f || b0.Y > 38.6f || b1.Y < 37.4f || b0.Z < ar + 2f) continue;
					Vector3 d = b1 - b0;
					float y0 = Math.Max(b0.Y, 37f), y1 = Math.Min(b1.Y, 39f);
					if (y1 - y0 < 0.5f) continue;
					if (d.Z < 0.1f && b0.Z > 0f) a.Boite(b0.X, b1.X, y0, y1, b0.Z - 0.5f, b0.Z + 0.75f, c.Accent, c.Clair, c.AccentSombre);
					else if (d.X < 0.1f) a.Boite(b0.X > 0 ? b0.X - 0.5f : b0.X - 0.75f, b0.X > 0 ? b0.X + 0.75f : b0.X + 0.5f, y0, y1, b0.Z, b1.Z, c.Accent, c.Clair, c.AccentSombre);
				}
				foreach (int s in new[] { 1, -1 })
				{
					a.Sens = s;
					a.Boite(l - 1f, l + 0.45f, 31f, 37.2f, -1.4f, 3f, c.Vif, c.Clair, c.Sombre); // jugulaire
					if (tt > 1) a.Boite(l + 0.4f, l + 1f, 33.2f, 35.6f, -0.4f, 2f, c.Accent, c.Clair, c.AccentSombre);
					if (Cornes.Contains(tete))
					{
						a.Boite(l - 1f, l + 1.6f, 38.8f, 41.2f, -1.6f, 1.4f, c.Clair, c.Clair, c.Sombre);
						a.Boite(l + 0.8f, l + 2.8f, 40.4f, 44.2f, -1.2f, 1f, c.Clair, c.Clair, c.Moyen);
						a.Boite(l + 1.2f, l + 2.4f, 44f, 47f, -0.8f, 0.6f, c.Accent, c.Clair, c.AccentSombre);
					}
				}
				a.Sens = 1;
				if (tt > 1 && !Cornes.Contains(tete)) // cimier
				{
					float y = Math.Clamp(crane.Max.Y, 42f, 47f);
					a.Boite(-1f, 1f, 38.8f, y - 1.4f, av - 1.6f, av + 0.1f, c.Accent, c.Clair, c.AccentSombre);
					a.Boite(-1.1f, 1.1f, y - 1.6f, y + 1.8f, ar + 3f, av - 1.6f, c.Accent, c.Clair, c.AccentSombre);
					if (tt > 2) a.Boite(-0.8f, 0.8f, y + 1.6f, y + 3.8f, ar + 4f, 2f, c.Accent, c.Clair, c.AccentSombre);
				}
				plus[crane] = a.V;
			}
			if (plus.Count > 0) Refaire(m, plus);
		}

		private static void Epaule(Atelier a, E f, int t, Teintes c, float i, float o, float h, float z0, float z1)
		{
			float g = t * 0.5f; // plus l'armure est lourde, plus c'est large
			void Socle()
			{
				a.Boite(i - 0.5f, o + 0.55f + g * 0.6f, h - 6.2f, h - 5f, z0 - 0.55f, z1 + 0.55f, c.Accent, c.Clair, c.AccentSombre);
				a.Boite(i - 0.3f, o + 0.2f + g * 0.6f, h - 5f, h - 1f, z0 - 0.3f, z1 + 0.3f, c.Moyen, c.Vif, c.Sombre);
				a.Boite(i, o - 0.5f + g * 0.6f, h - 1f, h + 1.2f, z0 + 0.8f, z1 - 0.8f, c.Vif, c.Clair, c.Sombre);
			}
			switch (f)
			{
				case E.Plaque:
					Socle();
					if (t > 1) a.Boite(o + 0.2f + g * 0.6f, o + 0.9f + g * 0.6f, h - 3.9f, h - 1.9f, -1.1f, 1.1f, c.Accent, c.Clair, c.AccentSombre);
					if (t > 2) { a.Boite(i + 0.6f, o - 0.8f, h + 1.2f, h + 2.4f, -2.4f, 2.4f, c.Moyen, c.Clair, c.Sombre); a.Boite(i - 0.6f, i + 0.4f, h, h + 3.6f, z0 + 1f, z1 - 1f, c.Accent, c.Clair, c.AccentSombre); }
					break;
				case E.Ailes: // l'armure sacrée : trois plumes d'or qui partent en arrière
					Socle();
					for (int k = 0; k < 3; k++)
						a.Boite(o + 0.1f + k * 0.6f, o + 0.9f + k * 0.6f, h - 2.6f + k * 1.6f, h + 0.8f + k * 2.4f, z0 - 2.4f - k * 1.6f, z1 - 1f - k * 2.2f, k == 1 ? c.Vif : c.Accent, c.Clair, c.AccentSombre);
					break;
				case E.Pointes:
					Socle();
					for (int k = 0; k < t; k++)
					{
						float z = t == 1 ? 0f : z0 + 1.6f + k * (z1 - z0 - 3.2f) / (t - 1), x = (i + o) * 0.5f + 1f;
						a.Boite(x - 1.2f, x + 1.2f, h + 1f, h + 2.8f, z - 1.2f, z + 1.2f, c.Clair, c.Clair, c.Moyen);
						a.Boite(x - 0.2f, x + 1.4f, h + 2.8f, h + 4.8f, z - 0.8f, z + 0.8f, c.Accent, c.Clair, c.AccentSombre);
						a.Boite(x + 0.5f, x + 1.5f, h + 4.8f, h + 6.2f, z - 0.5f, z + 0.5f, c.Accent);
					}
					break;
				case E.Flammes:
					Socle();
					for (int k = 0; k < 4; k++)
					{
						float z = z0 + 0.6f + k * 2.5f, x = o - 1.4f + (k % 2) * 0.8f, b = 2.2f + (k == 1 || k == 2 ? 2.6f : 0.6f) + (t - 2) * 1.2f;
						a.Boite(x - 0.9f, x + 0.9f, h + 1f, h + 1f + b * 0.55f, z - 0.9f, z + 0.9f, c.Accent, c.Clair, c.AccentSombre);
						a.Boite(x - 0.4f, x + 0.7f, h + 1f + b * 0.55f, h + 1f + b, z - 0.6f, z + 0.6f, c.Clair);
					}
					break;
				case E.Cristal:
					Socle();
					foreach (var (x, z, b, l) in new[] { (0f, 0f, 5.6f, 1.2f), (1.9f, -2.2f, 3.8f, 0.9f), (1.7f, 2.3f, 3.2f, 0.9f), (-1.3f, 1.8f, 2.6f, 0.7f) })
					{
						float m = (i + o) * 0.5f + x;
						a.Boite(m - l, m + l, h, h + b * 0.7f, z - l, z + l, c.Vif, c.Clair, c.Sombre);
						a.Boite(m - l * 0.5f, m + l * 0.5f, h + b * 0.7f, h + b, z - l * 0.5f, z + l * 0.5f, c.Clair);
					}
					break;
				case E.Ecailles: // des plaques qui se recouvrent
					for (int k = 0; k <= t; k++)
						a.Boite(i - 0.4f + k * 0.2f, o + 1.1f + g * 0.6f - k * 0.55f, h - 7f + k * 2.3f, h - 4.2f + k * 2.3f, z0 - 0.9f + k * 0.45f, z1 + 0.9f - k * 0.45f, k % 2 == 0 ? c.Moyen : c.Vif, c.Clair, c.Sombre);
					if (t > 2) { a.Boite(o - 1f, o + 1.4f, h + 2f, h + 4f, -1.4f, 1.4f, c.Accent, c.Clair, c.AccentSombre); a.Boite(o + 0.4f, o + 1.8f, h + 4f, h + 5.8f, -0.8f, 0.8f, c.Accent, c.Clair, c.AccentSombre); }
					break;
				case E.Os: // un petit crâne sur chaque épaule
					a.Boite(i - 0.8f, o + 1f, h - 6.4f, h - 4.6f, z0 - 1f, z1 + 1f, c.Sombre, c.Moyen, c.Noir);
					a.Boite(i, o + 1.6f, h - 4.6f, h + 1.4f, z0 + 0.4f, z1 - 0.4f, c.Clair, c.Clair, c.Moyen);
					a.Boite(o + 1.4f, o + 2.1f, h - 2.4f, h - 0.2f, 0.6f, 2.6f, c.Noir); a.Boite(o + 1.4f, o + 2.1f, h - 2.4f, h - 0.2f, -2.6f, -0.6f, c.Noir);
					a.Boite(o + 0.4f, o + 2f, h - 6f, h - 4.4f, -2.4f, 2.4f, c.Vif, c.Clair, c.Sombre);
					break;
				case E.Feuilles:
					for (int k = 0; k <= t; k++)
					{
						a.Boite(i - 0.4f, o + 1.3f - k * 0.6f, h - 5.4f + k * 2f, h - 3.8f + k * 2f, z0 - 1f + k * 0.6f, z1 + 1f - k * 0.6f, k % 2 == 0 ? c.Vif : c.Moyen, c.Clair, c.Sombre);
						a.Boite(o + 1f - k * 0.6f, o + 2.3f - k * 0.6f, h - 6f + k * 2f, h - 4.4f + k * 2f, -1.4f, 1.4f, c.Moyen, c.Vif, c.Sombre);
					}
					a.Boite(o - 2f, o - 0.4f, h + 0.4f + t, h + 2f + t, -0.8f, 0.8f, c.Accent, c.Accent, c.AccentSombre);
					break;
				case E.Fourrure:
					a.Boite(i - 0.4f, o + 0.8f, h - 4f, h - 0.4f, z0 - 0.6f, z1 + 0.6f, c.Clair, c.Clair, c.Moyen);
					a.Boite(i, o + 0.8f, h - 0.4f, h + 1.4f, z0 - 0.4f, z1 + 0.4f, c.Vif, c.Clair, c.Moyen);
					for (int k = 0; k < 5; k++) a.Boite(o + 0.5f, o + 1.3f, h - 5f + k % 2, h - 2f + k % 2, z0 - 1f + k * 2.2f, z0 + 0.6f + k * 2.2f, k % 2 == 0 ? c.Clair : c.Vif);
					break;
				case E.Aileron: // Vortex : une lame plate qui file vers l'arrière
					Socle();
					a.Boite(o + 0.7f, o + 1.8f, h - 5f, h + 1.4f, z0 - 1f, z1 - 1f, c.Accent, c.Clair, c.AccentSombre);
					a.Boite(o + 0.9f, o + 1.7f, h + 1.4f, h + 4f, z0 - 3.4f, z1 - 4f, c.Vif, c.Clair, c.Sombre);
					a.Boite(o + 1f, o + 1.6f, h + 4f, h + 6f, z0 - 5f, z0 + 1f, c.Accent, c.Clair, c.AccentSombre);
					break;
				case E.Orbe: // une perle tenue par un anneau
					if (t > 1) Socle(); else a.Boite(i - 0.6f, o + 0.9f, h - 3f, h - 0.4f, z0 - 0.7f, z1 + 0.7f, c.Moyen, c.Vif, c.Sombre);
					float q = (i + o) * 0.5f + 0.8f, y = h + (t > 1 ? 3.6f : 1.8f), r = t > 1 ? 1.9f : 1.3f;
					a.Boite(q - r, q + r, y - r, y + r, -r * 0.6f, r * 0.6f, c.Accent, c.Clair, c.AccentSombre);
					a.Boite(q - r * 0.6f, q + r * 0.6f, y - r, y + r, -r, r, c.Accent, c.Clair, c.AccentSombre);
					a.Boite(q - r * 0.4f, q + r * 0.4f, y + r - 0.4f, y + r + 0.5f, -r * 0.4f, r * 0.4f, c.Clair);
					break;
				case E.Etoile:
					Socle();
					float s = (i + o) * 0.5f + 1f;
					a.Boite(s - 0.7f, s + 0.7f, h + 1f, h + 6.6f, -0.7f, 0.7f, c.Accent, c.Clair, c.AccentSombre);
					a.Boite(s - 0.6f, s + 0.6f, h + 2.8f, h + 4.6f, -2.8f, 2.8f, c.Clair);
					a.Boite(s - 2.2f, s + 2.2f, h + 3f, h + 4.4f, -0.7f, 0.7f, c.Accent, c.Clair, c.AccentSombre);
					break;
				case E.Dome:
					a.Boite(i - 0.3f, o + 0.8f, h - 5f, h - 2.4f, z0 - 0.6f, z1 + 0.6f, c.Moyen, c.Vif, c.Sombre);
					a.Boite(i, o + 0.5f, h - 2.4f, h - 0.2f, z0 - 0.2f, z1 + 0.2f, c.Vif, c.Clair, c.Sombre);
					a.Boite(i + 0.6f, o + 0.4f, h - 0.2f, h + 1.4f, z0 + 0.8f, z1 - 0.8f, c.Vif, c.Clair, c.Moyen);
					a.Boite(o + 0.7f, o + 1.2f, h - 4.6f, h - 3f, -3.4f, -1.4f, c.Accent, c.Clair); a.Boite(o + 0.7f, o + 1.2f, h - 4f, h - 2.6f, 1f, 2.8f, c.Accent, c.Clair);
					break;
			}
		}

		private static void Torse(PlayerSculpt.Model m, PlayerSculpt.Piece p, E f, int t, Teintes c, Dictionary<PlayerSculpt.Piece, List<VertexPositionColorTexture>> plus)
		{
			var a = new Atelier { M = m };
			// Le dessin du devant ressort en plastron, avec ses propres couleurs.
			if (f != E.Fourrure)
			{
				float e = 0.8f + 0.3f * t;
				for (int q = p.First; q < p.First + p.Quads; q++)
				{
					Vector3 lo = new(9999f), hi = new(-9999f);
					for (int k = 0; k < 4; k++) { Vector3 v = m.Body.Vertices[q * 4 + k].Position; (lo, hi) = (Vector3.Min(lo, v), Vector3.Max(hi, v)); }
					if (hi.Z - lo.Z > 0.1f || lo.Z < 3f || lo.X < -6.1f || hi.X > 6.1f || lo.Y < 14.9f || hi.Y > 26.1f) continue;
					Vector2 u = m.Body.Vertices[q * 4].TextureCoordinate;
					int k0 = (int)(u.X * m.ColoursWide) + (int)(u.Y * m.ColoursTall) * m.ColoursWide;
					Color nu = m.Colours[k0];
					if (nu.G == 0 && nu.R > 0 && nu.B > 0 && Math.Abs(nu.R - nu.B) <= 48) k0 = c.Sombre;
					a.Boite(lo.X, hi.X, lo.Y, hi.Y, lo.Z - 0.3f, 5.2f + e, k0);
				}
			}
			a.Boite(-4.6f, 4.6f, 25.6f, 27.8f, -5.6f, 5.8f, c.Moyen, c.Vif, c.Sombre); // col
			if (t > 1) a.Boite(-4.8f, 4.8f, 25f, 26f, -5.8f, 6.1f, c.Accent, c.Clair, c.AccentSombre);
			a.Boite(-7.1f, 7.1f, 11.4f, 13.2f, -5.3f, 5.3f, c.Sombre, c.Moyen, c.Noir); // ceinture
			a.Boite(-1.5f, 1.5f, 11f, 13.6f, 5.1f, 6.1f, c.Accent, c.Clair, c.AccentSombre);
			if (t > 1) foreach (int s in new[] { 1, -1 }) { a.Sens = s; a.Boite(1.4f, 6.2f, 16f, 24.6f, -6.6f, -5f, c.Moyen, c.Vif, c.Sombre); a.Boite(2.2f, 5.4f, 18f, 22.6f, -7.3f, -6.4f, c.Vif, c.Clair, c.Sombre); } // omoplates
			if (!plus.TryGetValue(p, out var l)) plus[p] = l = new();
			l.AddRange(a.V);
		}

		private static void Refaire(PlayerSculpt.Model m, Dictionary<PlayerSculpt.Piece, List<VertexPositionColorTexture>> plus)
		{
			VertexPositionColorTexture[] Trier(VertexPositionColorTexture[] v, params List<PlayerSculpt.Piece>[] listes)
			{
				var r = new List<VertexPositionColorTexture>(v.Length + 2048);
				foreach (PlayerSculpt.Piece p in listes.SelectMany(l => l))
				{
					int debut = r.Count / 4;
					for (int i = p.First * 4; i < (p.First + p.Quads) * 4 && i < v.Length; i++) r.Add(v[i]);
					if (plus.TryGetValue(p, out var l)) r.AddRange(l);
					(p.First, p.Quads) = (debut, r.Count / 4 - debut);
				}
				return r.ToArray();
			}
			m.Body.Vertices = Trier(m.Body.Vertices, m.Pieces);
			m.Bent = Trier(m.Bent, m.Halves, m.Thighs);
			m.Body.Quads = m.Body.Vertices.Length / 4;
		}
	}
}
