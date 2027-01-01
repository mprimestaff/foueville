using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Rendering.PlayerModel;

namespace Foueville
{
	// Les armures sculptées : de vraies pièces (casque, épaulières, plastron, cape, jambières) posées sur le joueur,
	// avec ou sans skin. Elles suivent l'épaule, le coude et la cuisse comme le reste du corps.
	public static class Forge
	{
		public enum Ou { Tete, Torse, BrasHaut, BrasBas, JambeHaut, JambeBas, BrasHaut2, BrasBas2, JambeHaut2, JambeBas2 }
		public class Piece { public int L, H, N; public bool Leger; /* oreilles, lunettes : la tête garde sa taille */ public Color[] Dessin, Lueur; public byte[] G; public Vector3[] P; public Vector2[] T; public Color[] Ton; public float[] Bas = { 99f, 99f, 99f }, Haut = { -99f, -99f, -99f }; /* hauteurs couvertes : torse, bras, jambes */ }

		private static byte[] _octets;
		private static readonly Dictionary<(int, int), (int Ou, int Taille, bool Leger)> _places = new();
		private static readonly Dictionary<(int, int), Piece> _lues = new();
		private static readonly Ou[][] Morceaux = { new[] { Ou.Tete }, new[] { Ou.Torse, Ou.BrasHaut, Ou.BrasBas, Ou.BrasHaut2, Ou.BrasBas2 }, new[] { Ou.JambeHaut, Ou.JambeBas, Ou.JambeHaut2, Ou.JambeBas2 } };

		public static void Charger(Mod mod)
		{
			if (Main.dedServ || !mod.FileExists("Modeles/armures.bin")) return;
			_octets = mod.GetFileBytes("Modeles/armures.bin");
			Situer();
		}

		private static void Situer()
		{
			_places.Clear(); _lues.Clear();
			using var r = new BinaryReader(new MemoryStream(_octets));
			for (int n = r.ReadInt32(); n > 0; n--)
			{
				int quoi = r.ReadByte(), numero = r.ReadInt16(), taille = r.ReadInt32();
				_places[(quoi & 7, numero)] = ((int)r.BaseStream.Position, taille, (quoi & 8) != 0);
				r.BaseStream.Position += taille;
			}
		}

		public static void Vider() { _octets = null; _places.Clear(); _lues.Clear(); }

