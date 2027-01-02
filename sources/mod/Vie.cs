using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using TerraVoxel.World;

namespace Foueville
{
	// La vie du village : de la fumée aux cheminées, des oiseaux sur les toits, des guirlandes de lanternes autour de la place.
	// Tout est dessiné chez le joueur ; rien n'est posé dans le monde.
	public static class Vie
	{
		private const int Images = 12;
		private static readonly object[] _fumee = new object[Images];
		private static readonly object[][] _oiseaux = new object[3][];
		private static object _cheminee, _guirlande, _allumee, _attache, _mat;
		private static readonly Dictionary<(int, int), (Vector3 Faite, double Vu)> _toits = new();
		private static readonly Oiseau[] _vols = Enumerable.Range(0, 7).Select(i => new Oiseau { Graine = i * 1.7f, Couleur = i % 3 }).ToArray();

		private class Oiseau { public Vector3 De, A; public double Depart, Repart; public float Graine, Cap; public int Couleur; public bool Pret; }

		public static void Vider()
		{
			Humeur.Vider(); Ascenseurs.Vider(); Meubles.Vider(); Armes.Vider(); Failles.Vider();
			Array.Clear(_fumee); Array.Clear(_oiseaux); _toits.Clear();
			_cheminee = _guirlande = _allumee = _attache = _mat = null;
			foreach (Oiseau o in _vols) o.Pret = false;
		}

		internal static Action<object, List<Grappins.Quad>, Color[]> Temoin; // le banc d'essai note les modèles fabriqués
		internal static object Corps(List<Grappins.Quad> f, float taille, params Color[] teintes)
		{
			if (Main.dedServ) return (f, teintes); // le banc dessine sans carte graphique
			var pal = new Texture2D(Main.instance.GraphicsDevice, teintes.Length, 1);
			pal.SetData(teintes);
			object fait = Grappins.Corps(f, pal, 1, 1, taille);
			Temoin?.Invoke(fait, f, teintes);
			return fait; // les teintes sont déjà données en fraction
		}

		// ---- Les modèles ----

		internal static List<Grappins.Quad> Bouffees(int n)
		{
			var f = new List<Grappins.Quad>();
			const int nb = 7;
			for (int i = 0; i < nb; i++)
			{
				float u = (i + n / (float)Images) / nb, g = 0.12f + 0.3f * u;
				if (u > 0.8f) g *= (1f - u) / 0.2f; // elle se dissipe
				float a = i * 2.4f;
				Grappins.Cube(f, new Vector3(0.9f * u * u + 0.14f * MathF.Sin(a + u * 5f), 0.2f + 5f * u, 0.14f * MathF.Cos(a + u * 4f)), new Vector3(g, g * 0.85f, g), i % 2 == 0 ? 0.25f : 0.75f);
			}
			return f;
		}

