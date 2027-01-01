using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Foueville
{
	// Les armures et les chapeaux redessinés comme la seconde couche d'un skin : mêmes gros pixels et mêmes formes carrées que le personnage.
	// Le dessin vient de la pièce d'origine, regardée de face, de dos, de côté et de dessus. Ce qui dépasse vraiment (cornes, bords, pompons) devient des cubes.
	public static class Couche
	{
		public class Entree
		{
			public List<VertexPositionColorTexture> V; // quatre points par face
			public Func<Vector2, Color> Couleur;
			public Vector3 De0, De1; // ce que la pièce d'origine entoure
			public Vector3 Bas, Taille; // le membre du personnage
			public int L, H, P;
			public float Relief = 0.9f;
			public Func<int, int, int, bool> Coupe;
			public bool Cubes = true, Miroir, Boucher;
			public int Cornes; // 1 : deux cornes, 2 : un cimier
			public int CubesJusque = 99;
			public int Teintes = 6;
			public float Seuil = 1.8f; // surface qu'il faut dans une case pour en faire un cube
		}

		public static int Trous; // pour le banc d'essai

		// La tête du personnage, et la boîte qu'occupe le casque d'origine.
		public static void Tete(Entree e)
		{
			e.Boucher = true;
			(e.Bas, e.Taille, e.L, e.H, e.P) = (new(-9f, 26f, -8.5f), new(18f, 18f, 18f), 8, 8, 8);
			var front = e.V.Select(v => v.Position).Where(p => p.Y is > 33f and < 41f).ToList();
			var ciel = e.V.Select(v => v.Position).Where(p => MathF.Abs(p.X) < 3f && MathF.Abs(p.Z) < 3f).ToList();
			float C(IEnumerable<float> l, float sinon, float a, float b) { var t = l.OrderBy(x => x).ToList(); return Math.Clamp(t.Count == 0 ? sinon : t[(int)(t.Count * 0.94f)], a, b); }
			float x = C(front.Select(p => MathF.Abs(p.X)), 8f, 7f, 10f), av = C(front.Select(p => p.Z), 8f, 6.5f, 10.5f), ar = C(front.Select(p => -p.Z), 8f, 6.5f, 10.5f), h = C(ciel.Select(p => p.Y), 43f, 41f, 46f);
			(e.De0, e.De1) = (new(-x, 26f, -ar), new(x, h, av));
		}

		public static void Bras(Entree e, int cote)
		{
			float a = e.V.Min(v => MathF.Abs(v.Position.X)), b = e.V.Max(v => MathF.Abs(v.Position.X));
			a = Math.Clamp(a, 6f, 8f); b = Math.Clamp(b, a + 3f, 12.5f);
			(e.De0, e.De1) = cote > 0 ? (new(a, 10f, -4f), new(b, 28f, 4f)) : (new Vector3(-b, 10f, -4f), new Vector3(-a, 28f, 4f));
		}

		public static List<VertexPositionColorTexture> Faire(Entree e) => Faire(e, (0, e.H))[0];

		// Le dessin n'est calculé qu'une fois, puis découpé en tranches (bras entier, haut, bas).
		public static List<VertexPositionColorTexture>[] Faire(Entree e, params (int J0, int J1)[] tranches)
		{
			int l = e.L, h = e.H, p = e.P;
			Vector3 pas = new(e.Taille.X / l, e.Taille.Y / h, e.Taille.Z / p), t0 = e.De1 - e.De0;
			var teintes = new List<(Color C, Vector2 U, float N)>();
			int Teinte(Vector2 u)
			{
				Color c = e.Couleur(u);
				if (c.A < 128) return -1;
				for (int i = 0; i < teintes.Count; i++) if (teintes[i].C == c) { teintes[i] = (c, teintes[i].U, teintes[i].N + 1); return i; }
				teintes.Add((c, u, 1));
				return teintes.Count - 1;
			}
			// Échantillons de la surface d'origine, dans les cases du personnage.
			var pts = new List<(Vector3 G, Vector3 N, int C, float A)>();
			for (int q = 0; q + 3 < e.V.Count; q += 4)
			{
				Vector3 a = e.V[q].Position, b = e.V[q + 1].Position, c = e.V[q + 2].Position, d = e.V[q + 3].Position;
				int co = Teinte((e.V[q].TextureCoordinate + e.V[q + 2].TextureCoordinate) * 0.5f);
				if (co < 0) continue;
				Vector3 n = Vector3.Cross(b - a, d - a);
				float aire = n.Length();
				if (aire < 0.001f) continue;
				n /= -aire;
				int nu = Math.Max(1, (int)MathF.Ceiling((b - a).Length() / 0.45f)), nv = Math.Max(1, (int)MathF.Ceiling((d - a).Length() / 0.45f));
				for (int i = 0; i < nu; i++)
					for (int j = 0; j < nv; j++)
					{
						Vector3 x = a + (b - a) * ((i + 0.5f) / nu) + (d - a) * ((j + 0.5f) / nv);
						Vector3 g = (x - e.De0) / t0;
						pts.Add((new Vector3((1f - g.X) * l, (1f - g.Y) * h, g.Z * p), n, co, aire / (nu * nv)));
					}
			}
			var sorties = tranches.Select(_ => new List<VertexPositionColorTexture>()).ToArray();
			if (pts.Count < 20) return sorties;

			// Six dessins : 0 devant, 1 derrière, 2 et 3 côtés, 4 dessus, 5 dessous.
			var prof = new Dictionary<(int, int, int, int), (float D, int C)>();
			const int fin = 3;
			foreach (var (g, n, c, _) in pts)
				for (int f = 0; f < 6; f++)
				{
					float d = f switch { 0 => g.Z, 1 => p - g.Z, 2 => l - g.X, 3 => g.X, 4 => h - g.Y, _ => g.Y };
					float s = f switch { 0 => n.Z, 1 => -n.Z, 2 => n.X, 3 => -n.X, 4 => n.Y, _ => -n.Y };
					float fond = f < 2 ? p : f < 4 ? l : h;
					if (s < 0.3f || d < fond * 0.5f) continue;
					float u = f < 2 || f > 3 ? g.X : g.Z, v = f > 3 ? g.Z : g.Y;
					var k = (f, (int)MathF.Floor(u * fin), (int)MathF.Floor(v * fin), 0);
					if (!prof.TryGetValue(k, out var o) || o.D < d) prof[k] = (d, c);
				}
			int La(int f) => f is 2 or 3 ? p : l;
			int Ha(int f) => f > 3 ? p : h;
			var peint = new int[6][,];
			for (int f = 0; f < 6; f++)
			{
				peint[f] = new int[La(f), Ha(f)];
				for (int i = 0; i < La(f); i++)
					for (int j = 0; j < Ha(f); j++)
					{
						var n = new Dictionary<int, int>();
						int plein = 0;
						for (int a = 0; a < fin; a++)
							for (int b = 0; b < fin; b++)
								if (prof.TryGetValue((f, i * fin + a, j * fin + b, 0), out var o)) { plein++; n[o.C] = n.GetValueOrDefault(o.C) + 1; }
						peint[f][i, j] = plein * 2 > fin * fin ? n.OrderByDescending(x => x.Value * 1000 + teintes[x.Key].N).First().Key : -1;
					}
			}

			var cotes = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
			bool Dedans(int i, int j, int k) => i >= 0 && i < l && j >= 0 && j < h && k >= 0 && k < p && !e.Coupe(i, j, k);

			// Les cubes qui dépassent.
			var cubes = new Dictionary<(int, int, int), Dictionary<int, float>>();
			if (e.Cubes)
				foreach (var (g, n, c, a) in pts)
				{
					Vector3 q = g + new Vector3(n.X, n.Y, -n.Z) * 0.25f; // un peu à l'intérieur
					int i = (int)MathF.Floor(q.X), j = (int)MathF.Floor(q.Y), k = (int)MathF.Floor(q.Z);
					if (i >= 0 && i < l && j >= 0 && j < h && k >= 0 && k < p || j >= h || j > e.CubesJusque) continue;
					if (!cubes.TryGetValue((i, j, k), out var v)) cubes[(i, j, k)] = v = new();
					v[c] = v.GetValueOrDefault(c) + a / (pas.X * pas.Y);
				}
			foreach (var k in cubes.Where(x => x.Value.Values.Sum() < e.Seuil).Select(x => x.Key).ToList()) cubes.Remove(k);

			if (e.Cornes > 0 && pts.Count > 0)
			{
				foreach (var k in cubes.Keys.Where(k => k.Item2 < 2 && k.Item2 > -4).ToList()) cubes.Remove(k); // elles remplacent les bouts mal formés
				int clair = pts.Where(q => q.G.Y < h * 0.5f).GroupBy(q => q.C).Where(q => q.Count() * 40 > pts.Count).OrderByDescending(q => teintes[q.Key].C.R * 3 + teintes[q.Key].C.G * 6 + teintes[q.Key].C.B).Select(q => q.Key).DefaultIfEmpty(pts[0].C).First();
				void Cube(int i, int j, int k) => cubes[(i, j, k)] = new() { [clair] = 1000f };
				if (e.Cornes == 1) foreach (int s in new[] { 0, 1 })
				{
					int X(int n) => s == 0 ? -1 - n : l + n;
					Cube(X(0), 1, 4); Cube(X(1), 1, 4); Cube(X(1), 0, 4); Cube(X(1), -1, 4);
				}
				else for (int k = 2; k < 7; k++) { Cube(3, -1, k); Cube(4, -1, k); }
			}

			// Un cube doit tenir au personnage, directement ou par ses voisins : rien ne flotte.
			var tenus = new HashSet<(int, int, int)>();
			var suite = new Queue<(int, int, int)>(cubes.Keys.Where(c => cotes.Any(d => Dedans(c.Item1 + d.Item1, c.Item2 + d.Item2, c.Item3 + d.Item3))));
			while (suite.Count > 0)
			{
				var c = suite.Dequeue();
				if (!tenus.Add(c)) continue;
				foreach (var d in cotes) if (cubes.ContainsKey((c.Item1 + d.Item1, c.Item2 + d.Item2, c.Item3 + d.Item3))) suite.Enqueue((c.Item1 + d.Item1, c.Item2 + d.Item2, c.Item3 + d.Item3));
			}
			foreach (var c in cubes.Keys.Where(c => !tenus.Contains(c)).ToList()) cubes.Remove(c);

			// Peu de teintes, comme sur un skin : les voisines se confondent.
			var usage = new Dictionary<int, float>();
			foreach (var t in peint) foreach (int c in t) if (c >= 0) usage[c] = usage.GetValueOrDefault(c) + 1;
			foreach (var c in cubes.Values) { int m = c.OrderByDescending(x => x.Value).First().Key; usage[m] = usage.GetValueOrDefault(m) + 1; }
			if (usage.Count == 0) return sorties;
			float Ecart(int a, int b) { Vector3 x = teintes[a].C.ToVector3() - teintes[b].C.ToVector3(); return x.X * x.X * 0.9f + x.Y * x.Y * 1.4f + x.Z * x.Z * 0.7f; }
			var gardees = new List<int> { usage.OrderByDescending(x => x.Value).First().Key };
			while (gardees.Count < e.Teintes)
			{
				var s = usage.Keys.Where(k => !gardees.Contains(k)).Select(k => (k, w: gardees.Min(o => Ecart(k, o)) * MathF.Sqrt(usage[k]))).OrderByDescending(x => x.w).FirstOrDefault();
				if (s.w < 0.012f) break;
				gardees.Add(s.k);
			}
			int Net(int c) => c < 0 ? -1 : gardees.OrderBy(o => Ecart(c, o)).First();
			for (int f = 0; f < 6; f++)
			{
				int[,] t = peint[f];
				for (int i = 0; i < La(f); i++) for (int j = 0; j < Ha(f); j++) t[i, j] = Net(t[i, j]);
				if (e.Miroir && f is 0 or 1 or 4) // de face, les deux moitiés se répondent
					for (int i = 0; i < La(f) / 2; i++) for (int j = 0; j < Ha(f); j++)
					{
						int a = t[i, j], b = t[La(f) - 1 - i, j];
						if (a == b) continue;
						int m = a < 0 ? b : b < 0 ? a : usage.GetValueOrDefault(a) >= usage.GetValueOrDefault(b) ? a : b;
						t[i, j] = t[La(f) - 1 - i, j] = m;
					}
				if (e.Boucher) // un casque ne laisse pas voir le crâne par des trous
					for (int tour = 0; tour < 3; tour++)
					{
						var u = (int[,])t.Clone();
						for (int i = 0; i < La(f); i++) for (int j = 0; j < Ha(f); j++)
						{
							if (t[i, j] >= 0 || f == 0 && j > 2) continue;
							var v = new List<int>();
							int bord = 0;
							foreach (var (a, b) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
							{
								int x = i + a, y = j + b;
								if (x < 0 || x >= La(f) || y < 0) bord++;
								else if (y < Ha(f) && t[x, y] >= 0) v.Add(t[x, y]);
							}
							if (v.Count + bord >= 3 && v.Count > 0 || v.Count >= 2 && j < Ha(f) / 2) u[i, j] = v.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;
						}
						t = u;
					}
				if (e.Boucher) // le contour noir du dessin d'origine n'a rien à faire sur les arêtes
				{
					float Clarte(int x) => teintes[x].C.R * 3 + teintes[x].C.G * 6 + teintes[x].C.B;
					var u = (int[,])t.Clone();
					for (int i = 0; i < La(f); i++) for (int j = 0; j < Ha(f); j++)
					{
						bool bx = i == 0 || i == La(f) - 1, by = j == 0 || f == 4 && j == Ha(f) - 1;
						if (!bx && !by || f == 0 && j > 3 || t[i, j] < 0) continue;
						int d = t[Math.Clamp(i, 1, La(f) - 2), f == 4 ? Math.Clamp(j, 1, Ha(f) - 2) : Math.Max(j, 1)], d2 = t[Math.Clamp(i, 2, La(f) - 3), f == 4 ? Math.Clamp(j, 2, Ha(f) - 3) : Math.Max(j, 2)];
						if (d >= 0 && d2 >= 0 && Clarte(d2) > Clarte(d)) d = d2;
						if (d >= 0 && Clarte(t[i, j]) < Clarte(d) * 0.5f) u[i, j] = d;
					}
					t = u;
				}
				if (e.Boucher && f == 4) // le dessus est lissé : la couleur la plus présente autour l'emporte
					for (int tour = 0; tour < 2; tour++)
					{
						var u = (int[,])t.Clone();
						for (int i = 0; i < La(f); i++) for (int j = 0; j < Ha(f); j++)
						{
							var v = new Dictionary<int, int>();
							int rien = 0, vus = 0;
							for (int x = i - 1; x <= i + 1; x++) for (int y = j - 1; y <= j + 1; y++)
								if (x >= 0 && x < La(f) && y >= 0 && y < Ha(f)) { vus++; if (t[x, y] < 0) rien++; else v[t[x, y]] = v.GetValueOrDefault(t[x, y]) + (x == i && y == j ? 2 : 1); }
							if (v.Count > 0 && rien * 5 < vus * 4) u[i, j] = v.OrderByDescending(q => q.Value).First().Key;
						}
						t = u;
					}
				var neuf = (int[,])t.Clone(); // un pixel tout seul est du bruit
				for (int i = 0; i < La(f); i++) for (int j = 0; j < Ha(f); j++)
				{
					var v = new List<int>();
					foreach (var (a, b) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (i + a >= 0 && i + a < La(f) && j + b >= 0 && j + b < Ha(f)) v.Add(t[i + a, j + b]);
					if (v.Contains(t[i, j])) continue;
					var top = v.GroupBy(x => x).OrderByDescending(x => x.Count()).First();
					if (top.Count() >= 3) neuf[i, j] = top.Key;
				}
				peint[f] = neuf;
				if (e.Boucher && f is > 0 and < 5) for (int i = 0; i < La(f); i++) for (int j = 0; j < (f == 4 ? Ha(f) : 4); j++) if (neuf[i, j] < 0) Trous++;
			}

			for (int tr = 0; tr < tranches.Length; tr++) Poser(sorties[tr], tranches[tr].J0, tranches[tr].J1);
			return sorties;

			void Poser(List<VertexPositionColorTexture> sortie, int j0, int j1)
			{
			void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, int t)
			{
				float o = n.Y > 0.5f ? 1f : n.Y < -0.5f ? 0.62f : MathF.Abs(n.X) > 0.5f ? 0.84f : 0.93f;
				var k = new Color(o, o, o, 1f);
				if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f) (b, d) = (d, b);
				Vector2 u = teintes[t].U;
				sortie.Add(new(a, k, u)); sortie.Add(new(b, k, u)); sortie.Add(new(c, k, u)); sortie.Add(new(d, k, u));
			}
			Vector3 P(float i, float j, float k) => new(e.Bas.X + (l - i) * pas.X, e.Bas.Y + e.Taille.Y - j * pas.Y, e.Bas.Z + k * pas.Z);
			bool Plein(int i, int j, int k) => i >= 0 && i < l && j >= j0 && j < Math.Min(h, j1) && k >= 0 && k < p && !e.Coupe(i, j, k);
			// Une case est couverte dès qu'une de ses faces visibles est peinte : toute la case gonfle, sans fente aux coins.
			int Peinture(int f, int i, int j, int k) => peint[f][f is 2 or 3 ? k : i, f > 3 ? k : j];
			var sens = new[] { (0, 0, 1), (0, 0, -1), (-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0) };
			var normales = new[] { Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY };
			for (int i = 0; i < l; i++) for (int j = j0; j < Math.Min(h, j1); j++) for (int k = 0; k < p; k++)
			{
				if (!Plein(i, j, k)) continue;
				for (int f = 0; f < 6; f++)
				{
					var (di, dj, dk) = sens[f];
					if (Plein(i + di, j + dj, k + dk)) continue;
					int t = Peinture(f, i, j, k);
					if (t < 0 || cubes.ContainsKey((i + di, j + dj, k + dk))) continue;
					Vector3 A = P(i, j, k), B = P(i + 1, j + 1, k + 1), n = normales[f];
					Vector3[] q = f switch
					{
						0 => new[] { new Vector3(A.X, A.Y, B.Z), new(B.X, A.Y, B.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z) },
						1 => new[] { new Vector3(B.X, A.Y, A.Z), new(A.X, A.Y, A.Z), new(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z) },
						2 => new[] { new Vector3(A.X, A.Y, A.Z), new(A.X, A.Y, B.Z), new(A.X, B.Y, B.Z), new(A.X, B.Y, A.Z) },
						3 => new[] { new Vector3(B.X, A.Y, B.Z), new(B.X, A.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z) },
						4 => new[] { new Vector3(A.X, A.Y, A.Z), new(B.X, A.Y, A.Z), new(B.X, A.Y, B.Z), new(A.X, A.Y, B.Z) },
						_ => new[] { new Vector3(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z) }
					};
					Vector3 milieu = (q[0] + q[2]) * 0.5f;
					var o = q.Select(x => x + n * e.Relief).ToArray();
					Face(o[0], o[1], o[2], o[3], n, t);
					for (int a = 0; a < 4; a++)
					{
						Vector3 bord = Vector3.Normalize((q[a] + q[(a + 1) % 4]) * 0.5f - milieu);
						int vi = i - (int)MathF.Round(bord.X), vj = j - (int)MathF.Round(bord.Y), vk = k + (int)MathF.Round(bord.Z);
						if (Plein(vi, vj, vk) && !Plein(vi + di, vj + dj, vk + dk) && Peinture(f, vi, vj, vk) >= 0) continue; // la case d'à côté est au même niveau
						Face(q[a], q[(a + 1) % 4], o[(a + 1) % 4], o[a], bord, t);
					}
				}
			}
			foreach (var ((i, j, k), v) in cubes)
			{
				if (j0 > 0 && j < j0 || j >= j1) continue;
				int t = Net(v.OrderByDescending(x => x.Value).First().Key);
				Vector3 A = P(i, j, k), B = P(i + 1, j + 1, k + 1);
				// Le cube recouvre aussi le relief de la couche.
				for (int f = 0; f < 6; f++)
				{
					var (di, dj, dk) = sens[f];
					if (cubes.ContainsKey((i + di, j + dj, k + dk)) || Plein(i + di, j + dj, k + dk)) continue;
					Vector3 n = normales[f];
					switch (f)
					{
						case 0: Face(new(A.X, A.Y, B.Z), new(B.X, A.Y, B.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z), n, t); break;
						case 1: Face(new(B.X, A.Y, A.Z), new(A.X, A.Y, A.Z), new(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z), n, t); break;
						case 2: Face(new(A.X, A.Y, A.Z), new(A.X, A.Y, B.Z), new(A.X, B.Y, B.Z), new(A.X, B.Y, A.Z), n, t); break;
						case 3: Face(new(B.X, A.Y, B.Z), new(B.X, A.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z), n, t); break;
						case 4: Face(new(A.X, A.Y, A.Z), new(B.X, A.Y, A.Z), new(B.X, A.Y, B.Z), new(A.X, A.Y, B.Z), n, t); break;
						default: Face(new(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z), n, t); break;
					}
				}
			}
			}
		}
	}
}