		// quoi : 0 la tête, 1 le torse, 2 les jambes.
		public static Piece Trouver(int quoi, int numero)
		{
			if (numero <= 0 || _octets == null || !_places.TryGetValue((quoi, numero), out var ou)) return null;
			lock (_lues)
			{
				if (_lues.TryGetValue((quoi, numero), out Piece p)) return p;
				using var r = new BinaryReader(new System.IO.Compression.DeflateStream(new MemoryStream(_octets, ou.Ou, ou.Taille), System.IO.Compression.CompressionMode.Decompress));
				p = new Piece { L = r.ReadUInt16(), H = r.ReadUInt16(), Leger = ou.Leger };
				var teintes = new Color[r.ReadUInt16()];
				var eclats = new Color[teintes.Length]; // ce qui brille dans le noir : yeux, énergie, flammes
				bool brille = false;
				for (int i = 0; i < teintes.Length; i++)
				{
					teintes[i] = new Color(r.ReadByte(), r.ReadByte(), r.ReadByte());
					int force = r.ReadByte();
					if (force == 0) continue;
					(eclats[i], brille) = (new Color(teintes[i].R * force / 255, teintes[i].G * force / 255, teintes[i].B * force / 255), true);
				}
				p.Dessin = new Color[p.L * p.H];
				if (brille) p.Lueur = new Color[p.Dessin.Length];
				for (int i = 0; i < p.Dessin.Length; i++) { int t = r.ReadByte(); p.Dessin[i] = teintes[t]; if (brille) p.Lueur[i] = eclats[t]; }
				int n = p.N = r.ReadUInt16();
				p.G = r.ReadBytes(n);
				(p.P, p.T, p.Ton) = (new Vector3[n * 4], new Vector2[n * 4], new Color[n]);
				for (int i = 0; i < n * 4; i++) p.P[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 128f;
				for (int i = 0; i < n * 4; i++)
				{
					int d = Membre((Ou)p.G[i / 4]);
					if (d >= 0) (p.Bas[d], p.Haut[d]) = (Math.Min(p.Bas[d], p.P[i].Y), Math.Max(p.Haut[d], p.P[i].Y));
				}
				for (int i = 0; i < n * 4; i++) p.T[i] = new Vector2(r.ReadUInt16(), r.ReadUInt16()) / 16f;
				for (int i = 0; i < n; i++)
				{
					Vector3 m = Vector3.Cross(p.P[i * 4 + 2] - p.P[i * 4], p.P[i * 4 + 1] - p.P[i * 4]);
					m = m.LengthSquared() > 1e-9f ? Vector3.Normalize(m) : Vector3.Up;
					float t = m.X * m.X * 0.84f + m.Z * m.Z * 0.93f + m.Y * m.Y * (m.Y > 0f ? 1f : 0.62f);
					p.Ton[i] = new Color(t, t, t, 1f);
				}
				return _lues[(quoi, numero)] = p;
			}
		}

		// Les dessins des pièces portées, empilés sous l'image du joueur.
		public static (int large, int haut) Empiler(Piece[] portees)
		{
			int l = 0, h = 0;
			foreach (Piece p in portees) if (p != null) { l = Math.Max(l, p.L); h += p.H; }
			return (l, h);
		}

		public static bool Brille(Piece[] portees) => portees.Any(p => p?.Lueur != null);

		public static int[] Verser(Piece[] portees, Color[] image, int l, int y, bool lueur = false)
		{
			var ou = new int[portees.Length];
			for (int q = 0; q < portees.Length; q++)
				if (portees[q] is { } p)
				{
					ou[q] = y;
					Color[] source = lueur ? p.Lueur : p.Dessin;
					if (source != null) for (int j = 0; j < p.H; j++) Array.Copy(source, j * p.L, image, (y + j) * l, p.L);
					y += p.H;
				}
			return ou;
		}

		// Sous une armure, le corps s'affine un peu : ni peau ni pantalon ne traversent le métal.
		// Seulement là où la pièce couvre : sous un gilet les bras gardent leur taille, sous un short les mollets aussi.
		private static int Membre(Ou o) => o switch { Ou.Tete => -1, Ou.Torse => 0, Ou.BrasHaut or Ou.BrasBas or Ou.BrasHaut2 or Ou.BrasBas2 => 1, _ => 2 };

		public static Vector3 Serrer(Piece sur, Vector3 p, int quoi, bool torse, float cote)
		{
			int d = quoi == 2 ? 2 : torse ? 0 : 1;
			if (sur == null || sur.Leger || quoi > 0 && (p.Y < sur.Bas[d] - 1.6f || p.Y > sur.Haut[d] + 1.6f)) return p;
			if (quoi == 0) return new Vector3(p.X * 0.775f, 27.4f + (p.Y - 27f) * 0.8f, p.Z * 0.775f);
			if (torse) return new Vector3(p.X * 0.86f, p.Y, p.Z * 0.82f);
			float axe = (quoi == 2 ? 4f : 9.3f) * MathF.Sign(cote);
			return new Vector3(axe + (p.X - axe) * (quoi == 2 ? 0.64f : 0.74f), quoi == 2 ? 0.6f + p.Y * 0.95f : p.Y, p.Z * (quoi == 2 ? 0.56f : 0.7f));
		}

		public static void Ajouter(List<VertexPositionColorTexture> v, Piece p, int y0, int l, int h, float sens, params Ou[] morceaux)
		{
			if (p == null) return;
			for (int f = 0; f < p.N; f++)
			{
				if (Array.IndexOf(morceaux, (Ou)p.G[f]) < 0) continue;
				for (int k = 0; k < 4; k++)
				{
					int i = f * 4 + (sens < 0f ? (4 - k) % 4 : k);
					Vector3 a = p.P[i];
					v.Add(new(new Vector3(a.X * sens, a.Y, a.Z), p.Ton[f], new Vector2(p.T[i].X / l, (p.T[i].Y + y0) / h)));
				}
			}
		}

		// Quel morceau de la sculpture va avec quelle pièce du corps.
		public static (int quoi, Ou[] morceaux) Pour(string piece) => piece switch
		{
			"head" => (0, Morceaux[0]), "chest" => (1, new[] { Ou.Torse }),
			"near arm" => (1, new[] { Ou.BrasHaut, Ou.BrasBas }), "far arm" => (1, new[] { Ou.BrasHaut2, Ou.BrasBas2 }),
			"near arm upper" => (1, new[] { Ou.BrasHaut }), "near arm lower" => (1, new[] { Ou.BrasBas }), "far arm upper" => (1, new[] { Ou.BrasHaut2 }), "far arm lower" => (1, new[] { Ou.BrasBas2 }),
			"near leg" => (2, new[] { Ou.JambeHaut, Ou.JambeBas }), "far leg" => (2, new[] { Ou.JambeHaut2, Ou.JambeBas2 }),
			"cuisse near leg" => (2, new[] { Ou.JambeHaut }), "cuisse far leg" => (2, new[] { Ou.JambeHaut2 }),
			_ => (-1, null)
		};

		// ---- Joueur sans skin : on dessine le personnage de Terraria sans l'armure plate, puis on pose la vraie par-dessus.
		private static readonly MethodInfo _copie = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

		public static PlayerLook Deshabiller(PlayerLook l)
		{
			bool t = Trouver(0, l.Head) != null, c = Trouver(1, l.Body) != null, j = Trouver(2, l.Legs) != null;
			if (!t && !c && !j) return l;
			var n = (PlayerLook)_copie.Invoke(l, null);
			if (t)
			{
				if (!l.HeadFullHair && !l.HeadHatHair) n.HidesHair = true;
				(n.Head, n.HeadDrawsFace, n.HeadFullHair, n.HeadHatHair, n.HeadBehind) = (0, true, false, false, -1);
			}
			if (c) (n.Body, n.BodyHidesHands, n.BodyHidesArms, n.HidesTopSkin, n.BodyShouldersWhileJumping) = (0, false, false, false, true);
			if (j) (n.Legs, n.HidesBottomSkin, n.LegsOverride) = (0, false, false);
			return n;
		}

		public static void Poser(PlayerSculpt.Model m, int tete, int corps, int jambes)
		{
			Piece[] portees = { Trouver(0, tete), Trouver(1, corps), Trouver(2, jambes) };
			if (portees.All(p => p == null) || m == null || m.Body.Vertices.Length == 0 || m.Pieces.Any(p => p.Name == "statue")) return;
			var (pl, ph) = Empiler(portees);
			int l0 = m.ColoursWide, h0 = m.ColoursTall, l = Math.Max(l0, pl), h = h0 + ph;
			Color[] Agrandir(Color[] a)
			{
				var r = new Color[l * h];
				for (int y = 0; y < h0; y++) Array.Copy(a, y * l0, r, y * l, l0);
				return r;
			}
			var image = Agrandir(m.Colours);
			if (m.Glow != null) m.Glow = Agrandir(m.Glow); else if (Brille(portees)) m.Glow = new Color[l * h];
			if (m.Glow != null) Verser(portees, m.Glow, l, h0, true);
			int[] ou = Verser(portees, image, l, h0);
			var k = new Vector2((float)l0 / l, (float)h0 / h);
			VertexPositionColorTexture[] Reprendre(VertexPositionColorTexture[] v, bool cuisses, params List<PlayerSculpt.Piece>[] listes)
			{
				var r = new List<VertexPositionColorTexture>(v.Length + 4096);
				foreach (List<PlayerSculpt.Piece> liste in listes)
					foreach (PlayerSculpt.Piece p in liste)
					{
						int debut = r.Count / 4;
						var (q, morceaux) = Pour(cuisses && liste == m.Thighs ? "cuisse " + p.Name : p.Name);
						bool sous = q >= 0 && portees[q] is { Leger: false };
						for (int i = p.First * 4; i < (p.First + p.Quads) * 4 && i < v.Length; i++)
						{
							var w = v[i];
							w.TextureCoordinate *= k;
							if (sous) w.Position = Serrer(portees[q], w.Position, q, morceaux[0] == Ou.Torse, p.Joint.X);
							r.Add(w);
						}
						// Le bras « proche » n'est pas toujours du même côté.
						float sens = p.Name.StartsWith("near") && p.Joint.X < 0f || p.Name.StartsWith("far") && p.Joint.X > 0f ? -1f : 1f;
						if (q >= 0) Ajouter(r, portees[q], ou[q], l, h, sens, morceaux);
						if (q >= 0 && portees[q]?.Lueur != null) p.Glows = true;
						(p.First, p.Quads) = (debut, r.Count / 4 - debut);
					}
				return r.ToArray();
			}
			m.Body.Vertices = Reprendre(m.Body.Vertices, false, m.Pieces);
			m.Bent = Reprendre(m.Bent, true, m.Halves, m.Thighs);
			m.Body.Quads = m.Body.Vertices.Length / 4;
			(m.Colours, m.ColoursWide, m.ColoursTall) = (image, l, h);
		}
	}
}