		internal static List<Grappins.Quad> Cheminee()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, new Vector3(0f, 0.35f, 0f), new Vector3(0.36f, 0.75f, 0.36f), 0.125f);
			Grappins.Cube(f, new Vector3(0f, 1.15f, 0f), new Vector3(0.45f, 0.1f, 0.45f), 0.375f);
			Grappins.Cube(f, new Vector3(0f, 1.27f, 0f), new Vector3(0.25f, 0.04f, 0.25f), 0.875f);
			foreach (var (x, y, z) in new[] { (0.365f, 0.1f, 0.12f), (0.365f, 0.55f, -0.14f), (-0.365f, 0.3f, 0.1f), (-0.365f, 0.75f, -0.1f) }) Grappins.Cube(f, new Vector3(x, y, z), new Vector3(0.01f, 0.09f, 0.16f), 0.625f);
			foreach (var (x, y, z) in new[] { (0.12f, 0.3f, 0.365f), (-0.14f, 0.7f, 0.365f), (0.1f, 0.15f, -0.365f), (-0.1f, 0.6f, -0.365f) }) Grappins.Cube(f, new Vector3(x, y, z), new Vector3(0.16f, 0.09f, 0.01f), 0.625f);
			return f;
		}

		// Un petit oiseau qui regarde vers +Z. pose : 0 posé, 1 ailes hautes, 2 à plat, 3 basses.
		internal static List<Grappins.Quad> Piaf(int pose)
		{
			var f = new List<Grappins.Quad>();
			void C(float x, float y, float z, float l, float h, float p, int t) => Grappins.Cube(f, new Vector3(x, y, z) / 16f, new Vector3(l, h, p) / 32f, (t + 0.5f) / 5f);
			float b = pose == 0 ? 2f : 0f;
			C(0, b + 2.2f, 0, 4, 4, 7, 0); C(0, b + 1.5f, 1.2f, 3.2f, 3, 5, 2); // corps et ventre
			C(0, b + 5f, 3f, 3.6f, 3.6f, 3.6f, 0); C(0, b + 4.4f, 3.5f, 3f, 2f, 3.4f, 2); C(0, b + 4.6f, 5.4f, 1f, 1f, 1.8f, 3); // tête, joue, bec
			C(1.85f, b + 5.4f, 3.6f, 0.3f, 1f, 1f, 4); C(-1.85f, b + 5.4f, 3.6f, 0.3f, 1f, 1f, 4);
			C(0, b + 2.6f, -4.8f, 2.4f, 0.8f, 4f, 1);
			if (pose == 0)
			{
				C(2.2f, 4.6f, -0.6f, 0.8f, 2.8f, 5.6f, 1); C(-2.2f, 4.6f, -0.6f, 0.8f, 2.8f, 5.6f, 1);
				C(0.9f, 0.9f, 0.4f, 0.5f, 1.8f, 0.5f, 3); C(-0.9f, 0.9f, 0.4f, 0.5f, 1.8f, 0.5f, 3);
				return f;
			}
			float p1 = pose == 1 ? 1.6f : pose == 2 ? 0.3f : -1.2f, p2 = pose == 1 ? 4.2f : pose == 2 ? 0.5f : -3.2f;
			foreach (int s in new[] { 1, -1 }) { C(s * 3.6f, 3.2f + p1, 0.2f, 4f, 0.8f, 4.4f, 1); C(s * 6.8f, 3.2f + p2, -0.2f, 3.4f, 0.7f, 3.2f, 0); }
			return f;
		}

		// Une guirlande de 16 blocs, de (0,0,0) à (16,0,0) : un fil qui pend et sept lanternes de couleurs.
		internal static List<Grappins.Quad> Guirlande()
		{
			var f = new List<Grappins.Quad>();
			float Y(float x) => -1.1f * (1f - MathF.Pow((x - 8f) / 8f, 2f));
			for (int i = 0; i < 32; i++) Grappins.Cube(f, new Vector3(i * 0.5f + 0.25f, Y(i * 0.5f + 0.25f), 0f), new Vector3(0.27f, 0.045f, 0.025f), 0.5f / 8f);
			for (int i = 1; i <= 7; i++)
			{
				float x = i * 2f, y = Y(x);
				int t = 2 + i % 3 * 2;
				void C(float dy, float r, float h, int c) => Grappins.Cube(f, new Vector3(x, y - dy, 0f), new Vector3(r, h, r), (c + 0.5f) / 8f);
				C(0.06f, 0.02f, 0.06f, 0); C(0.14f, 0.1f, 0.03f, 1); C(0.3f, 0.17f, 0.13f, t); C(0.3f, 0.13f, 0.16f, t + 1 > 7 ? 7 : t + 1); C(0.47f, 0.08f, 0.025f, 1);
			}
			return f;
		}

		// L'attache : un collier de fer autour de la pointe du lampadaire, avec les deux crochets des fils.
		internal static List<Grappins.Quad> Attache()
		{
			var f = new List<Grappins.Quad>();
			void C(float x, float y, float z, float a, float b, float d, int c) => Grappins.Cube(f, new Vector3(x, y, z), new Vector3(a, b, d), (c + 0.5f) / 3f);
			C(0f, 5.85f, 0f, 0.2f, 0.09f, 0.2f, 0); C(0f, 5.95f, 0f, 0.16f, 0.02f, 0.16f, 1);
			C(0f, 6.06f, 0f, 0.11f, 0.1f, 0.11f, 2);
			foreach (int k in new[] { -1, 1 }) { C(k * 0.25f, 5.85f, 0f, 0.07f, 0.05f, 0.05f, 1); C(0f, 5.85f, k * 0.25f, 0.05f, 0.05f, 0.07f, 1); }
			return f;
		}

		// Le mât de secours, si quelqu'un a cassé le lampadaire : les fils ne pendent jamais dans le vide.
		internal static List<Grappins.Quad> Mat()
		{
			var f = new List<Grappins.Quad>();
			void C(float y, float r, float h, int c) => Grappins.Cube(f, new Vector3(0f, y, 0f), new Vector3(r, h, r), (c + 0.5f) / 3f);
			C(0.15f, 0.28f, 0.15f, 0); C(0.4f, 0.2f, 0.1f, 1); C(3.1f, 0.12f, 2.8f, 0);
			return f;
		}

		private static void Preparer()
		{
			if (_cheminee != null) return;
			_cheminee = Corps(Cheminee(), 2f, new(126, 84, 72), new(92, 88, 96), new(104, 66, 58), new(30, 26, 30));
			for (int i = 0; i < Images; i++) _fumee[i] = Corps(Bouffees(i), 7f, new(214, 216, 222), new(190, 193, 202));
			Color[][] plumes =
			{
				new Color[] { new(70, 122, 206), new(44, 78, 156), new(232, 226, 214), new(226, 160, 52), new(18, 16, 24) },
				new Color[] { new(206, 52, 48), new(146, 30, 38), new(236, 138, 100), new(238, 176, 60), new(18, 16, 24) },
				new Color[] { new(152, 112, 78), new(104, 74, 54), new(224, 204, 172), new(214, 150, 70), new(18, 16, 24) }
			};
			for (int c = 0; c < 3; c++) _oiseaux[c] = Enumerable.Range(0, 4).Select(p => Corps(Piaf(p), 1f, plumes[c])).ToArray();
			_attache = Corps(Attache(), 7f, new(50, 50, 54), new(96, 96, 104), new(214, 172, 92));
			_mat = Corps(Mat(), 7f, new(50, 50, 54), new(96, 96, 104), new(214, 172, 92));
			_guirlande = Corps(Guirlande(), 17f, new(60, 46, 40), new(96, 74, 50), new(184, 60, 52), new(204, 92, 74), new(190, 142, 58), new(214, 172, 92), new(70, 128, 150), new(108, 166, 180));
			_allumee = Corps(Guirlande(), 17f, new(60, 46, 40), new(120, 92, 60), new(255, 112, 84), new(255, 190, 140), new(255, 200, 96), new(255, 238, 176), new(120, 214, 240), new(206, 246, 255));
		}

		// ---- Le dessin, une fois par image ----

		public static void Peindre(VoxelWorld w, Vector3 oeil, Action<object, Matrix, Vector3> dessin, Action<object, Matrix> brille)
		{
			if (!Etat.Fonde || Performance.Palier < 1) return;
			var c = new Vector3(Etat.X + 0.5f, Etat.Sol + 1, Etat.Z + 0.5f);
			if (Vector3.DistanceSquared(c, oeil) > 110f * 110f) return;
			Preparer();
			double t = Main.timeForVisualEffects / 60.0;

			bool nuit = !Main.dayTime;
			for (int k = 0; k < 4; k++)
			{
				float a = k * MathHelper.PiOver2;
				Matrix m = Matrix.CreateTranslation(-8f, 5.85f, -8f) * Matrix.CreateRotationY(a) * Matrix.CreateTranslation(c - oeil);
				if (nuit) brille(_allumee, m); else dessin(_guirlande, m, c + Vector3.Up * 5f);
				var (lx, lz) = (k % 2 == 0 ? -8 : 8, k < 2 ? -8 : 8);
				Vector3 pied = c + new Vector3(lx, 0f, lz);
				Matrix mp = Matrix.CreateTranslation(pied - oeil);
				dessin(_attache, mp, pied + Vector3.Up * 6f);
				if (w.IsLoaded(Etat.X + lx, Etat.Z + lz) && !Lampadaire(w, Etat.X + lx, Etat.Z + lz)) dessin(_mat, mp, pied + Vector3.Up * 3f);
			}

			var perchoirs = new List<Vector3>();
			int n = 0;
			foreach (var (x, z) in Village.Baties)
			{
				if (Faite(w, x, z, t) is not { } f) continue;
				perchoirs.Add(f + new Vector3(0f, 0f, 0f));
				Vector3 p = f + new Vector3(0f, 0f, 1f);
				if (!w.IsSolid((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y) - 1, (int)MathF.Floor(p.Z))) p = f; // pas de cheminée dans le vide
				if (p == f) perchoirs.RemoveAt(perchoirs.Count - 1);
				dessin(_cheminee, Matrix.CreateTranslation(p - oeil), p + Vector3.Up * 2f);
				float vent = Math.Clamp(Main.windSpeedCurrent, -1f, 1f);
				int image = (int)((t * 9.0 + n * 5) % Images);
				if (!Main.raining || n % 2 == 0) dessin(_fumee[image], Matrix.CreateScale(vent < 0f ? -1f : 1f, 1f, vent < 0f ? -1f : 1f) * Matrix.CreateTranslation(p + Vector3.Up * 1.2f - oeil), p + Vector3.Up * 3f);
				n++;
			}
			foreach (var (dx, dz) in new[] { (-8, -8), (8, -8), (-8, 8), (8, 8) }) perchoirs.Add(c + new Vector3(dx, 6.16f, dz));
			if (Fontaine.Debout) foreach (var (dx, dz) in new[] { (-4, -4), (4, 4) }) perchoirs.Add(c + new Vector3(dx, 3f, dz));
			if (!nuit && !Main.raining) foreach (Oiseau o in _vols) Voler(o, perchoirs, oeil, t, dessin); // la nuit et sous la pluie, ils dorment
			else foreach (Oiseau o in _vols) o.Pret = false;
		}

		internal static bool Lampadaire(VoxelWorld w, int x, int z) => w.TryGetObjectAt(x, Etat.Sol + 1, z, out ObjectRef o) && (o.Kind?.Tile == 92 || o.Kind?.Key?.StartsWith("Terraria:92:") == true);

		// Le point le plus haut du toit, relu de temps en temps.
		private static Vector3? Faite(VoxelWorld w, int x, int z, double t)
		{
			if (_toits.TryGetValue((x, z), out var c) && t - c.Vu < 8.0 && t >= c.Vu) return c.Faite.Y > 0f ? c.Faite : null;
			Vector3 f = default;
			int haut = Etat.Sol + 4, nb = 0;
			var s = Vector2.Zero;
			for (int dx = -9; dx <= 9; dx++)
				for (int dz = -9; dz <= 9; dz++)
				{
					if (!w.IsLoaded(x + dx, z + dz)) { _toits[(x, z)] = (default, t); return null; }
					int h = w.HighestSolid(x + dx, z + dz);
					if (h < haut || h > Etat.Sol + 26) continue;
					if (h > haut) (haut, nb, s) = (h, 0, Vector2.Zero);
					nb++; s += new Vector2(x + dx, z + dz);
				}
			if (nb > 0)
			{
				s /= nb;
				// la case du faîte la plus proche du milieu
				float mieux = float.MaxValue;
				for (int dx = -9; dx <= 9; dx++)
					for (int dz = -9; dz <= 9; dz++)
						if (w.HighestSolid(x + dx, z + dz) == haut && Vector2.DistanceSquared(s, new Vector2(x + dx, z + dz)) is var d && d < mieux) (mieux, f) = (d, new Vector3(x + dx + 0.5f, haut + 1, z + dz + 0.5f));
			}
			_toits[(x, z)] = (f, t);
			return nb > 0 ? f : null;
		}

		private static void Voler(Oiseau o, List<Vector3> ou, Vector3 oeil, double t, Action<object, Matrix, Vector3> dessin)
		{
			if (ou.Count < 2) return;
			Vector3 Autre() { for (int i = 0; i < 8; i++) { Vector3 p = ou[Main.rand.Next(ou.Count)]; if (Vector3.DistanceSquared(p, o.A) > 9f && _vols.All(q => q == o || Vector3.DistanceSquared(q.A, p) > 0.5f)) return p; } return o.A; }
			if (!o.Pret)
			{
				o.A = o.De = Vector3.Zero;
				o.A = Autre();
				if (o.A == Vector3.Zero) return;
				(o.De, o.Depart, o.Repart, o.Cap, o.Pret) = (o.A, t - 100.0, t + 3.0 + o.Graine * 2.0, o.Graine * 2f, true);
			}
			float dist = Vector3.Distance(o.De, o.A), duree = Math.Max(1.2f, dist / 7f), u = dist < 0.1f ? 1f : (float)((t - o.Depart) / duree);
			if (t < o.Depart) o.Pret = false;
			if (u >= 1f && (t > o.Repart || Vector3.DistanceSquared(oeil, o.A) < 30f)) // l'envie de bouger, ou quelqu'un de trop près
			{
				Vector3 p = Autre();
				(o.De, o.A, o.Depart, o.Repart) = (o.A, p, t, t + 8.0 + Main.rand.NextDouble() * 16.0);
				return;
			}
			if (u >= 1f)
			{
				double k = t * 0.7 + o.Graine;
				float tete = o.Cap + 0.9f * MathF.Round(MathF.Sin((float)k) * 1.4f) * 0.5f, saut = Math.Max(0f, MathF.Sin((float)(k * 9.0)) - 0.9f) * ((int)k % 3 == 0 ? 0.9f : 0f);
				dessin(_oiseaux[o.Couleur][0], Matrix.CreateRotationY(tete) * Matrix.CreateTranslation(o.A + Vector3.Up * saut - oeil), o.A + Vector3.Up);
				return;
			}
			float e = u * u * (3f - 2f * u), arc = Math.Min(5f, 1.5f + dist * 0.16f);
			Vector3 P(float s) => Vector3.Lerp(o.De, o.A, s) + Vector3.Up * (arc * 4f * s * (1f - s)) + Vector3.Normalize(Vector3.Cross(o.A - o.De + new Vector3(0.01f, 0f, 0f), Vector3.Up)) * (MathF.Sin(s * MathF.PI) * 3f * MathF.Sin(o.Graine * 3f));
			Vector3 ici = P(e), v = P(Math.Min(1f, e + 0.02f)) - P(Math.Max(0f, e - 0.02f));
			o.Cap = MathF.Atan2(v.X, v.Z);
			float pique = -MathF.Atan2(v.Y, MathF.Sqrt(v.X * v.X + v.Z * v.Z) + 0.001f);
			bool plane = v.Y < 0f && e is > 0.6f and < 0.9f;
			int pose = plane ? 2 : new[] { 1, 2, 3, 2 }[(int)(t * 16.0 + o.Graine * 4f) & 3];
			dessin(_oiseaux[o.Couleur][pose], Matrix.CreateRotationX(Math.Clamp(pique, -0.7f, 0.7f)) * Matrix.CreateRotationY(o.Cap) * Matrix.CreateTranslation(ici - oeil), ici);
		}
	}
}
