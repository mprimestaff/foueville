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
		public enum Ou { Tete, Torse, BrasHaut, BrasBas, JambeHaut, JambeBas, BrasHaut2, BrasBas2, JambeHaut2, JambeBas2, AileD, AileG, Cape, Ballon, Queue }
		public class Piece { public int L, H, N; public bool Leger; /* oreilles, lunettes : la tête garde sa taille */ public Color[] Dessin, Lueur; public byte[] G; public Vector3[] P; public Vector2[] T; public Color[] Ton; public float[] Bas = { 99f, 99f, 99f }, Haut = { -99f, -99f, -99f }; /* hauteurs couvertes : torse, bras, jambes */ }

		private static byte[] _octets, _bijoux;
		private static readonly Dictionary<(int, int), (int Ou, int Taille, bool Leger)> _places = new();
		private static readonly Dictionary<(int, int), Piece> _lues = new();
		private static readonly Ou[][] Morceaux = { new[] { Ou.Tete }, new[] { Ou.Torse, Ou.BrasHaut, Ou.BrasBas, Ou.BrasHaut2, Ou.BrasBas2 }, new[] { Ou.JambeHaut, Ou.JambeBas, Ou.JambeHaut2, Ou.JambeBas2 } };

		public static void Charger(Mod mod)
		{
			if (Main.dedServ || !mod.FileExists("Modeles/armures.bin")) return;
			_octets = mod.GetFileBytes("Modeles/armures.bin");
			if (mod.FileExists("Modeles/accessoires.bin")) _bijoux = mod.GetFileBytes("Modeles/accessoires.bin");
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
			if (_bijoux == null) return;
			using var b = new BinaryReader(new MemoryStream(_bijoux));
			for (int n = b.ReadInt32(); n > 0; n--)
			{
				int quoi = b.ReadByte(), numero = b.ReadInt16(), taille = b.ReadInt32();
				_places[quoi == 12 ? (0, numero) : (Bijou + quoi, numero)] = (-(int)b.BaseStream.Position, taille, numero == 30000); // négatif : dans l'autre fichier
				b.BaseStream.Position += taille;
			}
		}

		public static void Vider() { _octets = _bijoux = null; _places.Clear(); _lues.Clear(); }

		// quoi : 0 la tête, 1 le torse, 2 les jambes.
		public static Piece Trouver(int quoi, int numero)
		{
			if (quoi == 0 && numero > 0 && numero == ChapeauDePaille.Place) numero = 30000; // notre chapeau : son numéro change selon les mods
			if (numero <= 0 || _octets == null || !_places.TryGetValue((quoi, numero), out var ou)) return null;
			lock (_lues)
			{
				if (_lues.TryGetValue((quoi, numero), out Piece p)) return p;
				using var r = new BinaryReader(new System.IO.Compression.DeflateStream(new MemoryStream(ou.Ou < 0 ? _bijoux : _octets, Math.Abs(ou.Ou), ou.Taille), System.IO.Compression.CompressionMode.Decompress));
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
					int d = p.G[i / 4] > 9 ? -1 : Membre((Ou)p.G[i / 4]);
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

		// ---- Ailes, capes et accessoires ----
		private const int Bijou = 20;
		private enum Sorte { Ailes, Dos, Devant, Bottes, Main, Main2, Cou, Visage, Ballon, Bouclier, Taille, Barbe }
		private static readonly (Ou Ou, string Nom, Vector3 Joint)[] Libres =
		{
			(Ou.AileD, "aile", new(1.5f, 21f, -6f)), (Ou.AileG, "aile", new(-1.5f, 21f, -6f)), (Ou.Cape, "cape", new(0f, 26.6f, -6f)), (Ou.Ballon, "ballon", new(-9.3f, 12f, 1f)), (Ou.Queue, "queue", new(0f, 11f, -4.5f))
		};

		// Ce que le joueur porte et que nous avons sculpté.
		public static List<Piece> Bijoux(PlayerLook l, PlayerLook sans = null)
		{
			var r = new List<Piece>();
			if (_bijoux == null || l == null) return r;
			bool Prendre(Sorte s, int numero)
			{
				if (numero <= 0 || Trouver(Bijou + (int)s, numero) is not { } p) return false;
				r.Add(p);
				return true;
			}
			if (Prendre(Sorte.Ailes, l.Wings) && sans != null) sans.Wings = -1;
			if (Prendre(Sorte.Dos, l.Back) && sans != null) sans.Back = -1;
			if (Prendre(Sorte.Dos, l.Backpack) && sans != null) sans.Backpack = -1;
			if (Prendre(Sorte.Dos, l.Tail) && sans != null) sans.Tail = -1;
			if (Prendre(Sorte.Devant, l.Front) && sans != null) sans.Front = -1;
			if (!l.ShoeOverridesLegs && Prendre(Sorte.Bottes, l.Shoe) && sans != null) sans.Shoe = -1;
			if (Prendre(Sorte.Main, l.HandOn) && sans != null) sans.HandOn = -1;
			if (Prendre(Sorte.Main2, l.HandOff) && sans != null) sans.HandOff = -1;
			if (Prendre(Sorte.Cou, l.Neck) && sans != null) sans.Neck = -1;
			if (Prendre(Sorte.Visage, l.Face) && sans != null) { sans.Face = -1; if (l.Face == 7) sans.Halo = false; }
			if (Prendre(Sorte.Visage, l.FaceHead) && sans != null) sans.FaceHead = -1;
			if (Prendre(Sorte.Visage, l.FaceFlower) && sans != null) sans.FaceFlower = -1;
			if (Prendre(Sorte.Ballon, l.Balloon) && sans != null) sans.Balloon = -1;
			if (Prendre(Sorte.Ballon, l.BalloonFront) && sans != null) sans.BalloonFront = -1;
			if (Prendre(Sorte.Bouclier, l.Shield) && sans != null) sans.Shield = -1;
			if (Prendre(Sorte.Taille, l.Waist) && sans != null) sans.Waist = -1;
			if (!l.HeadPreventsBeard && !l.BeardHairColor && Prendre(Sorte.Barbe, l.Beard) && sans != null) sans.Beard = -1;
			return r;
		}

		// La même tenue sans les accessoires sculptés : le jeu ne dessine pas les siens en plus.
		public static PlayerLook Depouiller(PlayerLook l)
		{
			if (_bijoux == null || l.Stone) return l;
			var n = (PlayerLook)_copie.Invoke(l, null);
			return Bijoux(l, n).Count > 0 ? n : l;
		}

		// Ce qui bouge à part (ailes, cape, ballon, queue) forme ses propres morceaux.
		public static void Detacher(List<VertexPositionColorTexture> v, List<PlayerSculpt.Piece> pieces, Piece[] portees, int[] ou, int l, int h, float sens, bool cachees = false)
		{
			foreach (var (quel, nom, joint) in Libres)
			{
				int debut = v.Count / 4;
				bool brille = false;
				for (int i = 3; i < portees.Length; i++)
				{
					int avant = v.Count;
					Ajouter(v, portees[i], ou[i], l, h, sens, quel);
					brille |= v.Count > avant && portees[i].Lueur != null;
				}
				int n = v.Count / 4 - debut;
				if (n == 0) continue;
				Vector3 min = new(9999f), max = new(-9999f);
				for (int i = debut * 4; i < v.Count; i++) (min, max) = (Vector3.Min(min, v[i].Position), Vector3.Max(max, v[i].Position));
				var j = new Vector3(joint.X * sens, joint.Y, joint.Z);
				pieces.Add(new PlayerSculpt.Piece { Name = cachees && nom == "aile" ? "aile en vol" : nom, First = debut, Quads = n, Cubes = n, Min = min, Max = max, Joint = j, End = j, Glows = brille });
			}
		}

		public static Matrix Placer(PlayerSculpt.Piece p, Allure a, bool vole)
		{
			float t = a?.Temps ?? Main.GlobalTimeWrappedHourly, air = a?.Air ?? 0f, course = a == null ? 0f : a.Pas * 0.6f + a.Course * 0.5f, chute = a == null ? 0f : Math.Max(0f, a.Chute), s = p.Joint.X < 0f ? -1f : 1f;
			Matrix m;
			switch (p.Name)
			{
				case "aile en vol" when air < 0.25f: return Matrix.CreateScale(0f);
				case "aile": case "aile en vol": // repliées au sol, ouvertes en l'air ; elles battent quand on monte et planent quand on descend
				{
					float bat = air * (vole ? 1f : 0.25f), onde = MathF.Sin(t * (vole ? 15f : 4f));
					float plie = MathHelper.Lerp(1.02f + 0.03f * MathF.Sin(t * 1.8f), 0.38f + 0.22f * bat * onde, air), leve = air * (0.12f + 0.3f * chute) + 0.5f * bat * onde;
					m = Matrix.CreateRotationZ(s * leve) * Matrix.CreateRotationY(s * plie);
					break;
				}
				case "cape": m = Matrix.CreateRotationX(Math.Min(1.35f, 0.04f + 0.55f * course + 0.9f * chute + (0.03f + 0.07f * course) * MathF.Sin(t * (2f + 7f * course)))); break;
				case "ballon": m = Matrix.CreateRotationX(-0.25f * course + 0.06f * MathF.Sin(t * 1.3f)) * Matrix.CreateRotationZ(0.07f * MathF.Sin(t * 1.7f)); break;
				default: m = Matrix.CreateRotationY((0.14f + 0.15f * course) * MathF.Sin(t * (2.2f + 5f * course))); break;
			}
			m = Matrix.CreateTranslation(-p.Joint) * m * Matrix.CreateTranslation(p.Joint);
			return a == null ? m : m * a.Haut;
		}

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
			if (j) (n.Legs, n.HidesBottomSkin, n.LegsOverride, n.Robe) = (0, false, false, false);
			return n;
		}

		public static Piece[] Portees(int tete, int corps, int jambes, PlayerLook l) => new[] { Trouver(0, tete), Trouver(1, corps), Trouver(2, jambes) }.Concat(Bijoux(l)).ToArray();

		public static void Poser(PlayerSculpt.Model m, int tete, int corps, int jambes, PlayerLook look = null)
		{
			Piece[] portees = Portees(tete, corps, jambes, look);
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
						if (q >= 0) for (int i = 3; i < portees.Length; i++) { int av = r.Count; Ajouter(r, portees[i], ou[i], l, h, sens, morceaux); if (r.Count > av && portees[i].Lueur != null) p.Glows = true; }
						if (q >= 0 && portees[q]?.Lueur != null) p.Glows = true;
						(p.First, p.Quads) = (debut, r.Count / 4 - debut);
					}
				if (!cuisses) Detacher(r, m.Pieces, portees, ou, l, h, m.Pieces.Find(p => p.Name == "near arm") is { } pres && pres.Joint.X < 0f ? -1f : 1f, look?.WingsHidden ?? false);
				return r.ToArray();
			}
			m.Body.Vertices = Reprendre(m.Body.Vertices, false, m.Pieces);
			m.Bent = Reprendre(m.Bent, true, m.Halves, m.Thighs);
			m.Body.Quads = m.Body.Vertices.Length / 4;
			(m.Colours, m.ColoursWide, m.ColoursTall) = (image, l, h);
		}
	}
}
